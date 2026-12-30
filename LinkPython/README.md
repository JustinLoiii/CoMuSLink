# LinkPython

**CoMuSLink · Programmatic groundwater modelling**

Build an eight-layer groundwater model from Python, run SkyCoMuS and compare the simulated response to changes in areal recharge. The [Lake Hampen example](examples/hampen.py) contains the grid geometry, material properties, time series and boundary definitions.

![Simulated hydraulic heads by layer, spatial head distribution and response to three recharge multipliers at Lake Hampen.](assets/Hampen.png)

## Quick start

From the LinkPython directory, use a Python 3.8+ virtual environment on 64-bit Windows or x86-64 Linux. The package includes both native solver builds. Installation adds NumPy and Matplotlib.

```sh
python -m pip install .
python examples/hampen.py
```

Open `hampen-output/Fig05_Programmatic_modelling_Preview.png`. The three simulations use 0.8, 1.0 and 1.2 times the reference recharge. Each covers 295 ten-day stress periods with ten time steps per period.

| Option | Default | Effect |
| --- | --- | --- |
| `--output PATH` | `hampen-output` | Set the destination for figures, CSVs, logs and the verification manifest. |
| `--jobs N` | `1` | Run one, two or three solver processes concurrently. Each can use up to five threads. |
| `--keep-native` | Off | Retain the model files in `native/recharge-*/Data.in` and `Data.out`. |

For shapefile export, install the optional geospatial dependencies with `python -m pip install ".[geo]"`.

## Build a model in Python

The following example writes the reference inputs without starting the solver. Run it from the LinkPython directory.

```python
from pathlib import Path
from examples.hampen import build_model

model = build_model(Path("hampen-reference"), recharge_factor=1.0)
model.write_files()
```

[Model construction](examples/hampen.py) starts with `LinkPythonModel`, `LinkPythonConPars` and `LinkPythonOutputPars`. It then sets layer properties, stress periods and cell arrays, followed by recharge, general-head boundaries, streams and lakes. The full example runs each scenario in its own process and checks its head records before analysis.

## Read the results

| Panel | Quantity | File |
| --- | --- | --- |
| (a) | Area-weighted mean head for each layer and period at reference recharge | `layer_heads.csv` |
| (b) | Spatial median and 5th to 95th percentiles of head, weighted by cell area | `head_distribution.csv` |
| (c) | Area-weighted head change relative to the reference over cells valid in all three runs | `recharge_response.csv` |

The day 2,950 comparison uses 30,006 layer cells in the reference Windows run. Mean head changes are −0.3952 m at 0.8× recharge and +0.2693 m at 1.2× recharge. The percentile band in panel (b) describes spatial variation across cells.

`verification.json` records grid dimensions, time coverage and file checksums. Both native builds produce `CELLHH.out`. The bundled Linux solver omits the lake-balance file `LAKBD.out`.

[Case background](https://doi.org/10.3390/w14193054) · [Model classes](linkpython/LinkPythonDis/) · [Boundary packages](linkpython/LinkPythonPackage/) · [Results](linkpython/LinkPythonResult/)

## Citation and licence

**Zhenjiang Wu and Wen Lu** · [Software citation](CITATION.cff)  
*CoMuSLink: Decoupling groundwater modelling workflows from numerical simulation*

[MIT](LICENSE) covers original source code, examples and documentation. The [native binaries](LICENSE-BINARY.txt) are supplied for non-commercial research and teaching.
