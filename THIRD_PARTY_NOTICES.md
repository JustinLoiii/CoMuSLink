# Third-party software

CoMuSLink's source and binary terms cover the contributors' work. Each dependency retains its own terms. The following inventory distinguishes packages installed by users from libraries supplied in binary form.

## LinkPython and LinkAPI

Both components include native SkyCoMuS libraries under the [binary licence](LICENSE-BINARY.txt). Python dependencies are installed separately.

| Component | Dependencies | Version constraints |
| --- | --- | --- |
| LinkPython | NumPy, Matplotlib. Optional geospatial export uses GeoPandas, Shapely and pyproj. | [pyproject.toml](LinkPython/pyproject.toml) |
| LinkAPI | Django, Django REST framework, pandas and PyMySQL. The example uses SQLite. | [requirements.txt](LinkAPI/requirements.txt) |

Postman, Newman and MySQL are separate products. Postman and Newman are alternative clients for the example collection.

## LinkAgent

The web client uses React, assistant-ui, remark-gfm, TypeScript and Vite. The [npm lockfile](LinkAgent/AgentWeb/package-lock.json) records the dependency versions and licence identifiers. The MCP adapter uses the Python standard library. The DeepSeek service has its own terms and requires a personal API key.

## LinkGIS desktop environment

ArcGIS Desktop and ArcObjects require a separate Esri licence. The Windows installer uses the Qt Installer Framework and includes the Microsoft Visual C++ 2015 x86 runtime, the controls below and the libraries listed in the table.

- **Xceed Extended WPF Toolkit 4.5.0** © Xceed Software, Inc. The [community licence](https://www.nuget.org/packages/Extended.Wpf.Toolkit/4.5.0/License) permits non-commercial deployment and distribution to fewer than ten users and requires visible attribution. Wider distribution requires a separate licence from Xceed.
- **FlexCell Grid Control 4.4.4** is proprietary. See the [vendor's licensing terms](https://www.grid2000.com/buynow.html) for development and redistribution rights.

The CoMuSLink licence grants no additional rights to third-party software. The Start menu entry **LinkGIS Software Licences** opens the local notices.

| NuGet package | Version | Licence or vendor reference |
| --- | --- | --- |
| AvalonEdit | 6.0.0 | [MIT](https://licenses.nuget.org/MIT) |
| cef.redist.x86 | 75.1.14 | [Terms](https://www.nuget.org/packages/cef.redist.x86/75.1.14) |
| CefSharp.Common | 75.1.143 | [Terms](https://www.nuget.org/packages/CefSharp.Common/75.1.143) |
| CefSharp.Wpf | 75.1.143 | [Terms](https://www.nuget.org/packages/CefSharp.Wpf/75.1.143) |
| ChartDirector.Net | 7.0.0 | [Terms](https://www.advsofteng.com/eula/license_v7.html) |
| CommonServiceLocator | 2.0.2 | [Terms](https://opensource.org/licenses/MS-PL) |
| DotNetZip | 1.16.0 | [Terms](https://www.nuget.org/packages/DotNetZip/1.16.0) |
| Extended.Wpf.Toolkit | 4.5.0 | [Xceed Community License](https://www.nuget.org/packages/Extended.Wpf.Toolkit/4.5.0/License) |
| MaterialDesignColors | 1.1.2 | [Terms](http://opensource.org/licenses/MS-PL) |
| MaterialDesignThemes | 2.4.0.1044 | [Terms](https://github.com/ButchersBoy/MaterialDesignInXamlToolkit/blob/master/LICENSE) |
| MvvmLightLibs | 5.4.1.1 | [Terms](https://github.com/lbugnion/mvvmlight/blob/master/LICENSE) |
| NPOI | 2.5.6 | [Apache-2.0](https://www.apache.org/licenses/LICENSE-2.0) |
| Ookii.Dialogs.Wpf | 4.0.0 | [BSD-3-Clause](https://licenses.nuget.org/BSD-3-Clause) |
| OxyPlot.Core | 2.1.2 | [MIT](https://licenses.nuget.org/MIT) |
| OxyPlot.Wpf | 2.1.2 | [MIT](https://licenses.nuget.org/MIT) |
| OxyPlot.Wpf.Shared | 2.1.2 | [MIT](https://licenses.nuget.org/MIT) |
| Portable.BouncyCastle | 1.8.9 | [Terms](https://www.bouncycastle.org/csharp/licence.html) |
| SharpZipLib | 1.3.3 | [MIT](https://licenses.nuget.org/MIT) |
| Stub.System.Data.SQLite.Core.NetFramework | 1.0.118.0 | [Terms](https://www.sqlite.org/copyright.html) |
