# LinkAPI

**CoMuSLink · Groundwater modelling over HTTP**

Build a SkyCoMuS model through a REST service and retrieve each run by its unique identifier. The [Postman collection](Example/hampen/LinkAPI-Hampen.postman_collection.json) constructs the Lake Hampen model, starts the simulation and queries the results.

![LinkAPI results viewer showing both simulated lake-stage series at the end of the 2,950-day Hampen run.](assets/Hampen.png)

## Start a local service

From the LinkAPI directory, use Python 3.10+ on 64-bit Windows or x86-64 Linux. The service uses SQLite by default. The solver libraries are included.

```sh
python -m venv .venv
```

Activate the environment with `.\.venv\Scripts\Activate.ps1` in PowerShell or `source .venv/bin/activate` in Bash.

```sh
python -m pip install -r requirements.txt
python manage.py migrate
python manage.py runserver 127.0.0.1:8770 --noreload
```

Open [the local viewer](http://127.0.0.1:8770/examples/hampen/). It prompts for a run ID until the first simulation completes. Keep the development server on the loopback interface.

## Reproduce Lake Hampen

1. Import [the Hampen collection](Example/hampen/LinkAPI-Hampen.postman_collection.json) into Postman Desktop. For another run in the same database, set a fresh `project_name`.
2. Run the collection in order. The grid and general-head requests use pre-request scripts to expand their arrays. The modelling inputs travel in the HTTP requests.
3. Wait for `Run Hampen simulation` to finish. Copy `viewer_url` from its JSON response into a browser.
4. Move the pointer over the plot or focus it and use the arrow keys. On day 2,950, the Windows example shows **79.513 m** for Lake 1 and **78.875 m** for Lake 2.

The lake-stage route reads `LAKBD.out`. The bundled Linux solver omits this file, so the collection skips the lake-stage request when that output is unavailable. The run summary lists the outputs present on disk.

### Inspect an existing run

The simulation response includes `results_url` and `viewer_url`. To reuse a run in Postman, set `run_id` and execute the two result requests. If a proxy returns HTTP 502, add `127.0.0.1` and `localhost` to its bypass list.

## Request sequence

| Step | Request | Contents |
| --- | --- | --- |
| Create the project | `POST /api/createModel/` | User and project names |
| Configure the model | `POST /api/linkAPICtrlPars/`, `POST /api/linkAPIOutPars/` | Grid size, solver settings, units and output frequency |
| Build the grid | `POST /api/linkAPISpace/`, `POST /api/linkAPILpfProperty/`, `POST /api/linkAPIGridPars/` | Horizontal spacing, layer properties, interfaces, IBOUND, conductivity, storage and initial heads |
| Define the simulation period | `POST /api/linkAPIPeriod/` | 295 ten-day stress periods with ten time steps per period |
| Apply groundwater boundaries | `POST /api/linkAPIRCH/`, `POST /api/linkAPIGHB/` | Areal recharge and western general-head boundaries |
| Configure streams | `POST /api/linkAPISTR/{ctrlpars,period,grid,wateruse,drn}/` | Stream routing, forcing, channel grid and the two empty optional tables |
| Configure lakes | `POST /api/linkAPILAK/{ctrlpars,period,grid}/` | Two lake units, forcing and lakebed cells |
| Run the solver | `POST /api/run/` | User and project names |
| Read the result | `GET /api/results/{run_id}/`, `GET /api/results/{run_id}/lake-stage/` | Run summary and period-end stages when the solver provides `LAKBD.out` |

The [model parameters](Example/hampen/parameters.py) and [collection generator](Example/hampen/build_collection.py) contain the input values and request construction. After editing them, regenerate the collection with `python Example/hampen/build_collection.py`.

To run the same collection from the terminal with Node.js, use the following command while the service is running.

```text
npx --yes newman run Example/hampen/LinkAPI-Hampen.postman_collection.json --bail --timeout-request 1200000
```

## Test the service

Run `python manage.py check` and `python manage.py test` in the activated environment. The tests cover output retrieval, failed runs and equivalent recharge representations. The full collection exercises the native solver.

## Service configuration

The default state directory is `.linkapi-local`. Set `LINKAPI_STATE_DIR` to use a separate database and output directory. Completed runs are stored under `runs/<run_id>` with their generated `Data.in`, solver `Data.out` and result metadata.

For MySQL, set `LINKAPI_MYSQL_DATABASE`, `LINKAPI_MYSQL_USER` and `LINKAPI_MYSQL_PASSWORD`. The optional `LINKAPI_MYSQL_HOST` and `LINKAPI_MYSQL_PORT` default to `localhost` and `3306`. Use an empty database for the LinkAPI migrations. Set `LINKAPI_SECRET_KEY` to a persistent private value for deployments. See the [API reference](API.md) for the endpoint contracts.

## Citation and licence

**Zhenjiang Wu and Wen Lu** · [Software citation](CITATION.cff)  
*CoMuSLink: Decoupling groundwater modelling workflows from numerical simulation*

[MIT](LICENSE) covers original source code, examples and documentation. The [native binaries](LICENSE-BINARY.txt) are supplied for non-commercial research and teaching.
