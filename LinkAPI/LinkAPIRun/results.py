"""Publish completed runs and read native solver results."""

from collections import defaultdict
import json
import math
from pathlib import Path

from django.conf import settings
from django.http import FileResponse, JsonResponse
from django.urls import reverse
from django.views.decorators.http import require_safe


def write_result(request, run_id, project, dimensions, time_unit, periods):
    directory = settings.RUN_ROOT / str(run_id)
    output_names = sorted(path.name for path in (directory / "Data.out").glob("*.out") if path.is_file())
    base = {"run_id": run_id}
    summary = {
        "run_id": str(run_id),
        "project_name": project.project_name,
        "grid": dimensions,
        "stress_periods": len(periods),
        "duration": sum(float(period["period_len"]) for period in periods.values()),
        "time_unit": time_unit,
        "outputs": {name: reverse("run-output", kwargs={**base, "filename": name}) for name in output_names},
        "lake_stage_url": reverse("lake-stage", kwargs=base) if "LAKBD.out" in output_names else None,
        "viewer_url": f'{reverse("hampen-viewer")}?run={run_id}',
    }
    if not output_names:
        raise ValueError("The solver completed without producing any output files.")

    temporary = directory / "result.tmp"
    temporary.write_text(json.dumps(summary, ensure_ascii=False), encoding="utf-8")
    temporary.replace(directory / "result.json")
    return {
        "success": "Model run successful!",
        "run_id": str(run_id),
        "results_url": request.build_absolute_uri(reverse("run-result", kwargs=base)),
        "viewer_url": request.build_absolute_uri(summary["viewer_url"]),
    }


def load_result(run_id):
    directory = settings.RUN_ROOT / str(run_id)
    try:
        return directory, json.loads((directory / "result.json").read_text(encoding="utf-8"))
    except FileNotFoundError:
        return directory, None


@require_safe
def run_result(request, run_id):
    _, summary = load_result(run_id)
    if summary is None:
        return JsonResponse({"error": "Completed simulation not found."}, status=404)
    return JsonResponse(summary)


@require_safe
def run_output(request, run_id, filename):
    directory, summary = load_result(run_id)
    if summary is not None and filename in summary["outputs"]:
        try:
            handle = (directory / "Data.out" / filename).open("rb")
            return FileResponse(handle, as_attachment=True, filename=filename, content_type="application/octet-stream")
        except FileNotFoundError:
            pass
    return JsonResponse({"error": "Output file not found."}, status=404)


def period_end_stages(path: Path):
    by_lake = defaultdict(dict)
    with path.open(encoding="ascii") as handle:
        columns = next(handle).split()
        fields = [columns.index(name) for name in ("IPER", "ISTEP", "TLEN", "LAKEID", "PNDSTAGE")]
        for line in handle:
            if not line.strip():
                continue
            entry = line.split()
            period, step, elapsed, lake, stage = (entry[index] for index in fields)
            period, step, lake = int(period), int(step), int(lake)
            elapsed, stage = float(elapsed), float(stage)
            if not (math.isfinite(elapsed) and math.isfinite(stage)):
                raise ValueError("Non-finite value in the lake balance output.")

            # A negative step marks an explicit period-end total. With per-step
            # output, the last step provides the stage at the end of the period.
            rank = (step < 0, step)
            previous = by_lake[lake].get(period)
            if previous is None or rank > previous[0]:
                by_lake[lake][period] = (rank, elapsed, stage)

    return [
        {"lake_id": lake, "points": [
            {"period": period, "elapsed_time": elapsed, "stage_m": stage}
            for period, (_, elapsed, stage) in sorted(periods.items())
        ]}
        for lake, periods in sorted(by_lake.items())
    ]


@require_safe
def lake_stage(request, run_id):
    directory, summary = load_result(run_id)
    if summary is None or "LAKBD.out" not in summary["outputs"]:
        return JsonResponse({"error": "Lake balance output is unavailable for this run."}, status=404)
    try:
        series = period_end_stages(directory / "Data.out" / "LAKBD.out")
    except (OSError, ValueError, IndexError, StopIteration) as error:
        return JsonResponse({"error": f"Could not read lake balance output: {error}"}, status=422)
    if not series:
        return JsonResponse({"error": "The lake balance output contains no stage records."}, status=422)
    return JsonResponse({"time_unit": summary["time_unit"], "source": "LAKBD.out", "lakes": series})
