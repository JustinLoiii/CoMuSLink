import { useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";
import { AssistantRuntimeProvider, ComposerPrimitive, MessagePrimitive, ThreadPrimitive, useAuiState, useLocalRuntime, useMessagePartData, type ChatModelAdapter } from "@assistant-ui/react";
import { MarkdownTextPrimitive } from "@assistant-ui/react-markdown";
import { ResultChart, type ChartData } from "./ResultChart";
import "./style.css";

type AnyMap = Record<string, any>;
type Language = "zh" | "en";
let activeLanguage: Language = "zh";
try { if (typeof window !== "undefined" && window.localStorage.getItem("linkagent-language") === "en") activeLanguage = "en"; } catch { }
const getLanguage = (): Language => activeLanguage;
const saveLanguage = (language: Language) => { activeLanguage = language; try { window.localStorage.setItem("linkagent-language", language); } catch { } };
// A fresh browser session is a fresh conversation, even if the page reloads.
const threadId = `ui-${Date.now().toString(36)}-${Math.random().toString(36).slice(2)}`;
let providerEventCursor = 0;
const field = (value: AnyMap | null | undefined, ...names: string[]) => { if (!value) return undefined; for (const name of names) if (value[name] !== undefined && value[name] !== null) return value[name]; return undefined; };
const textFromMessage = (message: any): string => { const content = message && message.content; if (typeof content === "string") return content; if (!Array.isArray(content)) return ""; return content.filter((part: any) => part && part.type === "text").map((part: any) => String(part.text || "")).join(""); };
const ui: AnyMap = {
  zh: { brand: "LinkAgent", title: "LinkAgent", connected: "已连接", provider: "DeepSeek", newChat: "＋ 新建对话", note: "CS 建模助手", note2: "自然语言驱动现有 LinkGIS 功能", emptyTitle: "你希望如何处理当前模型？", emptyDescription: "直接描述要读取、配置、运行或分析的任务。涉及写入和运行时，Agent 会先展示计划并等待确认。", context: "读取当前工程上下文", validate: "检查模型输入是否完整", external: "分析外部 CSV 数据", placeholder: "例如：梳理当前模型，检查输入是否完整", hint: "Enter 发送 · Shift+Enter 换行", running: "Agent 正在处理请求，正在调用 LinkGIS 功能…", live: "实时执行过程", you: "你", agent: "LinkAgent", process: "执行过程", accepted: "已接收请求", intent: "任务类型", breakdown: "任务拆解", records: "执行记录", waiting: "等待工具返回", result: "处理结果", failed: "处理失败", data: "工程数据", artifacts: "成果", confirm: "这是会修改工程或运行模型的操作。请检查上面的执行计划后回复“确认执行”。", identified: "已识别为" },
  en: { brand: "LinkAgent", title: "LinkAgent", connected: "Connected", provider: "DeepSeek", newChat: "＋ New conversation", note: "CS modelling assistant", note2: "Natural-language control for LinkGIS", emptyTitle: "How should I work with the current model?", emptyDescription: "Describe what to read, configure, run, or analyse. Write and run operations show a plan and wait for confirmation.", context: "Read project context", validate: "Validate model inputs", external: "Analyse external CSV", placeholder: "For example: review the current model and validate its inputs", hint: "Enter to send · Shift+Enter for a new line", running: "Agent is working and calling LinkGIS tools…", live: "Live execution", you: "You", agent: "LinkAgent", process: "Execution process", accepted: "Request received", intent: "Task type", breakdown: "Task breakdown", records: "Execution records", waiting: "Waiting for tool results", result: "Result", failed: "Failed", data: "Project data", artifacts: "Artifacts", confirm: "This operation may modify the project or run the model. Review the plan and reply with “confirm execution”.", identified: "Identified as" }
};
const toolLabels: AnyMap = { READ_MODEL_CONTEXT: ["读取完整模型上下文", "Read complete model context"], READ_PROJECT_CONTEXT: ["读取工程与模型上下文", "Read project and model context"], VALIDATE_MODEL_PROJECT: ["校验模型工程", "Validate model project"], COMPILE_MODEL_INPUT: ["编译模型输入", "Compile model inputs"], RUN_SKYCOMUS: ["运行 SkyCoMuS", "Run SkyCoMuS"], VERIFY_MODEL_OUTPUT: ["核验模型输出", "Verify model output"], ANALYZE_MODEL_OUTPUT: ["分析模型结果", "Analyse model results"], SET_MODEL_PARAMETERS: ["写入模型参数", "Write model parameters"], READ_MODEL_PARAMETER: ["读取模型参数", "Read model parameters"], LIST_INPUT_FILES: ["检查输入文件", "List input files"], LIST_OUTPUT_FILES: ["检查输出文件", "List output files"], READ_PARAMETER_STATUS: ["读取参数状态", "Read parameter status"], ANALYZE_EXTERNAL_DATA: ["分析外部数据", "Analyse external data"], SET_WELLS: ["配置井流", "Configure wells"], SET_RECHARGE: ["配置补给", "Configure recharge"], BUILD_CONTOUR: ["生成等值线 PNG", "Build contour PNG"], BUILD_WATER_LEVEL_CHART: ["生成水位剖面图", "Build water level profile"], BUILD_HEAD_TIME_SERIES_CHART: ["生成水头时序图", "Build hydraulic head time-series chart"], LIST_OTHER_MODEL_OUTPUTS: ["列出其他模拟输出", "List other model outputs"], QUERY_OTHER_MODEL_OUTPUT: ["查询其他模拟输出", "Query other model output"], READ_OTHER_MODEL_OUTPUT_RAW: ["查看其他模拟输出原文", "Read original model output text"], EXPORT_OTHER_MODEL_OUTPUT_CSV: ["导出其他模拟输出 CSV", "Export other model output CSV"], EXTRACT_WATER_BALANCE: ["提取水量平衡", "Extract water balance"] };
Object.assign(toolLabels, {
  EXECUTE_PROJECT_PYTHON: ["在 ArcGIS Python 中执行工程脚本", "Run project script in ArcGIS Python"],
  LIST_ARCGIS_PYTHON_PACKAGES: ["检查 ArcGIS Python 包", "List ArcGIS Python packages"],
  INSTALL_ARCGIS_PYTHON_PACKAGE: ["安装 ArcGIS Python 包", "Install ArcGIS Python package"],
  UNINSTALL_ARCGIS_PYTHON_PACKAGE: ["卸载 ArcGIS Python 包", "Uninstall ArcGIS Python package"],
  OPERATE_LAKE_MODEL: ["配置湖泊模型", "Configure lake model"], READ_LAKE_MODEL: ["读取湖泊模型", "Read lake model"],
  OPERATE_SUB_MODEL: ["配置地面沉降模型", "Configure subsidence model"], READ_SUB_MODEL: ["读取地面沉降模型", "Read subsidence model"],
  CREATE_LINKGIS_PROJECT: ["创建 LinkGIS 工程", "Create LinkGIS project"], OPEN_LINKGIS_PROJECT: ["打开 LinkGIS 工程", "Open LinkGIS project"], DELETE_LINKGIS_PROJECT: ["删除 LinkGIS 工程", "Delete LinkGIS project"], CREATE_GRID: ["创建模型网格", "Create model grid"],
  SET_GRID_SURFACE_CELL: ["设置顶底板单元", "Set top or bottom cell"], READ_GRID_SURFACE_CELL: ["读取顶底板单元", "Read top or bottom cell"],
  SET_GRID_SURFACE_REGION: ["批量设置顶底板", "Set top or bottom region"], READ_GRID_SURFACE_REGION: ["统计顶底板区域", "Summarise top or bottom region"],
  SET_GRID_PROPERTY_CELL: ["设置网格属性单元", "Set grid property cell"], READ_GRID_PROPERTY_CELL: ["读取网格属性单元", "Read grid property cell"],
  IMPORT_SPATIAL_GRID_VALUES: ["导入外部空间数据到模型网格", "Import external spatial data to model grid"],
  IMPORT_PSEUDOTHREEDIM_SHAPEFILE: ["导入拟三维双字段面数据", "Import pseudo three-dimensional polygon fields"],
  SET_GRID_PROPERTY_REGION: ["批量设置网格属性", "Set grid properties in a region"], READ_GRID_PROPERTY_REGION: ["统计网格属性区域", "Summarise grid properties in a region"],
  COPY_GRID_PROPERTY_LAYER: ["跨层复制网格属性", "Copy grid property between layers"],
  SET_BOUNDARY_GRID_CELL: ["设置边界单元", "Set boundary cell"], READ_BOUNDARY_GRID_CELL: ["读取边界单元", "Read boundary cell"],
  SET_BOUNDARY_GRID_REGION: ["批量设置边界单元", "Set boundary cells in a region"], READ_BOUNDARY_GRID_REGION: ["统计边界单元区域", "Summarise boundary cells in a region"],
  COPY_BOUNDARY_STRESS_PERIOD: ["复制源汇项应力期", "Copy boundary stress period"],
  IMPORT_BOUNDARY_STRESS_PERIODS: ["导入源汇项期间数据", "Import boundary stress periods"],
  SET_BOUNDARY_RENDER_STYLE: ["设置边界渲染样式", "Set boundary render style"], READ_BOUNDARY_RENDER_STYLE: ["读取边界渲染样式", "Read boundary render style"],
  SET_BOUNDARY_CONFIGURATION: ["设置边界启用与计算方式", "Set boundary enablement and calculation mode"], READ_BOUNDARY_CONFIGURATION: ["读取边界配置", "Read boundary configuration"],
  SET_STRESS_PERIOD_RECORD: ["设置应力期", "Set stress period"], READ_STRESS_PERIOD_RECORD: ["读取应力期", "Read stress period"],
  SET_LAYER_PROPERTY_RECORD: ["设置含水层属性", "Set aquifer layer properties"], READ_LAYER_PROPERTY_RECORD: ["读取含水层属性", "Read aquifer layer properties"],
  READ_GRID_SPACING: ["读取网格间距", "Read grid spacing"], SET_DOMAIN_BOUNDARY_DATA: ["设置扩展边界", "Set extended boundary"],
  COMPARE_OBSERVED_SIMULATED: ["对比观测与模拟数据", "Compare observed and simulated data"], CALCULATE_HEAD_CHANGE: ["计算水头变化", "Calculate head change"],
  ANALYZE_MODEL_SCIENCE: ["分析模拟结果", "Analyse simulation results"], DIAGNOSE_MODEL_ERRORS: ["诊断模型错误", "Diagnose model errors"],
  LIST_MODEL_GRID_RECORDS: ["列出模型网格结果记录", "List model grid output records"], EXTRACT_MODEL_GRID: ["提取模型网格结果", "Extract model grid output"],
  LIST_GRID_EXTRACT_ITEMS: ["列出可提取的网格物理量", "List available grid extraction items"],
  EXPORT_MODEL_GRID_CSV: ["导出模型网格结果 CSV", "Export model grid output CSV"],
  READ_ZONE_BUDGET_CONFIG: ["读取统计分区方案", "Read zone budget configuration"],
  SET_ZONE_BUDGET_CONFIG: ["设置统计分区方案", "Configure zone budget"],
  COPY_ZONE_BUDGET_VIEW: ["复制统计分区矩阵视图", "Copy zone budget matrix view"],
  EXPORT_ZONE_BUDGET_MATRIX_TXT: ["导出统计分区矩阵 TXT", "Export zone budget matrix TXT"],
  EXPORT_ZONE_BUDGET_CSV: ["导出统计分区方案", "Export zone budget CSV"],
  IMPORT_ZONE_BUDGET_FILE: ["导入统计分区方案", "Import zone budget file"],
  IMPORT_ZONE_BUDGET_SHAPEFILE: ["叠置多边形到统计分区", "Overlay polygons onto zone budget"],
  SUMMARIZE_CELL_BUDGET: ["汇总单元水量收支", "Summarise cell budget component"],
  IMPORT_BOUNDARY_SHAPEFILE: ["叠置边界矢量并写入各字段", "Overlay boundary shapefile and save fields"],
  IMPORT_STORAGE_SHAPEFILE: ["叠置夹层或沉降矢量", "Overlay interbed or subsidence shapefile"],
  IMPORT_STREAM_SHAPEFILE: ["导入季节河网络矢量", "Import stream network shapefile"],
  IMPORT_BOUNDARY_MATRIX_FILE: ["导入边界局部矩阵", "Import boundary matrix view"],
  IMPORT_COMPLEX_MATRIX_FILE: ["导入源汇项局部矩阵", "Import source and sink matrix view"],
  IMPORT_COMPLEX_PACKAGE_FILE: ["导入湖泊、水库或季节河表", "Import lake, reservoir or stream table"],
  EXPORT_MODEL_MATRIX_TXT: ["导出源汇项原生矩阵 TXT", "Export native source and sink matrix TXT"],
  GENERATE_MODEL_REPORT: ["生成模型分析报告", "Generate model analysis report"]
});
Object.assign(toolLabels, {
  PREVIEW_MODEL_FORMULATION_SWITCH: ["预览 BCF/LPF 模型公式切换影响", "Preview BCF/LPF formulation switch"],
  SWITCH_MODEL_FORMULATION: ["切换 BCF/LPF 模型公式并重置工程", "Switch BCF/LPF formulation and reset project"],
  EXPORT_HEAD_TIME_SERIES_TXT: ["导出原生水头历时 TXT", "Export native head time-series TXT"],
  READ_MODEL_CELL_SUMMARY: ["读取模型单元完整属性", "Read complete model cell properties"],
  READ_MODEL_CELL_AT_COORDINATE: ["按地图坐标识别并读取模型单元", "Identify and read a model cell by map coordinates"],
  ADD_RESULT_LAYER: ["将结果添加到地图", "Add result layer to map"], CALCULATE_BASIC_STATISTICS: ["计算基础统计量", "Calculate basic statistics"],
  CALCULATE_SPATIAL_SUMMARY: ["统计空间分布", "Summarise spatial distribution"], CALCULATE_WATER_BALANCE_SUMMARY: ["汇总水量平衡", "Summarise water balance"],
  CANCEL_SKYCOMUS: ["取消模拟运行", "Cancel simulation run"], CHECK_SPATIAL_REFERENCE: ["检查空间参考", "Check spatial reference"],
  COPY_GRID_PROPERTY_SLICE: ["复制网格属性切片", "Copy grid property slice"], COPY_MODEL_MATRIX_VIEW: ["复制模型矩阵视图", "Copy model matrix view"],
  DESCRIBE_BOUNDARY_OPTIONS: ["说明边界设置方式", "Explain boundary options"], DESCRIBE_LAYER: ["说明地图图层", "Describe map layer"],
  EXPORT_ANALYSIS_CSV: ["导出分析结果 CSV", "Export analysis CSV"], EXPORT_ANALYSIS_JSON: ["导出分析结果 JSON", "Export analysis JSON"],
  EXPORT_GRID_MATRIX_FILE: ["导出网格矩阵文件", "Export grid matrix file"], EXPORT_MODEL_GRID_TXT: ["导出模型网格文本", "Export model grid text"],
  EXPORT_STRESS_PERIOD_FILE: ["导出应力期文件", "Export stress period file"], EXTRACT_GRID_RESULT: ["提取网格模拟结果", "Extract grid result"],
  IMPORT_GRID_MATRIX_FILE: ["导入网格矩阵文件", "Import grid matrix file"], IMPORT_STRESS_PERIOD_FILE: ["导入应力期文件", "Import stress period file"],
  INSPECT_CSV: ["检查 CSV 数据", "Inspect CSV data"], INSPECT_EXCEL: ["检查 Excel 数据", "Inspect Excel data"],
  INSPECT_FILE_GDB: ["检查文件地理数据库", "Inspect file geodatabase"], INSPECT_RASTER: ["检查栅格数据", "Inspect raster data"],
  INSPECT_SHP: ["检查 Shapefile 数据", "Inspect shapefile data"], INTERPOLATE_GRID_IDW: ["反距离加权插值到网格", "Interpolate grid by inverse distance weighting"],
  INTERSECT_WITH_MODEL_GRID: ["与模型网格叠置", "Intersect with model grid"], INVOKE_UI_BUTTON: ["调用 LinkGIS 界面命令", "Invoke LinkGIS UI command"],
  LIST_MAP_LAYERS: ["列出地图图层", "List map layers"], LIST_UI_COVERAGE: ["检查界面功能覆盖", "List UI capability coverage"],
  MANAGE_STRESS_PERIOD_PAGE: ["管理应力期页面", "Manage stress period page"], MAP_LAYER_SUMMARY: ["汇总地图图层", "Summarise map layer"],
  OPERATE_IBS_MODEL: ["配置夹层储水模型", "Configure interbed storage model"], OPERATE_RESERVOIR_MODEL: ["配置水库模型", "Configure reservoir model"],
  OPERATE_STREAM_MODEL: ["配置季节河模型", "Configure stream model"], PREVIEW_STRESS_PERIOD_DELETE: ["预览应力期删除影响", "Preview stress period deletion"],
  PROFILE_EXTERNAL_TABLE: ["分析外部表格字段", "Profile external table"], PROFILE_EXTERNAL_TIME_SERIES: ["分析外部时间序列", "Profile external time series"],
  PROJECT_EXTERNAL_DATA: ["重投影外部数据", "Reproject external data"], READ_IBS_MODEL: ["读取夹层储水模型", "Read interbed storage model"],
  READ_RESERVOIR_MODEL: ["读取水库模型", "Read reservoir model"], READ_STREAM_MODEL: ["读取季节河模型", "Read stream model"],
  SAMPLE_RASTER_TO_GRID: ["采样栅格到模型网格", "Sample raster onto model grid"],
  SET_AQUIFER_PROPERTIES: ["设置含水层属性", "Set aquifer properties"], SET_CONTROL_PARAMETERS: ["设置模拟控制参数", "Set simulation controls"],
  SET_DRAIN: ["设置排水边界", "Set drain boundary"], SET_EVAPOTRANSPIRATION: ["设置潜水蒸发", "Set evapotranspiration"],
  SET_GENERAL_HEAD: ["设置广义水头边界", "Set general head boundary"], SET_HORIZONTAL_BARRIER: ["设置水平阻水边界", "Set horizontal flow barrier"],
  SET_IBOUND: ["设置活动网格", "Set active grid cells"], SET_INITIAL_HEAD: ["设置初始水头", "Set initial head"],
  SET_INTERBED_STORAGE: ["设置夹层储水", "Set interbed storage"], SET_KX_KY_KZ: ["设置渗透系数", "Set hydraulic conductivity"],
  SET_LAKE: ["设置湖泊源汇项", "Set lake package"], SET_MODEL_MATRIX_VIEW_UNIFORM: ["统一设置模型矩阵视图", "Set model matrix view uniformly"],
  SET_RESERVOIR: ["设置水库源汇项", "Set reservoir package"], SET_RIVER: ["设置河流边界", "Set river boundary"],
  SET_SEASONAL_RIVER: ["设置季节河源汇项", "Set seasonal river package"], SET_SPECIFIED_HEAD: ["设置定水头边界", "Set specified head boundary"],
  SET_STORAGE_PARAMETERS: ["设置储水参数", "Set storage parameters"], SET_STRESS_PERIOD: ["设置应力期", "Set stress period"],
  SET_SUBSIDENCE: ["设置地面沉降", "Set subsidence"], SET_TOP_BOTTOM: ["设置模型顶底板", "Set model top and bottom"],
  VALIDATE_GEOMETRY: ["校验几何数据", "Validate geometry"], WRITE_MODEL_TABLE_ROW: ["写入模型表格记录", "Write model table row"],
  UI_COMMAND_BARRIERCMD: ["打开水平阻水边界", "Open horizontal barrier"], UI_COMMAND_BOTTOMCMD: ["打开模型底板", "Open model bottom"],
  UI_COMMAND_BOUNDARYRENDERCMD: ["打开边界渲染", "Open boundary rendering"], UI_COMMAND_COEFFICIENTKXCMD: ["打开 X 向渗透系数", "Open X hydraulic conductivity"],
  UI_COMMAND_COEFFICIENTKYCMD: ["打开 Y 向渗透系数", "Open Y hydraulic conductivity"], UI_COMMAND_COEFFICIENTKZCMD: ["打开 Z 向渗透系数", "Open Z hydraulic conductivity"],
  UI_COMMAND_CONTOURCMD: ["打开等值线功能", "Open contour tool"], UI_COMMAND_CONTROLPARAMCMD: ["打开控制参数", "Open control parameters"],
  UI_COMMAND_CREATEGRIDCMD: ["打开网格创建", "Open grid creation"], UI_COMMAND_DATACOMPILECMD: ["打开数据编译", "Open data compilation"],
  UI_COMMAND_DATAEXTRACTCMD: ["打开数据提取", "Open data extraction"], UI_COMMAND_DELETEPROJECTCMD: ["删除 LinkGIS 工程", "Delete LinkGIS project"],
  UI_COMMAND_DRAINCMD: ["打开排水边界", "Open drain boundary"], UI_COMMAND_DRYWETCONVERTCMD: ["打开干湿转换", "Open wetting and drying"],
  UI_COMMAND_EVAPORATIONCMD: ["打开潜水蒸发", "Open evapotranspiration"], UI_COMMAND_GENERALHEADCMD: ["打开广义水头边界", "Open general head boundary"],
  UI_COMMAND_HYDRCONDCMD: ["打开导水系数", "Open hydraulic conductance"], UI_COMMAND_IBOUNDCMD: ["打开活动网格", "Open active grid"],
  UI_COMMAND_INITIALHEADSCMD: ["打开初始水头", "Open initial heads"], UI_COMMAND_LAKECMD: ["打开湖泊模型", "Open lake model"],
  UI_COMMAND_LAYERPROPETYCMD: ["打开含水层属性", "Open aquifer layer properties"], UI_COMMAND_MODELRUNCMD: ["打开模型运行", "Open model run"],
  UI_COMMAND_NEWPROJECTCMD: ["打开新建工程", "Open new project"], UI_COMMAND_OPENPROJECTCMD: ["打开已有工程", "Open existing project"],
  UI_COMMAND_OTHERDATAEXTRACTCMD: ["打开其他数据提取", "Open other data extraction"], UI_COMMAND_OVERFLOWCOEFFICIENTCMD: ["打开越流系数", "Open leakage coefficient"],
  UI_COMMAND_PERIODPOINTTOOL: ["打开应力期点选工具", "Open stress period point tool"], UI_COMMAND_POINTSELECTTOOL: ["打开网格点选工具", "Open grid point selection"],
  UI_COMMAND_PRINCIPLEMANUALCMD: ["查看原理说明书", "Open principle manual"], UI_COMMAND_PSEUDOTHREEDIMENSIONCMD: ["打开拟三维设置", "Open quasi-three-dimensional settings"],
  UI_COMMAND_PYTHONCONSOLECMD: ["打开 Python 控制台", "Open Python console"], UI_COMMAND_RECHARGECMD: ["打开面上补给", "Open recharge"],
  UI_COMMAND_RESERVOIRCMD: ["打开水库模型", "Open reservoir model"], UI_COMMAND_RIVERCMD: ["打开河流边界", "Open river boundary"],
  UI_COMMAND_SANDWICHCMD: ["打开夹层储水", "Open interbed storage"], UI_COMMAND_SEASONRIVERCMD: ["打开季节河模型", "Open seasonal river model"],
  UI_COMMAND_SOFTWAREMANUALCMD: ["查看软件手册", "Open software manual"], UI_COMMAND_STRESSPERIODCMD: ["打开应力期设置", "Open stress period settings"],
  UI_COMMAND_SUBSIDENCECMD: ["打开地面沉降", "Open subsidence"], UI_COMMAND_TIMEHEADCMD: ["打开水头时序图", "Open head time series"],
  UI_COMMAND_TOPCMD: ["打开模型顶板", "Open model top"], UI_COMMAND_VERSIONCMD: ["查看版本信息", "Open version information"],
  UI_COMMAND_WATERBALANCECMD: ["打开水量平衡", "Open water balance"], UI_COMMAND_WATERLEVELCMD: ["打开水位结果", "Open water level output"],
  UI_COMMAND_WATERSTORAGECOEFCMD: ["打开储水系数", "Open storage coefficient"], UI_COMMAND_WATERSTORAGERATECMD: ["打开给水度", "Open specific yield"],
  UI_COMMAND_WATERSUPPLYDEGREECMD: ["打开供水程度", "Open water supply degree"], UI_COMMAND_WELLCMD: ["打开井流设置", "Open wells"]
});
const toolLabel = (name: string, language: Language = getLanguage()) => { const pair = toolLabels[name.toUpperCase()]; return pair ? pair[language === "en" ? 1 : 0] : (language === "en" ? "Run LinkGIS operation" : "执行 LinkGIS 操作"); };
const parameterNames: AnyMap = { MAXIT: ["最大迭代次数", "Maximum iterations"], NUMROW: ["网格行数", "Grid rows"], NUMCOL: ["网格列数", "Grid columns"], NUMLYR: ["模型层数", "Model layers"], DIMUNIT: ["长度单位", "Length unit"], TIMEUNIT: ["时间单位", "Time unit"], INTBLKM: ["层间关系模式", "Layer relationship mode"], SIMTYPE: ["模拟类型", "Simulation type"], XSTCORD: ["网格原点 X", "Grid origin X"], YSTCORD: ["网格原点 Y", "Grid origin Y"], SIMMTHD: ["模拟方法", "Simulation method"], LAMBDA: ["加速因子", "Acceleration factor"], ISOLVE: ["求解器", "Solver"], DAMP: ["阻尼系数", "Damping factor"], HCLOSE: ["水头收敛阈值", "Head convergence tolerance"], RCLOSE: ["残差收敛阈值", "Residual convergence tolerance"], IRELAX: ["松弛开关", "Relaxation switch"], THETA: ["松弛参数 THETA", "Relaxation THETA"], GAMMA: ["松弛参数 GAMMA", "Relaxation GAMMA"], AKAPPA: ["松弛参数 AKAPPA", "Relaxation AKAPPA"], NITER: ["松弛迭代次数", "Relaxation iterations"], HNOFLO: ["无流单元水头标志值", "No-flow head sentinel"], ICHFLG: ["定水头流量计算开关", "Constant-head flow switch"], IWDFLG: ["干湿转换开关", "Wetting switch"], WETFCT: ["复湿系数", "Wetting factor"], IWETIT: ["复湿迭代间隔", "Wetting interval"], IHDWET: ["复湿水头计算方式", "Wetting head method"], IREGSTA: ["分区统计开关", "Regional statistics switch"], IMULTD: ["多时间步长开关", "Multiple time step switch"], NUMTD: ["时间步长数量", "Time step count"] };
function parameterSummary(data: unknown, language: Language): string {
  if (!data || typeof data !== "object" || Array.isArray(data)) return "";
  const rows = Object.keys(data as AnyMap).filter((key) => parameterNames[key.toUpperCase()] && (data as AnyMap)[key] !== null && (data as AnyMap)[key] !== undefined).map((key) => `- ${parameterNames[key.toUpperCase()][language === "en" ? 1 : 0]}: ${String((data as AnyMap)[key])}`);
  return rows.length ? `${language === "en" ? "Current model parameters" : "当前模型参数"}：\n${rows.join("\n")}` : "";
}
function toolDataSummary(data: unknown, toolName: string, language: Language): string {
  if (!data || typeof data !== "object" || Array.isArray(data)) return "";
  const record = data as AnyMap;
  if (toolName === "PREVIEW_MODEL_FORMULATION_SWITCH" || toolName === "SWITCH_MODEL_FORMULATION") {
    const snapshot = data as AnyMap;
    const zh = language === "zh";
    const affectedRows = (field(snapshot, "sqlite_rows_to_clear", "sqlite_rows_cleared") || {}) as AnyMap;
    const totalRows = affectedRows && typeof affectedRows === "object" && !Array.isArray(affectedRows) ? Object.values(affectedRows).reduce<number>((sum, item) => sum + (Number(item) || 0), 0) : 0;
    const lines = [
      `${zh ? "当前模型公式" : "Current formulation"}：${String(snapshot.old_mode || "—")}`,
      `${zh ? "目标模型公式" : "Target formulation"}：${String(snapshot.target_mode || "—")}`,
      `${toolName === "PREVIEW_MODEL_FORMULATION_SWITCH" ? (zh ? "将清空的数据库记录" : "Database rows to clear") : (zh ? "已清空的数据库记录" : "Database rows cleared")}：${totalRows}`
    ];
    if (toolName === "PREVIEW_MODEL_FORMULATION_SWITCH") {
      lines.push(`${zh ? "网格已创建" : "Grid exists"}：${snapshot.grid_created ? (zh ? "是" : "yes") : (zh ? "否" : "no")}`);
      lines.push(`${zh ? "FileGDB 文件" : "FileGDB files"}：${Number(snapshot.filegdb_file_count || 0)}`);
      lines.push(`${zh ? "缓存文件" : "Cache files"}：${Number(snapshot.cache_file_count || 0)}`);
      if (snapshot.mxd_layers_will_be_removed) lines.push(zh ? "MXD 中的模型图层将移除。" : "Model layers will be removed from the MXD.");
      const required = field(snapshot, zh ? "required_confirmation_zh" : "required_confirmation_en", "required_confirmation");
      if (required) lines.push(`${zh ? "确认短语" : "Confirmation phrase"}：${String(required)}`);
    } else {
      lines.push(`${zh ? "网格重置" : "Grid reset"}：${snapshot.grid_reset ? (zh ? "已完成" : "completed") : (zh ? "未确认" : "unconfirmed")}`);
      lines.push(`${zh ? "MXD 保存" : "MXD saved"}：${snapshot.mxd_saved ? (zh ? "已完成" : "completed") : (zh ? "未确认" : "unconfirmed")}`);
      if (snapshot.recovery_snapshot) lines.push(`${zh ? "恢复快照" : "Recovery snapshot"}：${String(snapshot.recovery_snapshot)}`);
    }
    return lines.map((line) => `- ${line}`).join("\n");
  }
  if (toolName === "READ_MODEL_CONTEXT") {
    const control = (record.control_parameters && typeof record.control_parameters === "object" ? record.control_parameters : {}) as AnyMap;
    const workflow = (record.workflow && typeof record.workflow === "object" ? record.workflow : {}) as AnyMap;
    const options = Array.isArray(record.boundary_options) ? record.boundary_options.filter((item: AnyMap) => String(item.Enable) === "1" || item.Enable === true).map((item: AnyMap) => String(item.Boundary)) : [];
    const periods = Array.isArray(record.stress_periods) ? record.stress_periods : [];
    const zh = language === "zh";
    const lines = [
      `${zh ? "网格" : "Grid"}：${control.NUMROW || record.rows || "—"} × ${control.NUMCOL || record.cols || "—"} × ${control.NUMLYR || record.layers || "—"}`,
      `${zh ? "层间关系模式" : "Formulation"}：${control.INTBLKM || record.intblkm || "—"}`,
      `${zh ? "边界启用" : "Enabled boundaries"}：${options.length ? options.join(zh ? "、" : ", ") : (zh ? "无" : "none")}`,
      `${zh ? "应力期数" : "Stress periods"}：${periods.length}`,
      `${zh ? "输入编译" : "Inputs compiled"}：${workflow.compiled ? (zh ? "是" : "yes") : (zh ? "未记录" : "not recorded")}`,
      `${zh ? "模型运行" : "Model run"}：${workflow.run_recorded ? (zh ? "已记录" : "recorded") : (zh ? "未记录" : "not recorded")}`
    ];
    return lines.map((line) => `- ${line}`).join("\n");
  }
  const names: AnyMap = {
    boundary: ["边界", "Boundary"], surface: ["顶底板", "Surface"], field: ["参数", "Property"], period: ["应力期", "Period"],
    layer: ["层", "Layer"], row: ["行", "Row"], col: ["列", "Column"], value: ["数值", "Value"], configured: ["设置状态", "Configured"],
    enabled: ["全局启用", "Enabled"], period_enabled: ["本期启用", "Enabled for this period"], mode: ["计算方式", "Calculation mode"],
    evt_num_segments: ["蒸发分段数", "Evaporation segments"], cell_count: ["网格单元数", "Grid cells"], value_count: ["有效数值数", "Valid values"],
    min: ["最小值", "Minimum"], max: ["最大值", "Maximum"], mean: ["平均值", "Mean"],
    PERLEN: ["期长", "Period length"], NSTEP: ["时间步数", "Time steps"], MULTR: ["步长倍率", "Step multiplier"],
    Space: ["网格间距", "Grid spacing"], Row: ["行", "Row"], Col: ["列", "Column"],
    LYRTYPE: ["含水层类型", "Layer type"], LYRCBD: ["弱透水层", "Confining bed"], LYRIBS: ["夹层储水", "Interbed storage"],
    count: ["结果数", "Result count"], record_count: ["记录数", "Record count"], label: ["物理量", "Quantity"],
    positive_sum: ["正值合计", "Positive total"], negative_sum: ["负值合计", "Negative total"], net_sum: ["净合计", "Net total"],
    mae: ["平均绝对误差", "Mean absolute error"], rmse: ["均方根误差", "Root mean square error"], bias: ["平均偏差", "Mean bias"],
    mapped_cells: ["叠置网格数", "Mapped cells"], updated_cells: ["更新网格数", "Updated cells"], preserved_cells: ["保留原值网格数", "Preserved cells"],
    imported_rows: ["导入记录数", "Imported rows"], segment_count: ["河段数", "Stream segments"], period_count: ["应力期数", "Stress periods"],
    replaced_existing_network: ["替换原有河网", "Replaced existing network"], grid_classified: ["网格分类已同步", "Grid classification updated"],
    family: ["源汇项", "Package"], package: ["储水或沉降项", "Storage package"], view: ["矩阵视图", "Matrix view"], index: ["视图序号", "View index"],
    mean_change: ["平均变化", "Mean change"], unit: ["单位", "Unit"], alignment: ["配对方式", "Alignment"],
    rows: ["网格行数", "Grid rows"], columns: ["网格列数", "Grid columns"], layers: ["模型层数", "Model layers"],
    source_count: ["源数据记录数", "Source records"], matched_count: ["成功匹配数", "Matched records"],
    skipped_count: ["跳过数", "Skipped records"], invalid_count: ["无效记录数", "Invalid records"],
    feature_count: ["要素数", "Features"], raster_count: ["栅格数", "Rasters"], field_count: ["字段数", "Fields"],
    scheme_count: ["方案数", "Schemes"], region_count: ["分区数", "Regions"], layer_count: ["图层数", "Map layers"],
    output_count: ["输出文件数", "Output files"], input_count: ["输入文件数", "Input files"],
    deleted_count: ["删除记录数", "Deleted records"], copied_count: ["复制记录数", "Copied records"],
    exists: ["文件存在", "File exists"], valid: ["校验通过", "Valid"], converged: ["计算收敛", "Converged"],
    path: ["文件位置", "File path"], output_path: ["输出位置", "Output path"], source_path: ["数据来源", "Source path"]
  };
  if (toolName === "READ_OTHER_MODEL_OUTPUT_RAW" && typeof record.text === "string") {
    const preview = record.text.slice(0, 8000);
    const fence = "~".repeat(Math.max(3, ...(preview.match(/~+/g) || []).map((match) => match.length + 1)));
    const source = language === "en" ? `Original output: ${record.physical_file}\nPath: ${record.path}\nSHA-256: ${record.sha256}` : `原始输出：${record.physical_file}\n路径：${record.path}\nSHA-256：${record.sha256}`;
    const truncation = record.truncated || record.text.length > preview.length ? (language === "en" ? "\nPreview truncated; use the source artifact for the full text." : "\n预览已截断；完整原文见源文件工件。") : "";
    return `${source}\n\n${fence}text\n${preview}\n${fence}${truncation}`;
  }
  if ((toolName === "READ_MODEL_CELL_SUMMARY" || toolName === "READ_MODEL_CELL_AT_COORDINATE") && record.fields && typeof record.fields === "object") {
    const labels: AnyMap = {
      IBOUND: ["单元活动状态", "Cell activity"], TOP: ["顶板高程", "Top elevation"], BOTTOM: ["底板高程", "Bottom elevation"],
      KX: ["X 向渗透系数", "X hydraulic conductivity"], KY: ["Y 向渗透系数", "Y hydraulic conductivity"], KZ: ["Z 向渗透系数", "Z hydraulic conductivity"],
      TRANSM: ["导水系数", "Transmissivity"], VCONT: ["越流系数", "Vertical leakance"],
      VKCB: ["弱透水层垂向渗透系数", "Confining bed vertical conductivity"], TKCB: ["弱透水层厚度", "Confining bed thickness"],
      SC1: ["第一储水参数", "Primary storage parameter"], SC2: ["第二储水参数", "Secondary storage parameter"],
      WETDRY: ["干湿转换参数", "Wetting and drying parameter"], SHEAD: ["初始水头", "Starting head"]
    };
    const position = toolName === "READ_MODEL_CELL_AT_COORDINATE" ? (language === "en" ? ` (map x=${record.x}, y=${record.y}, ${record.coordinate_system})` : `（地图坐标 x=${record.x}、y=${record.y}，${record.coordinate_system}）`) : "";
    const title = language === "en" ? `${record.model_mode} cell: layer ${record.layer}, row ${record.row}, column ${record.col}${position}` : `${record.model_mode} 单元：第 ${record.layer} 层、第 ${record.row} 行、第 ${record.col} 列${position}`;
    const rows = Object.entries(record.fields as AnyMap).map(([key, value]) => `- ${(labels[key] || [key, key])[language === "en" ? 1 : 0]}：${value === null || value === undefined ? (language === "en" ? "not set" : "未设置") : String(value)}`);
    return `${title}\n${rows.join("\n")}`;
  }
  if (toolName === "EXTRACT_MODEL_GRID" && Array.isArray(record.values)) {
    const samples = record.values.slice(0, 5).map((item: AnyMap) => `- ${language === "en" ? "Period" : "期"} ${item.period}, ${language === "en" ? "step" : "步"} ${item.step}, ${language === "en" ? "layer" : "层"} ${item.layer}, ${language === "en" ? "row" : "行"} ${item.row}, ${language === "en" ? "column" : "列"} ${item.column}: ${item.value} (${item.label})`);
    return `${language === "en" ? "Selected values" : "提取结果"}: ${record.count}\n${samples.join("\n")}${record.count > samples.length ? `\n${language === "en" ? "Showing the first" : "仅显示前"} ${samples.length}` : ""}`;
  }
  if (toolName === "LIST_MODEL_GRID_RECORDS" && Array.isArray(record.records)) {
    const samples = record.records.slice(0, 5).map((item: AnyMap) => `- ${language === "en" ? "Period" : "期"} ${item.period}, ${language === "en" ? "step" : "步"} ${item.step}: ${item.label} (${item.rows}×${item.columns})`);
    return `${language === "en" ? "Binary output records" : "二进制结果记录"}: ${record.record_count}\n${samples.join("\n")}${record.record_count > samples.length ? `\n${language === "en" ? "Showing the first" : "仅显示前"} ${samples.length}` : ""}`;
  }
  if (toolName === "LIST_GRID_EXTRACT_ITEMS" && Array.isArray(record.files)) {
    const rows: string[] = [];
    record.files.forEach((file: AnyMap) => (Array.isArray(file.items) ? file.items : []).forEach((item: AnyMap) => rows.push(`- ${language === "en" ? item.display_en : item.display_zh}: ${file.file} / ${item.label} (${item.record_count} ${language === "en" ? "records" : "条记录"})`)));
    return `${language === "en" ? "Available grid quantities" : "可提取的网格物理量"}: ${rows.length}\n${rows.slice(0, 32).join("\n")}`;
  }
  if (toolName === "READ_ZONE_BUDGET_CONFIG" && Array.isArray(record.schemes)) {
    const rows = record.schemes.map((scheme: AnyMap) => `- ${language === "en" ? "Scheme" : "方案"} ${scheme.scheme_id} ${scheme.scheme_name}: ${scheme.region_count} ${language === "en" ? "regions" : "个分区"}, ${scheme.cell_count} ${language === "en" ? "cells" : "个网格"}`);
    return `${language === "en" ? "Zone budget" : "统计分区"}: ${record.enabled ? (language === "en" ? "enabled" : "已启用") : (language === "en" ? "disabled" : "未启用")}\n${rows.join("\n") || (language === "en" ? "No persisted schemes" : "尚无已保存方案")}`;
  }
  const rows = Object.keys(names).filter((key) => record[key] !== null && record[key] !== undefined).map((key) => {
    const value = key === "configured" ? (record[key] ? (language === "en" ? "set" : "已设置") : (language === "en" ? "not set" : "未设置")) : typeof record[key] === "boolean" ? (record[key] ? (language === "en" ? "yes" : "是") : (language === "en" ? "no" : "否")) : String(record[key]);
    return `- ${names[key][language === "en" ? 1 : 0]}：${value}`;
  });
  return rows.length ? rows.join("\n") : "";
}

function AssistantMarkdownText() { return <MarkdownTextPrimitive smooth defer={false} />; }

function ProviderReasoning({ text, status }: { text: string; status?: { type: string } }) {
  const running = status && status.type === "running";
  const [expanded, setExpanded] = useState(Boolean(running));
  const previous = useRef(Boolean(running));
  const tail = useRef<HTMLSpanElement>(null);
  useLayoutEffect(() => { if (running && !previous.current) setExpanded(true); if (!running && previous.current) setExpanded(false); previous.current = Boolean(running); }, [running]);
  useLayoutEffect(() => { if (!running || !expanded) return; const frame = requestAnimationFrame(() => { const viewport = tail.current?.closest(".viewport") as HTMLElement | null; if (viewport && viewport.scrollHeight - viewport.scrollTop - viewport.clientHeight < 180) tail.current?.scrollIntoView({ block: "nearest", behavior: "instant" as ScrollBehavior }); }); return () => cancelAnimationFrame(frame); }, [text, running, expanded]);
  const language = getLanguage();
  return <section className={`ds-reasoning${running ? " is-streaming" : ""}`} aria-label={language === "en" ? "Model reasoning" : "大模型推理过程"} aria-busy={running}>
    <details open={expanded} onToggle={(event) => setExpanded(event.currentTarget.open)}><summary><span className="ds-reasoning-orb" /><span>{running ? (language === "en" ? "Model reasoning" : "大模型推理中") : text ? (language === "en" ? "Reasoning complete" : "大模型推理完成") : (language === "en" ? "Answered by DeepSeek" : "已通过 DeepSeek 回答")}</span>{running && <span className="ds-reasoning-dots">···</span>}<span className="ds-reasoning-chevron" /></summary><div className="ds-reasoning-body">{text || (running ? (language === "en" ? "Waiting for model reasoning…" : "等待模型返回独立推理…") : (language === "en" ? "DeepSeek returned the answer without a separate reasoning stream." : "DeepSeek 已返回正文，没有单独的思考过程。"))}<span ref={tail} className="ds-reasoning-tail" /></div></details>
  </section>;
}

function ReasoningUnavailable() { const language = getLanguage(); return <section className="ds-reasoning is-unavailable" aria-label={language === "en" ? "DeepSeek answer status" : "DeepSeek 回答状态"}><details><summary><span className="ds-reasoning-orb" /><span>{language === "en" ? "Answered by DeepSeek" : "已通过 DeepSeek 回答"}</span><span className="ds-reasoning-chevron" /></summary><div className="ds-reasoning-body">{language === "en" ? "DeepSeek returned the answer directly without a separate reasoning stream." : "DeepSeek 已返回正文。本次模型没有单独返回思考过程。"}</div></details></section>; }

function ModelOverviewCard() {
  const part = useMessagePartData<AnyMap>("model_overview");
  const data = (part && (part as any).data) || {};
  const language = getLanguage();
  const value = (...keys: string[]) => keys.map((key) => field(data, key)).find((item) => item !== undefined && item !== null && item !== "");
  const rows = value("rows", "nrow", "NROW", "grid_rows"); const cols = value("cols", "columns", "ncol", "NCOL", "grid_columns"); const layers = value("layers", "nlay", "NLAY", "layer_count");
  const boundaries = (value("active_boundaries", "boundaries", "boundary_summary") || []) as any;
  const inputs = value("input_files", "InputFiles") as string[] | undefined;
  const outputs = value("output_files", "OutputFiles") as string[] | undefined;
  const statuses = (value("parameter_status", "ParameterStatus") || {}) as AnyMap;
  const boundaryNames = Array.isArray(boundaries) ? boundaries.map((name) => { const code = String(name).match(/\(([A-Z]{2,4})\)/); return code ? code[1] : String(name); }) : [];
  const missing = language === "en" ? "Not found" : "未发现";
  const projectState = String(value("project_state", "ProjectState") || "");
  const currentness = value("output_currentness", "OutputCurrentness");
  const outputCount = Array.isArray(outputs) ? outputs.length : 0;
  const runRecorded = field(statuses, "MODELRUN", "modelrun", "ModelRun");
  const compiled = field(statuses, "DATACOMPILE", "datacompile", "DataCompile");
  const stale = projectState === "historical_output_not_current" || currentness === false || ["stale", "stale_run_status_cleared", "historical", "not_current", "historical_output_not_current"].includes(String(currentness).toLowerCase()) || (outputCount > 0 && runRecorded === false && compiled === false);
  const state = stale ? (language === "en" ? "Historical outputs stale" : "历史输出已失效") : currentness === "run_recorded_provenance_unverified" ? (language === "en" ? "Run recorded; outputs unverified" : "已记录运行，输出待核验") : outputCount > 0 || projectState === "completed_or_previously_run" ? (language === "en" ? "Run outputs available" : "已有模拟输出") : compiled ? (language === "en" ? "Inputs compiled" : "输入已编译") : statuses.GRIDCREATION ? (language === "en" ? "Grid created" : "网格已创建") : (language === "en" ? "No run output found" : "未发现模拟输出");
  const count = (files: string[] | undefined) => Array.isArray(files) ? (language === "en" ? `${files.length} files` : `${files.length} 个文件`) : missing;
  const items = [[language === "en" ? "Grid" : "网格", rows && cols ? `${rows} × ${cols}` : missing], [language === "en" ? "Layers" : "层数", layers ?? missing], [language === "en" ? "Boundary packages" : "边界组件", boundaryNames.length ? boundaryNames.join(language === "en" ? ", " : "、") : missing], [language === "en" ? "Model state" : "模型状态", state], [stale ? (language === "en" ? "Historical outputs" : "历史输出") : (language === "en" ? "Outputs" : "输出"), count(outputs)], [language === "en" ? "Inputs" : "输入", count(inputs)]];
  return <section className="model-overview-card"><div className="model-overview-title"><span className="model-overview-icon">⌁</span><div><strong>{language === "en" ? "Model overview" : "模型概况"}</strong><small>{language === "en" ? "Current project snapshot" : "当前工程快照"}</small></div></div><div className="model-overview-grid">{items.map(([label, item]) => <div className="model-overview-item" key={String(label)}><span>{label}</span><b>{String(item)}</b></div>)}</div><div className="model-overview-paths">{value("mxd_path", "project_file", "mxd", "model_file") && <span>{language === "en" ? "Project: " : "工程："}{String(value("mxd_path", "project_file", "mxd", "model_file"))}</span>}{value("data_in_directory", "input_directory", "input") && <span>{language === "en" ? "Input: " : "输入："}{String(value("data_in_directory", "input_directory", "input"))}</span>}{value("data_out_directory", "output_directory", "output") && <span>{language === "en" ? "Output: " : "输出："}{String(value("data_out_directory", "output_directory", "output"))}</span>}</div></section>;
}

const adapter: ChatModelAdapter = { async *run({ messages, abortSignal }) {
  const language = getLanguage(); const copy = ui[language]; const last = messages[messages.length - 1] as any;
  // An empty running part leaves the provider reasoning channel honest while
  // still showing the waiting disclosure before the first network delta.
  yield { content: [{ type: "reasoning", text: "", status: { type: "running" } }] as any };
  let response: Response | undefined; let requestError: unknown; let done = false;
  const request = fetch("/api/agent/message", { method: "POST", headers: { "Content-Type": "application/json; charset=utf-8", "Accept-Language": language }, body: JSON.stringify({ thread_id: threadId, language, content: textFromMessage(last) }), signal: abortSignal }).then((value) => { response = value; done = true; }, (error) => { requestError = error; done = true; });
  let reasoning = ""; let answer = "";
  while (!done) {
    await Promise.race([request, new Promise<void>((resolve) => window.setTimeout(resolve, 320))]);
    if (done) break;
    try {
      const eventResponse = await fetch(`/api/agent/events?thread_id=${encodeURIComponent(threadId)}&cursor=${providerEventCursor}`, { cache: "no-store", signal: abortSignal });
      if (!eventResponse.ok) continue;
      const raw = await eventResponse.text(); let changed = false; let unseen = true;
      for (const row of raw.split("\n")) {
        if (row.indexOf("id: ") === 0) { const sequence = Number(row.slice(4)); unseen = !Number.isFinite(sequence) || sequence > providerEventCursor; if (Number.isFinite(sequence)) providerEventCursor = Math.max(providerEventCursor, sequence); }
        if (row.indexOf("data: ") !== 0 || !unseen) continue;
        try { const event = JSON.parse(row.slice(6)) as AnyMap; const type = String(field(event, "eventType", "EventType") || ""); const eventData = field(event, "data", "Data") as AnyMap | undefined; const delta = String(field(eventData, "delta", "Delta") || ""); if (type === "agent.reasoning.delta" && delta) { reasoning += delta; changed = true; } if (type === "agent.answer.delta" && delta) { answer += delta; changed = true; } } catch { }
      }
      if (changed) yield { content: [...(reasoning || !answer ? [{ type: "reasoning", text: reasoning, status: { type: answer ? "complete" : "running" } }] : [{ type: "data", name: "reasoning_unavailable", data: {} }]), ...(answer ? [{ type: "text", text: answer }] : [])] as any, status: { type: "running" } as any };
    } catch (error) { if (abortSignal.aborted) throw error; }
  }
  await request;
  if (requestError || !response) {
    if (abortSignal.aborted) throw requestError || new Error("Request cancelled.");
    yield { content: [{ type: "text", text: `**${copy.failed}**\n\n${requestError instanceof Error ? requestError.message : (language === "en" ? "The local Agent service did not respond." : "本地 Agent 服务未响应。")}` }] as any, status: { type: "complete", reason: "stop" } as any };
    return;
  }
  let payload: AnyMap = {}; try { payload = await response.json(); } catch { payload = { error: `HTTP ${response.status}: non-JSON response` }; }
  const completedEvents = field(payload, "events", "Events");
  if (Array.isArray(completedEvents)) for (const event of completedEvents) providerEventCursor = Math.max(providerEventCursor, Number(field(event, "sequence", "Sequence")) || 0);
  if (!response.ok) { const error = field(payload, "error", "Error", "message", "Message"); const detail = typeof error === "object" ? field(error as AnyMap, "message", "Message") : error; yield { content: [{ type: "text", text: `**${copy.failed} (HTTP ${response.status})**\n\n${String(detail || "Agent request failed")}` }] as any, status: { type: "complete", reason: "stop" } as any }; return; }
  const plan = (field(payload, "plan", "Plan") || {}) as AnyMap; const result = (field(payload, "result", "Result") || {}) as AnyMap; const llmAnswer = String(field(payload, "llm_answer", "LlmAnswer") || answer); const llmReasoning = String(field(payload, "llm_reasoning", "LlmReasoning") || reasoning); const confirmation = Boolean(field(payload, "confirmation_required", "ConfirmationRequired")); const needsInput = Boolean(field(payload, "needs_input", "NeedsInput")); const steps = (field(plan, "steps", "Steps") || []) as AnyMap[]; const code = String(field(result, "code", "Code") || "OK"); const message = String(field(result, "message", "Message") || field(payload, "message", "Message") || ""); const ok = field(result, "ok", "Ok"); const data = field(result, "data", "Data"); const artifacts = (field(result, "artifacts", "Artifacts") || []) as AnyMap[];
  const llmStatus = field(payload, "llm_status", "LlmStatus") as AnyMap | undefined;
  const llmStatusCode = String(field(llmStatus, "code", "Code") || "");
  const llmStatusMessage = String(field(llmStatus, "message", "Message") || "");
  const publicSteps = steps.map((step) => `- ${toolLabel(String(field(step, "toolName", "ToolName") || ""), language)}`).filter(Boolean);
  const evidence = [artifacts.length ? `\n### ${copy.artifacts}\n${artifacts.map((item) => `- ${String(field(item, "path", "Path") || (language === "en" ? "Unnamed artifact" : "未命名成果"))}`).join("\n")}` : ""].join("\n");
  const missing = (field(payload, "missing_fields", "MissingFields") || field(plan, "missingFields", "MissingFields") || []) as string[];
  const missingLabels = missing.map((name) => ({
    workspace_path: language === "en" ? "project location" : "工程保存位置", project_name: language === "en" ? "project name" : "工程名称",
    external_data_path: language === "en" ? "absolute path or URL of the external data" : "外部数据的绝对路径或网址",
    rows: language === "en" ? "grid row count" : "网格行数", cols: language === "en" ? "grid column count" : "网格列数", layers: language === "en" ? "grid layer count" : "网格层数",
    total_length: language === "en" ? "total grid length" : "网格总长", total_width: language === "en" ? "total grid width" : "网格总宽",
    origin_x: language === "en" ? "upper-left X coordinate" : "左上角 X 坐标", origin_y: language === "en" ? "upper-left Y coordinate" : "左上角 Y 坐标",
    projected_crs: language === "en" ? "projected CRS (.prj path or WKID)" : "投影坐标系（.prj 路径或 WKID）",
    boundary_value: language === "en" ? "boundary value" : "边界数值", key_column: language === "en" ? "matching key column" : "配对键列名",
    value_column: language === "en" ? "numeric value column" : "数值列名", unit_or_unit_column: language === "en" ? "unit or unit column" : "单位或单位列名",
    quantity_or_quantity_column: language === "en" ? "physical quantity or quantity column" : "物理量名称或其列名",
    observed_path: language === "en" ? "observed CSV/TSV path" : "观测数据 CSV/TSV 路径", simulated_path: language === "en" ? "simulated CSV/TSV path" : "模拟数据 CSV/TSV 路径",
    before_path: language === "en" ? "before-series CSV/TSV path" : "变化前数据 CSV/TSV 路径", after_path: language === "en" ? "after-series CSV/TSV path" : "变化后数据 CSV/TSV 路径",
    period: language === "en" ? "stress-period number" : "应力期编号", layer: language === "en" ? "layer number" : "层号", row: language === "en" ? "row number" : "行号", col: language === "en" ? "column number" : "列号",
    value: language === "en" ? "numeric value" : "数值", boundary_setting: language === "en" ? "enablement, calculation mode, or segment count" : "启用状态、计算方式或分段数",
    stress_period_value: language === "en" ? "period length, step count, or multiplier" : "期长、时间步数或步长倍率",
    layer_property_value: language === "en" ? "layer property name and value" : "层属性字段及数值",
    boundary_value_or_remove: language === "en" ? "boundary value, or explicitly remove the cell" : "边界数值，或明确删除该单元",
    boundary: language === "en" ? "boundary type" : "边界类型", family: language === "en" ? "source or sink package" : "源汇项类型",
    field: language === "en" ? "model field" : "模型字段", values: language === "en" ? "field names and values" : "字段名称及数值",
    boundary_values: language === "en" ? "boundary field names and values" : "边界字段名称及数值",
    source_path: language === "en" ? "source data path" : "源数据路径", file: language === "en" ? "file path" : "文件路径",
    output_file: language === "en" ? "output file path" : "输出文件路径", output_label: language === "en" ? "output quantity" : "输出物理量",
    budget_label: language === "en" ? "water budget component" : "水量收支分量", view: language === "en" ? "matrix view" : "矩阵视图",
    index: language === "en" ? "view index" : "视图序号", axis: language === "en" ? "row or column axis" : "行或列方向",
    column: language === "en" ? "column number" : "列号", step: language === "en" ? "time step" : "时间步",
    operation: language === "en" ? "operation" : "操作方式", supported_operation: language === "en" ? "supported operation" : "受支持的操作方式",
    scope: language === "en" ? "selection scope" : "选择范围", section: language === "en" ? "table section" : "表格分区",
    entity_id: language === "en" ? "lake, reservoir or stream identifier" : "湖泊、水库或季节河编号",
    source_period: language === "en" ? "source stress period" : "源应力期", target_period: language === "en" ? "target stress period" : "目标应力期",
    source_layer: language === "en" ? "source layer" : "源层号", target_layer: language === "en" ? "target layer" : "目标层号",
    source_index: language === "en" ? "source view index" : "源视图序号", target_index: language === "en" ? "target view index" : "目标视图序号",
    scheme_id: language === "en" ? "zone budget scheme number" : "统计分区方案编号", scheme_name: language === "en" ? "zone budget scheme name" : "统计分区方案名称",
    region_id: language === "en" ? "region number" : "分区编号", region_name: language === "en" ? "region name" : "分区名称",
    all_periods: language === "en" ? "whether to apply to all stress periods" : "是否应用到全部应力期",
    period_enabled: language === "en" ? "enabled state for this stress period" : "本应力期启用状态",
    period_or_all_periods: language === "en" ? "one stress period or all periods" : "指定一个应力期或全部应力期",
    supported_period_boundary: language === "en" ? "supported period boundary type" : "受支持的应力期边界类型",
    render_setting: language === "en" ? "boundary visibility or colour" : "边界显示状态或颜色",
    r: language === "en" ? "red colour channel" : "红色通道数值", g: language === "en" ? "green colour channel" : "绿色通道数值", b: language === "en" ? "blue colour channel" : "蓝色通道数值",
    lake_id: language === "en" ? "lake identifier" : "湖泊编号", lake_operation: language === "en" ? "lake operation" : "湖泊操作方式",
    lake_one_group_per_request: language === "en" ? "one lake field group per request" : "每次仅设置一组湖泊字段",
    lake_period_or_cell: language === "en" ? "lake period or cell scope" : "湖泊应力期或单元范围",
    supported_table: language === "en" ? "supported model table" : "受支持的模型表格",
    non_key_column: language === "en" ? "at least one editable data field" : "至少一个可写入的数据字段",
    active_linkgis_project: language === "en" ? "an active LinkGIS project" : "当前打开的 LinkGIS 工程",
    confirm_delete_after_preview: language === "en" ? "confirm deletion after reviewing the preview" : "查看预览后确认删除",
    confirm_environment_change: language === "en" ? "confirm the ArcGIS Python environment change" : "确认更改 ArcGIS Python 环境",
    domain_value: language === "en" ? "extended boundary value" : "扩展边界数值",
    ibs_is_period_independent: language === "en" ? "whether interbed storage is independent of stress periods" : "夹层储水是否独立于应力期",
    ibs_value: language === "en" ? "interbed storage field and value" : "夹层储水字段及数值",
    lake_create_control_fields_only: language === "en" ? "lake creation accepts control fields only" : "创建湖泊时仅填写控制字段",
    lake_value: language === "en" ? "lake field and value" : "湖泊字段及数值",
    package: language === "en" ? "model package" : "模型组件",
    path: language === "en" ? "absolute file path" : "绝对文件路径",
    pos: language === "en" ? "record position" : "记录位置",
    python_package_operation: language === "en" ? "install, uninstall or inspect the Python package" : "安装、卸载或检查 Python 包的操作",
    reservoir_create_control_fields_only: language === "en" ? "reservoir creation accepts control fields only" : "创建水库时仅填写控制字段",
    reservoir_id: language === "en" ? "reservoir identifier" : "水库编号",
    reservoir_one_group_per_request: language === "en" ? "one reservoir field group per request" : "每次仅设置一组水库字段",
    reservoir_operation: language === "en" ? "reservoir operation" : "水库操作方式",
    reservoir_period_or_cell: language === "en" ? "reservoir period or cell scope" : "水库应力期或单元范围",
    reservoir_value: language === "en" ? "reservoir field and value" : "水库字段及数值",
    safe_package_name: language === "en" ? "supported and safe Python package name" : "受支持且安全的 Python 包名称",
    save_all_omit_record_and_view_selectors: language === "en" ? "save all without selecting a record or view" : "保存全部时不要指定记录或视图",
    segment_id: language === "en" ? "stream segment identifier" : "河段编号",
    source_field: language === "en" ? "source data field" : "源数据字段",
    stream_create_control_fields_only: language === "en" ? "stream creation accepts control fields only" : "创建季节河时仅填写控制字段",
    stream_one_group_per_request: language === "en" ? "one stream field group per request" : "每次仅设置一组季节河字段",
    stream_operation: language === "en" ? "stream operation" : "季节河操作方式",
    stream_period_or_cell: language === "en" ? "stream period or cell scope" : "季节河应力期或单元范围",
    stream_value: language === "en" ? "stream field and value" : "季节河字段及数值",
    sub_one_group_per_request: language === "en" ? "one subsidence field group per request" : "每次仅设置一组地面沉降字段",
    sub_operation: language === "en" ? "subsidence operation" : "地面沉降操作方式",
    sub_value: language === "en" ? "subsidence field and value" : "地面沉降字段及数值",
    system_or_media_id: language === "en" ? "system or porous medium identifier" : "系统或介质编号",
    unsupported_combined_ui_operation: language === "en" ? "one supported UI action per request" : "每次请求仅执行一项受支持的界面操作",
    verified_arcgis_python_2_7: language === "en" ? "verified ArcGIS Python 2.7 installation" : "已核验的 ArcGIS Python 2.7 环境",
    id: language === "en" ? "record identifier" : "记录编号", label: language === "en" ? "quantity label" : "物理量标识",
    values_not_allowed: language === "en" ? "omit field values for removal" : "删除操作不要附带字段数值",
    save_all_excludes_selection: language === "en" ? "save all without a specific period or view" : "保存全部时不要指定应力期或视图",
    "operation=cell|remove_cell": language === "en" ? "choose set cell or remove cell" : "选择设置单元或删除单元",
    "period|all_periods=true": language === "en" ? "stress period or explicitly all periods" : "指定应力期，或明确应用到全部应力期",
    "enabled|period_enabled|mode|evt_num_segments": language === "en" ? "global enablement, period enablement, calculation mode or evaporation segments" : "全局启用、本期启用、计算方式或蒸发分段数"
  } as AnyMap)[name] || (name.startsWith("values_for_") ? (language === "en" ? "supported fields and values for this operation" : "此操作允许的字段及数值") : name.endsWith("=system") ? (language === "en" ? "system view for this field" : "该字段的系统视图") : (language === "en" ? "the required setting for this operation" : "此操作所需的具体设置")));
  const readsParameter = steps.some((step) => String(field(step, "toolName", "ToolName") || "").toUpperCase() === "READ_MODEL_PARAMETER");
  const lastTool = steps.length ? String(field(steps[steps.length - 1], "toolName", "ToolName") || "").toUpperCase() : "";
  const localDetails = readsParameter ? parameterSummary(data, language) : toolDataSummary(data, lastTool, language);
  const localResult = [localDetails, message].filter(Boolean).join("\n\n") || (language === "en" ? `The operation finished (${code}), but no answer text was returned.` : `操作已结束（${code}），但没有返回可展示的答复。`);
  const llmFailure = llmStatusCode ? `**${language === "en" ? "DeepSeek response unavailable" : "DeepSeek 回答不可用"} (${llmStatusCode})**${llmStatusMessage ? `\n\n${llmStatusMessage}` : ""}` : "";
  const inputPrompt = missingLabels.length ? `${language === "en" ? "Please provide" : "请补充"}：${missingLabels.join(language === "en" ? ", " : "、")}` : message;
  const formulationSwitch = lastTool === "PREVIEW_MODEL_FORMULATION_SWITCH" || lastTool === "SWITCH_MODEL_FORMULATION";
  const mainBody = ok === false ? `**${copy.failed} (${code})**\n\n${message || code}` : needsInput ? [llmAnswer, inputPrompt].filter(Boolean).join("\n\n") : confirmation ? [llmAnswer, publicSteps.length ? `${copy.breakdown}:\n${publicSteps.join("\n")}` : "", copy.confirm].filter(Boolean).join("\n\n") : formulationSwitch ? [llmAnswer, localResult].filter(Boolean).join("\n\n") : (llmAnswer || localResult);
  const body = [llmFailure, mainBody].filter(Boolean).join("\n\n");
  const rawOverview = data && typeof data === "object" ? (field(data as AnyMap, "project_context", "ProjectContext") || data) as AnyMap : null;
  const overview = rawOverview && field(rawOverview, "mxd_path", "MxdPath") ? rawOverview : null;
  const llmUsed = Boolean(field(payload, "llm_used", "LlmUsed"));
  const content: any[] = llmReasoning ? [{ type: "reasoning", text: llmReasoning, status: { type: "complete" } }] : llmUsed ? [{ type: "data", name: "reasoning_unavailable", data: {} }] : [];
  const showOverview = Boolean(field(payload, "show_model_overview", "ShowModelOverview"));
  if (overview && showOverview) content.push({ type: "data", name: "model_overview", data: overview });
  content.push({ type: "text", text: body + evidence });
  const inlineChart = data && field(data, "inline_chart");
  if (ok && inlineChart?.points?.length) content.push({ type: "data", name: "result_chart", data: inlineChart });
  yield { content, status: { type: "complete", reason: "stop" } as any };
} };

function ReasoningPart({ text, status }: { text: string; status?: { type: string } }) { const running = status && status.type === "running"; const copy = ui[getLanguage()]; return <section className={`reasoning${running ? " is-running" : ""}`} aria-label={copy.process} aria-busy={running}><details open={running}><summary><span className="reasoning-dot" /><span>{running ? copy.running : copy.process}</span>{running ? <span className="reasoning-dots">···</span> : <span className="reasoning-chevron">⌄</span>}</summary><div className="reasoning-body">{text || (running ? copy.running : copy.waiting)}</div></details></section>; }
function ResultChartPart() {
  const part = useMessagePartData<ChartData>("result_chart");
  return part?.data ? <ResultChart chart={part.data} language={getLanguage()} /> : null;
}
function ChatMessage() { const components = useMemo(() => ({ Text: AssistantMarkdownText, Reasoning: ProviderReasoning, data: { by_name: { model_overview: ModelOverviewCard, reasoning_unavailable: ReasoningUnavailable, result_chart: ResultChartPart } } }), []); return <ThreadPrimitive.Messages>{() => <MessagePrimitive.Root className="message"><MessagePrimitive.If user><div className="message-label user-label"><span className="avatar user-avatar">{ui[getLanguage()].you}</span><span>{ui[getLanguage()].you}</span></div></MessagePrimitive.If><MessagePrimitive.If assistant><div className="message-label"><span className="avatar agent-avatar">A</span><span>{ui[getLanguage()].agent}</span></div></MessagePrimitive.If><div className="message-content"><MessagePrimitive.Parts components={components} /></div></MessagePrimitive.Root>}</ThreadPrimitive.Messages>; }
function Suggestions() { const copy = ui[getLanguage()]; const items = [copy.context, copy.validate, copy.external]; const send = (text: string, editOnly: boolean) => { const input = document.querySelector(".composer textarea, .composer input:not([type=hidden])") as HTMLTextAreaElement | HTMLInputElement | null; const sendButton = document.querySelector(".composer .send") as HTMLButtonElement | null; if (!input || !sendButton) return; const content = editOnly ? (getLanguage() === "en" ? "Analyse external data at: " : "分析外部数据：") : text; const setter = Object.getOwnPropertyDescriptor((input as any).__proto__, "value")?.set; if (setter) setter.call(input, content); else input.value = content; input.dispatchEvent(new Event("input", { bubbles: true })); input.focus(); if (editOnly) input.setSelectionRange(content.length, content.length); else window.setTimeout(() => sendButton.click(), 0); }; return <div className="suggestions">{items.map((item, index) => <button key={item} type="button" onClick={() => send(item, index === 2)}>{item}</button>)}</div>; }
function LiveExecutionFeed() {
  const running = useAuiState((s: any) => s.thread.isRunning);
  const [items, setItems] = useState<AnyMap[]>([]);
  const cursor = useRef(0);
  const language = getLanguage(); const copy = ui[language];
  useEffect(() => {
    if (!running) return;
    setItems([]);
    let stopped = false;
    let pending = false;
    const poll = async () => {
      if (pending || stopped) return;
      pending = true;
      try {
        const response = await fetch(`/api/agent/events?thread_id=${encodeURIComponent(threadId)}&cursor=${cursor.current}`, { cache: "no-store" });
        if (!response.ok) return;
        const next: AnyMap[] = [];
        for (const row of (await response.text()).split("\n")) {
          if (row.indexOf("id: ") === 0) cursor.current = Math.max(cursor.current, Number(row.slice(4)) || cursor.current);
          if (row.indexOf("data: ") !== 0) continue;
          try { const event = JSON.parse(row.slice(6)) as AnyMap; const type = String(field(event, "eventType", "EventType") || ""); if (type === "tool.started" || type === "tool.completed" || type === "tool.failed") next.push(event); } catch { }
        }
        if (!stopped && next.length) setItems((old) => {
          const seen = new Set(old.map((event) => String(field(event, "sequence", "Sequence"))));
          return [...old, ...next.filter((event) => !seen.has(String(field(event, "sequence", "Sequence"))))].slice(-10);
        });
      } catch { } finally { pending = false; }
    };
    poll(); const timer = window.setInterval(poll, 500);
    return () => { stopped = true; window.clearInterval(timer); };
  }, [running]);
  if (!running || items.length === 0) return null;
  return <div className="live-feed" aria-live="polite"><div className="live-feed-title"><span className="running-dot" />{copy.live}</div>{items.map((event, index) => { const data = (field(event, "data", "Data") || {}) as AnyMap; const name = String(field(data, "tool_name", "ToolName", "toolName") || ""); const type = String(field(event, "eventType", "EventType") || "event"); return <div className="live-feed-row" key={`${String(field(event, "sequence", "Sequence") || index)}-${type}`}><span className={`live-feed-state ${type.indexOf("failed") >= 0 ? "failed" : type.indexOf("completed") >= 0 ? "completed" : "started"}`} />{type.indexOf("failed") >= 0 ? (language === "en" ? "Failed" : "失败") : type.indexOf("completed") >= 0 ? (language === "en" ? "Done" : "完成") : (language === "en" ? "Running" : "执行")}：{toolLabel(name, language)}</div>; })}</div>;
}
function ChatShell() {
  const [sidebar, setSidebar] = useState(true);
  const [provider, setProvider] = useState("DeepSeek");
  const [llmConfigured, setLlmConfigured] = useState<boolean | null>(null);
  const [language, setLanguageState] = useState<Language>(getLanguage());
  const isRunning = useAuiState((s: any) => Boolean(s.thread.isRunning));
  const copy = ui[language];
  useEffect(() => {
    let active = true;
    fetch("/api/agent/session", { cache: "no-store" }).then((response) => response.json()).then((value) => {
      if (!active) return;
      setProvider(String(field(value, "provider", "Provider") || "DeepSeek"));
      setLlmConfigured(Boolean(field(value, "llm_configured", "LlmConfigured")));
    }).catch(() => { if (active) setLlmConfigured(false); });
    return () => { active = false; };
  }, []);
  const toggleLanguage = () => { const next = language === "zh" ? "en" : "zh"; saveLanguage(next); setLanguageState(next); };
  return <div className={`chat-shell${sidebar ? "" : " sidebar-collapsed"}`}>
    {sidebar && <aside className="sidebar"><div className="brand"><span className="brand-mark">◉</span><span>{copy.brand}</span><button className="sidebar-close" onClick={() => setSidebar(false)} aria-label={language === "en" ? "Collapse sidebar" : "收起侧栏"}>‹</button></div><button className="new-chat" onClick={() => window.location.reload()}>{copy.newChat}</button><div className="sidebar-note">{copy.note}<br /><small>{copy.note2}</small></div><div className="sidebar-spacer" /><div className="sidebar-foot"><span className="status-dot" /> {copy.connected}</div></aside>}
    <main className="chat-main"><header className="topbar">{!sidebar && <button className="sidebar-open" onClick={() => setSidebar(true)} aria-label={language === "en" ? "Open sidebar" : "展开侧栏"}>☰</button>}<h1>{copy.title}</h1><div className="topbar-actions"><button className="language-toggle" type="button" onClick={toggleLanguage}>{language === "zh" ? "EN" : "中文"}</button><span className="connection"><span className={`status-dot${llmConfigured === false ? " status-dot-off" : ""}`} /> {llmConfigured === false ? (language === "en" ? "Local tools" : "本地工具模式") : `${provider} ${copy.connected}`}</span></div></header><section className="stage"><ThreadPrimitive.Root className="thread"><ThreadPrimitive.Viewport className="viewport" turnAnchor="bottom" autoScroll scrollToBottomOnRunStart scrollToBottomOnInitialize><ThreadPrimitive.Empty><div className="empty"><div className="empty-orb">◉</div><h2>{copy.emptyTitle}</h2><p>{copy.emptyDescription}</p><Suggestions /></div></ThreadPrimitive.Empty><ChatMessage key={language} /><LiveExecutionFeed /><div className={`running-indicator${isRunning ? "" : " idle"}`} role="status" aria-live="polite"><span className="running-dot" /><span>{isRunning ? copy.running : " "}</span></div></ThreadPrimitive.Viewport><ComposerPrimitive.Root className="composer"><ComposerPrimitive.Input className="input" placeholder={copy.placeholder} submitMode="enter" /><div className="composer-bottom"><span className="composer-hint">{copy.hint}</span><ComposerPrimitive.Send className="send" aria-label={language === "en" ? "Send" : "发送"}>↑</ComposerPrimitive.Send></div></ComposerPrimitive.Root></ThreadPrimitive.Root></section></main>
  </div>;
}
function Chat() { const runtime = useLocalRuntime(adapter); return <AssistantRuntimeProvider runtime={runtime}><ChatShell /></AssistantRuntimeProvider>; }
export default Chat;




