from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch
from uuid import uuid4

from django.test import TestCase
from rest_framework.test import APIClient

from LinkAPIDis.models import (
    LinkAPICtrlParsModel,
    LinkAPIDisModel,
    LinkAPIGridParsModel,
    LinkAPILpfPropModel,
    LinkAPIOutParsModel,
    LinkAPIPeriodModel,
    LinkAPISpaceModel,
)


class RunResultsTests(TestCase):
    def setUp(self):
        temporary = TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.run_root = Path(temporary.name)
        run_settings = self.settings(RUN_ROOT=self.run_root)
        run_settings.enable()
        self.addCleanup(run_settings.disable)
        self.api = APIClient()
        self.identity = {"user_name": "example", "project_name": "Hampen test"}
        project = LinkAPIDisModel.objects.create(**self.identity)
        LinkAPICtrlParsModel.objects.create(linkapi_dis=project, intblkm=2, time_unit="Second")
        LinkAPIOutParsModel.objects.create(linkapi_dis=project)
        LinkAPISpaceModel.objects.create(
            linkapi_dis=project, data={"atti": ["C", "R"], "num_id": [1, 1], "delt": [100, 100]},
        )
        LinkAPILpfPropModel.objects.create(linkapi_dis=project, data={"type": [1], "cbd": [0], "ibs": [0]})
        LinkAPIGridParsModel.objects.create(linkapi_dis=project, data={"ibound": [1], "top": [10], "bot": [0]})
        LinkAPIPeriodModel.objects.create(linkapi_dis=project, period={
            "1": {"period_len": 864000, "num_step": 2, "multr": 1},
        })

    def test_success_publishes_native_data_and_viewer(self):
        lake_table = b"IPER ISTEP TLEN LAKEID PNDSTAGE\n1 -1 864000 1 80.1\n1 1 432000 1 79.3\n"

        def native_run(project_dir):
            output = Path(project_dir).parent / "Data.out"
            (output / "LAKBD.out").write_bytes(lake_table)
            return True, "complete"

        with patch("LinkAPIRun.views.LinkAPIRunView.run", side_effect=native_run):
            response = self.api.post("/api/run/", self.identity, format="json")
        self.assertEqual(response.status_code, 200)
        started = response.json()
        run_id = started["run_id"]
        self.assertIn(run_id, started["viewer_url"])
        result = self.api.get(f"/api/results/{run_id}/").json()
        self.assertEqual((result["stress_periods"], result["duration"]), (1, 864000))
        stages = self.api.get(result["lake_stage_url"]).json()
        self.assertEqual(stages["lakes"], [{
            "lake_id": 1, "points": [{"period": 1, "elapsed_time": 864000, "stage_m": 80.1}],
        }])
        self.assertEqual(b"".join(self.api.get(result["outputs"]["LAKBD.out"]).streaming_content), lake_table)
        self.assertEqual(self.api.get(f"/api/results/{run_id}/files/other.out/").status_code, 404)
        self.assertEqual(self.api.get("/examples/hampen/").status_code, 200)

    def test_failed_or_unknown_runs_have_no_public_result(self):
        with patch("LinkAPIRun.views.LinkAPIRunView.run", return_value=(False, "native error")):
            response = self.api.post("/api/run/", self.identity, format="json")
        self.assertEqual(response.status_code, 400)
        run_id = next(self.run_root.iterdir()).name
        self.assertEqual(self.api.get(f"/api/results/{run_id}/").status_code, 404)
        self.assertEqual(self.api.get(f"/api/results/{uuid4()}/lake-stage/").status_code, 404)

    def test_uniform_and_explicit_recharge_match(self):
        compact = {"uniform": {"cells": [[1, 1, 1]], "rates": {"1": 1e-8}}}
        expanded = {"data": {"1": [[1, 1, 1, 1e-8]]}}
        for form in (compact, expanded):
            response = self.api.post("/api/linkAPIRCH/", dict(self.identity, rech=2, **form), format="json")
            self.assertEqual(response.status_code, 201)
            saved = self.api.get("/api/linkAPIRCH/", self.identity).json()
            self.assertEqual(saved["data"], expanded["data"])
        invalid = {"uniform": {"cells": [[1, 1, 1]], "rates": {"2": 1e-8}}}
        self.assertEqual(self.api.post("/api/linkAPIRCH/", dict(self.identity, rech=2, **invalid), format="json").status_code, 400)
