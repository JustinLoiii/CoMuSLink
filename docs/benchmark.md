# Lake Hampen benchmark

The Python script and HTTP collection independently construct the eight-layer model. Use the reference recharge for a direct comparison. LinkPython also runs two recharge perturbations.

| Setting | Reference value |
| --- | --- |
| Grid | 8 layers × 72 rows × 84 columns |
| Horizontal cell spacing | 50 or 100 m |
| Time discretisation | 295 stress periods × 10 days, with 10 time steps per period |
| Boundary packages | Areal recharge, general-head boundaries, streams and lakes |
| Period-end head records | 295 × 8 = 2,360 layer records |
| Final elapsed time | 254,880,000 s or 2,950 days |

## Python outputs

Run the following from the CoMuSLink root after installing [LinkPython](../LinkPython/README.md).

```sh
python LinkPython/examples/hampen.py --keep-native
```

Inspect `hampen-output/recharge_response.csv`. The last three rows of the reference Windows run give the following differences in hydraulic head relative to the unscaled run.

| Recharge multiplier | Common valid layer cells at day 2,950 | Area-weighted mean change (m) |
| ---: | ---: | ---: |
| 0.8 | 30,006 | −0.3952 |
| 1.0 | 30,006 | 0.0000 |
| 1.2 | 30,006 | +0.2693 |

For each period, the comparison retains cells with nonzero `IBOUND` and valid heads in all three runs. Each layer cell contributes its horizontal area as a weight. The number of valid cells can change with time.

## HTTP outputs

Start [LinkAPI](../LinkAPI/README.md) and run the [collection](../LinkAPI/Example/hampen/LinkAPI-Hampen.postman_collection.json). The Windows reference run completed 20 HTTP requests and 23 Postman assertions. In the run summary, check the dimensions, period count and duration. Where `LAKBD.out` is available, check the lake-stage response.

| Lake | Period-end values | Final simulated stage (m) |
| --- | ---: | ---: |
| 1 | 295 | 79.5127 |
| 2 | 295 | 78.8750 |

The viewer rounds the displayed stages to three decimal places. The bundled Linux solver provides heads but omits `LAKBD.out`.

## Compare the head files

On the Windows reference build, the `CELLHH.out` files from LinkPython at 1.0× recharge, LinkAPI and the archived LinkGIS run were byte-identical. Each file contained 57,196,960 bytes. Use the following check with the Python and API runs you produced on the same platform. Replace `RUN_ID` with the identifier returned by LinkAPI. The paths assume the default output locations.

```python
from pathlib import Path
from hashlib import sha256

run_id = "RUN_ID"
paths = [
    Path("hampen-output/native/recharge-1.0/Data.out/CELLHH.out"),
    Path("LinkAPI/.linkapi-local/runs") / run_id / "Data.out/CELLHH.out",
]
for path in paths:
    print(path.stat().st_size, sha256(path.read_bytes()).hexdigest())
```

When comparing builds on different platforms, compare heads numerically by period, layer, row and column.

[Lake Hampen case background](https://doi.org/10.3390/w14193054) · [Back to CoMuSLink](../README.md)
