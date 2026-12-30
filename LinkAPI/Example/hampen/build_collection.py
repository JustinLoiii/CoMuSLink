"""Build the self-contained LinkAPI Postman collection."""

import json
from pathlib import Path

import parameters as model


EXAMPLE_DIR = Path(__file__).resolve().parent
COLLECTION_FILE = EXAMPLE_DIR / "LinkAPI-Hampen.postman_collection.json"
LAYERS, ROWS, COLUMNS = 8, 72, 84
PERIODS = len(model.AREAL_RECHARGE_M_S)
PERIOD_SECONDS = 10 * 86400
ROW_SPACING = [100] * 27 + [50] * 30 + [100] * 15
COLUMN_SPACING = [100] * 20 + [50] * 50 + [100] * 14
MODEL_KEY = {"user_name": "{{user_name}}", "project_name": "{{project_name}}"}
CONTROL = {
    "num_layer": LAYERS, "num_row": ROWS, "num_col": COLUMNS,
    "dim_unit": "m", "time_unit": "Second", "x_coord": 50, "y_coord": 5650,
    "sim_mtd": 1, "sim_type": 2, "acc_lambda": -1, "intblkm": 2, "solve": 2,
    "max_iter": 2000, "damp": 1, "h_close": 0.0001, "r_close": 0.001,
    "relax": 0, "theta": 0.7, "gamma": 0.05, "akappa": 0.5, "n_iter": 3,
    "hno_flo": -1e30, "ch_flg": 0, "wd_flg": 0, "wet_fct": 0.1,
    "newt_iter": 1, "hd_wet": 1, "reg_sta": 0, "mul_td": 1, "num_td": 5,
}
OUTPUT = dict.fromkeys(
    ("cell_bd", "cell_dd", "cell_flo", "ibs", "sub", "ndb", "db", "reg_bd"), 0,
)
OUTPUT.update(dict.fromkeys(("gdw_bd", "lyr_bd", "cell_hh", "lak_bd", "segm_bd", "rech_bd"), 2))


def compact_json(data):
    return json.dumps(data, ensure_ascii=False, separators=(",", ":"), allow_nan=False)


def script_event(listen, script):
    return {"listen": listen, "script": {"type": "text/javascript", "exec": script.strip().splitlines()}}


def request(name, route, description, *, data=None, before="", after="", code=201):
    method = "GET" if data is None else "POST"
    item = {
        "name": name,
        "request": {
            "method": method,
            "header": [{"key": "Accept", "value": "application/json"}],
            "url": {"raw": "{{base_url}}" + route, "host": ["{{base_url}}"], "path": route.strip("/").split("/") + [""]},
            "description": description,
        },
        "event": [],
    }
    if data is not None:
        body = dict(MODEL_KEY, **data)
        raw = json.dumps(body, indent=2, ensure_ascii=False, allow_nan=False)
        for variable in ("grid_fields", "ghb_records"):
            placeholder = "{{" + variable + "}}"
            raw = raw.replace(json.dumps(placeholder), placeholder)
        item["request"]["body"] = {"mode": "raw", "raw": raw, "options": {"raw": {"language": "json"}}}
        item["request"]["header"].append({"key": "Content-Type", "value": "application/json"})
    if before:
        item["event"].append(script_event("prerequest", before))
    item["event"].append(script_event("test", f'pm.test("HTTP {code}", () => pm.response.to.have.status({code}));\n{after}'))
    return item


def model_requests():
    spacing = {
        "atti": ["C"] * ROWS + ["R"] * COLUMNS,
        "num_id": [*range(1, ROWS + 1), *range(1, COLUMNS + 1)],
        "delt": ROW_SPACING + COLUMN_SPACING,
    }
    periods = {
        period: {"period_len": PERIOD_SECONDS, "num_step": 10, "multr": 1}
        for period in range(1, PERIODS + 1)
    }
    return [
        request("Create the Hampen project", "/api/createModel/", "Create a project in the service database.", data={}),
        request("Solver controls", "/api/linkAPICtrlPars/", "Set grid dimensions, units and the solver configuration.", data=CONTROL),
        request("Output controls", "/api/linkAPIOutPars/", "Write water balance and head output at stress-period ends.", data=OUTPUT),
        request("Row and column spacing", "/api/linkAPISpace/", "Assign the 50 m and 100 m subdivisions. In the native format, C indexes the rows and R indexes the columns.", data={"data": spacing}),
        request("Layer properties", "/api/linkAPILpfProperty/", "Configure all eight LPF layers.", data={"data": {"type": [1] * LAYERS, "cbd": [0] * LAYERS, "ibs": [0] * LAYERS}}),
        request("Grid geometry and hydraulic fields", "/api/linkAPIGridPars/", "The pre-request script constructs the layer-row-column arrays from the material zones, interface elevations and initial heads.", data={"data": "{{grid_fields}}"}, before=grid_script()),
        request("Stress periods", "/api/linkAPIPeriod/", "Define 295 periods of 10 days, each with ten time steps.", data={"period": periods}),
    ]


def grid_script():
    constants = {
        "materialProperties": model.HYDRAULIC_PROPERTIES,
        "zoneRows": model.GRID_ZONES,
        "outsideElevations": model.OUTSIDE_INTERFACE_M,
        "interfaceElevations": model.INTERFACE_ELEVATIONS_M,
        "initialHeads": model.INITIAL_HEAD_M,
    }
    lines = [f"const {name} = {compact_json(value)};" for name, value in constants.items()]
    return "\n".join(lines) + f"""
const layers = {LAYERS};
const columns = {COLUMNS};
const layerSize = {ROWS} * columns;
const zones = zoneRows.join("");
const materialAt = cell => materialProperties[zones.charCodeAt(cell) - 65];
const footprint = new Int32Array(layerSize).fill(-1);
let inside = 0;
for (let cell = 0; cell < layerSize; cell++) {{
    for (let layer = 0; layer < layers; layer++) {{
        if (materialAt(layer * layerSize + cell)[0] !== 0) {{
            footprint[cell] = inside++;
            break;
        }}
    }}
}}
const fields = {{
    top: [], bot: [], ibound: [], kx: [], ky: [], kz: [],
    vkcb: [], tkcb: [], sc1: [], sc2: [], wet_dry: [], shead: []
}};
const elevation = (layer, cell) => footprint[cell] < 0
    ? outsideElevations[layer]
    : interfaceElevations[layer][footprint[cell]];
for (let layer = 0; layer < layers; layer++) {{
    let active = 0;
    for (let cell = 0; cell < layerSize; cell++) {{
        const [ibound, kx, kz, storage, yieldValue] = materialAt(layer * layerSize + cell);
        fields.top.push(elevation(layer, cell));
        fields.bot.push(elevation(layer + 1, cell));
        fields.ibound.push(ibound);
        fields.kx.push(kx);
        fields.ky.push(kx);
        fields.kz.push(kz);
        fields.vkcb.push(0);
        fields.tkcb.push(0);
        fields.sc1.push(storage);
        fields.sc2.push(yieldValue);
        fields.wet_dry.push(0);
        fields.shead.push(ibound !== 0 ? initialHeads[layer][active++] : 0);
    }}
}}
pm.variables.set("grid_fields", JSON.stringify(fields));
"""


def groundwater_requests():
    recharge_cells = [
        [1, row, column] for row, zone_row in enumerate(model.GRID_ZONES[:ROWS], 1)
        for column, zone in enumerate(zone_row, 1)
        if model.HYDRAULIC_PROPERTIES[ord(zone) - ord("A")][0] != 0
    ]
    recharge = {"rech": 2, "uniform": {"cells": recharge_cells, "rates": dict(enumerate(model.AREAL_RECHARGE_M_S, 1))}}
    ghb_script = f"""
const boundaryCells = {compact_json(model.WESTERN_BOUNDARY_CELLS)};
const boundaryStages = {compact_json(model.WESTERN_HEADS_M)};
const records = {{}};
boundaryStages.forEach((stages, index) => {{
    const period = [];
    for (let layer = 5; layer <= 8; layer++) {{
        boundaryCells.forEach(([row, column, series, conductance]) => {{
            const stage = stages[series];
            period.push([layer, row, column, stage, stage, conductance]);
        }});
    }}
    records[index + 1] = period;
}});
pm.variables.set("ghb_records", JSON.stringify(records));
"""
    return [
        request("Areal recharge", "/api/linkAPIRCH/", "Assign each of the 295 recharge rates to the 4,210 listed active top-layer cells.", data=recharge),
        request("General-head boundaries", "/api/linkAPIGHB/", "Construct the western boundary cells and period water levels in layers five to eight. A record is [layer, row, column, start head, end head, conductance].", data={"data": "{{ghb_records}}"}, before=ghb_script),
    ]


def stream_requests():
    control = {1: [0, 0, 0, 0, 0, 1, 0, 0, 0], 2: [2, 2, 0, 0, 0, 1, 0, 0, 0]}
    forcing = [1, 0, 0, 0, 0, 0, 0, 0, 0, 2e-8, 0, 0]
    periods = {segment: {period: forcing for period in range(1, PERIODS + 1)} for segment in control}
    grid = {segment: [] for segment in control}
    for segment, cell_id, layer, row, column, length, bed, width, conductivity, thickness, slope in model.STREAM_CELLS:
        grid[segment].append([layer, row, column, cell_id, length, bed, width, 0, 0,
                              conductivity, thickness, slope, 0.022])
    return [
        request("Stream control", "/api/linkAPISTR/ctrlpars/", "Set the two stream segments and their routing.", data={"data": control}),
        request("Stream forcing", "/api/linkAPISTR/period/", "Set the forcing for both segments through all 295 periods.", data={"data": periods}),
        request("Stream cells", "/api/linkAPISTR/grid/", "Assign 55 cells their channel geometry and hydraulic properties.", data={"data": grid}),
        request("Stream water use", "/api/linkAPISTR/wateruse/", "Set the stream water-use table. This benchmark has no water-use records.", data={"data": {}}),
        request("Stream drains", "/api/linkAPISTR/drn/", "Set the stream drain table. This benchmark has no stream-drain records.", data={"data": {}}),
    ]


def lake_requests():
    control = {
        1: [2, 0, 0, 0, 78.7, 75.9, 2.5, 2.5, 10, 79.5, 1.0, 0.022, 0.0184709283649213],
        2: [1, 0, 0, 0, 78.7, 65.9, 2.5, 2.5, 10, 78.9, 0.7, 0.022, 0.001708775064323],
    }
    periods = {
        lake: {period: [precip, 0, response, evaporation, 1, 0, 0, 0]
               for period, (precip, response, evaporation) in enumerate(model.LAKE_PERIOD_FORCING, 1)}
        for lake in control
    }
    grid = {lake: [] for lake in control}
    for lake, cell_id, layer, row, column, bed, leakance, storage in model.LAKE_BED_CELLS:
        grid[lake].append([layer, row, column, cell_id, bed, leakance, storage, 0.3])
    return [
        request("Lake control", "/api/linkAPILAK/ctrlpars/", "Configure the two lake units, initial stages, outlets and geometry settings.", data={"data": control}),
        request("Lake forcing", "/api/linkAPILAK/period/", "Assign precipitation, runoff and evaporation for all 295 periods.", data={"data": periods}),
        request("Lake cells", "/api/linkAPILAK/grid/", "Assign bathymetry, leakance and storage to 379 lakebed cells.", data={"data": grid}),
    ]


def result_requests():
    require_run_id = """
const runId = pm.variables.get("run_id") || "";
if (!/^[a-f0-9]{8}-(?:[a-f0-9]{4}-){3}[a-f0-9]{12}$/i.test(runId)) {
    console.error("Set the collection's run_id from a completed run, or send Run Hampen simulation first.");
    pm.execution.skipRequest();
}
"""
    return [
        request("Run Hampen simulation", "/api/run/", "Run the model. Open viewer_url in a browser to inspect this run.", data={}, code=200, after="""
if (pm.response.code === 200) {
    const result = pm.response.json();
    pm.test("Run provides a result and viewer URL", () => {
        pm.expect(result.success).to.equal("Model run successful!");
        pm.expect(result.run_id).to.match(/^[a-f0-9-]{36}$/);
        pm.expect(result.viewer_url).to.include(result.run_id);
    });
    pm.collectionVariables.set("run_id", result.run_id);
    pm.collectionVariables.unset("has_lake_stage");
    console.log("Result viewer: " + result.viewer_url);
}
"""),
        request("Inspect completed run", "/api/results/{{run_id}}/", "Get the grid, stress-period count and the native output routes. Run the simulation first or enter a completed run ID in the collection variables.", code=200, before=require_run_id, after="""
if (pm.response.code === 200) {
    const result = pm.response.json();
    pm.test("Eight layers and 295 periods", () => {
        pm.expect(result.grid).to.deep.equal([8, 72, 84]);
        pm.expect(result.stress_periods).to.equal(295);
        pm.expect(result.outputs).to.have.property("CELLHH.out");
    });
    pm.collectionVariables.set("has_lake_stage", result.lake_stage_url ? "1" : "0");
}
"""),
        request("Read lake stages", "/api/results/{{run_id}}/lake-stage/", "Read the simulated lake stages at the end of every stress period. Run the simulation first or enter a completed run ID in the collection variables.", code=200, before=require_run_id + """
if (pm.collectionVariables.get("has_lake_stage") === "0") {
    pm.execution.skipRequest();
}
""", after="""
if (pm.response.code === 200) {
    const result = pm.response.json();
    pm.test("Two 295-period lake-stage series", () => {
        pm.expect(result.source).to.equal("LAKBD.out");
        pm.expect(result.lakes).to.have.lengthOf(2);
        result.lakes.forEach(lake => {
            pm.expect(lake.points).to.have.lengthOf(295);
            pm.expect(lake.points[294].elapsed_time).to.equal(254880000);
        });
        pm.expect(result.lakes.map(lake => lake.points[294].stage_m)).to.deep.equal([79.5127, 78.8750]);
    });
}
"""),
    ]


def collection():
    folders = [
        ("Model and discretisation", model_requests()),
        ("Groundwater boundaries", groundwater_requests()),
        ("Streams", stream_requests()),
        ("Lakes", lake_requests()),
        ("Run and results", result_requests()),
    ]
    return {
        "info": {
            "name": "LinkAPI · Hampen Lake",
            "description": "Build the complete Hampen Lake model through the LinkAPI HTTP API, run it and inspect the outputs.",
            "schema": "https://schema.getpostman.com/json/collection/v2.1.0/collection.json",
        },
        "variable": [
            {"key": "base_url", "value": "http://127.0.0.1:8770"},
            {"key": "user_name", "value": "linkapi-hampen"},
            {"key": "project_name", "value": "Hampen Lake"},
            {"key": "run_id", "value": ""},
            {"key": "has_lake_stage", "value": ""},
        ],
        "item": [{"name": name, "item": requests} for name, requests in folders],
    }


if __name__ == "__main__":
    COLLECTION_FILE.write_text(
        json.dumps(collection(), ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n",
    )
    print(COLLECTION_FILE)
