# LinkGIS

**CoMuSLink · Spatial groundwater modelling in ArcMap**

LinkGIS connects a map document, a file geodatabase and a SQLite project database. Each grid cell has a layer, row and column in the numerical model and a location on the map. LinkAgent uses this same desktop project.

![Lake Hampen grid, hydraulic conductivity, boundary cells, a hydraulic head profile and simulated time series.](../assets/LinkGIS.png)

## Desktop distribution

LinkGIS is supplied as a Windows installer for non-commercial research and teaching. For access, [contact the developers](mailto:zhenjiangwu@stu.xjtu.edu.cn) with your ArcGIS Desktop version and intended number of users. Distribution is subject to [third-party terms](../THIRD_PARTY_NOTICES.md).

## Install and open

1. Check that Windows has a licensed ArcGIS Desktop 10.4 installation with ArcObjects and .NET Framework 4.5.2.
2. Close ArcMap. Run `LinkGIS-Setup.exe` with permission to register the extension. Setup uses the Esri registration utility installed with ArcGIS Desktop.
3. Start ArcMap and enable **LinkGIS** under **Customize → Toolbars**. Open a project map document or create a project in a writable workspace.
4. Keep the project’s `.mxd`, `.gdb` and `.db` together. Preserve the directory structure when moving a project.

## Inspect a spatial model

Select a layer and locate a cell by row and column. Compare its hydraulic conductivity with the mapped zones. Switch layers to examine how boundary cells intersect the aquifer. After a simulation, inspect a hydraulic head profile and the time series at the selected cells.

For a natural-language inspection, open [LinkAgent](../LinkAgent/README.md) on the same toolbar. Ask for the active grid dimensions, then compare them with the model settings.

[Desktop binary licence](../LICENSE-BINARY.txt) · [Back to CoMuSLink](../README.md)
