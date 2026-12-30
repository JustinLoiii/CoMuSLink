# Contributing to CoMuSLink

For a reproducible modelling issue, identify the workflow, operating system, component version or commit and the smallest example that demonstrates the behaviour. Include expected and actual values with units. For spatial problems, specify the layer, row and column. For transient problems, include the stress period and time step.

## Validate a change

| Component | Run from its directory | Check |
| --- | --- | --- |
| LinkPython | `python -m pip install .` then `python examples/hampen.py` | Head frames, CSVs and [benchmark values](docs/benchmark.md) |
| LinkAPI | `python manage.py check` then `python manage.py test` | Service configuration, response handling and recharge equivalence |
| LinkAgent | `msbuild LinkAgent.csproj /t:Test /p:Configuration=Release` | Offline validation and approval rules |
| LinkAgent web client | `npm ci` then `npm run build` from `AgentWeb/` | TypeScript and production bundle |

For a change to the service contract, update the API reference and collection generator. Run `python Example/hampen/build_collection.py` from LinkAPI and exercise the resulting collection against a fresh local database.

Include a short description of the change, the checks run and any change in model outputs. Keep credentials, full project directories, generated runs and proprietary desktop files out of submissions. See [security guidance](SECURITY.md).
