using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Threading;
using ESRI.ArcGIS.Framework;
using LinkAgent.Application;
using LinkAgent.Contracts;
using LinkAgent.Tools;
using LinkGIS.Commom;

namespace LinkAgent.Host
{
    public sealed class LinkAgentLoopbackServer : IDisposable
    {
        private readonly IApplication _application;
        private readonly LinkAgentSettings _settings;
        // HttpListener can be finalized by the host/runtime during COM reflection
        // probing (observed in the standalone x86 smoke runner). Keep it replaceable
        // so a disposed native listener never prevents the Agent from starting.
        private HttpListener _listener = new HttpListener();
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();
        private readonly LinkAgentOrchestrator _orchestrator;
        private readonly ToolRegistry _registry;
        private readonly DeepSeekGateway _deepSeek;
        private readonly DeepSeekStructuredPlanner _structuredPlanner;
        private readonly Dispatcher _hostDispatcher;
        private readonly object _conversationGate = new object();
        private readonly Dictionary<string, List<Dictionary<string, string>>> _conversation = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        private sealed class SpatialCrsRequest { public string Tool,Path,Original,Binding; }
        private sealed class AnalysisExportRequest { public string Original; public Dictionary<string,object> Data; }
        private sealed class StressDeletePreview { public int Period,DependentRows; public string DatabasePath,ProjectPath,Token; public long DatabaseLength,DatabaseWriteTicks; public DateTime CreatedUtc; }
        private sealed class FormulationPreview { public int Mode; public string DatabasePath,ProjectPath,Token,Fingerprint; public DateTime CreatedUtc; }
        private readonly object _hostIntentGate = new object();
        private readonly Dictionary<string,SpatialCrsRequest> _spatialCrsRequests = new Dictionary<string,SpatialCrsRequest>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string,AnalysisExportRequest> _analysisExportRequests = new Dictionary<string,AnalysisExportRequest>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string,StressDeletePreview> _stressDeletePreviews = new Dictionary<string,StressDeletePreview>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string,FormulationPreview> _formulationPreviews = new Dictionary<string,FormulationPreview>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string,Dictionary<string,object>> _verifiedAnalysis = new Dictionary<string,Dictionary<string,object>>(StringComparer.OrdinalIgnoreCase);
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private readonly string _webRoot;
        private Task _loop;
        private int _port;

        public LinkAgentLoopbackServer(IApplication application, LinkAgentSettings settings)
        {
            _application = application;
            // The ArcMap command always supplies settings, but keeping the
            // host safe for COM reflection and standalone diagnostics avoids a
            // null settings object breaking the session endpoint before the UI
            // has a chance to render.
            _settings = settings ?? CreateFallbackSettings();
            var registry = new ToolRegistry();
            registry.Register(new ProjectContextTool());
            registry.Register(new ReadModelContextTool());
            registry.Register(new ValidateModelProjectTool());
            registry.Register(new CompileModelInputTool());
            registry.Register(new RunSkyCoMuSTool());
            registry.Register(new VerifyModelOutputTool());
            registry.Register(new ExecuteProjectPythonTool());
            registry.Register(new ListArcGisPythonPackagesTool());
            registry.Register(new InstallArcGisPythonPackageTool());
            registry.Register(new UninstallArcGisPythonPackageTool());
            registry.Register(new ExternalDataAnalysisTool());
            registry.Register(new SetModelParametersTool());
            registry.Register(new PreviewModelFormulationSwitchTool());
            registry.Register(new SwitchModelFormulationTool());
            registry.Register(new ReadModelParameterTool());
            registry.Register(new AnalyzeModelOutputTool());
            registry.Register(new ListModelGridRecordsTool());
            registry.Register(new ListGridExtractItemsTool());
            registry.Register(new ExtractModelGridTool());
            registry.Register(new ExportModelGridCsvTool());
            registry.Register(new ExportModelGridTxtTool());
            registry.Register(new SummarizeCellBudgetTool());
            registry.Register(new ListInputFilesTool());
            registry.Register(new ListOutputFilesTool());
            registry.Register(new ReadParameterStatusTool());
            registry.Register(new ProfileExternalTableTool());
            registry.Register(new CalculateBasicStatisticsTool());
            registry.Register(new CalculateWaterBalanceSummaryTool());
            registry.Register(new ReadZoneBudgetConfigTool());
            registry.Register(new SetZoneBudgetConfigTool());
            registry.Register(new ExportZoneBudgetCsvTool());
            registry.Register(new ImportZoneBudgetFileTool());
            registry.Register(new ImportZoneBudgetShapefileTool());
            registry.Register(new CopyZoneBudgetViewTool());
            registry.Register(new ExportZoneBudgetMatrixTxtTool());
            registry.Register(new ListMapLayersTool());
            registry.Register(new DescribeLayerTool());
            registry.Register(new AddResultLayerTool());
            var external = new ExternalDataAnalysisTool();
            registry.Register(new DelegateTool("INSPECT_CSV", external));
            registry.Register(new DelegateTool("INSPECT_EXCEL", external));
            registry.Register(new DelegateTool("INSPECT_SHP", external));
            registry.Register(new DelegateTool("INSPECT_RASTER", external));
            registry.Register(new DelegateTool("PROFILE_EXTERNAL_TIME_SERIES", external));
            registry.Register(new InspectFileGdbTool());
            registry.Register(new ValidateGeometryTool());
            registry.Register(new CheckSpatialReferenceTool());
            registry.Register(new DelegateTool("MAP_LAYER_SUMMARY", new ListMapLayersTool()));
            registry.Register(new ProjectExternalDataTool());
            registry.Register(new IntersectWithModelGridTool());
            registry.Register(new SampleRasterToGridTool());
            registry.Register(new SpatialGridImportTool());
            registry.Register(new ImportPseudoThreeDimShapefileTool());
            RegisterExistingCommands(registry);
            registry.Register(new BuildContourTool());
            registry.Register(new CreateGridTool());
            registry.Register(new NativeLpfInputTool());
            registry.Register(new GridPropertyCellTool());
            registry.Register(new ReadGridPropertyCellTool());
            registry.Register(new ReadModelCellSummaryTool());
            registry.Register(new ReadModelCellAtCoordinateTool());
            registry.Register(new GridPropertyRegionTool());
            registry.Register(new GridPropertyLayerCopyTool());
            registry.Register(new GridPropertySliceCopyTool());
            registry.Register(new GridPropertyRegionReadTool());
            registry.Register(new BoundaryConfigurationTool());
            registry.Register(new BoundaryStressPeriodCopyTool());
            registry.Register(new ModelMatrixViewCopyTool());
            registry.Register(new ModelMatrixUniformTool());
            registry.Register(new BoundaryRenderStyleTool());
            registry.Register(new ReadBoundaryRenderStyleTool());
            registry.Register(new BoundaryGridRegionTool());
            registry.Register(new ReadBoundaryGridRegionTool());
            registry.Register(new BoundaryPeriodImportTool());
            registry.Register(new BoundaryMatrixFileImportTool());
            registry.Register(new ComplexMatrixFileImportTool());
            registry.Register(new ModelMatrixTextExportTool());
            registry.Register(new BoundaryShapefileImportTool());
            registry.Register(new StorageShapefileImportTool());
            registry.Register(new StreamShapefileImportTool());
            registry.Register(new ReadBoundaryConfigurationTool());
            registry.Register(new SetStressPeriodRecordTool());
            registry.Register(new ReadStressPeriodRecordTool());
            registry.Register(new GridIdwTool());
            registry.Register(new GridMatrixFileImportTool());
            registry.Register(new GridMatrixTextExportTool());
            registry.Register(new PreviewStressPeriodDeleteTool());
            registry.Register(new ManageStressPeriodPageTool());
            registry.Register(new ImportStressPeriodFileTool());
            registry.Register(new ExportStressPeriodFileTool());
            registry.Register(new SetLayerPropertyRecordTool());
            registry.Register(new ReadLayerPropertyRecordTool());
            registry.Register(new ReadGridSpacingTool());
            registry.Register(new CompareObservedSimulatedTool());
            registry.Register(new CalculateHeadChangeTool());
            registry.Register(new CalculateSpatialSummaryTool());
            registry.Register(new ExportAnalysisTool(false));
            registry.Register(new ExportAnalysisTool(true));
            registry.Register(new CancelSkyCoMuSTool());
            registry.Register(new UiCoverageTool());
            registry.Register(new CreateProjectTool());
            registry.Register(new OpenLinkGISProjectTool());
            registry.Register(new DeleteLinkGISProjectTool());
            registry.Register(new BoundaryDataTool());
            registry.Register(new ReadBoundaryGridCellTool());
            registry.Register(new BoundaryOptionsTool());
            registry.Register(new ScientificModelAnalysisTool());
            registry.Register(new DiagnoseModelErrorsTool());
            registry.Register(new GenerateModelReportTool());
            registry.Register(new GridSurfaceCellTool());
            registry.Register(new ReadGridSurfaceCellTool());
            registry.Register(new GridSurfaceRegionTool());
            registry.Register(new ReadGridSurfaceRegionTool());
            // Replace the legacy dialog alias with the headless, artifact-producing chart service.
            registry.Register(new BuildWaterLevelChartTool());
            registry.Register(new BuildHeadTimeSeriesChartTool());
            registry.Register(new ExportHeadTimeSeriesNativeTxtTool());
            registry.Register(new ListOtherModelOutputsTool());
            registry.Register(new QueryOtherModelOutputTool());
            registry.Register(new ReadOtherModelOutputRawTool());
            registry.Register(new ExportOtherModelOutputCsvTool());
            registry.Register(new LakeModelTool());
            registry.Register(new ReadLakeModelTool());
            registry.Register(new ReservoirModelTool());
            registry.Register(new ReadReservoirModelTool());
            registry.Register(new StreamModelTool());
            registry.Register(new ComplexPackageFileImportTool());
            registry.Register(new ReadStreamModelTool());
            registry.Register(new IbsModelTool());
            registry.Register(new ReadIbsModelTool());
            registry.Register(new SubModelTool());
            registry.Register(new ReadSubModelTool());
            // A real ArcMap application owns a WPF dispatcher on the command
            // thread, which is the boundary required for ArcObjects calls.
            // Standalone probes and local UI harnesses pass no application and
            // have no dispatcher message pump. Binding one there would make an
            // HTTP request block forever inside Dispatcher.Invoke.
            _hostDispatcher = _application == null && string.IsNullOrWhiteSpace(_settings.StandaloneWorkspace) ? null : Dispatcher.CurrentDispatcher;
            _registry = registry;
            _orchestrator = new LinkAgentOrchestrator(registry, _settings, _hostDispatcher);
            _deepSeek = new DeepSeekGateway(_settings);
            _structuredPlanner = new DeepSeekStructuredPlanner(_settings);
            _webRoot = ResolveWebRoot();
        }

        private static LinkAgentSettings CreateFallbackSettings()
        {
            var root = Path.Combine(Path.GetTempPath(), "LinkAgent");
            return new LinkAgentSettings
            {
                KeyFilePath = string.Empty,
                DeepSeekApiKey = string.Empty,
                DeepSeekBaseUrl = "https://api.deepseek.com",
                DeepSeekModel = "deepseek-chat",
                RequestTimeoutSeconds = 120,
                ModelRunTimeoutSeconds = 86400,
                AllowedExternalDataRoot = null,
                EventLogPath = Path.Combine(root, "events.jsonl"),
                PlanLogPath = Path.Combine(root, "plans.jsonl")
            };
        }

        private static void RegisterExistingCommands(ToolRegistry registry)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "SET_CONTROL_PARAMETERS", "ControlParamCmd" }, { "CREATE_GRID", "CreateGridCmd" }, { "SET_TOP_BOTTOM", "TopCmd" },
                { "SET_AQUIFER_PROPERTIES", "LayerPropetyCmd" }, { "SET_IBOUND", "IboundCmd" }, { "SET_STRESS_PERIOD", "StressPeriodCmd" },
                { "SET_INITIAL_HEAD", "InitialHeadsCmd" }, { "SET_KX_KY_KZ", "CoefficientKxCmd" }, { "SET_STORAGE_PARAMETERS", "WaterStorageCoefCmd" },
                { "SET_RECHARGE", "RechargeCmd" }, { "SET_WELLS", "WellCmd" }, { "SET_DRAIN", "DrainCmd" }, { "SET_RIVER", "RiverCmd" },
                { "SET_SEASONAL_RIVER", "SeasonRiverCmd" }, { "SET_GENERAL_HEAD", "GeneralHeadCmd" }, { "SET_SPECIFIED_HEAD", "TimeHeadCmd" },
                { "SET_EVAPOTRANSPIRATION", "EvaporationCmd" }, { "SET_RESERVOIR", "ReservoirCmd" }, { "SET_LAKE", "LakeCmd" },
                { "SET_INTERBED_STORAGE", "SandwichCmd" }, { "SET_HORIZONTAL_BARRIER", "BarrierCmd" }, { "SET_SUBSIDENCE", "SubsidenceCmd" },
                { "EXTRACT_GRID_RESULT", "DataExtractCmd" }, { "EXTRACT_WATER_BALANCE", "WaterBalanceCmd" }, { "BUILD_CONTOUR", "ContourCmd" },
                { "BUILD_WATER_LEVEL_CHART", "WaterLevelCmd" }
            };
            foreach (var pair in map) registry.Register(new ExistingCommandTool(pair.Key, pair.Value));

            // Register legacy UI commands that are safe to dispatch as an open
            // editor action. Direct compile/run, project deletion and Python
            // console commands use dedicated guarded workflows instead.
            foreach (var descriptor in ExistingCommandCatalog.All)
            {
                if (string.Equals(descriptor.TypeName, "LinkGISToolBar", StringComparison.OrdinalIgnoreCase)) continue;
                if (ExistingCommandTool.RestrictedRoute(descriptor.TypeName) != null) continue;
                registry.Register(new ExistingCommandTool(descriptor.ToolName, descriptor.TypeName));
            }
        }

        public string BaseUrl { get { return "http://127.0.0.1:" + _port + "/"; } }

        public void Start()
        {
            try { if (_listener != null && _listener.IsListening) return; }
            catch (ObjectDisposedException) { _listener = new HttpListener(); }
            for (var port = 28081; port < 28180; port++)
            {
                try
                {
                    _listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
                    _listener.Start(); _port = port; break;
                }
                catch (ObjectDisposedException)
                {
                    _listener = new HttpListener();
                }
                catch (HttpListenerException)
                {
                    try { _listener.Prefixes.Clear(); } catch (ObjectDisposedException) { _listener = new HttpListener(); }
                }
            }
            if (!_listener.IsListening) throw new InvalidOperationException("Could not bind Agent loopback port.");
            _loop = Task.Factory.StartNew(ListenLoop, _stop.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        private void ListenLoop()
        {
            while (!_stop.IsCancellationRequested)
            {
                HttpListenerContext context;
                try { context = _listener.GetContext(); }
                catch (Exception) { if (_stop.IsCancellationRequested) return; continue; }
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try { Handle(context); }
                    catch (Exception ex)
                    {
                        var traceId = Guid.NewGuid().ToString("N");
                        try { Write(context.Response, 500, new Dictionary<string, object> { { "ok", false }, { "error", new Dictionary<string, object> { { "code", "AGENT_SERVER_ERROR" }, { "message", ex.Message }, { "trace_id", traceId } } }, { "code", "AGENT_SERVER_ERROR" }, { "message", ex.Message }, { "trace_id", traceId } }); } catch { }
                    }
                });
            }
        }

        private void Handle(HttpListenerContext context)
        {
            if (context.Request.RemoteEndPoint == null || !IPAddress.IsLoopback(context.Request.RemoteEndPoint.Address))
            { Write(context.Response, 403, new Dictionary<string, object> { { "ok", false }, { "code", "LOOPBACK_ONLY" } }); return; }
            var origin = context.Request.Headers["Origin"];
            if (!string.IsNullOrEmpty(origin) && !string.Equals(origin.TrimEnd('/'), BaseUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
            { Write(context.Response, 403, new Dictionary<string, object> { { "ok", false }, { "code", "ORIGIN_NOT_ALLOWED" } }); return; }
            if (context.Request.HttpMethod == "POST" && (context.Request.ContentType == null || !context.Request.ContentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase)))
            { Write(context.Response, 415, new Dictionary<string, object> { { "ok", false }, { "code", "JSON_REQUIRED" } }); return; }
            var path = context.Request.Url.AbsolutePath;
            if (path == "/" || path == "/index.html" || path.StartsWith("/assets/")) { ServeStatic(context); return; }
            if (path == "/api/agent/session") { Write(context.Response, 200, new Dictionary<string, object> { { "ok", true }, { "base_url", BaseUrl }, { "model", _settings == null ? "deepseek-chat" : (_settings.DeepSeekModel ?? "deepseek-chat") }, { "llm_configured", _settings != null && !string.IsNullOrWhiteSpace(_settings.DeepSeekApiKey) }, { "provider", "DeepSeek" } }); return; }
            if (path == "/api/agent/tools" && context.Request.HttpMethod == "GET") { var tools = new List<Dictionary<string, object>>(); foreach (var tool in _orchestrator.Tools) tools.Add(new Dictionary<string, object> { { "name", tool.Name }, { "permission", tool.Permission }, { "requires_arcmap_thread", tool.RequiresArcMapThread } }); Write(context.Response, 200, new Dictionary<string, object> { { "tools", tools } }); return; }
            if (path == "/api/agent/threads" && context.Request.HttpMethod == "POST") { Write(context.Response, 200, new Dictionary<string, object> { { "thread_id", Guid.NewGuid().ToString("N") } }); return; }
            if (path == "/api/agent/events") { WriteEvents(context, null); return; }
            if (path == "/api/agent/message" && context.Request.HttpMethod == "POST") { HandleMessage(context, null); return; }
            var segments = path.Trim('/').Split('/');
            if (segments.Length >= 4 && segments[0] == "api" && segments[1] == "agent" && segments[2] == "threads")
            {
                var threadId = segments[3];
                if (segments.Length == 5 && segments[4] == "messages" && context.Request.HttpMethod == "POST") { HandleMessage(context, threadId); return; }
                if (segments.Length == 5 && segments[4] == "events") { WriteEvents(context, threadId); return; }
                if (segments.Length == 4 && context.Request.HttpMethod == "GET") { WriteThread(context, threadId); return; }
            }
            if (segments.Length == 5 && segments[0] == "api" && segments[1] == "agent" && segments[2] == "plans" && segments[4] == "approve" && context.Request.HttpMethod == "POST") { HandleApproval(context, segments[3]); return; }
            if (segments.Length == 5 && segments[0] == "api" && segments[1] == "agent" && segments[2] == "runs" && segments[4] == "cancel" && context.Request.HttpMethod == "POST") { var cancelled = _orchestrator.CancelRun(segments[3]); Write(context.Response, 200, new Dictionary<string, object> { { "ok", cancelled }, { "code", cancelled ? "CANCEL_REQUESTED" : "CANCEL_NOT_RUNNING" }, { "message", cancelled ? "Cancellation requested." : "No cancellable run is active." } }); return; }
            if (segments.Length == 4 && segments[0] == "api" && segments[1] == "agent" && segments[2] == "artifacts" && context.Request.HttpMethod == "GET") { WriteArtifact(context, segments[3]); return; }
            Write(context.Response, 404, new Dictionary<string, object> { { "error", "NOT_FOUND" } });
        }


        private void HandleMessage(HttpListenerContext context, string routeThreadId)
        {
            if (context.Request.ContentLength64 > 1024 * 1024) { Write(context.Response, 413, new Dictionary<string, object> { { "ok", false }, { "code", "REQUEST_TOO_LARGE" }, { "message", "Request body exceeds 1 MB." } }); return; }
            var requestEncoding = context.Request.ContentEncoding;
            if (requestEncoding == null || string.IsNullOrEmpty(context.Request.ContentType) || context.Request.ContentType.IndexOf("charset=", StringComparison.OrdinalIgnoreCase) < 0) requestEncoding = Encoding.UTF8;
            using (var reader = new StreamReader(context.Request.InputStream, requestEncoding))
            {
                Dictionary<string, object> body;
                try { body = _json.Deserialize<Dictionary<string, object>>(reader.ReadToEnd()); }
                catch (Exception ex) { Write(context.Response, 400, new Dictionary<string, object> { { "ok", false }, { "code", "INVALID_JSON" }, { "message", ex.Message } }); return; }
                var threadId = !string.IsNullOrEmpty(routeThreadId) ? routeThreadId : (body != null && body.ContainsKey("thread_id") ? Convert.ToString(body["thread_id"]) : Guid.NewGuid().ToString("N"));
                var content = body != null && body.ContainsKey("content") ? Convert.ToString(body["content"]) : string.Empty;
                if (string.IsNullOrWhiteSpace(content)) { Write(context.Response, 400, new Dictionary<string, object> { { "ok", false }, { "code", "CONTENT_REQUIRED" }, { "message", "content is required." } }); return; }
                LinkAgentPlan plan;
                string hostPrompt;
                var hostHandled = TryPrepareHostIntent(threadId, content, out plan, out hostPrompt);
                if(hostHandled && hostPrompt!=null)
                {
                    // Host-side safety gates still need a natural-language
                    // answer. Keep the deterministic instruction as evidence,
                    // then let DeepSeek phrase the user-facing response.
                    var hostLanguage = context.Request.Headers["Accept-Language"] ?? "zh-CN";
                    var hostLlm = AskDeepSeek(threadId, content, null, null, hostLanguage);
                    var hostResponse = new Dictionary<string, object>{{"needs_input",true},{"code","HOST_VERIFICATION_REQUIRED"},
                        {"message",hostPrompt},{"thread_id",threadId}};
                    AddLlm(hostResponse, hostLlm);
                    Write(context.Response,200,hostResponse);
                    return;
                }
                var confirmed = !hostHandled && _orchestrator.TryTakeConfirmedPlan(threadId, content, out plan);
                if (!confirmed && !hostHandled)
                {
                    plan = _orchestrator.BuildPlan(threadId, content);
                    if ((plan.MissingFields == null || !plan.MissingFields.Contains("formulation_switch_separate_request")) &&
                        _settings != null && !string.IsNullOrWhiteSpace(_settings.DeepSeekApiKey) &&
                        !string.Equals(plan.Intent, "CHAT", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(plan.Intent, "PYTHON_ENVIRONMENT", StringComparison.OrdinalIgnoreCase))
                    {
                        var candidate = _structuredPlanner.Propose(plan.Summary, context.Request.Headers["Accept-Language"] ?? "zh-CN", _registry);
                        StructuredPlanDraft draft; string draftCode;
                        if (candidate.Accepted && StructuredToolPlanFactory.TryDraft(candidate, _registry, out draft, out draftCode) &&
                            draft.MissingFields.Count == 0 && MayAdoptStructuredDraft(plan, draft))
                        {
                            plan = _orchestrator.AdoptStructuredDraft(threadId, plan.Summary, draft);
                            _orchestrator.PublishExternalEvent(threadId, plan.PlanId, "agent.planning.structured",
                                new Dictionary<string, object> { { "tool_name", draft.ToolName }, { "source", "DeepSeek" } });
                        }
                    }
                    // The native planner remains the authority for permissions and
                    // required arguments. DeepSeek may clarify terminology only
                    // when that planner could not produce an actionable plan.
                    if ((plan.MissingFields == null || !plan.MissingFields.Contains("formulation_switch_separate_request")) &&
                        !string.Equals(plan.Intent, "CHAT", StringComparison.OrdinalIgnoreCase) &&
                        (plan.Steps == null || plan.Steps.Count == 0 ||
                         (plan.MissingFields != null && plan.MissingFields.Count > 0)) &&
                        _settings != null && !string.IsNullOrWhiteSpace(_settings.DeepSeekApiKey))
                    {
                        var normalized = _deepSeek.NormalizeForPlanning(content, context.Request.Headers["Accept-Language"] ?? "zh-CN");
                        if (normalized.Used && SafePlanningNormalization(content, normalized.NormalizedRequest) &&
                            !string.Equals(content.Trim(), normalized.NormalizedRequest.Trim(), StringComparison.Ordinal))
                        {
                            var alternative = _orchestrator.BuildPlan(threadId, normalized.NormalizedRequest);
                            if (alternative.Steps != null && alternative.Steps.Count > 0 &&
                                (alternative.MissingFields == null || alternative.MissingFields.Count == 0) &&
                                SafeAlternativePlan(content, alternative))
                            {
                                plan = alternative;
                                plan.Summary = content + "\n[DeepSeek normalized] " + normalized.NormalizedRequest;
                                _orchestrator.PublishExternalEvent(threadId, plan.PlanId, "agent.planning.normalized",
                                    new Dictionary<string, object> { { "original", content }, { "normalized", normalized.NormalizedRequest } });
                            }
                        }
                    }
                }
                DeepSeekReply llm = null;
                if (!confirmed && plan.MissingFields != null && plan.MissingFields.Count > 0)
                {
                    llm = AskDeepSeek(threadId, content, plan, null, context.Request.Headers["Accept-Language"] ?? "zh-CN");
                    var language = context.Request.Headers["Accept-Language"] ?? "zh-CN";
                    var prompt = plan.MissingFields.Contains("formulation_switch_separate_request") ?
                        (language.StartsWith("en", StringComparison.OrdinalIgnoreCase) ?
                            "Switching BCF/LPF clears the current grid and dependent data. Please request the formulation switch separately; after it completes, request the other parameter changes." :
                            "切换 BCF/LPF 会清空当前网格及关联数据。请先单独提出模式切换；完成后再提出其他参数修改。") :
                        (language.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "Please provide: " + string.Join(", ", plan.MissingFields) : "请补充：" + string.Join("、", plan.MissingFields));
                    var response = new Dictionary<string, object> { { "plan", plan }, { "needs_input", true }, { "missing_fields", plan.MissingFields }, { "message", prompt }, { "events", EventsFor(threadId, plan.PlanId) } }; AddLlm(response, llm); Write(context.Response, 200, response);
                    return;
                }
                if (!confirmed && plan.RequiresConfirmation)
                {
                    llm = AskDeepSeek(threadId, content, plan, null, context.Request.Headers["Accept-Language"] ?? "zh-CN");
                    var response = new Dictionary<string, object> { { "plan", plan }, { "confirmation_required", true }, { "message", "请检查计划后回复‘确认执行’。" }, { "events", EventsFor(threadId, plan.PlanId) } }; AddLlm(response, llm); Write(context.Response, 200, response);
                    return;
                }
                var result = _orchestrator.Execute(plan, _application);
                AttachProjectContext(plan, result);
                RememberStressDeletePreview(threadId,plan,result);
                RememberFormulationPreview(threadId,plan,result,context.Request.Headers["Accept-Language"] ?? "zh-CN");
                RememberVerifiedAnalysis(threadId,plan,result);
                llm = AskDeepSeek(threadId, content, plan, result, context.Request.Headers["Accept-Language"] ?? "zh-CN");
                var completed = new Dictionary<string, object> { { "plan", plan }, { "result", result }, { "events", EventsFor(threadId, plan.PlanId) },
                    { "show_model_overview", WantsModelOverview(content) } }; AddLlm(completed, llm); Write(context.Response, 200, completed);
            }
        }

        private static bool WantsModelOverview(string text)
        {
            return Regex.IsMatch(text ?? string.Empty,
                @"模型概况|工程概况|当前工程快照|梳理当前模型|检查当前模型|当前模型状态|model overview|project overview|current project snapshot|review the current model|inspect the current model",
                RegexOptions.IgnoreCase);
        }

        private bool TryPrepareHostIntent(string threadId,string content,out LinkAgentPlan plan,out string prompt)
        {
            plan=null;prompt=null;
            var formulationReply=(content??string.Empty).Trim().Trim('。','.','!','！');
            int confirmedMode=string.Equals(formulationReply,"确认切换为 BCF 并清空当前模型",StringComparison.Ordinal)||
                string.Equals(formulationReply,"confirm switch to BCF and clear current model",StringComparison.OrdinalIgnoreCase)?1:
                string.Equals(formulationReply,"确认切换为 LPF 并清空当前模型",StringComparison.Ordinal)||
                string.Equals(formulationReply,"confirm switch to LPF and clear current model",StringComparison.OrdinalIgnoreCase)?2:0;
            if(confirmedMode!=0)
            {
                FormulationPreview preview;lock(_hostIntentGate){_formulationPreviews.TryGetValue(threadId,out preview);_formulationPreviews.Remove(threadId);}
                if(preview==null||preview.Mode!=confirmedMode){prompt="请先预览要切换的 BCF/LPF 模式及将清空的数据。";return true;}
                try
                {
                    if(string.IsNullOrWhiteSpace(Variables.DbPath)||string.IsNullOrWhiteSpace(Variables.MxdPath)||
                       !File.Exists(Variables.DbPath)||!File.Exists(Variables.MxdPath)||
                       !string.Equals(Path.GetFullPath(Variables.DbPath),preview.DatabasePath,StringComparison.OrdinalIgnoreCase)||
                       !string.Equals(Path.GetFullPath(Variables.MxdPath),preview.ProjectPath,StringComparison.OrdinalIgnoreCase)||
                       !string.Equals(ModelFormulationReset.Fingerprint(Variables.DbPath,Variables.MxdPath,Variables.GdbPath,Variables.OtherPath),preview.Fingerprint,StringComparison.Ordinal)||
                       DateTime.UtcNow-preview.CreatedUtc>TimeSpan.FromMinutes(10))
                    {prompt="模式切换预览已过期或工程数据已变化，请重新预览。";return true;}
                }
                catch {prompt="无法重新核对工程状态，请重新预览。";return true;}
                plan=_orchestrator.BuildHostFormulationSwitchPlan(threadId,content,preview.Mode,preview.Token);
                return true;
            }
            var deletionReply=(content??string.Empty).Trim().Trim('。','.','!','！');
            var deletePlain=string.Equals(deletionReply,"确认删除最后一期",StringComparison.Ordinal)||
                string.Equals(deletionReply,"确认删除应力期",StringComparison.Ordinal)||
                string.Equals(deletionReply,"confirm delete last stress period",StringComparison.OrdinalIgnoreCase);
            var deleteWithData=string.Equals(deletionReply,"确认删除最后一期及关联数据",StringComparison.Ordinal)||
                string.Equals(deletionReply,"confirm delete last stress period and dependent data",StringComparison.OrdinalIgnoreCase);
            if(deletePlain||deleteWithData)
            {
                StressDeletePreview preview;lock(_hostIntentGate){_stressDeletePreviews.TryGetValue(threadId,out preview);_stressDeletePreviews.Remove(threadId);}
                if(preview==null){prompt="请先预览要删除的最后一个应力期及关联记录数。";return true;}
                var currentDb=Variables.DbPath;
                if(string.IsNullOrWhiteSpace(currentDb)||string.IsNullOrWhiteSpace(Variables.MxdPath)||
                    !string.Equals(Path.GetFullPath(currentDb),preview.DatabasePath,StringComparison.OrdinalIgnoreCase)||
                    !string.Equals(Path.GetFullPath(Variables.MxdPath),preview.ProjectPath,StringComparison.OrdinalIgnoreCase)||
                    !File.Exists(currentDb)||new FileInfo(currentDb).Length!=preview.DatabaseLength||
                    File.GetLastWriteTimeUtc(currentDb).Ticks!=preview.DatabaseWriteTicks||
                    DateTime.UtcNow-preview.CreatedUtc>TimeSpan.FromMinutes(10))
                {prompt="应力期预览已过期或工程数据已变化，请重新预览。";return true;}
                if(preview.DependentRows>0&&!deleteWithData)
                {prompt="最后一期含关联记录。请重新预览后明确回复“确认删除最后一期及关联数据”。";return true;}
                plan=_orchestrator.BuildHostStressDeletePlan(threadId,content,preview.Period,preview.DependentRows,preview.Token);
                return true;
            }
            if(Regex.IsMatch(content??string.Empty,@"(?:取消|停止|终止).{0,8}(?:当前)?(?:模拟|模型运行)|(?:cancel|stop|terminate).{0,16}(?:model run|simulation)",RegexOptions.IgnoreCase))
            {
                plan=_orchestrator.BuildHostCancelModelPlan(threadId,content);
                if(plan==null)prompt="本会话没有正在运行的 SkyCoMuS 模拟。";
                return true;
            }
            string tool,path;
            if(LinkAgentOrchestrator.TryHostSpatialIntent(content,out tool,out path))
            {
                _orchestrator.ClearPendingApproval(threadId);
                if(string.IsNullOrWhiteSpace(path)||!Path.IsPathRooted(path))
                {
                    lock(_hostIntentGate)_spatialCrsRequests[threadId]=new SpatialCrsRequest{Tool=tool,Path=null,Original=content};
                    prompt="请提供待处理数据的绝对文件路径。";return true;
                }
                Dictionary<string,object> checkedArguments;string sourceCode;
                if(!StructuredToolPlanFactory.TryHostSpatialArguments(tool,path,out checkedArguments,out sourceCode))
                {prompt="网格相交需要 CSV、TSV 或 TXT 点表；栅格采样需要 ESRI ASCII .asc 文件。";return true;}
                var binding=SpatialSourceBinding(path);
                if(binding==null){prompt="请先打开已保存且有网格坐标系的 LinkGIS 工程，并确认源文件存在且不超过 100 MB。";return true;}
                lock(_hostIntentGate)_spatialCrsRequests[threadId]=new SpatialCrsRequest{Tool=tool,Path=path,Original=content,Binding=binding};
                prompt="请先核对源数据和当前模型网格的坐标参考系及坐标单位。核对一致后，单独回复“我已核对源数据与模型网格的坐标系一致”。";
                return true;
            }
            SpatialCrsRequest pending;
            lock(_hostIntentGate)_spatialCrsRequests.TryGetValue(threadId,out pending);
            if(pending!=null)
            {
                if(pending.Path==null)
                {
                    var supplied=ExternalDataAnalysisTool.ExtractPath(content);
                    if(!string.IsNullOrWhiteSpace(supplied)&&Path.IsPathRooted(supplied))
                    {
                        Dictionary<string,object> checkedArguments;string sourceCode;
                        if(!StructuredToolPlanFactory.TryHostSpatialArguments(pending.Tool,supplied,out checkedArguments,out sourceCode))
                        {prompt="网格相交需要 CSV、TSV 或 TXT 点表；栅格采样需要 ESRI ASCII .asc 文件。";return true;}
                        var binding=SpatialSourceBinding(supplied);
                        if(binding==null){prompt="请先打开已保存且有网格坐标系的 LinkGIS 工程，并确认源文件存在且不超过 100 MB。";return true;}
                        lock(_hostIntentGate){pending.Path=supplied;pending.Binding=binding;pending.Original+="\n"+content;}
                        prompt="请先核对源数据和当前模型网格的坐标参考系及坐标单位。核对一致后，单独回复“我已核对源数据与模型网格的坐标系一致”。";
                        return true;
                    }
                }
                var acknowledgement=(content??string.Empty).Trim().Trim('。','.','!','！');
                if(pending.Path!=null && (string.Equals(acknowledgement,"我已核对源数据与模型网格的坐标系一致",StringComparison.Ordinal)||
                    string.Equals(acknowledgement,"I verified that the source and model grid use the same CRS",StringComparison.OrdinalIgnoreCase)))
                {
                    lock(_hostIntentGate)_spatialCrsRequests.Remove(threadId);
                    if(!string.Equals(pending.Binding,SpatialSourceBinding(pending.Path),StringComparison.Ordinal))
                    {prompt="源文件或当前工程坐标信息已变化。请重新提出相交或采样请求并再次核对坐标系。";return true;}
                    plan=_orchestrator.BuildHostConfirmedSpatialPlan(threadId,pending.Original,pending.Tool,pending.Path);
                    return true;
                }
                if(string.Equals(acknowledgement,"确认执行",StringComparison.OrdinalIgnoreCase)||
                   string.Equals(acknowledgement,"confirm execution",StringComparison.OrdinalIgnoreCase))
                {prompt="坐标系核对必须单独确认。请核对后回复指定的完整语句。";return true;}
                lock(_hostIntentGate)_spatialCrsRequests.Remove(threadId);
            }
            AnalysisExportRequest pendingExport;
            lock(_hostIntentGate)_analysisExportRequests.TryGetValue(threadId,out pendingExport);
            if(pendingExport!=null)
            {
                var answer=(content??string.Empty).Trim();
                var output=ExplicitAnalysisOutputPath(answer);
                if(output!=null&&Regex.IsMatch(answer,@"\A\s*(?:[""']?(?:[A-Za-z]:\\|\\\\).+?\.(?:csv|json)[""']?)\s*[。.!]?\s*\z",RegexOptions.IgnoreCase))
                {
                    lock(_hostIntentGate)_analysisExportRequests.Remove(threadId);
                    plan=_orchestrator.BuildHostAnalysisExportPlan(threadId,pendingExport.Original+"\n"+content,output,pendingExport.Data);
                    return true;
                }
                lock(_hostIntentGate)_analysisExportRequests.Remove(threadId);
            }
            if(Regex.IsMatch(content,@"(?:导出|保存|export|save).{0,30}(?:分析结果|统计结果|analysis results?|statistical results?)",RegexOptions.IgnoreCase))
            {
                _orchestrator.ClearPendingApproval(threadId);
                var output=ExplicitAnalysisOutputPath(content);
                Dictionary<string,object> data;
                lock(_hostIntentGate)_verifiedAnalysis.TryGetValue(threadId,out data);
                if(data==null)
                {prompt="本会话尚无已完成的分析结果。请先运行具体的模型或外部数据分析。";return true;}
                if(string.IsNullOrWhiteSpace(output)||!Path.IsPathRooted(output))
                {
                    lock(_hostIntentGate)_analysisExportRequests[threadId]=new AnalysisExportRequest{
                        Original=content,Data=new Dictionary<string,object>(data,StringComparer.OrdinalIgnoreCase)};
                    prompt="请提供 CSV 或 JSON 分析结果的绝对输出路径。";return true;
                }
                plan=_orchestrator.BuildHostAnalysisExportPlan(threadId,content,output,data);
                return true;
            }
            return false;
        }
        private void RememberStressDeletePreview(string threadId,LinkAgentPlan plan,ToolResult result)
        {
            if(plan==null||plan.Steps==null||!plan.Steps.Exists(s=>s.ToolName=="PREVIEW_STRESS_PERIOD_DELETE"))return;
            lock(_hostIntentGate)_stressDeletePreviews.Remove(threadId);
            if(result==null||!result.Ok||result.Data==null||string.IsNullOrWhiteSpace(Variables.DbPath)||!File.Exists(Variables.DbPath))return;
            object periodRaw,countRaw,tokenRaw;
            if(!result.Data.TryGetValue("period",out periodRaw)||!result.Data.TryGetValue("dependent_rows",out countRaw)||
               !result.Data.TryGetValue("preview_token",out tokenRaw))return;
            var db=Path.GetFullPath(Variables.DbPath);var file=new FileInfo(db);
            var preview=new StressDeletePreview{Period=Convert.ToInt32(periodRaw),DependentRows=Convert.ToInt32(countRaw),
                DatabasePath=db,ProjectPath=Path.GetFullPath(Variables.MxdPath),Token=Convert.ToString(tokenRaw),DatabaseLength=file.Length,
                DatabaseWriteTicks=file.LastWriteTimeUtc.Ticks,CreatedUtc=DateTime.UtcNow};
            lock(_hostIntentGate)_stressDeletePreviews[threadId]=preview;
            var phrase=preview.DependentRows>0?"确认删除最后一期及关联数据":"确认删除最后一期";
            result.Data["required_confirmation"]=phrase;
            result.Message="预览完成：最后一期有 "+preview.DependentRows+" 条关联记录。核对后单独回复“"+phrase+"”。";
        }
        private void RememberFormulationPreview(string threadId,LinkAgentPlan plan,ToolResult result,string language)
        {
            if(plan==null||plan.Steps==null||!plan.Steps.Exists(s=>s.ToolName=="PREVIEW_MODEL_FORMULATION_SWITCH"))return;
            lock(_hostIntentGate)_formulationPreviews.Remove(threadId);
            if(result==null||!result.Ok||result.Code!="FORMULATION_SWITCH_PREVIEW"||result.Data==null)return;
            object modeRaw,tokenRaw;
            if(!result.Data.TryGetValue("target_mode_code",out modeRaw)||!result.Data.TryGetValue("preview_token",out tokenRaw))return;
            var preview=new FormulationPreview{Mode=Convert.ToInt32(modeRaw),Token=Convert.ToString(tokenRaw),
                DatabasePath=Path.GetFullPath(Variables.DbPath),ProjectPath=Path.GetFullPath(Variables.MxdPath),
                Fingerprint=ModelFormulationReset.Fingerprint(Variables.DbPath,Variables.MxdPath,Variables.GdbPath,Variables.OtherPath),CreatedUtc=DateTime.UtcNow};
            lock(_hostIntentGate)_formulationPreviews[threadId]=preview;
            var name=preview.Mode==1?"BCF":"LPF";
            var chinese="确认切换为 "+name+" 并清空当前模型";
            var english="confirm switch to "+name+" and clear current model";
            result.Data["required_confirmation_zh"]=chinese;
            result.Data["required_confirmation_en"]=english;
            result.Data["required_confirmation"]=language.StartsWith("en",StringComparison.OrdinalIgnoreCase)?english:chinese;
            result.Message=language.StartsWith("en",StringComparison.OrdinalIgnoreCase)?
                "Preview complete: switching to "+name+" will clear the current grid, layer properties, boundary records, stress periods and caches, and remove map layers from the MXD. Boundary and output selections remain saved, but their old data is invalid. Reply separately with \""+english+"\" to confirm.":
                "预览完成：切换为 "+name+" 将清空当前工程的网格、层属性、边界记录、应力期和缓存，并移除 MXD 中的图层。边界和输出选项保留，但原数据已失效。核对后单独回复“"+chinese+"”。";
        }
        private string SpatialSourceBinding(string sourcePath)
        {
            try
            {
                string error;
                if(!ProjectContextTool.PrepareHostProject(new ToolExecutionContext{Application=_application},out error))return null;
                if(!File.Exists(sourcePath)||new FileInfo(sourcePath).Length>100L*1024*1024)return null;
                var mxd=Path.GetFullPath(Variables.MxdPath);
                var projection=Path.Combine(Variables.OtherPath,"ProjectedCoordinate.prj");
                if(!File.Exists(projection))return null;
                return mxd.ToUpperInvariant()+"|"+ProjectExternalDataTool.Hash(projection)+"|"+
                    Path.GetFullPath(sourcePath).ToUpperInvariant()+"|"+ProjectExternalDataTool.Hash(sourcePath);
            }
            catch{return null;}
        }
        private static string ExplicitAnalysisOutputPath(string text)
        {
            var quoted=Regex.Match(text??string.Empty,"[\\\"']([^\\\"']+\\.(?:csv|json))[\\\"']",RegexOptions.IgnoreCase);
            if(quoted.Success&&Path.IsPathRooted(quoted.Groups[1].Value))return quoted.Groups[1].Value;
            var bare=Regex.Match(text??string.Empty,@"(?:[A-Za-z]:\\|\\\\)[^\r\n""']+?\.(?:csv|json)(?![A-Za-z0-9])",RegexOptions.IgnoreCase);
            return bare.Success&&Path.IsPathRooted(bare.Value)?bare.Value:null;
        }
        private void RememberVerifiedAnalysis(string threadId,LinkAgentPlan plan,ToolResult result)
        {
            if(result==null||!result.Ok||result.Data==null||plan==null||plan.Steps==null)return;
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"ANALYZE_MODEL_OUTPUT","ANALYZE_MODEL_SCIENCE",
                "DIAGNOSE_MODEL_ERRORS","COMPARE_OBSERVED_SIMULATED","CALCULATE_HEAD_CHANGE","CALCULATE_SPATIAL_SUMMARY",
                "ANALYZE_EXTERNAL_DATA","CALCULATE_BASIC_STATISTICS","CALCULATE_WATER_BALANCE_SUMMARY",
                "SUMMARIZE_CELL_BUDGET","INTERSECT_WITH_MODEL_GRID","SAMPLE_RASTER_TO_GRID"};
            if(!plan.Steps.Exists(step=>step!=null&&names.Contains(step.ToolName)))return;
            var data=new Dictionary<string,object>(result.Data,StringComparer.OrdinalIgnoreCase);
            data.Remove("project_context");
            lock(_hostIntentGate)_verifiedAnalysis[threadId]=data;
        }

        private bool MayAdoptStructuredDraft(LinkAgentPlan nativePlan, StructuredPlanDraft draft)
        {
            if (nativePlan == null || draft == null || nativePlan.Steps == null) return false;
            if (nativePlan.MissingFields != null && nativePlan.MissingFields.Contains("formulation_switch_separate_request")) return false;
            LinkAgentStep substantive = null;
            foreach (var step in nativePlan.Steps)
            {
                if (step == null) return false;
                if (step.ToolName == "READ_PROJECT_CONTEXT") continue;
                if (substantive != null) return false;
                substantive = step;
            }
            if (substantive == null) return true;
            if (!string.Equals(substantive.ToolName, draft.ToolName, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(substantive.Permission, draft.Permission, StringComparison.Ordinal)) return false;
            if (substantive.Arguments != null)
                foreach (var pair in substantive.Arguments)
                {
                    object proposed;
                    if (draft.Arguments.TryGetValue(pair.Key, out proposed))
                    {
                        if (!SamePlanArgument(pair.Value, proposed)) return false;
                    }
                    else return false;
                }
            return true;
        }

        private bool SamePlanArgument(object nativeValue, object proposedValue)
        {
            if (object.Equals(nativeValue, proposedValue)) return true;
            if (nativeValue == null || proposedValue == null) return false;
            var nativeText = Convert.ToString(nativeValue, System.Globalization.CultureInfo.InvariantCulture);
            var proposedText = Convert.ToString(proposedValue, System.Globalization.CultureInfo.InvariantCulture);
            decimal left, right;
            if (decimal.TryParse(nativeText, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out left) &&
                decimal.TryParse(proposedText, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out right))
                return left == right;
            if (nativeValue is string && proposedValue is string)
                return string.Equals(nativeText, proposedText, StringComparison.OrdinalIgnoreCase);
            return string.Equals(_json.Serialize(nativeValue), _json.Serialize(proposedValue), StringComparison.Ordinal);
        }

        private static bool SafePlanningNormalization(string original, string normalized)
        {
            if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > 4096) return false;
            if (Regex.IsMatch(original ?? string.Empty,@"(?:BCF|LPF|INTBLKM)",RegexOptions.IgnoreCase) &&
                !Regex.IsMatch(normalized,@"(?:BCF|LPF|INTBLKM)",RegexOptions.IgnoreCase)) return false;
            // A model cannot silently change numerical values, paths or a user's
            // question into a write request. Tool-specific validation still runs.
            var numericPattern = @"(?<![A-Za-z0-9_.])[-+]?\d+(?:\.\d+)?(?:[eE][-+]?\d+)?(?![A-Za-z0-9_.])";
            var originalNumbers = new HashSet<string>(StringComparer.Ordinal);
            var normalizedNumbers = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match number in Regex.Matches(original, numericPattern)) originalNumbers.Add(number.Value);
            foreach (Match number in Regex.Matches(normalized, numericPattern)) normalizedNumbers.Add(number.Value);
            if (!originalNumbers.SetEquals(normalizedNumbers)) return false;
            var pathPattern = @"[A-Za-z]:\\[^\s\""'，；;]*?\.(?:mxd|db|gdb|txt|csv|tsv|xlsx?|shp|tiff?|img|json|prj|png|pdf)(?=$|[^A-Za-z0-9_.])";
            if ((Regex.IsMatch(original, @"[A-Za-z]:\\") && !Regex.IsMatch(original, pathPattern, RegexOptions.IgnoreCase)) ||
                (Regex.IsMatch(normalized, @"[A-Za-z]:\\") && !Regex.IsMatch(normalized, pathPattern, RegexOptions.IgnoreCase))) return false;
            var originalPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var normalizedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match path in Regex.Matches(original, pathPattern)) originalPaths.Add(path.Value);
            foreach (Match path in Regex.Matches(normalized, pathPattern)) normalizedPaths.Add(path.Value);
            if (!originalPaths.SetEquals(normalizedPaths)) return false;
            if (Regex.IsMatch(original, @"[?？]|(?:什么|哪些|如何|怎么|是否|what|which|how|whether)", RegexOptions.IgnoreCase) &&
                Regex.IsMatch(normalized, @"(?:请设置|帮我设置|请修改|帮我修改|创建|删除|导入|运行|执行|set\s|change\s|create\s|delete\s|import\s|run\s|execute\s)", RegexOptions.IgnoreCase))
                return false;
            return true;
        }

        private static bool SafeAlternativePlan(string original, LinkAgentPlan plan)
        {
            if (plan == null || plan.Steps == null) return false;
            var writes = false;
            foreach (var step in plan.Steps)
            {
                if (step == null) return false;
                if (step.ToolName == "IMPORT_GRID_MATRIX_FILE" &&
                    !Regex.IsMatch(original, @"矩阵|matrix", RegexOptions.IgnoreCase)) return false;
                if (step.Permission == "WRITE" || step.Permission == "RUN") writes = true;
            }
            return !writes || Regex.IsMatch(original,
                @"设置|修改|创建|删除|导入|上传|读进来|复制|拷贝|运行|模拟|执行|导出|保存|生成|添加|移除|改变|设为|设成|set\b|change\b|create\b|delete\b|import\b|upload\b|copy\b|run\b|execute\b|export\b|save\b|generate\b|add\b|remove\b",
                RegexOptions.IgnoreCase);
        }

        private DeepSeekReply AskDeepSeek(string threadId, string content, LinkAgentPlan plan, ToolResult result, string language)
        {
            var context = BuildLlmEvidence(plan, result, plan == null ? null : EventsFor(threadId, plan.PlanId));
            List<Dictionary<string, string>> history; lock (_conversationGate) { if (!_conversation.TryGetValue(threadId, out history)) { history = new List<Dictionary<string, string>>(); _conversation[threadId] = history; } history = new List<Dictionary<string, string>>(history); }
            var reply = _deepSeek.Complete(content, history, context, language,
                delta => _orchestrator.PublishExternalEvent(threadId, plan == null ? null : plan.PlanId, "agent.reasoning.delta", new Dictionary<string, object> { { "delta", delta } }),
                delta => _orchestrator.PublishExternalEvent(threadId, plan == null ? null : plan.PlanId, "agent.answer.delta", new Dictionary<string, object> { { "delta", delta } }));
            lock (_conversationGate) { List<Dictionary<string, string>> saved; if (!_conversation.TryGetValue(threadId, out saved)) { saved = new List<Dictionary<string, string>>(); _conversation[threadId] = saved; } saved.Add(new Dictionary<string, string> { { "role", "user" }, { "content", content } }); if (reply != null && reply.Used && !string.IsNullOrWhiteSpace(reply.Answer)) saved.Add(new Dictionary<string, string> { { "role", "assistant" }, { "content", reply.Answer } }); if (saved.Count > 12) saved.RemoveRange(0, saved.Count - 12); }
            return reply;
        }
        private static string BuildLlmEvidence(LinkAgentPlan plan, ToolResult result, IList<LinkAgentEvent> events)
        {
            var sb = new StringBuilder(); sb.Append("\n受控执行证据（仅供组织自然语言回答，不要原样输出内部字段）：");
            if (plan != null) { sb.Append(" 意图=").Append(plan.Intent ?? string.Empty).Append("；步骤="); for (var i = 0; i < plan.Steps.Count; i++) { if (i > 0) sb.Append("、"); sb.Append(plan.Steps[i].ToolName); } }
            if (result == null) return sb.ToString(); sb.Append("；结果=").Append(result.Code ?? string.Empty).Append(" ").Append(result.Message ?? string.Empty);
            if (result.Warnings != null) { var count = 0; foreach (var warning in result.Warnings) { if (++count > 4) break; sb.Append("；限制提示=").Append(warning); } }
            AppendStepEvidence(sb, events);
            var data = result.Data as Dictionary<string, object>; if (data == null) return sb.ToString();
            if (data.ContainsKey("project_context_refresh_failed")) sb.Append("；写入后的工程状态刷新失败，不能用写入前的快照说明当前状态");
            object contextData; if (data.TryGetValue("project_context", out contextData) && contextData is Dictionary<string, object>) data = (Dictionary<string, object>)contextData;
            AppendEvidenceValue(sb, data, "mxd_path", "工程位置"); AppendEvidenceValue(sb, data, "rows", "行数"); AppendEvidenceValue(sb, data, "cols", "列数"); AppendEvidenceValue(sb, data, "layers", "层数"); AppendEvidenceValue(sb, data, "length_unit", "长度单位"); AppendEvidenceValue(sb, data, "time_unit", "时间单位"); AppendEvidenceValue(sb, data, "coordinate_system", "坐标信息");
            AppendEvidenceCount(sb, data, "input_files", "输入文件数"); AppendEvidenceCount(sb, data, "output_files", "输出文件数"); AppendEvidenceCount(sb, data, "files", "结果文件数");
            object controlRaw; if (data.TryGetValue("control_parameters", out controlRaw) && controlRaw is Dictionary<string, object>)
            {
                var control = (Dictionary<string, object>)controlRaw;
                foreach (var key in new[] { "NUMROW", "NUMCOL", "NUMLYR", "INTBLKM", "SIMTYPE", "SIMMTHD", "ISOLVE", "MAXIT", "HCLOSE", "RCLOSE", "XSTCORD", "YSTCORD", "DIMUNIT", "TIMEUNIT" }) AppendEvidenceValue(sb, control, key, key);
            }
            object boundaryRaw; if (data.TryGetValue("boundary_options", out boundaryRaw) && boundaryRaw is System.Collections.IEnumerable)
            {
                var enabled = new List<string>(); foreach (var row in (System.Collections.IEnumerable)boundaryRaw) { var map = row as Dictionary<string, object>; if (map == null) continue; object on; object name; if (map.TryGetValue("Enable", out on) && map.TryGetValue("Boundary", out name) && (Convert.ToString(on) == "1" || string.Equals(Convert.ToString(on), "true", StringComparison.OrdinalIgnoreCase))) enabled.Add(Convert.ToString(name)); }
                sb.Append("；边界启用明细=").Append(enabled.Count == 0 ? "无" : string.Join("、", enabled));
            }
            object stressRaw; if (data.TryGetValue("stress_periods", out stressRaw) && stressRaw is System.Collections.ICollection) sb.Append("；应力期记录数=").Append(((System.Collections.ICollection)stressRaw).Count);
            object active; if (data.TryGetValue("active_boundaries", out active)) { var list = active as System.Collections.IEnumerable; var names = new List<string>(); if (list != null) foreach (var item in list) if (item != null) names.Add(Convert.ToString(item)); sb.Append("；已启用边界=").Append(names.Count == 0 ? "无" : string.Join("、", names)); }
            object statuses; if (data.TryGetValue("parameter_status", out statuses)) { var map = statuses as Dictionary<string, bool>; if (map != null) { bool compiled, run; map.TryGetValue("DATACOMPILE", out compiled); map.TryGetValue("MODELRUN", out run); sb.Append("；输入编译状态=").Append(compiled ? "已完成" : "未记录完成"); sb.Append("；模型运行状态=").Append(run ? "已记录运行" : "未记录运行"); sb.Append("；注意：ParameterStatus 的 false 项可能是不适用或未启用的可选功能，不能据此判定整个模型未完成"); } }
            return sb.ToString();
        }
        private static void AppendStepEvidence(StringBuilder sb, IList<LinkAgentEvent> events)
        {
            if (events == null) return;
            foreach (var e in events)
            {
                if (e == null || (e.EventType != "tool.completed" && e.EventType != "tool.failed") || e.Data == null) continue;
                object name, code, raw;
                e.Data.TryGetValue("tool_name", out name); e.Data.TryGetValue("code", out code); e.Data.TryGetValue("data", out raw);
                var tool = Convert.ToString(name); var data = raw as Dictionary<string, object>;
                sb.Append("；").Append(tool).Append(":").Append(Convert.ToString(code));
                if (data == null) continue;
                if (tool == "READ_GRID_SURFACE_CELL")
                {
                    foreach (var surfaceName in new[] { "surface", "layer", "row", "col", "value", "configured" })
                        AppendEvidenceValue(sb, data, surfaceName, surfaceName);
                }
                else if (tool == "SET_GRID_SURFACE_CELL" || tool == "SET_GRID_PROPERTY_CELL")
                {
                    foreach (var evidenceKey in new[] { "surface", "field", "layer", "row", "col", "previous", "value", "linked_top_layer" })
                        AppendEvidenceValue(sb, data, evidenceKey, evidenceKey);
                }
                else if (tool == "READ_GRID_SURFACE_REGION" || tool == "SET_GRID_SURFACE_REGION")
                {
                    foreach (var surfaceName in new[] { "surface", "scope", "layer", "row", "col", "cell_count", "updated_cells", "min", "max", "mean", "configured", "artifact_path" })
                        AppendEvidenceValue(sb, data, surfaceName, surfaceName);
                }
                else if (tool == "READ_BOUNDARY_GRID_CELL")
                {
                    foreach (var fieldName in new[] { "boundary", "period", "layer", "row", "col", "RECHR", "WELLR", "SATTHR", "COND", "DELEV", "RIVBTM", "SHEAD", "EHEAD", "ETEXP", "ETSURF", "ETRATE", "ETMXD", "POS", "HCDW", "HC", "SFE", "SFV", "COM" })
                        AppendEvidenceValue(sb, data, fieldName, fieldName);
                }
                else if (tool == "READ_MODEL_PARAMETER")
                {
                    foreach (var parameterName in new[] { "NUMROW", "NUMCOL", "NUMLYR", "MAXIT", "SIMTYPE", "INTBLKM", "DIMUNIT", "TIMEUNIT", "XSTCORD", "YSTCORD" })
                        AppendEvidenceValue(sb, data, parameterName, parameterName);
                }
                else if (tool == "READ_GRID_PROPERTY_CELL")
                {
                    foreach (var gridFieldName in new[] { "field", "layer", "row", "col", "value", "configured" })
                        AppendEvidenceValue(sb, data, gridFieldName, gridFieldName);
                }
                else if (tool == "READ_MODEL_CELL_SUMMARY" || tool == "READ_MODEL_CELL_AT_COORDINATE")
                {
                    foreach (var coordinate in new[] { "layer", "row", "col", "x", "y", "coordinate_system", "model_wkid", "model_mode" })
                        AppendEvidenceValue(sb, data, coordinate, coordinate);
                    object rawFields;
                    var fields = data.TryGetValue("fields", out rawFields) ? rawFields as Dictionary<string, object> : null;
                    if (fields != null)
                        foreach (var field in fields) if (field.Value != null)
                            sb.Append("；").Append(field.Key).Append("=").Append(Convert.ToString(field.Value, System.Globalization.CultureInfo.InvariantCulture));
                }
                else if (tool == "READ_OTHER_MODEL_OUTPUT_RAW")
                {
                    foreach (var item in new[] { "physical_file", "path", "size_bytes", "sha256", "truncated" })
                        AppendEvidenceValue(sb, data, item, item);
                    object preview;
                    if (data.TryGetValue("text", out preview) && preview != null)
                    {
                        var snippet = Convert.ToString(preview);
                        sb.Append("；原文片段=").Append(snippet.Length > 4000 ? snippet.Substring(0, 4000) : snippet);
                    }
                }
                else if (tool == "SET_GRID_PROPERTY_REGION")
                {
                    foreach (var regionName in new[] { "field", "scope", "layer", "row", "col", "value", "updated_cells" })
                        AppendEvidenceValue(sb, data, regionName, regionName);
                }
                else if (tool == "COPY_GRID_PROPERTY_LAYER")
                {
                    foreach (var fieldName in new[] { "field", "source_layer", "target_layer", "copied_cells" })
                        AppendEvidenceValue(sb, data, fieldName, fieldName);
                }
                else if (tool == "IMPORT_COMPLEX_PACKAGE_FILE")
                {
                    foreach (var evidenceKey in new[] { "family", "section", "entity_id", "source_path", "source_sha256", "imported_rows", "period_count", "cache_updated", "readback_verified" })
                        AppendEvidenceValue(sb, data, evidenceKey, evidenceKey);
                }
                else if (tool == "IMPORT_NATIVE_LPF_STAGE")
                {
                    foreach (var key in new[] { "section", "source_path", "cell_count", "imported_rows", "readback_verified" })
                        AppendEvidenceValue(sb, data, key, key);
                }
                else if (tool == "IMPORT_BOUNDARY_SHAPEFILE")
                {
                    foreach (var evidenceKey in new[] { "boundary", "period", "layer", "source_path", "source_sha256", "mapped_cells", "preserved_cells", "aggregation", "imported_rows", "cache_updated", "grid_classified", "readback_verified" })
                        AppendEvidenceValue(sb, data, evidenceKey, evidenceKey);
                }
                else if (tool == "IMPORT_STORAGE_SHAPEFILE")
                {
                    foreach (var evidenceKey in new[] { "package", "layer", "system_id", "source_path", "source_sha256", "mapped_cells", "updated_cells", "cache_updated", "grid_classified", "readback_verified", "classification_warning" })
                        AppendEvidenceValue(sb, data, evidenceKey, evidenceKey);
                }
                else if (tool == "IMPORT_STREAM_SHAPEFILE")
                {
                    foreach (var evidenceKey in new[] { "source_path", "source_sha256", "segment_count", "cell_count", "period_count", "replaced_existing_network", "grid_classified", "readback_verified" })
                        AppendEvidenceValue(sb, data, evidenceKey, evidenceKey);
                }
                else if (tool == "COPY_ZONE_BUDGET_VIEW" || tool == "EXPORT_ZONE_BUDGET_MATRIX_TXT")
                {
                    foreach (var evidenceKey in new[] { "scheme_id", "axis", "view", "source_index", "target_index", "index", "copied_cells", "cell_count", "path", "sha256", "readback_verified", "artifact_hash_verified" })
                        AppendEvidenceValue(sb, data, evidenceKey, evidenceKey);
                }
                else if (tool == "IMPORT_GRID_MATRIX_FILE" || tool == "IMPORT_BOUNDARY_MATRIX_FILE" || tool == "IMPORT_COMPLEX_MATRIX_FILE" || tool == "EXPORT_MODEL_MATRIX_TXT" ||
                         tool == "EXPORT_GRID_MATRIX_FILE" || tool == "COPY_GRID_PROPERTY_SLICE" ||
                         tool == "COPY_MODEL_MATRIX_VIEW" || tool == "SET_MODEL_MATRIX_VIEW_UNIFORM" || tool == "IMPORT_SPATIAL_GRID_VALUES" || tool == "IMPORT_PSEUDOTHREEDIM_SHAPEFILE" ||
                         tool == "INTERPOLATE_GRID_IDW")
                {
                    foreach (var evidenceKey in new[] { "boundary", "family", "field", "axis", "view", "scope", "index",
                        "source_index", "target_index", "period", "entity_id", "layer", "source_path", "path",
                        "source_field", "vkcb_source_field", "tkcb_source_field", "source_sha256", "source_hash_kind", "value", "updated_cells", "copied_cells", "configured",
                        "selected_cells", "cell_count", "unmatched_cells", "readback_verified", "grid_classified" })
                        AppendEvidenceValue(sb, data, evidenceKey, evidenceKey);
                }
                else if (tool == "READ_GRID_PROPERTY_REGION")
                {
                    foreach (var regionName in new[] { "field", "scope", "layer", "row", "col", "cell_count", "value_count", "missing_count", "min", "max", "mean", "negative_one_count", "zero_count", "positive_one_count", "configured", "artifact_path" })
                        AppendEvidenceValue(sb, data, regionName, regionName);
                }
                else if (tool == "SET_BOUNDARY_CONFIGURATION" || tool == "READ_BOUNDARY_CONFIGURATION")
                {
                    foreach (var settingName in new[] { "boundary", "enabled", "period", "period_enabled", "mode", "evt_num_segments" })
                        AppendEvidenceValue(sb, data, settingName, settingName);
                }
                else if (tool == "COPY_BOUNDARY_STRESS_PERIOD")
                {
                    foreach (var fieldName in new[] { "boundary", "source_period", "target_period", "copied_rows", "cache_updated", "target_period_enabled" })
                        AppendEvidenceValue(sb, data, fieldName, fieldName);
                }
                else if (tool == "SET_BOUNDARY_RENDER_STYLE" || tool == "READ_BOUNDARY_RENDER_STYLE")
                {
                    foreach (var fieldName in new[] { "boundary", "display_name", "enabled", "r", "g", "b", "classified_cells", "host_map_refreshed", "count" })
                        AppendEvidenceValue(sb, data, fieldName, fieldName);
                }
                else if (tool == "SET_BOUNDARY_GRID_REGION" || tool == "READ_BOUNDARY_GRID_REGION")
                {
                    foreach (var fieldName in new[] { "boundary", "period", "scope", "layer", "row", "col", "cell_count", "updated_cells", "inserted_cells", "cache_updated", "grid_classified", "host_map_refreshed", "record_count", "missing_cells", "field_statistics", "artifact_path" })
                        AppendEvidenceValue(sb, data, fieldName, fieldName);
                }
                else if (tool == "IMPORT_BOUNDARY_STRESS_PERIODS")
                {
                    foreach (var fieldName in new[] { "boundary", "source_path", "source_sha256", "period_count", "imported_rows", "rows_by_period", "cache_updated", "grid_classified", "host_map_refreshed" })
                        AppendEvidenceValue(sb, data, fieldName, fieldName);
                }
                else if (tool == "SET_STRESS_PERIOD_RECORD" || tool == "READ_STRESS_PERIOD_RECORD" || tool == "SET_LAYER_PROPERTY_RECORD" || tool == "READ_LAYER_PROPERTY_RECORD" || tool == "READ_GRID_SPACING")
                {
                    foreach (var recordName in new[] { "IPER", "PERLEN", "NSTEP", "MULTR", "LYRID", "LYRTYPE", "LYRCBD", "LYRIBS", "LYRCON", "LYRTRPY", "axis", "Row", "Col", "Space", "configured", "formulation" })
                        AppendEvidenceValue(sb, data, recordName, recordName);
                }
                else if (tool == "PREVIEW_STRESS_PERIOD_DELETE" || tool == "MANAGE_STRESS_PERIOD_PAGE" || tool == "IMPORT_STRESS_PERIOD_FILE" || tool == "EXPORT_STRESS_PERIOD_FILE")
                {
                    foreach (var field in new[] { new[] { "period", "待删期号" }, new[] { "dependent_rows", "关联记录数" }, new[] { "remaining_periods", "保留期数" },
                        new[] { "old_periods", "原期数" }, new[] { "new_periods", "新期数" }, new[] { "removed_boundary_rows", "清理关联记录" },
                        new[] { "readback", "保存后回读" }, new[] { "source_path", "导入来源" }, new[] { "path", "导出文件" }, new[] { "periods", "导出期数" } })
                        AppendEvidenceValue(sb, data, field[0], field[1]);
                }
                else if (tool == "COMPARE_OBSERVED_SIMULATED" || tool == "CALCULATE_HEAD_CHANGE")
                {
                    foreach (var metricName in new[] { "pairs", "count", "mae", "rmse", "bias", "mean_change", "min_change", "max_change", "absolute_max_change", "unit", "alignment" })
                        AppendEvidenceValue(sb, data, metricName, metricName);
                    sb.Append("；仅在按键、单位和物理量完成一致性核验后解释配对统计，不能把相关性等同因果关系");
                }
                else if (tool == "VERIFY_MODEL_OUTPUT") { AppendEvidenceValue(sb, data, "file_count", "核验输出文件数"); AppendEvidenceValue(sb, data, "bytes", "输出字节数"); }
                else if (tool == "ANALYZE_MODEL_SCIENCE")
                {
                    AppendEvidenceValue(sb, data, "file_count", "数值结果文件数"); AppendEvidenceValue(sb, data, "total_numeric_values", "数值样本数");
                    object files; if (data.TryGetValue("files", out files))
                    {
                        var list = files as System.Collections.IEnumerable; var count = 0;
                        if (list != null) foreach (var item in list)
                        {
                            var file = item as Dictionary<string, object>; if (file == null || ++count > 8) break;
                            sb.Append("；文件").Append(Convert.ToString(file.ContainsKey("name") ? file["name"] : ""));
                            AppendEvidenceValue(sb, file, "count", "样本数");
                            object series;
                            if (file.TryGetValue("series", out series))
                            {
                                var groups = series as System.Collections.IEnumerable; var groupCount = 0;
                                if (groups != null) foreach (var group in groups)
                                {
                                    var entry = group as Dictionary<string, object>; if (entry == null || ++groupCount > 16) break;
                                    sb.Append("；记录标签").Append(Convert.ToString(entry.ContainsKey("name") ? entry["name"] : ""));
                                    AppendEvidenceValue(sb, entry, "count", "样本数"); AppendEvidenceValue(sb, entry, "min", "最小值"); AppendEvidenceValue(sb, entry, "max", "最大值"); AppendEvidenceValue(sb, entry, "mean", "均值");
                                }
                            }
                            else
                            {
                                AppendEvidenceValue(sb, file, "metric", "指标"); AppendEvidenceValue(sb, file, "min", "最小值"); AppendEvidenceValue(sb, file, "max", "最大值"); AppendEvidenceValue(sb, file, "mean", "均值");
                            }
                        }
                    }
                }
                else if (tool == "DIAGNOSE_MODEL_ERRORS") { AppendEvidenceValue(sb, data, "error_count", "错误数"); AppendEvidenceValue(sb, data, "warning_count", "警告数"); }
                else if (tool == "CALCULATE_WATER_BALANCE_SUMMARY")
                {
                    AppendEvidenceValue(sb, data, "available", "水量平衡数据可用");
                    object files; if (data.TryGetValue("files", out files))
                    {
                        var list = files as System.Collections.IEnumerable; var count = 0;
                        if (list != null) foreach (var item in list)
                        {
                            var file = item as Dictionary<string, object>; if (file == null || ++count > 6) break;
                            AppendEvidenceValue(sb, file, "path", "均衡文件"); AppendEvidenceValue(sb, file, "source_column", "误差来源列");
                            AppendEvidenceValue(sb, file, "max_abs_aber", "最大绝对ABER"); AppendEvidenceValue(sb, file, "mean_abs_aber", "平均绝对ABER");
                            object periods; if (file.TryGetValue("periods", out periods))
                            {
                                var rows = periods as System.Collections.IEnumerable; var pcount = 0;
                                if (rows != null) foreach (var row in rows)
                                {
                                    var period = row as Dictionary<string, object>; if (period == null || ++pcount > 12) break;
                                    AppendEvidenceValue(sb, period, "period", "期"); AppendEvidenceValue(sb, period, "max_abs_aber", "该期最大绝对ABER");
                                }
                            }
                        }
                    }
                    sb.Append("；ABER 的单位及合格阈值未由输出表头给出，不得据此自动宣称模型通过或失败");
                }
                else if (tool == "DESCRIBE_BOUNDARY_OPTIONS")
                {
                    object modes; if (data.TryGetValue("modes", out modes))
                    {
                        var items = modes as System.Collections.IEnumerable;
                        if (items != null) foreach (var item in items)
                        {
                            var mode = item as Dictionary<string, object>; if (mode == null) continue;
                            AppendEvidenceValue(sb, mode, "value", "方式编号"); AppendEvidenceValue(sb, mode, "label_zh", "方式");
                        }
                    }
                    object selections; if (data.TryGetValue("current_selections", out selections))
                    {
                        var items = selections as System.Collections.IEnumerable;
                        if (items != null) foreach (var item in items)
                        {
                            var selection = item as Dictionary<string, object>; if (selection == null) continue;
                            AppendEvidenceValue(sb, selection, "name", "当前选项"); AppendEvidenceValue(sb, selection, "value", "当前值");
                        }
                    }
                }
                else if (tool == "ANALYZE_EXTERNAL_DATA" || tool == "PROFILE_EXTERNAL_TABLE")
                {
                    AppendEvidenceValue(sb, data, "format", "外部格式");
                    AppendEvidenceValue(sb, data, data.ContainsKey("data_rows") ? "data_rows" : "rows", "外部数据行数");
                    AppendEvidenceValue(sb, data, "numeric_values", "数值总个数"); AppendEvidenceValue(sb, data, "missing_values", "空值数");
                    AppendEvidenceValue(sb, data, "duplicate_rows", "重复行数"); AppendEvidenceValue(sb, data, "has_crs", "具有坐标系");
                    AppendEvidenceValue(sb, data, "requires_crs", "需要补充坐标系"); AppendEvidenceValue(sb, data, "topology_validated", "拓扑已校验");
                    AppendEvidenceValue(sb, data, "aggregate_scope", "汇总口径"); AppendEvidenceValue(sb, data, "time_alignment", "时间对齐状态");
                    AppendEvidenceValue(sb, data, "analysis_complete", "数值分析完整"); AppendEvidenceValue(sb, data, "formula_cells_excluded", "排除的公式单元格");
                    AppendEvidenceValue(sb, data, "date_cells_excluded", "排除的日期单元格");
                    AppendEvidenceValue(sb, data, "analysis_level", "分析层级"); AppendEvidenceValue(sb, data, "pixel_values_analyzed", "已分析像元值");
                    object fields; if (data.TryGetValue("fields", out fields))
                    {
                        var list = fields as System.Collections.IEnumerable; var names = new List<string>();
                        if (list != null) foreach (var item in list) { if (item == null || names.Count >= 12) break; names.Add(Convert.ToString(item)); }
                        if (names.Count > 0) sb.Append("；字段=").Append(string.Join("、", names.ToArray()));
                    }
                    object numericFields; if (data.TryGetValue("numeric_fields", out numericFields) || data.TryGetValue("column_profiles", out numericFields))
                    {
                        var list = numericFields as System.Collections.IEnumerable; var count = 0;
                        if (list != null) foreach (var item in list)
                        {
                            var field = item as Dictionary<string, object>; if (field == null || ++count > 8) break;
                            object fieldCount;
                            if (!field.TryGetValue("count", out fieldCount) || Convert.ToInt64(fieldCount) <= 0) continue;
                            AppendEvidenceValue(sb, field, field.ContainsKey("path") ? "path" : "name", "数值字段");
                            AppendEvidenceValue(sb, field, "count", "字段数值数"); AppendEvidenceValue(sb, field, "mean", "字段均值");
                            AppendEvidenceValue(sb, field, "min", "字段最小值"); AppendEvidenceValue(sb, field, "max", "字段最大值");
                        }
                    }
                    object bandProfiles; if (data.TryGetValue("band_profiles", out bandProfiles))
                    {
                        var list = bandProfiles as System.Collections.IEnumerable; var count = 0;
                        if (list != null) foreach (var item in list)
                        {
                            var band = item as Dictionary<string, object>; if (band == null || ++count > 8) break;
                            AppendEvidenceValue(sb, band, "band", "波段");
                            AppendEvidenceValue(sb, band, "valid_count", "有效像元数");
                            AppendEvidenceValue(sb, band, "nodata_count", "无数据像元数");
                            AppendEvidenceValue(sb, band, "min", "波段最小值");
                            AppendEvidenceValue(sb, band, "max", "波段最大值");
                            AppendEvidenceValue(sb, band, "mean", "波段均值");
                        }
                    }
                    AppendEvidenceValue(sb, data, "crs", "坐标系");
                    AppendEvidenceValue(sb, data, "crs_wkid", "坐标系代码");
                    sb.Append("；不同字段的总体数值统计可能混合不同物理量，不能直接作科学解释；缺 CRS 或仅元数据分析时须明确说明限制");
                }
                else if (tool == "RUN_SKYCOMUS") AppendEvidenceValue(sb, data, "exit_code", "模拟退出码");
                else if (tool == "GENERATE_MODEL_REPORT") AppendEvidenceValue(sb, data, "path", "报告路径");
            }
        }
        private void AttachProjectContext(LinkAgentPlan plan, ToolResult result)
        {
            if (plan == null || result == null || (result.Data != null && result.Data.ContainsKey("project_context"))) return;
            if (plan.Steps != null)
            {
                var changed = false;
                foreach (var step in plan.Steps) if (step.Permission == "WRITE" || step.Permission == "RUN") { changed = true; break; }
                if (changed)
                {
                    try
                    {
                        var reader = new ProjectContextTool();
                        var execution = new ToolExecutionContext { Application = _application, Settings = _settings, ThreadId = plan.ThreadId, PlanId = plan.PlanId, TraceId = Guid.NewGuid().ToString("N") };
                        Func<ToolResult> read = () => reader.Execute(new Dictionary<string, object>(), execution);
                        var current = _hostDispatcher != null && !_hostDispatcher.CheckAccess() ? (ToolResult)_hostDispatcher.Invoke(read, DispatcherPriority.Normal) : read();
                        if (current != null && current.Ok && current.Data != null)
                        {
                            if (result.Data == null) result.Data = new Dictionary<string, object>();
                            result.Data["project_context"] = current.Data;
                            return;
                        }
                    }
                    catch { }
                    if (result.Data == null) result.Data = new Dictionary<string, object>();
                    result.Data["project_context_refresh_failed"] = true;
                    return;
                }
            }
            if (result.Data != null && result.Data.ContainsKey("mxd_path")) return;
            foreach (var e in EventsFor(plan.ThreadId, plan.PlanId))
            {
                object toolName, data;
                if (e.EventType != "tool.completed" || e.Data == null || !e.Data.TryGetValue("tool_name", out toolName) || !string.Equals(Convert.ToString(toolName), "READ_PROJECT_CONTEXT", StringComparison.OrdinalIgnoreCase) || !e.Data.TryGetValue("data", out data)) continue;
                var snapshot = data as Dictionary<string, object>;
                if (snapshot == null) continue;
                if (result.Data == null) result.Data = new Dictionary<string, object>();
                result.Data["project_context"] = snapshot;
                return;
            }
        }
        private static void AppendEvidenceValue(StringBuilder sb, Dictionary<string, object> data, string key, string label) { object value; if (data.TryGetValue(key, out value) && value != null && !string.IsNullOrWhiteSpace(Convert.ToString(value))) sb.Append("；").Append(label).Append("=").Append(Convert.ToString(value)); }
        private static void AppendEvidenceCount(StringBuilder sb, Dictionary<string, object> data, string key, string label) { object value; var list = data.TryGetValue(key, out value) ? value as System.Collections.ICollection : null; if (list != null) sb.Append("；").Append(label).Append("=").Append(list.Count); }
        private static void AddLlm(Dictionary<string, object> response, DeepSeekReply reply)
        { if (reply == null) return; response["llm_used"] = reply.Used; if (reply.Used && !string.IsNullOrWhiteSpace(reply.Answer)) response["llm_answer"] = reply.Answer; if (reply.Used && !string.IsNullOrWhiteSpace(reply.Reasoning)) response["llm_reasoning"] = reply.Reasoning; if (!reply.Used && !string.IsNullOrEmpty(reply.ErrorCode)) response["llm_status"] = new Dictionary<string, object> { { "code", reply.ErrorCode }, { "message", reply.ErrorMessage } }; }

        private void HandleApproval(HttpListenerContext context, string planId)
        {
            LinkAgentPlan plan;
            if (!_orchestrator.TryTakeConfirmedPlanById(planId, out plan))
            {
                Write(context.Response, 409, new Dictionary<string, object> { { "ok", false }, { "code", "PLAN_NOT_PENDING" }, { "message", "The plan is missing, expired, or already approved." } }); return;
            }
            var result = _orchestrator.Execute(plan, _application);
            AttachProjectContext(plan, result);
            RememberVerifiedAnalysis(plan.ThreadId,plan,result);
            Write(context.Response, 200, new Dictionary<string, object> { { "plan", plan }, { "result", result }, { "events", EventsFor(plan.ThreadId, plan.PlanId) } });
        }

        private void WriteEvents(HttpListenerContext context, string threadId)
        {
            var response = context.Response; response.StatusCode = 200; response.ContentType = "text/event-stream"; response.Headers["Cache-Control"] = "no-cache"; response.Headers["Connection"] = "keep-alive";
            var queryThreadId = context.Request.QueryString["thread_id"];
            if (!string.IsNullOrEmpty(queryThreadId)) threadId = queryThreadId;
            var cursor = 0L; long.TryParse(context.Request.QueryString["cursor"], out cursor);
            foreach (var e in _orchestrator.Events) if (e.Sequence > cursor && (string.IsNullOrEmpty(threadId) || string.Equals(e.ThreadId, threadId, StringComparison.OrdinalIgnoreCase))) { var payload = _json.Serialize(e); var bytes = Encoding.UTF8.GetBytes("id: " + e.Sequence + "\ndata: " + payload + "\n\n"); response.OutputStream.Write(bytes, 0, bytes.Length); }
            response.OutputStream.Flush(); response.Close();
        }

        private IList<LinkAgentEvent> EventsFor(string threadId, string planId)
        {
            var events = new List<LinkAgentEvent>();
            foreach (var item in _orchestrator.Events)
                if ((string.IsNullOrEmpty(threadId) || string.Equals(item.ThreadId, threadId, StringComparison.OrdinalIgnoreCase)) &&
                    (string.IsNullOrEmpty(planId) || string.Equals(item.PlanId, planId, StringComparison.OrdinalIgnoreCase))) events.Add(item);
            return events;
        }

        private void WriteThread(HttpListenerContext context, string threadId)
        {
            var events = new List<LinkAgentEvent>();
            foreach (var item in _orchestrator.Events) if (string.Equals(item.ThreadId, threadId, StringComparison.OrdinalIgnoreCase)) events.Add(item);
            Write(context.Response, 200, new Dictionary<string, object> { { "thread_id", threadId }, { "events", events }, { "event_count", events.Count } });
        }

        private void WriteArtifact(HttpListenerContext context, string artifactId)
        {
            foreach (var e in _orchestrator.Events)
            {
                object value;
                if (e.Data == null || !e.Data.TryGetValue("artifact", out value) || value == null) continue;
                var artifact = value as ArtifactRef;
                if (artifact != null && string.Equals(artifact.ArtifactId, artifactId, StringComparison.OrdinalIgnoreCase)) { Write(context.Response, 200, artifact); return; }
                var serialized = _json.Serialize(value);
                if (serialized.IndexOf(artifactId, StringComparison.OrdinalIgnoreCase) >= 0) { Write(context.Response, 200, value); return; }
            }
            Write(context.Response, 404, new Dictionary<string, object> { { "ok", false }, { "code", "ARTIFACT_NOT_FOUND" } });
        }

        private void ServeStatic(HttpListenerContext context)
        {
            var relative = context.Request.Url.AbsolutePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
            if (string.IsNullOrEmpty(relative)) relative = "index.html";
            var root = _webRoot;
            var file = Path.GetFullPath(Path.Combine(root, relative));
            var rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar.ToString()) ? root : root + Path.DirectorySeparatorChar;
            if (!file.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase) && !string.Equals(file, root, StringComparison.OrdinalIgnoreCase) || !File.Exists(file)) { Write(context.Response, 404, new Dictionary<string, object> { { "error", "ASSET_NOT_FOUND" } }); return; }
            var bytes = File.ReadAllBytes(file);
            context.Response.ContentType = Mime(file);
            context.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
            context.Response.Headers["Pragma"] = "no-cache";
            context.Response.Headers["Expires"] = "0";
            context.Response.ContentLength64 = bytes.Length;
            context.Response.OutputStream.Write(bytes, 0, bytes.Length);
            context.Response.Close();
        }

        private static string ResolveWebRoot()
        {
            var assemblyRoot = Path.GetDirectoryName(typeof(LinkAgentLoopbackServer).Assembly.Location);
            var candidates = new[]
            {
                Path.Combine(assemblyRoot ?? string.Empty, "AgentWeb", "dist"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AgentWeb", "dist")
            };
            foreach (var candidate in candidates)
            {
                if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "index.html"))) return Path.GetFullPath(candidate);
            }
            return Path.GetFullPath(candidates[0]);
        }

        private static string Mime(string file) { var ext = Path.GetExtension(file).ToLowerInvariant(); if (ext == ".js") return "application/javascript"; if (ext == ".css") return "text/css"; if (ext == ".json") return "application/json"; if (ext == ".svg") return "image/svg+xml"; if (ext == ".png") return "image/png"; return "text/html; charset=utf-8"; }

        private void Write(HttpListenerResponse response, int status, object value)
        {
            var bytes = Encoding.UTF8.GetBytes(_json.Serialize(value)); response.StatusCode = status; response.ContentType = "application/json; charset=utf-8"; response.ContentLength64 = bytes.Length; response.OutputStream.Write(bytes, 0, bytes.Length); response.Close();
        }

        public void Dispose()
        {
            _stop.Cancel();
            try { if (_listener.IsListening) _listener.Stop(); } catch { }
            try { if (_loop != null) _loop.Wait(1000); } catch { }
            try { if (_listener != null) _listener.Close(); } catch { }
            _stop.Dispose();
        }
    }
}
