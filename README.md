<h1 align="center">CoMuSLink</h1>

<p align="center"><strong>Decoupling groundwater modelling workflows from numerical simulation</strong></p>
<p align="center">
  <a href="LinkPython/README.md">LinkPython</a> &nbsp;·&nbsp;
  <a href="LinkAPI/README.md">LinkAPI</a> &nbsp;·&nbsp;
  <a href="docs/LinkGIS.md">LinkGIS</a> &nbsp;·&nbsp;
  <a href="LinkAgent/README.md">LinkAgent</a>
</p>

![CoMuSLink connects spatial modelling, natural-language assistance, Python experiments and HTTP services to SkyCoMuS.](assets/CoMuSLink.png)

CoMuSLink gives groundwater modellers four ways to work with **SkyCoMuS**. Build a model on a map, run a recharge experiment in Python, submit a simulation over HTTP or ask an assistant to inspect the active desktop project. Each workflow prepares inputs for the same numerical model.

## Choose a workflow

| Workflow | Requirements |
| --- | --- |
| **[LinkPython](LinkPython/README.md)** · Build the Lake Hampen model and vary recharge. | Python 3.8+ and the bundled solver |
| **[LinkAPI](LinkAPI/README.md)** · Run a model over HTTP and retrieve lake stages. | Python 3.10+ and an HTTP client |
| **[LinkGIS](docs/LinkGIS.md)** · Map aquifer properties and examine simulated heads. | Windows, ArcGIS Desktop 10.4 and the [installer](LinkGIS/LinkGIS-Setup.exe) |
| **[LinkAgent](LinkAgent/README.md)** · Inspect a project and review edits in natural language. | LinkGIS and a DeepSeek key for LLM requests |

## Install LinkGIS

**[Download LinkGIS for ArcMap](https://github.com/JustinLoiii/CoMuSLink/raw/refs/heads/main/LinkGIS/LinkGIS-Setup.exe)** · Windows x86 · 88.0 MiB · [Installation guide and SHA-256](docs/LinkGIS.md)

Setup includes LinkAgent, the SkyCoMuS solver, Xceed Extended WPF Toolkit 4.5.0 and FlexCell Grid Control 4.4.4. Both controls install with LinkGIS. You need a licensed ArcGIS Desktop 10.4 installation with ArcObjects and .NET Framework 4.5.2. LinkAgent uses your own DeepSeek API key for language model requests.

**Third-party terms.** The [Xceed community licence](https://www.nuget.org/packages/Extended.Wpf.Toolkit/4.5.0/License) limits non-commercial deployment and distribution to **fewer than ten users**. Wider distribution requires separate authorisation from Xceed. [FlexCell](https://www.grid2000.com/buynow.html) is proprietary and has separate redistribution terms. The CoMuSLink licences grant no additional rights to either control.

## Reproduce the Lake Hampen example

The example represents Lake Hampen, Denmark, with **8 layers, 72 rows and 84 columns**. Each of the **295** stress periods spans ten days. The Python script and Postman collection each contain the inputs to construct the model from scratch.

From the repository root, run the Python example in an isolated Python environment on 64-bit Windows or x86-64 Linux.

```sh
python -m pip install ./LinkPython
python LinkPython/examples/hampen.py
```

Open `hampen-output/Fig05_Programmatic_modelling_Preview.png` to compare the simulations. On day 2,950, reducing recharge by 20% lowered the area-weighted mean hydraulic head by **0.395 m** in the Windows benchmark. Increasing recharge by 20% raised it by **0.269 m** over the same set of cells.

[Inspect the numerical checks](docs/benchmark.md) · [Run the HTTP example](LinkAPI/README.md) · [Read the case background](https://doi.org/10.3390/w14193054)

## Software and citation

**Developers** &nbsp; Zhenjiang Wu and Wen Lu  
**Contact** &nbsp; China Institute of Water Resources and Hydropower Research, Beijing 100038, China · [Email](mailto:zhenjiangwu@stu.xjtu.edu.cn)

This repository accompanies *CoMuSLink: Decoupling groundwater modelling workflows from numerical simulation*. Use [CITATION.cff](CITATION.cff) to cite the software. Include the commit or release you used when reporting results.

## Licensing

| Material | Terms |
| --- | --- |
| Original source, examples and documentation | [MIT licence](LICENSE) |
| SkyCoMuS native libraries and the LinkGIS desktop distribution | [Non-commercial research and teaching](LICENSE-BINARY.txt) |
| Dependencies and desktop controls | [Third-party terms](THIRD_PARTY_NOTICES.md) |

[Contributing](CONTRIBUTING.md) · [Security and privacy](SECURITY.md)
