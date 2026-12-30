using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Threading;
using LinkAgent.Contracts;
using LinkAgent.Tools;
using LinkGIS.Commom;

namespace LinkAgent.Application
{
    public sealed class LinkAgentOrchestrator
    {
        private readonly ToolRegistry _registry; private readonly LinkAgentSettings _settings; private readonly Dispatcher _dispatcher;
        private readonly object _gate=new object(); private readonly List<LinkAgentEvent> _events=new List<LinkAgentEvent>(); private long _sequence;
        private readonly Dictionary<string,LinkAgentPlan> _pending=new Dictionary<string,LinkAgentPlan>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string,string> _questions=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string,CancellationTokenSource> _runs=new Dictionary<string,CancellationTokenSource>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string,string> _modelRunsByThread=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        private readonly JavaScriptSerializer _json=new JavaScriptSerializer();
        public LinkAgentOrchestrator(ToolRegistry registry,LinkAgentSettings settings=null,Dispatcher dispatcher=null){_registry=registry;_settings=settings;_dispatcher=dispatcher;}
        public IList<LinkAgentEvent> Events { get { lock(_gate)return new List<LinkAgentEvent>(_events); } }
        public IEnumerable<ILinkAgentTool> Tools { get { return _registry.All; } }
        public LinkAgentPlan AdoptStructuredDraft(string threadId,string originalText,StructuredPlanDraft draft)
        {
            if(draft==null||draft.MissingFields==null||draft.MissingFields.Count!=0)
                throw new ArgumentException("A complete, validated structured draft is required.","draft");
            ILinkAgentTool tool;
            if(!_registry.TryGet(draft.ToolName,out tool)||!string.Equals(tool.Permission,draft.Permission,StringComparison.Ordinal))
                throw new InvalidOperationException("The proposed tool or permission changed after validation.");
            var step=Step(tool.Name,tool.Permission,new Dictionary<string,object>(draft.Arguments??new Dictionary<string,object>(),StringComparer.OrdinalIgnoreCase));
            var plan=new LinkAgentPlan{PlanId=Guid.NewGuid().ToString("N"),ThreadId=threadId,
                Intent=tool.Permission=="READ_ONLY"?"PROJECT_CONTEXT":"MODEL_CONFIG",Summary=originalText,
                Steps=new List<LinkAgentStep>{step},MissingFields=new List<string>(),
                RequiresConfirmation=tool.Permission!="READ_ONLY"};
            lock(_gate)
            {
                _pending.Remove(threadId);_questions.Remove(threadId);
                if(plan.RequiresConfirmation)_pending[threadId]=plan;
            }
            return plan;
        }
        public void PublishExternalEvent(string threadId, string planId, string eventType, Dictionary<string, object> data)
        { Emit(threadId, planId, eventType, data ?? new Dictionary<string, object>()); }
        public void ClearPendingApproval(string threadId)
        {if(string.IsNullOrWhiteSpace(threadId))return;lock(_gate)_pending.Remove(threadId);}
        /// <summary>Only the host may call this after a separate user CRS acknowledgement.</summary>
        public LinkAgentPlan BuildHostConfirmedSpatialPlan(string threadId,string sourceText,string toolName,string sourcePath)
        {
            Dictionary<string,object> args;string code;
            if(!StructuredToolPlanFactory.TryHostSpatialArguments(toolName,sourcePath,out args,out code))
                throw new ArgumentException("Host spatial contract rejected: "+code);
            var permission=toolName=="SAMPLE_RASTER_TO_GRID"?"WRITE":"READ_ONLY";
            var plan=new LinkAgentPlan{PlanId=Guid.NewGuid().ToString("N"),ThreadId=threadId,Intent="EXTERNAL_DATA",Summary=sourceText,
                Steps=new List<LinkAgentStep>{Step(toolName,permission,args)},MissingFields=new List<string>(),RequiresConfirmation=permission=="WRITE"};
            if(plan.RequiresConfirmation)lock(_gate)_pending[threadId]=plan;
            return plan;
        }
        /// <summary>Exports exact data from a successful tool result retained by the host.</summary>
        public LinkAgentPlan BuildHostAnalysisExportPlan(string threadId,string sourceText,string path,Dictionary<string,object> data)
        {
            Dictionary<string,object> args;string name,code;
            if(!StructuredToolPlanFactory.TryHostAnalysisExportArguments(path,data,out name,out args,out code))
                throw new ArgumentException("Host analysis export contract rejected: "+code);
            var plan=new LinkAgentPlan{PlanId=Guid.NewGuid().ToString("N"),ThreadId=threadId,Intent="MODEL_RESULT",Summary=sourceText,
                Steps=new List<LinkAgentStep>{Step(name,"WRITE",args)},MissingFields=new List<string>(),RequiresConfirmation=true};
            lock(_gate)_pending[threadId]=plan;
            return plan;
        }
        public static bool TryHostSpatialIntent(string text,out string tool,out string path)
        {
            tool=null;path=null;
            if(ContainsAny(text,"模型网格相交","与网格相交","网格求交","intersect with model grid","intersect model grid"))
                tool="INTERSECT_WITH_MODEL_GRID";
            else if(ContainsAny(text,"栅格采样到网格","栅格采样至网格","采样栅格到网格","sample raster to grid"))
                tool="SAMPLE_RASTER_TO_GRID";
            if(tool==null)return false;
            path=ExplicitSourcePath(text);
            return true;
        }
        public LinkAgentPlan BuildPlan(string threadId,string content)
        {
            var text=content??string.Empty;
            lock(_gate)
            {
                LinkAgentPlan previous;
                if(_pending.TryGetValue(threadId,out previous)&&IsPlanCorrection(text))text=previous.Summary+"\n"+text;
                _pending.Remove(threadId);
                string old;
                if(_questions.TryGetValue(threadId,out old)){if(!IsCancel(text))text=old+"\n"+text;_questions.Remove(threadId);}
            }
            var pythonPlan=BuildPythonPlan(threadId,text);
            if(pythonPlan!=null)return pythonPlan;
            if (!IsReadOnlyQuestion(text) && ContainsAny(text, "导入", "import") &&
                ContainsAny(text, "LPF 原生输入表", "LPF原生输入表", "原生 LPF 输入表", "native LPF input"))
                return BuildNativeLpfStagePlan(threadId, text);
            var greeting=IsGreeting(text);
            var readOnlyRequest=IsReadOnlyQuestion(text)&&!ContainsAny(text,"请设置","帮我设置","请把","帮我把","请写入","帮我写入","please set","please change");
            var tableRow=ModelTableArgs(text);
            var cell=BoundaryArgs(text); var surface=SurfaceArgs(text); var domain=DomainArgs(text); var options=IsOptions(text); var updates=ExtractParameterUpdates(text);
            var formulationSwitch=updates.ContainsKey("INTBLKM");
            if(readOnlyRequest){tableRow.Clear();domain.Clear();updates.Clear();}
            var readCell=readOnlyRequest&&cell.Count>1&&!IsOptions(text)&&(cell.ContainsKey("row")||cell.ContainsKey("col")||cell.ContainsKey("layer"));
            var surfaceRegion=ContainsAny(text,"整行","全行","entire row")?"row":(ContainsAny(text,"整列","全列","entire column")?"col":(ContainsAny(text,"整层","全层","entire layer")?"layer":(ContainsAny(text,"全部网格","所有网格","所有单元","全模型","分布","区域统计","all cells","distribution","spatial summary")?"all":null)));
            if(surfaceRegion=="all"&&surface.ContainsKey("layer")&&ContainsAny(text,"分布","区域统计","distribution","spatial summary"))surfaceRegion="layer";
            var readSurface=readOnlyRequest&&surface.Count>0&&(surface.ContainsKey("row")||surface.ContainsKey("col")||surface.ContainsKey("layer")||surfaceRegion!=null)&&
                !ContainsAny(text,"湖泊","水库","季节河","季节性河流","seasonal river","lake","reservoir","stream");
            var surfaceSummaryField=readOnlyRequest&&surface.Count==1&&surfaceRegion==null&&
                ContainsAny(text,"是否","已经设置","配置","状态","configured","status")&&
                !ContainsAny(text,"湖泊","水库","季节河","季节性河流","seasonal river","lake","reservoir","stream")
                    ? Convert.ToString(surface["surface"]).ToUpperInvariant() : null;
            if(readOnlyRequest&&!readCell)cell.Clear();
            if(readOnlyRequest&&!readSurface)surface.Clear();
            if(!HasFeatureWriteIntent(text)&&!IsHfbRemoval(text)&&!readCell&&!readSurface){cell.Clear();surface.Clear();domain.Clear();}
            if(tableRow.Count>0){cell.Clear();surface.Clear();domain.Clear();updates.Clear();}
            if(surface.Count>0&&surfaceRegion!=null)surface["scope"]=surfaceRegion;
            var asksForExplanation=readOnlyRequest;
            var create=IsCreate(text)&&!asksForExplanation; var createArgs=create?ProjectArgs(text):new Dictionary<string,object>();
            var projectOpenIntent=!asksForExplanation&&(ContainsAny(text,"打开工程","打开项目","加载工程","open project","open LinkGIS project")||
                Regex.IsMatch(text,@"(?:打开|加载).{0,12}(?:工程|项目)|(?:open|load).{0,12}project",RegexOptions.IgnoreCase));
            var projectDeleteIntent=!asksForExplanation&&!ContainsAny(text,"工程中的","项目中的","工程里的","项目里的")&&
                (ContainsAny(text,"删除工程","删除项目","移除工程","delete project","remove project","delete LinkGIS project")||
                 Regex.IsMatch(text,@"(?:删除|移除).{0,12}(?:工程|项目)|(?:delete|remove).{0,12}project",RegexOptions.IgnoreCase));
            var projectLifecycleArgs=projectOpenIntent||projectDeleteIntent?ProjectLifecycleArgs(text):new Dictionary<string,object>();
            var createGrid=!asksForExplanation&&ContainsAny(text,"创建网格","生成网格","建立网格","create grid","generate grid");
            var gridArgs=createGrid?GridArgs(text,updates):new Dictionary<string,object>();
            if(createGrid)updates.Clear();
            var gridProperty=!createGrid&&tableRow.Count==0&&(HasFeatureWriteIntent(text)||readOnlyRequest)?GridPropertyArgs(text):new Dictionary<string,object>();
            if(surfaceSummaryField!=null&&gridProperty.Count==0)gridProperty["field"]=surfaceSummaryField;
            var iboundSummaryQuery=readOnlyRequest&&!gridProperty.ContainsKey("layer")&&!gridProperty.ContainsKey("row")&&!gridProperty.ContainsKey("col")&&
                ContainsAny(text,"IBOUND","活动单元","有效网格","active cell")&&
                ContainsAny(text,"有","存在","是否","哪些","多少","等于","为","-1","负一","值","分布","any","where","value");
            if(iboundSummaryQuery)
            {
                gridProperty["field"]="IBOUND";
                gridProperty["scope"]="all";
            }
            var modelCellSummary=!HasFeatureWriteIntent(text)&&ContainsAny(text,"单元详情","网格详情","全部属性","所有属性","单元参数","网格单元信息","cell summary","cell details","all cell properties","cell properties");
            var modelCellSummaryArgs=new Dictionary<string,object>();
            if(modelCellSummary)
            {
                int cellIndex;
                if(TryIndex(text,"层","layer",out cellIndex))modelCellSummaryArgs["layer"]=cellIndex;
                if(TryIndex(text,"行","row",out cellIndex))modelCellSummaryArgs["row"]=cellIndex;
                if(TryIndex(text,"列","col(?:umn)?",out cellIndex))modelCellSummaryArgs["col"]=cellIndex;
            }
            var modelCellCoordinate=!HasFeatureWriteIntent(text)&&ContainsAny(text,"地图坐标","按坐标","坐标点","坐标","coordinate","map point","pointselect")&&
                (ContainsAny(text,"定位","识别","单元","网格","identify","cell","pointselect")||Regex.IsMatch(text,@"(?<![A-Za-z])x\s*[:=：]",RegexOptions.IgnoreCase));
            var modelCellCoordinateArgs=new Dictionary<string,object>();
            if(modelCellCoordinate)
            {
                const string number=@"([-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][-+]?\d+)?)";
                var x=LastMatch(text,@"(?<![A-Za-z])x\s*[:=：]\s*"+number,RegexOptions.IgnoreCase);
                var y=LastMatch(text,@"(?<![A-Za-z])y\s*[:=：]\s*"+number,RegexOptions.IgnoreCase);
                if(x.Success&&y.Success){modelCellCoordinateArgs["x"]=double.Parse(x.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture);modelCellCoordinateArgs["y"]=double.Parse(y.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture);}
                else
                {
                    var pair=LastMatch(text,@"(?:地图)?坐标\s*[（(]\s*"+number+@"\s*[,，]\s*"+number+@"\s*[）)]",RegexOptions.IgnoreCase);
                    if(pair.Success){modelCellCoordinateArgs["x"]=double.Parse(pair.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture);modelCellCoordinateArgs["y"]=double.Parse(pair.Groups[2].Value,System.Globalization.CultureInfo.InvariantCulture);}
                }
                int coordinateLayer;if(TryIndex(text,"层","layer",out coordinateLayer))modelCellCoordinateArgs["layer"]=coordinateLayer;
                if(ContainsAny(text,"模型坐标系","模型投影","当前工程坐标系","model crs","model coordinate system","coordinate_system=model"))modelCellCoordinateArgs["coordinate_system"]="model";
                var wkid=LastMatch(text,@"(?:WKID|EPSG)\s*[:=：]?\s*(\d+)",RegexOptions.IgnoreCase);
                if(wkid.Success)modelCellCoordinateArgs["wkid"]=int.Parse(wkid.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture);
            }
            if(modelCellCoordinate)updates.Clear(); // "layer=1" is a lookup coordinate, not a NUMLYR change.
            var readGridProperty=readOnlyRequest&&gridProperty.Count>0&&(iboundSummaryQuery||gridProperty.Count>1||ContainsAny(text,"分布","区域统计","distribution","spatial summary","所有网格","全部网格","all cells"));
            var propertySummaryQuery=readOnlyRequest&&gridProperty.ContainsKey("field")&&
                !gridProperty.ContainsKey("layer")&&!gridProperty.ContainsKey("row")&&!gridProperty.ContainsKey("col")&&
                ContainsAny(text,"是否","有没有","有无","当前","设置","配置","数值","值","状态","configured","is","has","value","status");
            if(propertySummaryQuery)
            {
                gridProperty["scope"]="all";
                readGridProperty=true;
            }
            if(readOnlyRequest&&!readGridProperty)gridProperty.Clear();
            string gridRegion=null;
            if(gridProperty.Count>0)
            {
                gridRegion=(iboundSummaryQuery||propertySummaryQuery)?"all":(ContainsAny(text,"整行","全行","entire row")?"row":(ContainsAny(text,"整列","全列","entire column")?"col":(ContainsAny(text,"整层","全层","entire layer","uniformly for layer","uniformly on layer","layer-wide")?"layer":(ContainsAny(text,"全部网格","所有网格","所有单元","all cells")?"all":null))));
                if(readGridProperty&&gridRegion==null&&ContainsAny(text,"分布","区域统计","distribution","spatial summary"))gridRegion=gridProperty.ContainsKey("layer")?"layer":"all";
                if(gridRegion!=null)gridProperty["scope"]=gridRegion;
            }
            // "设置方式有哪些" names a setting but asks for its available modes;
            // it must not be mistaken for a request to read or change one value.
            var boundaryConfig=readOnlyRequest&&options?new Dictionary<string,object>():BoundaryConfigurationArgs(text);
            var readBoundaryConfig=readOnlyRequest&&boundaryConfig.Count>0;
            var lakeModel=LakeModelArgs(text,readOnlyRequest);
            var lakeIntent=lakeModel.Count>0;
            var readLakeModel=lakeIntent&&readOnlyRequest;
            var reservoirModel=ReservoirModelArgs(text,readOnlyRequest);
            var reservoirIntent=reservoirModel.Count>0;
            var readReservoirModel=reservoirIntent&&readOnlyRequest;
            var streamModel=StreamModelArgs(text,readOnlyRequest);
            var streamIntent=streamModel.Count>0;
            var readStreamModel=streamIntent&&readOnlyRequest;
            var ibsModel=IbsModelArgs(text,readOnlyRequest);
            var ibsIntent=ibsModel.Count>0;
            var readIbsModel=ibsIntent&&readOnlyRequest;
            var subModel=SubModelArgs(text,readOnlyRequest);
            var subIntent=subModel.Count>0;
            var readSubModel=subIntent&&(readOnlyRequest||subModel.ContainsKey("preview_delete"));
            var complexPackageImport=!readOnlyRequest&&ContainsAny(text,"导入","上传","import","upload")&&
                (ContainsAny(text,"湖泊","水库","季节河","LAK","RES","STR","lake","reservoir","stream")||
                 Regex.IsMatch(text,@"(?<![A-Za-z0-9_])family\s*[=:：]\s*(?:LAK|RES|STR)\b",RegexOptions.IgnoreCase))&&
                (ContainsAny(text,"控制表","控制参数文件","期间表","期间文件","control table","period table")||
                 Regex.IsMatch(text,@"(?<![A-Za-z0-9_])section\s*[=:：]\s*(?:control|period)\b",RegexOptions.IgnoreCase));
            var complexPackageImportArgs=complexPackageImport?ComplexPackageImportArgs(text):new Dictionary<string,object>();
            var boundaryShapefileImport=!readOnlyRequest&&ContainsAny(text,".shp","shapefile")&&
                ContainsAny(text,"导入","叠置","相交","import","overlay","intersect")&&
                !(ContainsAny(text,"导入网格","导入到网格","导入至网格","import into grid","import to grid")&&
                  Regex.IsMatch(text,@"(?<![A-Za-z0-9_])field\s*[=:：]\s*(?:KX|KY|KZ|SC1|SC2|SHEAD|WETDRY|IBOUND|TRANSM|VCONT|VKCB|TKCB|TOP|BOTTOM)\b",RegexOptions.IgnoreCase))&&
                !ContainsAny(text,"夹层","interbed","无延迟沉降","有延迟沉降","subsidence")&&!HasTerm(text,"IBS")&&!HasTerm(text,"SUB")&&
                !(ContainsAny(text,"季节河","季节性河流","河流包","seasonal stream","stream network","stream package")&&!HasTerm(text,"RIV"))&&
                ContainsAny(text,"边界","源汇项","面上补给","定水头","通用水头","蒸发","排水","井","河流","RCH","SHB","GHB","EVT","DRN","WEL","RIV","recharge","well","drain","river","evaporation","boundary");
            var boundaryShapefileImportArgs=boundaryShapefileImport?BoundaryShapefileImportArgs(text):new Dictionary<string,object>();
            var storageShapefileImport=!readOnlyRequest&&ContainsAny(text,".shp","shapefile")&&
                ContainsAny(text,"导入","叠置","相交","import","overlay","intersect")&&
                ContainsAny(text,"夹层","IBS","interbed","无延迟沉降","有延迟沉降","SUB","subsidence");
            var storageShapefileImportArgs=storageShapefileImport?StorageShapefileImportArgs(text):new Dictionary<string,object>();
            var streamShapefileImport=!readOnlyRequest&&ContainsAny(text,".shp","shapefile")&&
                ContainsAny(text,"导入","叠置","相交","import","overlay","intersect")&&
                (ContainsAny(text,"季节河","季节性河流","河道线","河流包","seasonal stream","stream network","stream shapefile","stream package")||HasTerm(text,"STR"));
            var streamShapefileImportArgs=streamShapefileImport?StreamShapefileImportArgs(text):new Dictionary<string,object>();
            var stressPeriod=StressPeriodArgs(text);
            var mappedStressPeriodRow=false;
            // Explicit table syntax may use the dedicated stress-period writer.
            if(tableRow.Count>0&&string.Equals(Convert.ToString(tableRow["table"]),"StressPeriod",StringComparison.OrdinalIgnoreCase)&&
                string.Equals(Convert.ToString(tableRow["mode"]),"update",StringComparison.OrdinalIgnoreCase))
            {
                var rowValues=(Dictionary<string,object>)tableRow["values"];
                if(rowValues.Count>1&&rowValues.ContainsKey("IPER")&&
                    rowValues.Keys.All(key=>new[]{"IPER","PERLEN","NSTEP","MULTR"}.Contains(key,StringComparer.OrdinalIgnoreCase)))
                {
                    stressPeriod=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
                    stressPeriod["period"]=rowValues["IPER"];
                    foreach(var key in new[]{"PERLEN","NSTEP","MULTR"})if(rowValues.ContainsKey(key))stressPeriod[key.ToLowerInvariant()]=rowValues[key];
                    tableRow.Clear();
                    mappedStressPeriodRow=true;
                }
            }
            var readStressPeriod=readOnlyRequest&&stressPeriod.Count>0;
            string stressPageTool;var stressPageArgs=StressPeriodPageArgs(text,out stressPageTool);
            if(stressPageTool!=null)stressPeriod.Clear();
            var idwIntent=!readOnlyRequest&&(ContainsAny(text,"IDW","反距离权重","反距离平方","反距离插值","inverse distance")||
                ContainsAny(text,"顶板插值","底板插值","初始水头插值","interpolate top","interpolate bottom","interpolate initial head"));
            var idwArgs=idwIntent?GridIdwArgs(text):new Dictionary<string,object>();
            if(idwIntent){surface.Clear();gridProperty.Clear();updates.Clear();}
            var boundaryMatrixImport=!idwIntent&&!readOnlyRequest&&ContainsAny(text,"导入","上传","import","upload")&&
                ContainsAny(text,"矩阵文件","矩阵表","局部矩阵","matrix file","matrix table","matrix view")&&
                ContainsAny(text,"补给","井","排水","河流","通用水头","定水头","蒸发","RCH","WEL","DRN","RIV","GHB","SHB","EVT","recharge","well","drain","river","evaporation");
            var boundaryMatrixImportArgs=boundaryMatrixImport?BoundaryMatrixImportArgs(text):new Dictionary<string,object>();
            var complexMatrixImport=!boundaryMatrixImport&&!idwIntent&&!readOnlyRequest&&ContainsAny(text,"导入","上传","import","upload")&&
                ContainsAny(text,"矩阵文件","矩阵表","局部矩阵","matrix file","matrix table","matrix view")&&
                ContainsAny(text,"水平流屏障","屏障","barrier","HFB","夹层","IBS","湖泊","LAK","水库","RES","季节河","STR","沉降","SUB","interbed","subsidence","reservoir","lake","stream");
            var complexMatrixImportArgs=complexMatrixImport?ComplexMatrixImportArgs(text):new Dictionary<string,object>();
            var matrixImport=!complexMatrixImport&&!boundaryMatrixImport&&!idwIntent&&!readOnlyRequest&&ContainsAny(text,"导入","上传","import","upload")&&
                ContainsAny(text,"矩阵文件","矩阵表","局部矩阵","矩阵","matrix file","matrix table","matrix view","matrix");
            var matrixImportArgs=matrixImport?GridMatrixArgs(text):new Dictionary<string,object>();
            if(matrixImport){surface.Clear();gridProperty.Clear();updates.Clear();}
            var modelMatrixExport=!matrixImport&&!complexMatrixImport&&!boundaryMatrixImport&&!readOnlyRequest&&ContainsAny(text,"导出","保存","输出","export","save")&&
                ContainsAny(text,"矩阵文件","矩阵表","参数矩阵","矩阵视图","matrix file","matrix table","matrix view")&&
                ContainsAny(text,"边界","源汇","补给","井","排水","河流","通用水头","定水头","蒸发","屏障","夹层","湖泊","水库","季节河","沉降","RCH","WEL","DRN","RIV","GHB","SHB","EVT","HFB","IBS","LAK","RES","STR","SUB","boundary","recharge","well","drain","river","evaporation","lake","reservoir","stream","subsidence");
            var modelMatrixExportArgs=modelMatrixExport?ComplexMatrixImportArgs(text):new Dictionary<string,object>();
            var matrixExport=!modelMatrixExport&&!matrixImport&&!boundaryMatrixImport&&!readOnlyRequest&&ContainsAny(text,"导出","保存","输出","export","save")&&
                ContainsAny(text,"矩阵文件","矩阵表","参数矩阵","矩阵视图","matrix file","matrix table","matrix view");
            var matrixExportArgs=matrixExport?GridMatrixArgs(text):new Dictionary<string,object>();
            if(matrixExport){surface.Clear();gridProperty.Clear();updates.Clear();}
            var layerProperty=LayerPropertyArgs(text);
            var readLayerProperty=readOnlyRequest&&layerProperty.Count>0;
            var gridSpacing=readOnlyRequest?GridSpacingArgs(text):new Dictionary<string,object>();
            var comparisonTool=ContainsAny(text,"对比观测和模拟","对比观测与模拟","观测模拟对比","compare observed","compare measured")?"COMPARE_OBSERVED_SIMULATED":
                (ContainsAny(text,"计算水头变化","head change")&&ContainsAny(text,"before_path","after_path","变化前","变化后")?"CALCULATE_HEAD_CHANGE":null);
            var comparisonArgs=comparisonTool==null?new Dictionary<string,object>():ComparisonArgs(text,comparisonTool);
            var pseudoPairImport=!readOnlyRequest&&ContainsAny(text,"导入","叠置","相交","设置","import","overlay","intersect")&&
                (ContainsAny(text,"拟三维","伪三维","pseudo three","pseudothree")||ContainsAny(text,"VKCB")&&ContainsAny(text,"TKCB"))&&
                ContainsAny(text,"shp","shapefile","面矢量","polygon");
            var pseudoPairArgs=pseudoPairImport?PseudoThreeDimImportArgs(text):new Dictionary<string,object>();
            if(pseudoPairImport)updates.Clear();
            var spatialImport=!pseudoPairImport&&!boundaryShapefileImport&&!storageShapefileImport&&!streamShapefileImport&&!idwIntent&&!matrixImport&&!boundaryMatrixImport&&comparisonTool==null&&!readOnlyRequest&&!ContainsAny(text,"统计分区","zone budget","regional budget")&&
                (ContainsAny(text,"导入网格","导入到网格","导入至网格","导入模型网格","import into grid","import to grid","import spatial grid")||
                 (ContainsAny(text,"叠置","叠加","相交","overlay","intersect")&&ContainsAny(text,".shp","shapefile","面矢量","线矢量")));
            var spatialImportArgs=spatialImport?SpatialImportArgs(text):new Dictionary<string,object>();
            if(spatialImport)updates.Clear();
            var boundaryImport=!pseudoPairImport&&!complexPackageImport&&!boundaryShapefileImport&&!storageShapefileImport&&!streamShapefileImport&&!idwIntent&&!matrixImport&&!boundaryMatrixImport&&stressPageTool==null&&!spatialImport&&!readOnlyRequest&&!ContainsAny(text,"统计分区","zone budget","regional budget")&&ContainsAny(text,"导入","import")&&
                (ContainsAny(text,"应力期","期间","边界","boundary","源汇项","到模型","到工程","into model","into project")||
                Regex.IsMatch(text,@"(?:导入|import)\s*(?:井|补给|排水|河流|蒸发|定水头|通用水头|well|recharge|drain|river|evaporation|RCH|WEL|DRN|RIV|GHB|SHB|EVT)",RegexOptions.IgnoreCase));
            var boundaryImportArgs=boundaryImport?BoundaryImportArgs(text):new Dictionary<string,object>();
            if(boundaryImport)updates.Clear();
            var matrixViewCopy=!readOnlyRequest&&ContainsAny(text,"复制","拷贝","copy")&&
                (Regex.IsMatch(text,@"(?<![A-Za-z0-9_])family\s*[=:：]",RegexOptions.IgnoreCase)||
                 ContainsAny(text,"边界矩阵","源汇矩阵","补给矩阵","井矩阵","湖泊矩阵","水库矩阵","河流矩阵","沉降矩阵","河道用水区","季节河用水区","河道排水区","季节河排水区","boundary matrix","package matrix")||
                 (ContainsAny(text,"湖泊","lake","LAK","水库","reservoir","RES","季节河","stream","STR")&&ContainsAny(text,"矩阵","matrix"))||
                 ContainsAny(text,"屏障","barrier","HFB")&&ContainsAny(text,"矩阵","matrix")||
                 Regex.IsMatch(text,@"(?<![A-Za-z0-9_])(?:RECHR|WELLR|SATTHR|RIVBTM|ETEXP|ETRATE|ETMXD|HCDW|DELEV|SFE|SFV|LNK|SEGMID|WUREGID|RATIO)\b",RegexOptions.IgnoreCase));
            var matrixViewCopyArgs=matrixViewCopy?ModelMatrixCopyArgs(text):new Dictionary<string,object>();
            if(matrixViewCopy)updates.Clear();
            var matrixUniform=!readOnlyRequest&&(ContainsAny(text,"矩阵同值","矩阵统一赋值","矩阵区域同值","矩阵整层同值","SameValue","all same value","uniform matrix","set uniformly")||
                ContainsAny(text,"屏障","barrier","HFB")&&ContainsAny(text,"矩阵","matrix")&&ContainsAny(text,"统一设为","全部设为","都设为","同值","set all","uniformly set")||
                ContainsAny(text,"河道用水区","季节河用水区","河道排水区","季节河排水区")&&ContainsAny(text,"统一设为","统一设置为","统一赋值"));
            var matrixUniformArgs=matrixUniform?ModelMatrixUniformArgs(text):new Dictionary<string,object>();
            if(matrixUniform)updates.Clear();
            var periodCopy=!matrixViewCopy&&!readOnlyRequest&&ContainsAny(text,"复制","拷贝","copy")&&ContainsAny(text,"期","period")&&
                ContainsAny(text,"井","well","补给","recharge","排水","drain","河流","river","通用水头","general head","定水头","specified head","蒸发","evaporation","evt","rch","wel","drn","riv","ghb","shb");
            var periodCopyArgs=periodCopy?BoundaryPeriodCopyArgs(text):new Dictionary<string,object>();
            if(periodCopy)updates.Clear();
            var sliceCopy=!matrixViewCopy&&!readOnlyRequest&&ContainsAny(text,"复制","拷贝","copy")&&
                (ContainsAny(text,"行","row","列","column","col")||Regex.IsMatch(text,@"scope\s*[=:：]\s*(?:row|col|column)\b",RegexOptions.IgnoreCase))&&
                (GridPropertyArgs(text).ContainsKey("field")||ContainsAny(text,"TOP","BOTTOM","顶板","底板"));
            var sliceCopyArgs=sliceCopy?GridSliceCopyArgs(text):new Dictionary<string,object>();
            if(sliceCopy)updates.Clear();
            var layerCopy=!sliceCopy&&!readOnlyRequest&&ContainsAny(text,"复制","拷贝","copy")&&ContainsAny(text,"层","layer")&&
                (GridPropertyArgs(text).ContainsKey("field")||ContainsAny(text,"BOTTOM","底板"));
            var layerCopyArgs=layerCopy?GridLayerCopyArgs(text):new Dictionary<string,object>();
            if(layerCopy)updates.Clear();
            var renderIntent=ContainsAny(text,"渲染颜色","显示颜色","边界颜色","色值","渲染样式","渲染设为","渲染成","启用渲染","关闭渲染","render color","render style","boundary color","boundary colour","enable render","disable render","所有边界颜色","全部边界颜色");
            var renderArgs=renderIntent?BoundaryRenderArgs(text):new Dictionary<string,object>();
            var renderRead=renderIntent&&readOnlyRequest;
            if(renderIntent&&!renderRead)updates.Clear();
            var boundaryRegionArgs=BoundaryRegionArgs(text);
            var boundaryRegion=boundaryRegionArgs.Count>0;
            var boundaryRegionRead=boundaryRegion&&readOnlyRequest;
            if(boundaryRegion&&!boundaryRegionRead)updates.Clear();
            var external=!pseudoPairImport&&!complexPackageImport&&!complexMatrixImport&&!boundaryShapefileImport&&!storageShapefileImport&&!streamShapefileImport&&!idwIntent&&!matrixImport&&!boundaryMatrixImport&&!matrixExport&&!modelMatrixExport&&stressPageTool==null&&comparisonTool==null&&!lakeIntent&&!reservoirIntent&&!streamIntent&&!ibsIntent&&!subIntent&&!spatialImport&&!boundaryImport&&(ContainsAny(text,"外部数据","外部栅格","外部影像","分析栅格","external data","external raster","http://","https://")||
                Regex.IsMatch(text,@"\.(?:csv|tsv|txt|json|xlsx?|shp|tiff?|img)\b",RegexOptions.IgnoreCase)||
                HasTerm(text,"csv")||HasTerm(text,"excel")||HasTerm(text,"shapefile")||HasTerm(text,"raster")||HasTerm(text,"filegdb")||HasTerm(text,"geodatabase"));
            var externalPath=external?ExternalDataAnalysisTool.ExtractPath(text):string.Empty;
            var modelStateQuery=ContainsAny(text,"模型搭建","模型状态","工程状态","参数设置情况","当前模型","当前工程","model status","project status","model configuration","model setup");
            var science=ContainsAny(text,"科学分析","科学统计","后处理分析","结果分析","分析模拟结果","分析模型输出","分析输出结果","scientific analysis","post-processing","output analysis","analyze result","quantile","percentile");
            var diagnose=ContainsAny(text,"错误诊断","检查错误","检查模型错误","诊断模型","模型错误","运行失败","模型运行失败","运行模型失败","模拟失败","diagnose","diagnostic","model errors","error check","run fail","simulation fail");
            var report=ContainsAny(text,"生成报告","分析报告","报告","generate report","scientific report")&&(!IsReadOnlyQuestion(text)||ContainsAny(text,"请生成","帮我生成","生成一份","generate a report","create a report"));
            string outputTool;var outputArgs=GridOutputArgs(text,out outputTool);
            var nativeTxtExport=outputTool!=null&&ContainsAny(text,"导出","保存","export","save")&&
                (ContainsAny(text,"TXT","文本格式","原生文本","text format","native text")||Regex.IsMatch(text,@"output_path\s*[=:：]\s*[^\s,，;；]+\.txt\b",RegexOptions.IgnoreCase));
            var nativeTxtArgs=nativeTxtExport?NativeGridTxtArgs(text,outputArgs):new Dictionary<string,object>();
            var gridResultCue=ContainsAny(text,"结果","输出","提取","导出","save all","grid output","model output","extract","export");
            var outputExport=!readOnlyRequest&&ContainsAny(text,"导出","export")&&
                (outputTool!=null||ContainsAny(text,"网格结果","模拟网格","grid output","model grid"));
            if(outputExport||nativeTxtExport)external=false;
            if(outputExport)
            {
                var target=LastMatch(text,@"(?<![A-Za-z0-9_])output_path\s*[=:：]\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase);
                if(target.Success)outputArgs["output_path"]=target.Groups[1].Success?target.Groups[1].Value:(target.Groups[2].Success?target.Groups[2].Value:target.Groups[3].Value);
            }
            var contourIntent=!readOnlyRequest&&ContainsAny(text,"等值线","contour")&&ContainsAny(text,"生成","绘制","画","导出","build","create","plot","export");
            var contourArgs=contourIntent?ChartArgs(text,true):new Dictionary<string,object>();
            var waterChartIntent=!readOnlyRequest&&ContainsAny(text,"水位剖面图","水位图","水位曲线","water level chart","water-level chart","head profile")&&ContainsAny(text,"生成","绘制","画","导出","build","create","plot","export");
            var waterChartArgs=waterChartIntent?ChartArgs(text,false):new Dictionary<string,object>();
            var headSeriesIntent=!readOnlyRequest&&ContainsAny(text,"水头时序图","水头过程线","水头变化曲线","水头随时间","hydraulic head chart","head time series","head timeseries","head hydrograph","hydraulic head time series")&&ContainsAny(text,"生成","绘制","画","导出","build","create","plot","export");
            var headSeriesArgs=headSeriesIntent?HeadSeriesArgs(text):new Dictionary<string,object>();
            var headSeriesNativeTxtIntent=!readOnlyRequest&&ContainsAny(text,"水头历时","水位历时","水头时序","水头过程线","hydraulic head time series","head time series","head timeseries")&&
                ContainsAny(text,"TXT","文本","text")&&ContainsAny(text,"导出","保存","export","save");
            var headSeriesNativeTxtArgs=headSeriesNativeTxtIntent?HeadSeriesArgs(text):new Dictionary<string,object>();
            if(headSeriesNativeTxtIntent){headSeriesIntent=false;nativeTxtExport=false;outputExport=false;updates.Clear();}
            var otherOutputName=Regex.Match(text,@"(?<![A-Za-z0-9_])(GDWBD|LYRBD|LAKBD|LAKSEG|SEGMBD|RECHBD|SIMORD|IBS|RESSEG|SUB|NDB|DB|REGFR|REGBD|GSOT)(?:\.out)?(?![A-Za-z0-9_])",RegexOptions.IgnoreCase);
            var otherOutputAlias=OtherOutputFileAlias(text);
            var otherOutputIntent=(otherOutputName.Success&&(otherOutputName.Value.EndsWith(".out",StringComparison.OrdinalIgnoreCase)||otherOutputName.Groups[1].Value.Length>=5||ContainsAny(text,"输出","output","提取","extract")))||otherOutputAlias!=null||ContainsAny(text,"其他数据提取","其他模拟输出","其他输出","其它输出","other data extract","other model output");
            var otherOutputArgs=otherOutputIntent?OtherOutputArgs(text,otherOutputName,otherOutputAlias):new Dictionary<string,object>();
            var otherOutputList=otherOutputIntent&&!otherOutputArgs.ContainsKey("file")&&ContainsAny(text,"有哪些","哪些","可用","列出","清单","list","available");
            var otherOutputExport=otherOutputIntent&&!readOnlyRequest&&ContainsAny(text,"导出","export")&&!otherOutputList;
            var otherOutputRaw=otherOutputIntent&&!otherOutputList&&!otherOutputExport&&ContainsAny(text,"原文","原始文本","原文件","原始输出","raw text","raw output","original text","open original");
            if(otherOutputIntent){external=false;outputExport=false;}
            var gridExtractList=!otherOutputIntent&&ContainsAny(text,"网格数据提取有哪些","网格结果有哪些物理量","可提取哪些网格结果","可提取哪些物理量","list grid extract items","available grid output items","grid extraction options");
            var zoneBudgetIntent=!otherOutputIntent&&(ContainsAny(text,"统计分区方案","统计分区设置","统计分区网格","分区水量平衡","水量平衡分区","分区统计方案","zone budget","regional budget configuration","regional statistics scheme")||
                ContainsAny(text,"统计分区")&&ContainsAny(text,"叠置","相交","设置","归属","编辑","导入","上传","查看","读取","有哪些","overlay","intersect","import"));
            var zoneBudgetArgs=zoneBudgetIntent?ZoneBudgetArgs(text):new Dictionary<string,object>();
            var zoneBudgetExport=zoneBudgetIntent&&ContainsAny(text,"导出","export");
            var zoneBudgetViewCopy=zoneBudgetIntent&&!zoneBudgetExport&&ContainsAny(text,"复制","拷贝","copy")&&
                (ContainsAny(text,"层","行","列","layer","row","column","col")||zoneBudgetArgs.ContainsKey("axis"));
            var zoneBudgetMatrixExport=zoneBudgetExport&&
                (ContainsAny(text,"txt","三列","矩阵视图","matrix view","matrix txt")||zoneBudgetArgs.ContainsKey("view"));
            var zoneBudgetShape=zoneBudgetIntent&&!readOnlyRequest&&!zoneBudgetExport&&
                (ContainsAny(text,"叠置","相交","空间相交","面矢量赋值","polygon overlay","polygon intersect","intersect shapefile","overlay shapefile")||
                 zoneBudgetArgs.ContainsKey("source_path")&&Convert.ToString(zoneBudgetArgs["source_path"]).EndsWith(".shp",StringComparison.OrdinalIgnoreCase));
            var zoneBudgetImport=zoneBudgetIntent&&(zoneBudgetShape||ContainsAny(text,"导入","上传","import","upload"));
            var zoneBudgetRead=zoneBudgetIntent&&!zoneBudgetExport&&!zoneBudgetImport&&readOnlyRequest;
            if(zoneBudgetIntent){external=false;outputExport=false;matrixExport=false;modelMatrixExport=false;matrixViewCopy=false;nativeTxtExport=false;updates.Clear();}
            // Chart grid selectors are not requests to change NUMROW/NUMLYR.
            if(contourIntent||waterChartIntent||headSeriesIntent||otherOutputIntent)updates.Clear();
            var anyChartIntent=contourIntent||waterChartIntent||headSeriesIntent;
            // A period used only to select chart data is not an edit of that period.
            if(anyChartIntent&&stressPeriod.Count==1&&stressPeriod.ContainsKey("period"))stressPeriod.Clear();
            var separateGridExport=anyChartIntent&&ContainsAny(text,"同时导出网格","并导出网格","同时导出CELL","and export grid csv","also export grid csv");
            if(anyChartIntent&&!separateGridExport)outputExport=false;
            var parameterQuery=ParameterQueryArgs(text);
            var run=!projectOpenIntent&&!projectDeleteIntent&&!nativeTxtExport&&!idwIntent&&stressPageTool==null&&IsRunRequest(text)&&(!zoneBudgetShape||ContainsAny(text,"运行模型","开始模拟","执行模拟","run model","simulate model")); var query=!nativeTxtExport&&!idwIntent&&stressPageTool==null&&tableRow.Count==0&&(parameterQuery.ContainsKey("name")||ContainsAny(text,"输入文件","输出文件","input files","output files","图层","参数","parameter","statistics","统计","water balance","水量平衡","菜单","按钮","页面","ui coverage"));
            string op=null;
            if(comparisonTool==null)
            {
                if(create)op="CREATE_LINKGIS_PROJECT";
                else if(projectOpenIntent)op="OPEN_LINKGIS_PROJECT";
                else if(projectDeleteIntent)op="DELETE_LINKGIS_PROJECT";
                else if(createGrid)op="CREATE_GRID";
                else if(complexPackageImport)op="IMPORT_COMPLEX_PACKAGE_FILE";
                else if(complexMatrixImport)op="IMPORT_COMPLEX_MATRIX_FILE";
                else if(boundaryShapefileImport)op="IMPORT_BOUNDARY_SHAPEFILE";
                else if(storageShapefileImport)op="IMPORT_STORAGE_SHAPEFILE";
                else if(streamShapefileImport)op="IMPORT_STREAM_SHAPEFILE";
                else if(stressPageTool!=null)op=stressPageTool;
                else if(idwIntent)op="INTERPOLATE_GRID_IDW";
                else if(boundaryMatrixImport)op="IMPORT_BOUNDARY_MATRIX_FILE";
                else if(matrixImport)op="IMPORT_GRID_MATRIX_FILE";
                else if(modelMatrixExport)op="EXPORT_MODEL_MATRIX_TXT";
                else if(matrixExport)op="EXPORT_GRID_MATRIX_FILE";
                else if(headSeriesNativeTxtIntent)op="EXPORT_HEAD_TIME_SERIES_TXT";
                else if(nativeTxtExport)op="EXPORT_MODEL_GRID_TXT";
                else if(pseudoPairImport)op="IMPORT_PSEUDOTHREEDIM_SHAPEFILE";
                else if(spatialImport)op="IMPORT_SPATIAL_GRID_VALUES";
                else if(boundaryImport)op="IMPORT_BOUNDARY_STRESS_PERIODS";
                else if(matrixViewCopy)op="COPY_MODEL_MATRIX_VIEW";
                else if(matrixUniform)op="SET_MODEL_MATRIX_VIEW_UNIFORM";
                else if(periodCopy)op="COPY_BOUNDARY_STRESS_PERIOD";
                else if(sliceCopy)op="COPY_GRID_PROPERTY_SLICE";
                else if(layerCopy)op="COPY_GRID_PROPERTY_LAYER";
                else if(renderIntent)op=renderRead?"READ_BOUNDARY_RENDER_STYLE":"SET_BOUNDARY_RENDER_STYLE";
                else if(boundaryRegion)op=boundaryRegionRead?"READ_BOUNDARY_GRID_REGION":"SET_BOUNDARY_GRID_REGION";
                else if(zoneBudgetIntent)op=zoneBudgetMatrixExport?"EXPORT_ZONE_BUDGET_MATRIX_TXT":zoneBudgetExport?"EXPORT_ZONE_BUDGET_CSV":zoneBudgetShape?"IMPORT_ZONE_BUDGET_SHAPEFILE":zoneBudgetImport?"IMPORT_ZONE_BUDGET_FILE":zoneBudgetViewCopy?"COPY_ZONE_BUDGET_VIEW":zoneBudgetRead?"READ_ZONE_BUDGET_CONFIG":"SET_ZONE_BUDGET_CONFIG";
                else if(tableRow.Count>0)op="WRITE_MODEL_TABLE_ROW";
                else if(outputTool!=null&&gridResultCue&&!anyChartIntent)op=outputExport?"EXPORT_MODEL_GRID_CSV":outputTool;
                else if(lakeIntent)op=readLakeModel?"READ_LAKE_MODEL":"OPERATE_LAKE_MODEL";
                else if(reservoirIntent)op=readReservoirModel?"READ_RESERVOIR_MODEL":"OPERATE_RESERVOIR_MODEL";
                else if(streamIntent)op=readStreamModel?"READ_STREAM_MODEL":"OPERATE_STREAM_MODEL";
                else if(ibsIntent)op=readIbsModel?"READ_IBS_MODEL":"OPERATE_IBS_MODEL";
                else if(subIntent)op=readSubModel?"READ_SUB_MODEL":"OPERATE_SUB_MODEL";
                else if(modelCellCoordinate)op="READ_MODEL_CELL_AT_COORDINATE";
                else if(boundaryConfig.Count>0)op=readBoundaryConfig?"READ_BOUNDARY_CONFIGURATION":"SET_BOUNDARY_CONFIGURATION";
                else if(cell.Count>0)op=readCell?"READ_BOUNDARY_GRID_CELL":"SET_BOUNDARY_GRID_CELL";
                else if(domain.Count>0)op="SET_DOMAIN_BOUNDARY_DATA";
                else if(surface.Count>0)op=surfaceRegion!=null?(readSurface?"READ_GRID_SURFACE_REGION":"SET_GRID_SURFACE_REGION"):(readSurface?"READ_GRID_SURFACE_CELL":"SET_GRID_SURFACE_CELL");
                else if(modelCellSummary)op="READ_MODEL_CELL_SUMMARY";
                else if(gridProperty.Count>0)op=readGridProperty?(gridRegion!=null?"READ_GRID_PROPERTY_REGION":"READ_GRID_PROPERTY_CELL"):(gridRegion!=null?"SET_GRID_PROPERTY_REGION":"SET_GRID_PROPERTY_CELL");
                else if(stressPeriod.Count>0)op=readStressPeriod?"READ_STRESS_PERIOD_RECORD":"SET_STRESS_PERIOD_RECORD";
                else if(layerProperty.Count>0)op=readLayerProperty?"READ_LAYER_PROPERTY_RECORD":"SET_LAYER_PROPERTY_RECORD";
                else if(gridSpacing.Count>0)op="READ_GRID_SPACING";
                else if(otherOutputIntent)op=otherOutputList?"LIST_OTHER_MODEL_OUTPUTS":otherOutputExport?"EXPORT_OTHER_MODEL_OUTPUT_CSV":otherOutputRaw?"READ_OTHER_MODEL_OUTPUT_RAW":"QUERY_OTHER_MODEL_OUTPUT";
                else if(gridExtractList)op="LIST_GRID_EXTRACT_ITEMS";
                else if(outputExport&&!anyChartIntent)op="EXPORT_MODEL_GRID_CSV";
                else if(contourIntent)op="BUILD_CONTOUR";
                else if(waterChartIntent)op="BUILD_WATER_LEVEL_CHART";
                else if(headSeriesIntent)op="BUILD_HEAD_TIME_SERIES_CHART";
                else if(outputTool!=null)op=outputTool;
                else if(options)op="DESCRIBE_BOUNDARY_OPTIONS";
                else if(!asksForExplanation&&updates.Count==0&&!run)op=Detect(text);
            }
            var steps=new List<LinkAgentStep>(); if(!greeting&&!external&&!create&&!projectOpenIntent&&!projectDeleteIntent&&comparisonTool==null&&(!query||modelStateQuery))steps.Add(Step(modelStateQuery?"READ_MODEL_CONTEXT":"READ_PROJECT_CONTEXT","READ_ONLY",null));
            if(query&&!run&&!create&&!external&&!lakeIntent&&!reservoirIntent&&!streamIntent&&!ibsIntent&&!subIntent&&!zoneBudgetIntent&&!gridExtractList&&!modelStateQuery&&!modelCellSummary&&!modelCellCoordinate&&outputTool==null&&!otherOutputIntent){if(ContainsAny(text,"菜单","按钮","页面","ui coverage"))steps.Add(Step("LIST_UI_COVERAGE","READ_ONLY",null));else if(text.IndexOf("输出文件",StringComparison.OrdinalIgnoreCase)>=0||text.IndexOf("output files",StringComparison.OrdinalIgnoreCase)>=0)steps.Add(Step("LIST_OUTPUT_FILES","READ_ONLY",null));else if(ContainsAny(text,"输入文件","input files"))steps.Add(Step("LIST_INPUT_FILES","READ_ONLY",null));else if(ContainsAny(text,"参数状态","parameter status"))steps.Add(Step("READ_PARAMETER_STATUS","READ_ONLY",null));else if(ContainsAny(text,"水量平衡","water balance"))steps.Add(Step("CALCULATE_WATER_BALANCE_SUMMARY","READ_ONLY",null));else steps.Add(Step("READ_MODEL_PARAMETER","READ_ONLY",parameterQuery));}
            if(external&&!string.IsNullOrEmpty(externalPath))steps.Add(Step("ANALYZE_EXTERNAL_DATA","READ_ONLY",new Dictionary<string,object>{{"path",externalPath},{"query",text},{"allow_network",text.IndexOf("allow_network=true",StringComparison.OrdinalIgnoreCase)>=0||text.IndexOf("授权网络",StringComparison.OrdinalIgnoreCase)>=0}}));
            if(comparisonTool!=null)steps.Add(Step(comparisonTool,"READ_ONLY",comparisonArgs));
            if(science&&!run&&outputTool==null)steps.Add(Step("ANALYZE_MODEL_SCIENCE","READ_ONLY",null));
            if(diagnose&&!run)steps.Add(Step("DIAGNOSE_MODEL_ERRORS","READ_ONLY",null));
            if(report&&!run)steps.Add(Step("GENERATE_MODEL_REPORT","WRITE",new Dictionary<string,object>{{"language",ContainsAny(text,"report","analysis")?"en-US":"zh-CN"}}));
            if(formulationSwitch)
                steps.Add(Step("PREVIEW_MODEL_FORMULATION_SWITCH","READ_ONLY",new Dictionary<string,object>{{"mode",updates["INTBLKM"]}}));
            else if(updates.Count>0)steps.Add(Step("SET_MODEL_PARAMETERS","WRITE",new Dictionary<string,object>{{"updates",updates}}));
            if(op!=null&&(!run||IsHeadlessWriteOperation(op)))
            {
                var readTools=new[]{"DESCRIBE_BOUNDARY_OPTIONS","READ_BOUNDARY_CONFIGURATION","READ_LAKE_MODEL","READ_RESERVOIR_MODEL","READ_STREAM_MODEL","READ_IBS_MODEL","READ_SUB_MODEL","READ_BOUNDARY_RENDER_STYLE","READ_BOUNDARY_GRID_CELL","READ_BOUNDARY_GRID_REGION","READ_GRID_SURFACE_CELL","READ_GRID_SURFACE_REGION","READ_GRID_PROPERTY_CELL","READ_MODEL_CELL_SUMMARY","READ_MODEL_CELL_AT_COORDINATE","READ_GRID_PROPERTY_REGION","EXPORT_GRID_MATRIX_FILE","EXPORT_MODEL_MATRIX_TXT","EXPORT_ZONE_BUDGET_MATRIX_TXT","READ_STRESS_PERIOD_RECORD","PREVIEW_STRESS_PERIOD_DELETE","READ_LAYER_PROPERTY_RECORD","READ_GRID_SPACING","LIST_MODEL_GRID_RECORDS","LIST_GRID_EXTRACT_ITEMS","EXTRACT_MODEL_GRID","SUMMARIZE_CELL_BUDGET","LIST_OTHER_MODEL_OUTPUTS","QUERY_OTHER_MODEL_OUTPUT","READ_ZONE_BUDGET_CONFIG"};
                Dictionary<string,object> args=new Dictionary<string,object>{{"query",text}};
                if(op=="IMPORT_SPATIAL_GRID_VALUES")args=spatialImportArgs;
                else if(op=="IMPORT_PSEUDOTHREEDIM_SHAPEFILE")args=pseudoPairArgs;
                else if(op=="IMPORT_COMPLEX_MATRIX_FILE")args=complexMatrixImportArgs;
                else if(op=="EXPORT_MODEL_MATRIX_TXT")args=modelMatrixExportArgs;
                else if(op=="IMPORT_BOUNDARY_SHAPEFILE")args=boundaryShapefileImportArgs;
                else if(op=="IMPORT_STORAGE_SHAPEFILE")args=storageShapefileImportArgs;
                else if(op=="IMPORT_STREAM_SHAPEFILE")args=streamShapefileImportArgs;
                else if(op=="IMPORT_COMPLEX_PACKAGE_FILE")args=complexPackageImportArgs;
                else if(op=="IMPORT_BOUNDARY_MATRIX_FILE")args=boundaryMatrixImportArgs;
                else if(op=="IMPORT_BOUNDARY_STRESS_PERIODS")args=boundaryImportArgs;
                else if(op=="COPY_MODEL_MATRIX_VIEW")args=matrixViewCopyArgs;
                else if(op=="SET_MODEL_MATRIX_VIEW_UNIFORM")args=matrixUniformArgs;
                else if(op=="COPY_BOUNDARY_STRESS_PERIOD")args=periodCopyArgs;
                else if(op=="COPY_GRID_PROPERTY_SLICE")args=sliceCopyArgs;
                else if(op=="COPY_GRID_PROPERTY_LAYER")args=layerCopyArgs;
                else if(op=="READ_BOUNDARY_RENDER_STYLE"||op=="SET_BOUNDARY_RENDER_STYLE")args=renderArgs;
                else if(op=="READ_BOUNDARY_GRID_REGION"||op=="SET_BOUNDARY_GRID_REGION")args=boundaryRegionArgs;
                else if(outputExport&&op=="EXPORT_MODEL_GRID_CSV")args=outputArgs;
                else if(contourIntent&&op=="BUILD_CONTOUR")args=contourArgs;
                else if(waterChartIntent&&op=="BUILD_WATER_LEVEL_CHART")args=waterChartArgs;
                else if(headSeriesIntent&&op=="BUILD_HEAD_TIME_SERIES_CHART")args=headSeriesArgs;
                else if(headSeriesNativeTxtIntent&&op=="EXPORT_HEAD_TIME_SERIES_TXT")args=headSeriesNativeTxtArgs;
                else if(otherOutputIntent&&(op=="LIST_OTHER_MODEL_OUTPUTS"||op=="QUERY_OTHER_MODEL_OUTPUT"||op=="EXPORT_OTHER_MODEL_OUTPUT_CSV"))args=otherOutputArgs;
                else if(zoneBudgetIntent&&(op=="READ_ZONE_BUDGET_CONFIG"||op=="SET_ZONE_BUDGET_CONFIG"||op=="EXPORT_ZONE_BUDGET_CSV"||op=="IMPORT_ZONE_BUDGET_FILE"||op=="IMPORT_ZONE_BUDGET_SHAPEFILE"||op=="COPY_ZONE_BUDGET_VIEW"||op=="EXPORT_ZONE_BUDGET_MATRIX_TXT"))args=zoneBudgetArgs;
                else if(op=="LIST_GRID_EXTRACT_ITEMS")args=new Dictionary<string,object>();
                else if(outputTool!=null&&op==outputTool)args=outputArgs;
                else if(op=="CREATE_LINKGIS_PROJECT")args=createArgs;
                else if(op=="OPEN_LINKGIS_PROJECT"||op=="DELETE_LINKGIS_PROJECT")args=projectLifecycleArgs;
                else if(op=="CREATE_GRID")args=gridArgs;
                else if(op=="WRITE_MODEL_TABLE_ROW")args=tableRow;
                else if(op=="READ_LAKE_MODEL"||op=="OPERATE_LAKE_MODEL")args=lakeModel;
                else if(op=="READ_RESERVOIR_MODEL"||op=="OPERATE_RESERVOIR_MODEL")args=reservoirModel;
                else if(op=="READ_STREAM_MODEL"||op=="OPERATE_STREAM_MODEL")args=streamModel;
                else if(op=="READ_IBS_MODEL"||op=="OPERATE_IBS_MODEL")args=ibsModel;
                else if(op=="READ_SUB_MODEL"||op=="OPERATE_SUB_MODEL")args=subModel;
                else if(op=="READ_BOUNDARY_CONFIGURATION"||op=="SET_BOUNDARY_CONFIGURATION")args=boundaryConfig;
                else if(op=="READ_BOUNDARY_GRID_CELL"||op=="SET_BOUNDARY_GRID_CELL")args=cell;
                else if(op=="SET_DOMAIN_BOUNDARY_DATA")args=domain;
                else if(op=="READ_GRID_SURFACE_CELL"||op=="SET_GRID_SURFACE_CELL"||op=="READ_GRID_SURFACE_REGION"||op=="SET_GRID_SURFACE_REGION")args=surface;
                else if(op=="READ_GRID_PROPERTY_CELL"||op=="SET_GRID_PROPERTY_CELL"||op=="READ_GRID_PROPERTY_REGION"||op=="SET_GRID_PROPERTY_REGION")args=gridProperty;
                else if(op=="READ_MODEL_CELL_SUMMARY")args=modelCellSummaryArgs;
                else if(op=="READ_MODEL_CELL_AT_COORDINATE")args=modelCellCoordinateArgs;
                else if(op=="READ_STRESS_PERIOD_RECORD"||op=="SET_STRESS_PERIOD_RECORD")args=stressPeriod;
                else if(stressPageTool!=null&&op==stressPageTool)args=stressPageArgs;
                else if(op=="INTERPOLATE_GRID_IDW")args=idwArgs;
                else if(op=="IMPORT_GRID_MATRIX_FILE")args=matrixImportArgs;
                else if(op=="EXPORT_GRID_MATRIX_FILE")args=matrixExportArgs;
                else if(op=="EXPORT_MODEL_GRID_TXT")args=nativeTxtArgs;
                else if(op=="READ_LAYER_PROPERTY_RECORD"||op=="SET_LAYER_PROPERTY_RECORD")args=layerProperty;
                else if(op=="READ_GRID_SPACING")args=gridSpacing;
                steps.Add(Step(op,readTools.Contains(op)||op=="READ_OTHER_MODEL_OUTPUT_RAW"?"READ_ONLY":"WRITE",args));
                if(mappedStressPeriodRow&&op=="SET_STRESS_PERIOD_RECORD")
                    steps.Add(Step("READ_STRESS_PERIOD_RECORD","READ_ONLY",new Dictionary<string,object>{{"period",stressPeriod["period"]}}));
            }
            if(outputExport&&anyChartIntent&&!run)steps.Add(Step("EXPORT_MODEL_GRID_CSV","WRITE",outputArgs));
            if(run&&otherOutputIntent)steps.Add(Step(otherOutputList?"LIST_OTHER_MODEL_OUTPUTS":otherOutputExport?"EXPORT_OTHER_MODEL_OUTPUT_CSV":otherOutputRaw?"READ_OTHER_MODEL_OUTPUT_RAW":"QUERY_OTHER_MODEL_OUTPUT",otherOutputExport?"WRITE":"READ_ONLY",otherOutputArgs));
            if(run){steps.Add(Step("VALIDATE_MODEL_PROJECT","READ_ONLY",null));steps.Add(Step("COMPILE_MODEL_INPUT","RUN",null));steps.Add(Step("RUN_SKYCOMUS","RUN",null));steps.Add(Step("VERIFY_MODEL_OUTPUT","READ_ONLY",null));steps.Add(Step("DIAGNOSE_MODEL_ERRORS","READ_ONLY",null));steps.Add(Step("ANALYZE_MODEL_OUTPUT","READ_ONLY",null));steps.Add(Step("ANALYZE_MODEL_SCIENCE","READ_ONLY",null));if(report)steps.Add(Step("GENERATE_MODEL_REPORT","WRITE",new Dictionary<string,object>{{"language",ContainsAny(text,"report","analysis")?"en-US":"zh-CN"}}));if(outputExport&&!headSeriesIntent)steps.Add(Step("EXPORT_MODEL_GRID_CSV","WRITE",outputArgs));if(contourIntent)steps.Add(Step("BUILD_CONTOUR","WRITE",contourArgs));if(waterChartIntent)steps.Add(Step("BUILD_WATER_LEVEL_CHART","WRITE",waterChartArgs));if(headSeriesIntent)steps.Add(Step("BUILD_HEAD_TIME_SERIES_CHART","WRITE",headSeriesArgs));}
            var missing=new List<string>();
            if(formulationSwitch&&(updates.Count>1||op!=null||run||report||science||diagnose||external||create||comparisonTool!=null))
                missing.Add("formulation_switch_separate_request");
            if(modelCellCoordinate)
            {
                foreach(var coordinate in new[]{"layer","x","y"})if(!modelCellCoordinateArgs.ContainsKey(coordinate))missing.Add(coordinate);
                if(!modelCellCoordinateArgs.ContainsKey("coordinate_system")&&!modelCellCoordinateArgs.ContainsKey("wkid"))missing.Add("coordinate_system_or_wkid");
            }
            else if(modelCellSummary)foreach(var coordinate in new[]{"layer","row","col"})if(!modelCellSummaryArgs.ContainsKey(coordinate))missing.Add(coordinate);
            if(comparisonTool!=null)
            {
                var left=comparisonTool=="CALCULATE_HEAD_CHANGE"?"before":"observed";
                var right=comparisonTool=="CALCULATE_HEAD_CHANGE"?"after":"simulated";
                foreach(var field in new[]{left+"_path",right+"_path"})
                    if(!comparisonArgs.ContainsKey(field))missing.Add(field);
                if(!comparisonArgs.ContainsKey("key_column")&&!(comparisonArgs.ContainsKey(left+"_key_column")&&comparisonArgs.ContainsKey(right+"_key_column")))missing.Add("key_column");
                if(!comparisonArgs.ContainsKey("value_column")&&!(comparisonArgs.ContainsKey(left+"_value_column")&&comparisonArgs.ContainsKey(right+"_value_column")))missing.Add("value_column");
                if(!comparisonArgs.ContainsKey("unit_column")&&!(comparisonArgs.ContainsKey(left+"_unit")&&comparisonArgs.ContainsKey(right+"_unit")))missing.Add("unit_or_unit_column");
                if(!comparisonArgs.ContainsKey("quantity_column")&&!(comparisonArgs.ContainsKey(left+"_quantity")&&comparisonArgs.ContainsKey(right+"_quantity")))missing.Add("quantity_or_quantity_column");
            }
            if(outputTool=="SUMMARIZE_CELL_BUDGET"&&!outputArgs.ContainsKey("label"))missing.Add("budget_label");
            if(outputTool=="EXTRACT_MODEL_GRID"&&ContainsAny(text,"CELLFL","CELLBD")&&!outputArgs.ContainsKey("label"))missing.Add("output_label");
            if(outputExport&&!outputArgs.ContainsKey("file"))missing.Add("output_file");
            if(waterChartIntent){if(!waterChartArgs.ContainsKey("period"))missing.Add("period");if(!waterChartArgs.ContainsKey("index"))missing.Add("index");}
            if(headSeriesIntent){if(!headSeriesArgs.ContainsKey("row"))missing.Add("row");if(!headSeriesArgs.ContainsKey("column"))missing.Add("column");}
            if(headSeriesNativeTxtIntent)foreach(var field in new[]{"layer","row","column"})if(!headSeriesNativeTxtArgs.ContainsKey(field))missing.Add(field);
            if(otherOutputIntent&&!otherOutputList&&!otherOutputArgs.ContainsKey("file"))missing.Add("file");
            if(zoneBudgetIntent)
            {
                if(!zoneBudgetArgs.ContainsKey("scheme_id")&&!zoneBudgetRead)missing.Add("scheme_id");
                if(zoneBudgetImport&&!zoneBudgetArgs.ContainsKey("source_path"))missing.Add("source_path");
                if(zoneBudgetShape)
                {
                    if(!zoneBudgetArgs.ContainsKey("scheme_name"))missing.Add("scheme_name");
                    if(!zoneBudgetArgs.ContainsKey("layer"))missing.Add("layer");
                }
                if(zoneBudgetMatrixExport)
                    foreach(var field in new[]{"view","index"})if(!zoneBudgetArgs.ContainsKey(field))missing.Add(field);
                if(zoneBudgetViewCopy&&!zoneBudgetImport)
                    foreach(var field in new[]{"axis","source_index","target_index"})if(!zoneBudgetArgs.ContainsKey(field))missing.Add(field);
                if(!zoneBudgetRead&&!zoneBudgetExport&&!zoneBudgetImport&&!zoneBudgetViewCopy)
                {
                    var action=zoneBudgetArgs.ContainsKey("action")?Convert.ToString(zoneBudgetArgs["action"]):"assign";
                    if(action=="assign")
                    {
                        foreach(var field in new[]{"scheme_name","region_id","region_name"})if(!zoneBudgetArgs.ContainsKey(field))missing.Add(field);
                        var scope=zoneBudgetArgs.ContainsKey("scope")?Convert.ToString(zoneBudgetArgs["scope"]):"cell";
                        foreach(var field in scope=="layer"?new[]{"layer"}:scope=="row"?new[]{"row"}:scope=="column"?new[]{"column"}:scope=="all"?new string[0]:new[]{"layer","row","column"})
                            if(!zoneBudgetArgs.ContainsKey(field))missing.Add(field);
                    }
                    else if(action=="rename_scheme"&&!zoneBudgetArgs.ContainsKey("scheme_name"))missing.Add("scheme_name");
                    else if(action=="rename_region"){if(!zoneBudgetArgs.ContainsKey("region_id"))missing.Add("region_id");if(!zoneBudgetArgs.ContainsKey("region_name"))missing.Add("region_name");}
                    else if(action=="delete_region"&&!zoneBudgetArgs.ContainsKey("region_id"))missing.Add("region_id");
                    else if(action=="copy_layer"){foreach(var field in new[]{"source_layer","target_layer"})if(!zoneBudgetArgs.ContainsKey(field))missing.Add(field);}
                }
            }
            if(spatialImport){foreach(var field in new[]{"path","field","layer"})if(!spatialImportArgs.ContainsKey(field))missing.Add(field);if(spatialImportArgs.ContainsKey("path")&&Convert.ToString(spatialImportArgs["path"]).EndsWith(".shp",StringComparison.OrdinalIgnoreCase)&&!spatialImportArgs.ContainsKey("source_field"))missing.Add("source_field");}
            if(pseudoPairImport)foreach(var field in new[]{"path","layer"})if(!pseudoPairArgs.ContainsKey(field))missing.Add(field);
            if(boundaryShapefileImport)foreach(var field in new[]{"boundary","period","layer","path"})if(!boundaryShapefileImportArgs.ContainsKey(field))missing.Add(field);
            if(storageShapefileImport)
            {
                foreach(var field in new[]{"package","path"})if(!storageShapefileImportArgs.ContainsKey(field))missing.Add(field);
                object storagePackage;
                if(storageShapefileImportArgs.TryGetValue("package",out storagePackage))
                {
                    var selector=Convert.ToString(storagePackage)=="IBS"?"layer":"system_id";
                    if(!storageShapefileImportArgs.ContainsKey(selector))missing.Add(selector);
                }
            }
            if(streamShapefileImport&&!streamShapefileImportArgs.ContainsKey("path"))missing.Add("path");
            if(matrixImport)foreach(var field in new[]{"field","view","index","source_path"})if(!matrixImportArgs.ContainsKey(field))missing.Add(field);
            if(complexMatrixImport)
            {
                foreach(var field in new[]{"family","field","view","index","source_path"})if(!complexMatrixImportArgs.ContainsKey(field))missing.Add(field);
                object complexFamily;
                if(complexMatrixImportArgs.TryGetValue("family",out complexFamily))
                {
                    var familyCode=Convert.ToString(complexFamily);
                    if(familyCode=="HFB"&&!complexMatrixImportArgs.ContainsKey("period"))missing.Add("period");
                    if(new[]{"LAK","RES","STR","STR_DRAINAGE","STR_WATER_USE"}.Contains(familyCode)&&
                       !LinkAgentRules.Handles(familyCode,complexMatrixImportArgs.ContainsKey("field")?Convert.ToString(complexMatrixImportArgs["field"]):"")&&
                       !complexMatrixImportArgs.ContainsKey("entity_id"))missing.Add("entity_id");
                }
            }
            if(complexPackageImport)
            {
                foreach(var field in new[]{"family","section","source_path"})if(!complexPackageImportArgs.ContainsKey(field))missing.Add(field);
                if(complexPackageImportArgs.ContainsKey("section")&&Convert.ToString(complexPackageImportArgs["section"])=="period"&&
                   !complexPackageImportArgs.ContainsKey("entity_id"))missing.Add("entity_id");
            }
            if(boundaryMatrixImport)
            {
                foreach(var field in new[]{"boundary","period","field","view","index","source_path"})if(!boundaryMatrixImportArgs.ContainsKey(field))missing.Add(field);
                if(boundaryMatrixImportArgs.ContainsKey("boundary")&&
                   !new[]{"RCH","WEL","DRN","RIV","GHB","SHB","EVT"}.Contains(Convert.ToString(boundaryMatrixImportArgs["boundary"]),StringComparer.OrdinalIgnoreCase))
                    missing.Add("supported_period_boundary");
            }
            if(matrixExport)foreach(var field in new[]{"field","view","index"})if(!matrixExportArgs.ContainsKey(field))missing.Add(field);
            if(modelMatrixExport)
            {
                foreach(var field in new[]{"family","field","view","index"})if(!modelMatrixExportArgs.ContainsKey(field))missing.Add(field);
                object familyValue;
                if(modelMatrixExportArgs.TryGetValue("family",out familyValue))
                {
                    var familyCode=Convert.ToString(familyValue);
                    if(new[]{"SHB","GHB","RCH","WEL","DRN","EVT","RIV","HFB"}.Contains(familyCode)&&!modelMatrixExportArgs.ContainsKey("period"))missing.Add("period");
                    if(new[]{"LAK","RES","STR","STR_DRAINAGE","STR_WATER_USE"}.Contains(familyCode)&&
                       !LinkAgentRules.Handles(familyCode,modelMatrixExportArgs.ContainsKey("field")?Convert.ToString(modelMatrixExportArgs["field"]):"")&&
                       !modelMatrixExportArgs.ContainsKey("entity_id"))missing.Add("entity_id");
                }
            }
            if(boundaryImport)foreach(var field in new[]{"boundary","source_path"})if(!boundaryImportArgs.ContainsKey(field))missing.Add(field);
            if(periodCopy)foreach(var field in new[]{"boundary","source_period","target_period"})if(!periodCopyArgs.ContainsKey(field))missing.Add(field);
            if(matrixViewCopy)
            {
                foreach(var field in new[]{"family","field","axis","source_index","target_index"})if(!matrixViewCopyArgs.ContainsKey(field))missing.Add(field);
                var family=matrixViewCopyArgs.ContainsKey("family")?Convert.ToString(matrixViewCopyArgs["family"]):string.Empty;
                if(new[]{"RCH","WEL","DRN","RIV","GHB","SHB","EVT","HFB"}.Contains(family,StringComparer.OrdinalIgnoreCase)&&!matrixViewCopyArgs.ContainsKey("period"))missing.Add("period");
                if(new[]{"LAK","RES","STR","STR_DRAINAGE","STR_WATER_USE"}.Contains(family,StringComparer.OrdinalIgnoreCase)&&
                   !LinkAgentRules.Handles(family,matrixViewCopyArgs.ContainsKey("field")?Convert.ToString(matrixViewCopyArgs["field"]):"")&&
                   !matrixViewCopyArgs.ContainsKey("entity_id"))missing.Add("entity_id");
            }
            if(matrixUniform)
            {
                foreach(var field in new[]{"family","field","axis","index","value"})if(!matrixUniformArgs.ContainsKey(field))missing.Add(field);
                var family=matrixUniformArgs.ContainsKey("family")?Convert.ToString(matrixUniformArgs["family"]):string.Empty;
                if(new[]{"RCH","WEL","DRN","RIV","GHB","SHB","EVT","HFB"}.Contains(family,StringComparer.OrdinalIgnoreCase)&&!matrixUniformArgs.ContainsKey("period"))missing.Add("period");
                if(new[]{"LAK","RES","STR","STR_DRAINAGE","STR_WATER_USE"}.Contains(family,StringComparer.OrdinalIgnoreCase)&&
                   !LinkAgentRules.Handles(family,matrixUniformArgs.ContainsKey("field")?Convert.ToString(matrixUniformArgs["field"]):"")&&
                   !matrixUniformArgs.ContainsKey("entity_id"))missing.Add("entity_id");
            }
            if(layerCopy)foreach(var field in new[]{"field","source_layer","target_layer"})if(!layerCopyArgs.ContainsKey(field))missing.Add(field);
            if(sliceCopy)foreach(var field in new[]{"field","scope","source_index","target_index"})if(!sliceCopyArgs.ContainsKey(field))missing.Add(field);
            if(renderIntent&&!renderRead)
            {
                if(!renderArgs.ContainsKey("boundary"))missing.Add("boundary");
                if(!renderArgs.ContainsKey("enabled")&&!renderArgs.ContainsKey("r")&&!renderArgs.ContainsKey("g")&&!renderArgs.ContainsKey("b"))missing.Add("render_setting");
                if(renderArgs.ContainsKey("r")||renderArgs.ContainsKey("g")||renderArgs.ContainsKey("b"))foreach(var channel in new[]{"r","g","b"})if(!renderArgs.ContainsKey(channel))missing.Add(channel);
            }
            if(boundaryRegion)
            {
                foreach(var field in new[]{"boundary","period"})if(!boundaryRegionArgs.ContainsKey(field))missing.Add(field);
                var scope=Convert.ToString(boundaryRegionArgs["scope"]);
                if(scope=="layer"&&!boundaryRegionArgs.ContainsKey("layer"))missing.Add("layer");
                if(scope=="row"&&!boundaryRegionArgs.ContainsKey("row"))missing.Add("row");
                if(scope=="col"&&!boundaryRegionArgs.ContainsKey("col"))missing.Add("col");
                if(!boundaryRegionRead&&((Dictionary<string,object>)boundaryRegionArgs["values"]).Count==0)missing.Add("boundary_values");
            }
            if(external&&string.IsNullOrEmpty(externalPath)&&!readOnlyRequest)missing.Add("external_data_path");
            if(create){if(!createArgs.ContainsKey("workspace_path"))missing.Add("workspace_path");if(!createArgs.ContainsKey("project_name"))missing.Add("project_name");}
            if((projectOpenIntent||projectDeleteIntent)&&!projectLifecycleArgs.ContainsKey("mxd_path"))missing.Add("mxd_path");
            else if(createGrid)
            {
                foreach(var field in new[]{"rows","cols","layers","total_length","total_width","origin_x","origin_y"})if(!gridArgs.ContainsKey(field))missing.Add(field);
                if(!gridArgs.ContainsKey("prj_path")&&!gridArgs.ContainsKey("wkid"))missing.Add("projected_crs");
            }
            else if(pseudoPairImport||spatialImport||boundaryShapefileImport||storageShapefileImport||streamShapefileImport||matrixImport||boundaryMatrixImport||complexMatrixImport||matrixExport||modelMatrixExport||complexPackageImport||boundaryImport||matrixViewCopy||matrixUniform||periodCopy||sliceCopy||layerCopy||renderIntent||boundaryRegion) { }
            else if(tableRow.Count>0)
            {
                missing.Add("specialized_table_operation_required");
            }
            else if(op=="SET_DOMAIN_BOUNDARY_DATA")missing.Add("specialized_domain_operation_required");
            else if(lakeIntent&&(op=="READ_LAKE_MODEL"||op=="OPERATE_LAKE_MODEL"))
            {
                if(!lakeModel.ContainsKey("lake_id")&&!lakeModel.ContainsKey("include_lakes"))missing.Add("lake_id");
                if(lakeModel.ContainsKey("mixed_fields"))missing.Add("lake_one_group_per_request");
                if(!readLakeModel&&lakeModel.ContainsKey("mixed_scope"))missing.Add("lake_period_or_cell");
                if(!readLakeModel)
                {
                    if(!lakeModel.ContainsKey("operation"))missing.Add("lake_operation");
                    var lakeOperation=lakeModel.ContainsKey("operation")?Convert.ToString(lakeModel["operation"]):string.Empty;
                    if(lakeOperation=="create"&&((Dictionary<string,object>)lakeModel["values"]).Keys.Any(field=>!new[]{"STRID","DIVSID","DIVSAT","BETA","INIHLEV","DEADHLEV","EVEXP","EVMAXD","STRBED","STRWDT","STRNDC","STRSLP"}.Contains(field,StringComparer.OrdinalIgnoreCase)))missing.Add("lake_create_control_fields_only");
                    if(lakeOperation=="period"||lakeOperation=="disable_period")if(!lakeModel.ContainsKey("period"))missing.Add("period");
                    if(lakeOperation=="cell"||lakeOperation=="remove_cell")foreach(var field in new[]{"layer","row","col"})if(!lakeModel.ContainsKey(field))missing.Add(field);
                    if((lakeOperation=="control"||lakeOperation=="cell")&&((Dictionary<string,object>)lakeModel["values"]).Count==0)missing.Add("lake_value");
                }
                else if(lakeModel.ContainsKey("layer")||lakeModel.ContainsKey("row")||lakeModel.ContainsKey("col"))
                    foreach(var field in new[]{"layer","row","col"})if(!lakeModel.ContainsKey(field))missing.Add(field);
            }
            else if(reservoirIntent&&(op=="READ_RESERVOIR_MODEL"||op=="OPERATE_RESERVOIR_MODEL"))
            {
                if(!reservoirModel.ContainsKey("reservoir_id")&&!reservoirModel.ContainsKey("include_reservoirs"))missing.Add("reservoir_id");
                if(reservoirModel.ContainsKey("mixed_fields"))missing.Add("reservoir_one_group_per_request");
                if(!readReservoirModel&&reservoirModel.ContainsKey("mixed_scope"))missing.Add("reservoir_period_or_cell");
                if(!readReservoirModel)
                {
                    if(!reservoirModel.ContainsKey("operation"))missing.Add("reservoir_operation");
                    var reservoirOperation=reservoirModel.ContainsKey("operation")?Convert.ToString(reservoirModel["operation"]):string.Empty;
                    if(reservoirOperation=="create"&&((Dictionary<string,object>)reservoirModel["values"]).Keys.Any(field=>!new[]{"EVEXP","EVMAXD","NUMPT"}.Contains(field,StringComparer.OrdinalIgnoreCase)))missing.Add("reservoir_create_control_fields_only");
                    if(reservoirOperation=="period"||reservoirOperation=="disable_period")if(!reservoirModel.ContainsKey("period"))missing.Add("period");
                    if(reservoirOperation=="cell"||reservoirOperation=="remove_cell")foreach(var field in new[]{"layer","row","col"})if(!reservoirModel.ContainsKey(field))missing.Add(field);
                    if((reservoirOperation=="control"||reservoirOperation=="cell")&&((Dictionary<string,object>)reservoirModel["values"]).Count==0)missing.Add("reservoir_value");
                }
                else if(reservoirModel.ContainsKey("layer")||reservoirModel.ContainsKey("row")||reservoirModel.ContainsKey("col"))
                    foreach(var field in new[]{"layer","row","col"})if(!reservoirModel.ContainsKey(field))missing.Add(field);
            }
            else if(streamIntent&&(op=="READ_STREAM_MODEL"||op=="OPERATE_STREAM_MODEL"))
            {
                if(!streamModel.ContainsKey("segment_id")&&!streamModel.ContainsKey("include_segments"))missing.Add("segment_id");
                if(streamModel.ContainsKey("mixed_fields"))missing.Add("stream_one_group_per_request");
                if(!readStreamModel&&streamModel.ContainsKey("mixed_scope"))missing.Add("stream_period_or_cell");
                if(!readStreamModel)
                {
                    if(!streamModel.ContainsKey("operation"))missing.Add("stream_operation");
                    var streamOperation=streamModel.ContainsKey("operation")?Convert.ToString(streamModel["operation"]):string.Empty;
                    if(streamOperation=="create"&&((Dictionary<string,object>)streamModel["values"]).Keys.Any(field=>!new[]{"NEXTID","NEXTAT","DIVSID","DIVSAT","DIVTPOPT","WUTPOPT","WUREGID","WUBKOPT","DRNOPT"}.Contains(field,StringComparer.OrdinalIgnoreCase)))missing.Add("stream_create_control_fields_only");
                    if(streamOperation=="period"||streamOperation=="disable_period")if(!streamModel.ContainsKey("period"))missing.Add("period");
                    if(streamOperation=="cell"||streamOperation=="remove_cell"||streamOperation=="water_use"||streamOperation=="remove_water_use"||streamOperation=="drainage"||streamOperation=="remove_drainage")foreach(var field in new[]{"layer","row","col"})if(!streamModel.ContainsKey(field))missing.Add(field);
                    if((streamOperation=="control"||streamOperation=="cell"||streamOperation=="water_use"||streamOperation=="drainage")&&((Dictionary<string,object>)streamModel["values"]).Count==0)missing.Add("stream_value");
                }
                else if(streamModel.ContainsKey("layer")||streamModel.ContainsKey("row")||streamModel.ContainsKey("col"))
                    foreach(var field in new[]{"layer","row","col"})if(!streamModel.ContainsKey(field))missing.Add(field);
            }
            else if(ibsIntent&&(op=="READ_IBS_MODEL"||op=="OPERATE_IBS_MODEL"))
            {
                if(ibsModel.ContainsKey("invalid_period"))missing.Add("ibs_is_period_independent");
                if(!readIbsModel||(!ibsModel.ContainsKey("include_rows")&&!ibsModel.ContainsKey("count_only")))
                    foreach(var field in new[]{"layer","row","col"})if(!ibsModel.ContainsKey(field))missing.Add(field);
                if(!readIbsModel&&Convert.ToString(ibsModel["operation"])=="cell"&&((Dictionary<string,object>)ibsModel["values"]).Count==0)missing.Add("ibs_value");
            }
            else if(subIntent&&(op=="READ_SUB_MODEL"||op=="OPERATE_SUB_MODEL"))
            {
                if(subModel.ContainsKey("mixed_fields"))missing.Add("sub_one_group_per_request");
                if(readSubModel&&subModel.ContainsKey("preview_delete")&&!subModel.ContainsKey("id"))missing.Add("system_or_media_id");
                if(!readSubModel)
                {
                    if(!subModel.ContainsKey("operation"))missing.Add("sub_operation");
                    var action=subModel.ContainsKey("operation")?Convert.ToString(subModel["operation"]):string.Empty;
                    if(action=="media"||action=="no_delay_layer"||action=="delay_layer"||action.EndsWith("_cell"))if(!subModel.ContainsKey("id"))missing.Add("system_or_media_id");
                    if(action.StartsWith("delete_"))
                    {
                        if(!subModel.ContainsKey("id"))missing.Add("system_or_media_id");
                        if(!subModel.ContainsKey("confirm_delete"))missing.Add("confirm_delete_after_preview");
                        foreach(var field in action=="delete_media_zone"?new[]{"expected_media_rows","expected_referenced_cells"}:new[]{"expected_layer_rows","expected_cell_rows"})
                            if(!subModel.ContainsKey(field))missing.Add(field);
                    }
                    if(action=="no_delay_layer"||action=="delay_layer")if(!subModel.ContainsKey("layer"))missing.Add("layer");
                    if(action.EndsWith("_cell"))foreach(var field in new[]{"row","col"})if(!subModel.ContainsKey(field))missing.Add(field);
                    if((action=="control"||action=="media"||action=="no_delay_cell"||action=="delay_cell")&&((Dictionary<string,object>)subModel["values"]).Count==0)missing.Add("sub_value");
                }
            }
            else if(boundaryConfig.Count>0)
            {
                if(!readBoundaryConfig&&boundaryConfig.Keys.All(field=>field=="boundary"||field=="period"))missing.Add("boundary_setting");
            }
            else if(stressPeriod.Count>0)
            {
                if(!stressPeriod.ContainsKey("period"))missing.Add("period");
                if(!readStressPeriod&&!stressPeriod.Keys.Any(field=>field=="perlen"||field=="nstep"||field=="multr"))missing.Add("stress_period_value");
            }
            else if(stressPageTool!=null)
            {
                if(stressPageTool=="IMPORT_STRESS_PERIOD_FILE"&&!stressPageArgs.ContainsKey("source_path"))missing.Add("source_path");
                if(stressPageTool=="MANAGE_STRESS_PERIOD_PAGE"&&!stressPageArgs.ContainsKey("confirm_delete"))missing.Add("confirm_delete_after_preview");
            }
            else if(idwIntent)
            {
                foreach(var field in new[]{"field","layer","source_path"})if(!idwArgs.ContainsKey(field))missing.Add(field);
            }
            else if(nativeTxtExport)
            {
                if(!nativeTxtArgs.ContainsKey("file"))missing.Add("output_file");
                if(Convert.ToString(nativeTxtArgs["scope"])=="save")
                {
                    foreach(var field in new[]{"period","step","view","index"})if(!nativeTxtArgs.ContainsKey(field))missing.Add(field);
                }
                else if(new[]{"period","step","view","index"}.Any(selector=>nativeTxtArgs.ContainsKey(selector)))
                    missing.Add("save_all_omit_record_and_view_selectors");
            }
            else if(layerProperty.Count>0)
            {
                if(!layerProperty.ContainsKey("layer"))missing.Add("layer");
                if(!readLayerProperty&&((Dictionary<string,object>)layerProperty["updates"]).Count==0)missing.Add("layer_property_value");
            }
            else if(gridSpacing.Count>0){if(!gridSpacing.ContainsKey("index"))missing.Add("index");}
            else if(gridProperty.Count>0&&!spatialImport&&!layerCopy&&!periodCopy)
            {
                var required=readGridProperty?(gridRegion==null?new[]{"layer","row","col"}:(gridRegion=="layer"?new[]{"layer"}:(gridRegion=="row"?new[]{"row"}:(gridRegion=="col"?new[]{"col"}:new string[0])))):
                    (gridRegion=="all"?new[]{"value"}:(gridRegion=="layer"?new[]{"layer","value"}:(gridRegion=="row"?new[]{"row","value"}:(gridRegion=="col"?new[]{"col","value"}:new[]{"layer","row","col","value"}))));
                foreach(var field in required)if(!gridProperty.ContainsKey(field))missing.Add(field);
            }
            else if(cell.Count>0)
            {
                var boundary=Convert.ToString(cell["boundary"]);
                foreach(var field in new[]{"period","layer","row","col"})if(!cell.ContainsKey(field))missing.Add(field);
                if(!readCell)
                {
                    if(boundary=="hfb"&&!cell.ContainsKey("pos")&&!cell.ContainsKey("hcdw"))missing.Add("pos_or_hcdw");
                    if(!cell.Keys.Any(field=>field!="boundary"&&field!="period"&&field!="layer"&&field!="row"&&field!="col"))missing.Add("boundary_value");
                }
            }
            else if(domain.Count>0)
            {
                var values=(Dictionary<string,object>)domain["values"];
                foreach(var field in DomainRequiredKeys(Convert.ToString(domain["domain"])))if(!values.ContainsKey(field))missing.Add(field);
                if(values.Keys.All(key=>DomainRequiredKeys(Convert.ToString(domain["domain"])).Contains(key,StringComparer.OrdinalIgnoreCase)))missing.Add("domain_value");
            }
            else if(surface.Count>0)
            {
                var required=surfaceRegion==null?(readSurface?new[]{"layer","row","col"}:new[]{"layer","row","col","value"}):
                    (surfaceRegion=="all"?(readSurface?new string[0]:new[]{"value"}):(surfaceRegion=="layer"?(readSurface?new[]{"layer"}:new[]{"layer","value"}):(surfaceRegion=="row"?(readSurface?new[]{"row"}:new[]{"row","value"}):(readSurface?new[]{"col"}:new[]{"col","value"}))));
                foreach(var field in required)if(!surface.ContainsKey(field))missing.Add(field);
            }
            if(run&&op==null&&updates.Count==0&&(HasFeatureWriteIntent(text)||ContainsAny(text,"打开")||HasTerm(text,"open"))&&Detect(text)!=null)missing.Add("unsupported_combined_ui_operation");
            if(missing.Count>0){steps.Clear();if(!missing.Contains("formulation_switch_separate_request"))lock(_gate)_questions[threadId]=text;}
            var intent=greeting?"CHAT":(comparisonTool!=null?"DATA_COMPARISON":(external?"EXTERNAL_DATA":(run?"MODEL_RUN":(outputTool!=null?"MODEL_RESULT":(op!=null?"MODEL_CONFIG":"PROJECT_CONTEXT"))))); var plan=new LinkAgentPlan{PlanId=Guid.NewGuid().ToString("N"),ThreadId=threadId,Intent=intent,Summary=text,Steps=steps,MissingFields=missing,RequiresConfirmation=missing.Count==0&&steps.Any(s=>s.Permission=="WRITE"||s.Permission=="RUN")};
            if(plan.RequiresConfirmation)lock(_gate)_pending[threadId]=plan; return plan;
        }
        private static LinkAgentStep Step(string tool,string permission,Dictionary<string,object> args){return new LinkAgentStep{StepId=Guid.NewGuid().ToString("N"),ToolName=tool,Permission=permission,Arguments=args??new Dictionary<string,object>()};}
        private LinkAgentPlan BuildNativeLpfStagePlan(string threadId, string text)
        {
            var stage = LastMatch(text, @"(?<![A-Za-z0-9_])(?:section|阶段)\s*[=:：]\s*([a-z_]+)", RegexOptions.IgnoreCase);
            var source = ExplicitSourcePath(text);
            if (string.IsNullOrWhiteSpace(source))
            {
                var quotedFile = LastMatch(text, @"[""']([^""']+\.in)[""']", RegexOptions.IgnoreCase);
                if (quotedFile.Success) source = quotedFile.Groups[1].Value;
            }
            var request = string.IsNullOrWhiteSpace(source) ? text : text.Replace(source, string.Empty);
            var section = stage.Success ? stage.Groups[1].Value.ToLowerInvariant() : NativeLpfSection(request);
            var plan = new LinkAgentPlan { PlanId = Guid.NewGuid().ToString("N"), ThreadId = threadId,
                Summary = text, Intent = "MODEL_CONFIG", Steps = new List<LinkAgentStep>(), MissingFields = new List<string>() };
            if (string.IsNullOrWhiteSpace(source)) plan.MissingFields.Add("source_path");
            if (!LinkAgentRules.SupportsSection(section)) plan.MissingFields.Add("section");
            lock (_gate)
            {
                if (plan.MissingFields.Count > 0) _questions[threadId] = text;
                else
                {
                    plan.Steps.Add(Step("IMPORT_NATIVE_LPF_STAGE", "WRITE", new Dictionary<string, object>
                        { { "source_path", source }, { "section", section } }));
                    plan.RequiresConfirmation = true;
                    _pending[threadId] = plan;
                }
            }
            return plan;
        }
        private static string NativeLpfSection(string text)
        {
            var packages = new[]
            {
                new[] { "stream_control", "季节性河流控制", "季节河控制", "stream control" },
                new[] { "stream_grid", "季节性河流网格", "季节河网格", "stream grid" },
                new[] { "stream_periods", "季节性河流应力期", "季节河应力期", "stream periods" },
                new[] { "stream_water_use", "季节性河流用水区", "stream water use" },
                new[] { "stream_drainage", "季节性河流排水区", "stream drainage" },
                new[] { "lake_control", "湖泊控制", "lake control" },
                new[] { "lake_grid", "湖泊对应网格", "湖泊网格", "lake grid" },
                new[] { "lake_periods", "湖泊应力期", "lake periods" },
                new[] { "rch", "面上补给", "recharge" },
                new[] { "ghb", "通用水头", "general head" }
            };
            var packageMatches = packages.Where(candidate => ContainsAny(text, candidate.Skip(1).ToArray())).ToList();
            if (packageMatches.Count > 0) return packageMatches.Count == 1 ? packageMatches[0][0] : null;
            if (ContainsAny(text, "底板与相邻层顶板", "bottom and linked top")) return "bottom";
            var stages = new[]
            {
                new[] { "control", "控制参数", "control parameters" },
                new[] { "top", "顶板", "top elevation" },
                new[] { "bottom", "底板", "bottom elevation" },
                new[] { "ibound", "IBOUND", "活动单元标志" },
                new[] { "layers", "含水层类型", "含水层属性", "layer properties" },
                new[] { "kx", "KX" }, new[] { "ky", "KY" }, new[] { "kz", "KZ" },
                new[] { "confining_bed", "拟三维", "confining bed" },
                new[] { "storage", "贮水率", "specific storage" },
                new[] { "yield", "给水度", "specific yield" },
                new[] { "wetting", "干湿转换", "wetting" },
                new[] { "initial_head", "初始水头", "initial head" },
                new[] { "periods", "应力期", "stress periods" },
                new[] { "outputs", "输出选项", "output options" }
            };
            var matches = stages.Where(candidate => ContainsAny(text, candidate.Skip(1).ToArray())).ToList();
            return matches.Count == 1 ? matches[0][0] : null;
        }
        private LinkAgentPlan BuildPythonPlan(string threadId, string text)
        {
            // Only an explicit ArcGIS Python request enters this path. In particular,
            // model-generated prose and ordinary SkyCoMuS simulation requests cannot
            // become executable code or package changes.
            var codeBlock=Regex.Match(text,@"```(?:python|py)\s*\r?\n([\s\S]*?)\r?\n?```",RegexOptions.IgnoreCase);
            var request=codeBlock.Success?text.Remove(codeBlock.Index,codeBlock.Length):text;
            if(!Regex.IsMatch(request,@"ArcGIS\s*(?:Desktop\s*)?(?:的\s*)?Python",RegexOptions.IgnoreCase))return null;
            var install=Regex.IsMatch(request,@"(?<!已)安装|\binstall\b",RegexOptions.IgnoreCase);
            var uninstall=Regex.IsMatch(request,@"卸载|\buninstall\b",RegexOptions.IgnoreCase);
            var packages=ContainsAny(request,"包列表","已安装包","列出包","检查包","packages","pip list","pip freeze");
            var execute=codeBlock.Success&&ContainsAny(request,"执行","运行","execute","run");
            if(!install&&!uninstall&&!packages&&!execute)return null;
            var args=new Dictionary<string,object>();
            var missing=new List<string>();
            string environmentTarget=null;
            string boundProject=null;
            string name; string permission;
            if(install||uninstall)
            {
                name=uninstall?"UNINSTALL_ARCGIS_PYTHON_PACKAGE":"INSTALL_ARCGIS_PYTHON_PACKAGE";
                permission="WRITE";
                if(install&&uninstall)missing.Add("python_package_operation");
                var package=Regex.Match(request,@"(?:package|包名)\s*[=:：]\s*([^\s,，；]+)",RegexOptions.IgnoreCase);
                if(!package.Success)package=Regex.Match(request,@"(?:安装|卸载|install|uninstall)\s+([^\s,，；]+)\s+(?:到|至|into|in)\s+ArcGIS",RegexOptions.IgnoreCase);
                if(!package.Success)missing.Add("package");
                else if(!Regex.IsMatch(package.Groups[1].Value,uninstall?@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,127}\z":@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,127}(?:==[A-Za-z0-9][A-Za-z0-9._+-]{0,63})?\z"))missing.Add("safe_package_name");
                else args["package"]=package.Groups[1].Value;
                if(ContainsAny(request,"confirm_environment_change=true","确认修改 ArcGIS Python 环境","确认修改ArcGIS Python环境"))args["confirm_environment_change"]=true;
                else missing.Add("confirm_environment_change");
                try { environmentTarget=PythonToolCore.Interpreter(); args["interpreter_path"]=environmentTarget; }
                catch { missing.Add("verified_arcgis_python_2_7"); }
            }
            else if(execute)
            {
                name="EXECUTE_PROJECT_PYTHON";permission="RUN";args["code"]=codeBlock.Groups[1].Value;
                var path=Regex.Match(request,@"project_path\s*[=:：]\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase);
                if(path.Success)args["project_path"]=path.Groups[1].Success?path.Groups[1].Value:path.Groups[2].Success?path.Groups[2].Value:path.Groups[3].Value;
                else
                {
                    Func<string> bind=()=>
                    {
                        string error;
                        return ProjectContextTool.PrepareHostProject(new ToolExecutionContext { Application=Variables.Application },out error)
                            ? Variables.MxdPath : null;
                    };
                    boundProject=_dispatcher!=null&&!_dispatcher.CheckAccess()?(string)_dispatcher.Invoke(bind,DispatcherPriority.Normal):bind();
                    if(string.IsNullOrWhiteSpace(boundProject))missing.Add("active_linkgis_project");
                    else { args["project_path"]=Path.GetFullPath(boundProject); args["bind_active_project"]=true; }
                }
            }
            else {name="LIST_ARCGIS_PYTHON_PACKAGES";permission="READ_ONLY";}
            var steps=missing.Count==0?new List<LinkAgentStep>{Step(name,permission,args)}:new List<LinkAgentStep>();
            var summary=environmentTarget!=null?text+"\nArcGIS Python 2.7: "+environmentTarget:
                boundProject!=null?text+"\nBound SkyCoMuS MXD: "+boundProject:text;
            var plan=new LinkAgentPlan{PlanId=Guid.NewGuid().ToString("N"),ThreadId=threadId,Intent="PYTHON_ENVIRONMENT",Summary=summary,Steps=steps,MissingFields=missing,RequiresConfirmation=missing.Count==0&&permission!="READ_ONLY"};
            if(missing.Count>0)lock(_gate)_questions[threadId]=text;
            if(plan.RequiresConfirmation)lock(_gate)_pending[threadId]=plan;
            return plan;
        }
private static bool IsHeadlessWriteOperation(string op){return op=="CREATE_LINKGIS_PROJECT"||op=="CREATE_GRID"||op=="IMPORT_SPATIAL_GRID_VALUES"||op=="IMPORT_PSEUDOTHREEDIM_SHAPEFILE"||op=="IMPORT_BOUNDARY_SHAPEFILE"||op=="IMPORT_STORAGE_SHAPEFILE"||op=="IMPORT_STREAM_SHAPEFILE"||op=="IMPORT_GRID_MATRIX_FILE"||op=="IMPORT_BOUNDARY_MATRIX_FILE"||op=="IMPORT_COMPLEX_MATRIX_FILE"||op=="IMPORT_COMPLEX_PACKAGE_FILE"||op=="IMPORT_BOUNDARY_STRESS_PERIODS"||op=="COPY_GRID_PROPERTY_LAYER"||op=="COPY_GRID_PROPERTY_SLICE"||op=="COPY_MODEL_MATRIX_VIEW"||op=="SET_MODEL_MATRIX_VIEW_UNIFORM"||op=="COPY_BOUNDARY_STRESS_PERIOD"||op=="SET_BOUNDARY_RENDER_STYLE"||op=="SET_BOUNDARY_GRID_REGION"||op=="SET_GRID_SURFACE_REGION"||op=="WRITE_MODEL_TABLE_ROW"||op=="OPERATE_LAKE_MODEL"||op=="OPERATE_RESERVOIR_MODEL"||op=="OPERATE_STREAM_MODEL"||op=="OPERATE_IBS_MODEL"||op=="OPERATE_SUB_MODEL"||op=="SET_BOUNDARY_CONFIGURATION"||op=="SET_STRESS_PERIOD_RECORD"||op=="MANAGE_STRESS_PERIOD_PAGE"||op=="SET_BOUNDARY_GRID_CELL"||op=="IMPORT_STRESS_PERIOD_FILE"||op=="EXPORT_STRESS_PERIOD_FILE"||op=="INTERPOLATE_GRID_IDW"||op=="EXPORT_MODEL_GRID_TXT"||op=="SET_LAYER_PROPERTY_RECORD"||op=="SET_GRID_PROPERTY_REGION"||op=="SET_GRID_PROPERTY_CELL"||op=="SET_GRID_SURFACE_CELL"||op=="SET_DOMAIN_BOUNDARY_DATA"||op=="SET_ZONE_BUDGET_CONFIG"||op=="COPY_ZONE_BUDGET_VIEW"||op=="EXPORT_ZONE_BUDGET_CSV"||op=="IMPORT_ZONE_BUDGET_FILE"||op=="IMPORT_ZONE_BUDGET_SHAPEFILE";}
        public bool TryTakeConfirmedPlan(string thread,string content,out LinkAgentPlan plan){plan=null;var answer=(content??string.Empty).Trim().Trim('。','！','!','.', ' ');if(!string.Equals(answer,"确认执行",StringComparison.OrdinalIgnoreCase)&&!string.Equals(answer,"确认",StringComparison.OrdinalIgnoreCase)&&!string.Equals(answer,"confirm",StringComparison.OrdinalIgnoreCase)&&!string.Equals(answer,"confirm execution",StringComparison.OrdinalIgnoreCase)&&!string.Equals(answer,"execute",StringComparison.OrdinalIgnoreCase))return false;lock(_gate){if(!_pending.TryGetValue(thread,out plan))return false;_pending.Remove(thread);return true;}}
        public bool TryTakeConfirmedPlanById(string id,out LinkAgentPlan plan){plan=null;lock(_gate){foreach(var p in _pending.ToList())if(p.Value.PlanId.Equals(id,StringComparison.OrdinalIgnoreCase)){plan=p.Value;_pending.Remove(p.Key);return true;}return false;}}
        public bool TryTakeAnyPendingPlan(out LinkAgentPlan plan){lock(_gate){if(_pending.Count>0){var x=_pending.First();plan=x.Value;_pending.Remove(x.Key);return true;}plan=null;return false;}}
        public ToolResult Execute(LinkAgentPlan plan,object app)
        {
            if(plan==null)
                return Fail("PLAN_REQUIRED","No executable plan was produced for this request.",Guid.NewGuid().ToString("N"));
            if(string.IsNullOrWhiteSpace(plan.PlanId))
                return Fail("PLAN_ID_REQUIRED","The executable plan has no plan id.",Guid.NewGuid().ToString("N"));
            if(plan.Steps==null||plan.Steps.Count==0)
                return new ToolResult{Ok=true,Code="NOOP",Message="No executable steps were requested.",TraceId=plan.PlanId};
            var cts=new CancellationTokenSource(); lock(_gate){_runs[plan.PlanId]=cts;
                if(plan.Steps!=null&&plan.Steps.Any(s=>s.ToolName=="RUN_SKYCOMUS"))_modelRunsByThread[plan.ThreadId]=plan.PlanId;}
            ToolResult last=null;
            try
            {
                foreach(var step in plan.Steps)
                {
                    if(cts.IsCancellationRequested)return Fail("CANCELLED","Run cancelled.",plan.PlanId);
                    ILinkAgentTool tool;
                    if(!_registry.TryGet(step.ToolName,out tool))return Fail("TOOL_NOT_FOUND",step.ToolName,plan.PlanId);
                    var trace=Guid.NewGuid().ToString("N");
                    Emit(plan.ThreadId,plan.PlanId,"tool.started",new Dictionary<string,object>{{"tool_name",step.ToolName},{"trace_id",trace}});
                    var context=new ToolExecutionContext{Application=app,Settings=_settings,ThreadId=plan.ThreadId,PlanId=plan.PlanId,TraceId=trace,CancellationToken=cts.Token,CancelCurrentRun=()=>{cts.Cancel();return true;},CancelRun=id=>id!=plan.PlanId&&CancelModelRun(id),Emit=Store};
                    try
                    {
                        last=VerifyPinnedPythonProject(step,context);
                        if(last==null)
                        {
                            Func<ToolResult> invoke=()=>tool.Execute(step.Arguments,context);
                            last=tool.RequiresArcMapThread&&_dispatcher!=null&&!_dispatcher.CheckAccess()?(ToolResult)_dispatcher.Invoke(invoke,DispatcherPriority.Normal):invoke();
                        }
                        if(last==null)last=Fail("TOOL_RETURNED_NULL","Tool returned no result.",trace);
                    }
                    catch(OperationCanceledException){last=Fail("CANCELLED","Run cancelled.",trace);}
                    catch(Exception ex){last=Fail("TOOL_EXECUTION_FAILED",ex.Message,trace);}
                    Emit(plan.ThreadId,plan.PlanId,last.Ok?"tool.completed":"tool.failed",new Dictionary<string,object>{{"tool_name",step.ToolName},{"code",last.Code},{"message",last.Message},{"data",last.Data}});
                    if(last.Artifacts!=null)foreach(var artifact in last.Artifacts)Emit(plan.ThreadId,plan.PlanId,"artifact.available",new Dictionary<string,object>{{"tool_name",step.ToolName},{"artifact",artifact}});
                    if(!last.Ok)return last;
                }
                return last??new ToolResult{Ok=true,Code="NOOP",Message="No steps.",TraceId=plan.PlanId};
            }
            finally{lock(_gate){_runs.Remove(plan.PlanId);string active;
                if(_modelRunsByThread.TryGetValue(plan.ThreadId,out active)&&active==plan.PlanId)_modelRunsByThread.Remove(plan.ThreadId);}cts.Dispose();}
        }
        private ToolResult VerifyPinnedPythonProject(LinkAgentStep step, ToolExecutionContext context)
        {
            object boundFlag;
            if(step.ToolName!="EXECUTE_PROJECT_PYTHON" || step.Arguments==null ||
                !step.Arguments.TryGetValue("bind_active_project",out boundFlag) || !object.Equals(boundFlag,true))return null;
            Func<ToolResult> check=()=>
            {
                string error;
                if(!ProjectContextTool.PrepareHostProject(context,out error))
                    return Fail("PROJECT_SWITCHED","The active LinkGIS project is unavailable or changed after this Python plan was approved.",context.TraceId);
                object planned;
                if(!step.Arguments.TryGetValue("project_path",out planned) || planned==null ||
                    !string.Equals(Path.GetFullPath(Convert.ToString(planned)),Path.GetFullPath(Variables.MxdPath),StringComparison.OrdinalIgnoreCase))
                    return Fail("PROJECT_SWITCHED","The active MXD changed after the Python plan was created. Create a new plan for the current project.",context.TraceId);
                return null;
            };
            return _dispatcher!=null&&!_dispatcher.CheckAccess()?(ToolResult)_dispatcher.Invoke(check,DispatcherPriority.Normal):check();
        }
        public bool CancelRun(string id){lock(_gate){CancellationTokenSource c;if(_runs.TryGetValue(id,out c)){c.Cancel();return true;}return false;}}
        private bool CancelModelRun(string id){lock(_gate){CancellationTokenSource c;
            if(_modelRunsByThread.Values.Contains(id,StringComparer.OrdinalIgnoreCase)&&_runs.TryGetValue(id,out c)){c.Cancel();return true;}return false;}}
        public LinkAgentPlan BuildHostCancelModelPlan(string threadId,string originalText)
        {
            string runId;lock(_gate)if(!_modelRunsByThread.TryGetValue(threadId,out runId))return null;
            return new LinkAgentPlan{PlanId=Guid.NewGuid().ToString("N"),ThreadId=threadId,Intent="MODEL_RUN",Summary=originalText,
                Steps=new List<LinkAgentStep>{Step("CANCEL_SKYCOMUS","RUN",new Dictionary<string,object>{{"run_id",runId}})},
                MissingFields=new List<string>(),RequiresConfirmation=false};
        }
        public LinkAgentPlan BuildHostStressDeletePlan(string threadId,string originalText,int period,int dependentRows,string previewToken)
        {
            if(period<2||dependentRows<0||string.IsNullOrWhiteSpace(previewToken))throw new ArgumentException("A valid last-period preview is required.");
            var args=new Dictionary<string,object>{{"action","delete_last"},{"period",period},
                {"confirm_delete",true},{"expected_period",period},{"expected_dependent_rows",dependentRows},
                {"delete_boundary_data",dependentRows>0},{"preview_token",previewToken}};
            return new LinkAgentPlan{PlanId=Guid.NewGuid().ToString("N"),ThreadId=threadId,Intent="MODEL_CONFIG",Summary=originalText,
                Steps=new List<LinkAgentStep>{Step("MANAGE_STRESS_PERIOD_PAGE","WRITE",args)},
                MissingFields=new List<string>(),RequiresConfirmation=false};
        }
        /// <summary>The host creates this only after a separate, exact reset confirmation.</summary>
        public LinkAgentPlan BuildHostFormulationSwitchPlan(string threadId,string originalText,int mode,string previewToken)
        {
            if(mode!=1&&mode!=2||string.IsNullOrWhiteSpace(previewToken))
                throw new ArgumentException("A valid BCF/LPF reset preview is required.");
            var args=new Dictionary<string,object>{{"mode",mode},{"confirm",true},{"preview_token",previewToken}};
            return new LinkAgentPlan{PlanId=Guid.NewGuid().ToString("N"),ThreadId=threadId,Intent="MODEL_CONFIG",Summary=originalText,
                Steps=new List<LinkAgentStep>{Step("SWITCH_MODEL_FORMULATION","WRITE",args)},
                MissingFields=new List<string>(),RequiresConfirmation=false};
        }
        private static ToolResult Fail(string code,string msg,string trace){return new ToolResult{Ok=false,Code=code,Message=msg,TraceId=trace};}
        private void Emit(string thread,string plan,string type,Dictionary<string,object> data){Store(new LinkAgentEvent{EventId=Guid.NewGuid().ToString("N"),ThreadId=thread,PlanId=plan,EventType=type,Data=data,OccurredAtUtc=DateTime.UtcNow});}
        private void Store(LinkAgentEvent e){lock(_gate){e.Sequence=++_sequence;_events.Add(e);}try{if(_settings!=null&&!string.IsNullOrEmpty(_settings.EventLogPath)){Directory.CreateDirectory(Path.GetDirectoryName(_settings.EventLogPath));File.AppendAllText(_settings.EventLogPath,_json.Serialize(e)+Environment.NewLine,Encoding.UTF8);}}catch{}}
        private static bool ContainsAny(string t,params string[] xs){foreach(var x in xs)if(t.IndexOf(x,StringComparison.OrdinalIgnoreCase)>=0)return true;return false;}
        private static Match LastMatch(string text,string pattern,RegexOptions options)
        {
            var match=Regex.Match(text,pattern,options);
            while(match.Success){var next=match.NextMatch();if(!next.Success)break;match=next;}
            return match;
        }
        private static bool IsCancel(string text)
        {
            var value=(text??string.Empty).Trim().Trim('。','！','!','.', ' ');
            return string.Equals(value,"取消",StringComparison.OrdinalIgnoreCase)||string.Equals(value,"cancel",StringComparison.OrdinalIgnoreCase);
        }
        private static bool IsPlanCorrection(string text)
        {
            if(IsReadOnlyQuestion(text))return false;
            if(!ContainsAny(text,"不对","更正","改为","改成","应该是","不是","instead","actually","correct to"))return false;
            return Regex.IsMatch(text,@"\d")||ContainsAny(text,"项目名","工程名","table=","数据表=");
        }
        private static bool HasFeatureWriteIntent(string text)
        {
            if(ContainsAny(text,"已设置")&&!ContainsAny(text,"请设置","帮我设置","把","将","改为","改成","写入","更新"))return false;
            return ContainsAny(text,"把","将","设置","设为","改为","改成","更新","写入","赋值","修改","配置")||
                HasTerm(text,"set")||HasTerm(text,"change")||HasTerm(text,"update")||HasTerm(text,"assign")||HasTerm(text,"configure")||
                Regex.IsMatch(text,@"(?<![A-Za-z0-9_])(?:RECHR|WELLR|SATTHR|COND|DELEV|RIVBTM|SHEAD|EHEAD|ETEXP|ETSURF|ETRATE|ETMXD|POS|HCDW|SFE|SFV)\s*=",RegexOptions.IgnoreCase);
        }
        private static bool IsHfbRemoval(string text)
        {
            return ContainsAny(text,"屏障","HFB","barrier")&&ContainsAny(text,"删除","清除","移除","去掉","remove","delete","clear");
        }
        private static Dictionary<string,object> ParameterQueryArgs(string text)
        {
            var args=new Dictionary<string,object>();
            if(ContainsAny(text,"迭代次数","最大迭代","maxit","maximum iterations"))args["name"]="MAXIT";
            else if(ContainsAny(text,"行数","number of rows"))args["name"]="NUMROW";
            else if(ContainsAny(text,"列数","number of columns"))args["name"]="NUMCOL";
            else if(ContainsAny(text,"层数","number of layers"))args["name"]="NUMLYR";
            else if(ContainsAny(text,"长度单位","length unit"))args["name"]="DIMUNIT";
            else if(ContainsAny(text,"时间单位","time unit"))args["name"]="TIMEUNIT";
            if(args.Count==0)
            {
                var aliases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase)
                {
                    {"模拟方法","SIMMTHD"},{"模拟类型","SIMTYPE"},{"层间导水方式","INTBLKM"},{"求解器","ISOLVE"},
                    {"阻尼系数","DAMP"},{"水头收敛阈值","HCLOSE"},{"残差收敛阈值","RCLOSE"},{"加速因子","LAMBDA"},
                    {"无流单元水头标志值","HNOFLO"},{"干湿转换开关","IWDFLG"},{"复湿系数","WETFCT"},
                    {"复湿迭代间隔","IWETIT"},{"复湿水头计算方式","IHDWET"},{"分区统计开关","IREGSTA"},
                    {"多时间步长开关","IMULTD"},{"时间步长数量","NUMTD"},{"网格原点X","XSTCORD"},{"网格原点Y","YSTCORD"},
                    {"松弛开关","IRELAX"},{"松弛参数","IRELAX"},{"松弛迭代次数","NITER"},
                    {"定水头单元流量计算","ICHFLG"},{"复湿水头算法","IHDWET"},
                    {"水头变化权重","THETA"},{"水头权重","THETA"},{"流量变化权重","GAMMA"},
                    {"松弛系数","AKAPPA"},{"网格原点 X","XSTCORD"},{"网格原点 Y","YSTCORD"}
                };
                foreach(var pair in aliases)if(ContainsAny(text,pair.Key)){args["name"]=pair.Value;break;}
                if(args.Count==0)
                {
                    foreach(var name in new[]{"XSTCORD","YSTCORD","INTBLKM","SIMTYPE","SIMMTHD","LAMBDA","ISOLVE","DAMP","HCLOSE","RCLOSE","IRELAX","THETA","GAMMA","AKAPPA","NITER","HNOFLO","ICHFLG","IWDFLG","WETFCT","IWETIT","IHDWET","IREGSTA","IMULTD","NUMTD"})
                        if(HasTerm(text,name)){args["name"]=name;break;}
                }
            }
            return args;
        }
        private static Dictionary<string,object> GridArgs(string text,Dictionary<string,object> updates)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            foreach(var pair in new[]{new[]{"NUMROW","rows"},new[]{"NUMCOL","cols"},new[]{"NUMLYR","layers"}})
                if(updates.ContainsKey(pair[0]))args[pair[1]]=updates[pair[0]];
            GridInteger(text,@"(\d+)\s*行",args,"rows");
            GridInteger(text,@"(\d+)\s*列",args,"cols");
            GridInteger(text,@"(\d+)\s*层",args,"layers");
            GridInteger(text,@"(?:rows?|行数)\s*(?:设置|设|改|调整)?\s*(?:为|是|成|到|=|:|to)?\s*(\d+)",args,"rows");
            GridInteger(text,@"(?:cols?|columns?|列数)\s*(?:设置|设|改|调整)?\s*(?:为|是|成|到|=|:|to)?\s*(\d+)",args,"cols");
            GridInteger(text,@"(?:layers?|层数)\s*(?:设置|设|改|调整)?\s*(?:为|是|成|到|=|:|to)?\s*(\d+)",args,"layers");
            GridNumber(text,@"(?:total_length|总长|东西长度|网格长度|length)\s*(?:为|是|=|:|：)?\s*(-?\d+(?:\.\d+)?)",args,"total_length");
            GridNumber(text,@"(?:total_width|总宽|南北宽度|网格宽度|width)\s*(?:为|是|=|:|：)?\s*(-?\d+(?:\.\d+)?)",args,"total_width");
            GridNumber(text,@"(?:origin_x|起点x|左上角x|x坐标|\bx\b)\s*(?:为|是|=|:|：)?\s*(-?\d+(?:\.\d+)?)",args,"origin_x");
            GridNumber(text,@"(?:origin_y|起点y|左上角y|y坐标|\by\b)\s*(?:为|是|=|:|：)?\s*(-?\d+(?:\.\d+)?)",args,"origin_y");
            GridNumber(text,@"(?:angle|旋转角度|旋转角)\s*(?:为|是|=|:|：)?\s*(-?\d+(?:\.\d+)?)",args,"angle");
            GridInteger(text,@"(?:wkid|epsg|坐标系编号)\s*(?:为|是|=|:|：)?\s*(\d+)",args,"wkid");
            var prj=LastMatch(text,@"[""']([^""']+\.prj)[""']",RegexOptions.IgnoreCase);
            if(prj.Success)args["prj_path"]=prj.Groups[1].Value;
            foreach(var name in new[]{"row_spacings","col_spacings"})
            {
                var match=LastMatch(text,@"(?<![A-Za-z])"+name+@"\s*=\s*\[([^\]]+)\]",RegexOptions.IgnoreCase);
                if(!match.Success)match=LastMatch(text,name=="row_spacings"?@"(?:各行宽度|各行间距|行宽列表)\s*(?:为|是|:|：)?\s*([0-9.,，、;；\s]+)":@"(?:各列长度|各列间距|列宽列表)\s*(?:为|是|:|：)?\s*([0-9.,，、;；\s]+)",RegexOptions.IgnoreCase);
                if(!match.Success)continue;
                var parts=match.Groups[1].Value.Split(new[]{',','，','、',';','；'},StringSplitOptions.RemoveEmptyEntries);
                var numbers=new List<double>();double number;
                foreach(var part in parts)if(double.TryParse(part.Trim(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out number))numbers.Add(number);
                if(numbers.Count==parts.Length&&numbers.Count>0)args[name]=numbers.ToArray();
            }
            return args;
        }
        private static void GridInteger(string text,string pattern,Dictionary<string,object> args,string key)
        {
            var match=LastMatch(text,pattern,RegexOptions.IgnoreCase);int value;
            if(match.Success&&int.TryParse(match.Groups[1].Value,out value))args[key]=value;
        }
        private static void GridNumber(string text,string pattern,Dictionary<string,object> args,string key)
        {
            var match=LastMatch(text,pattern,RegexOptions.IgnoreCase);double value;
            if(match.Success&&double.TryParse(match.Groups[1].Value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out value))args[key]=value;
        }
        private static Dictionary<string,object> GridPropertyArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var aliases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase)
            {
                {"KX","KX"},{"KY","KY"},{"KZ","KZ"},{"水平渗透系数","KX"},{"X方向渗透系数","KX"},{"Y方向渗透系数","KY"},{"垂向渗透系数","KZ"},{"垂直渗透系数","KZ"},{"垂向水力传导系数","KZ"},{"vertical hydraulic conductivity","KZ"},{"vertical permeability","KZ"},{"给水度","SC2"},{"specific yield","SC2"},{"贮水系数","SC1"},{"储水系数","SC1"},{"比贮水量","SC1"},{"specific storage","SC1"},{"storage coefficient","SC1"},{"初始水头","SHEAD"},{"起始水头","SHEAD"},{"starting head","SHEAD"},
                {"TRANSM","TRANSM"},{"VCONT","VCONT"},{"SC1","SC1"},{"SC2","SC2"},
                {"导水系数","TRANSM"},{"transmissivity","TRANSM"},{"垂向渗漏系数","VCONT"},{"vertical leakance","VCONT"},
                {"干湿转换阈值","WETDRY"},{"干湿转换系数","WETDRY"},{"drying rewetting threshold","WETDRY"},
                {"活动单元标志","IBOUND"},{"有效网格标志","IBOUND"},{"active cell flag","IBOUND"},
                {"WETDRY","WETDRY"},{"IBOUND","IBOUND"},{"VKCB","VKCB"},{"TKCB","TKCB"}
            };
            string field=null;var latest=-1;
            foreach(var pair in aliases){var at=LastTermIndex(text,pair.Key);if(at>latest){latest=at;field=pair.Value;}}
            if(field==null)return args;
            args["field"]=field;int index;
            if(TryIndex(text,"层","layer",out index))args["layer"]=index;
            if(TryIndex(text,"行","row",out index))args["row"]=index;
            if(TryIndex(text,"列","col(?:umn)?",out index))args["col"]=index;
            double value;
            if(TryNamedNumber(text,new[]{field,"数值","值","value","设为","设置为","改为","改成","to"},out value))args["value"]=value;
            return args;
        }
        private static Dictionary<string,object> BoundaryConfigurationArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            if(IsOptions(text)&&IsReadOnlyQuestion(text)&&!HasFeatureWriteIntent(text))return args;
            if(!ContainsAny(text,"启用","禁用","开启","关闭","计算方式","设置方式","最上层","指定层","分段数","是否启用","enabled","disabled","enable","disable","calculation mode","mode="))return args;
            var aliases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase)
            {
                {"补给","RCH"},{"recharge","RCH"},{"RCH","RCH"},{"井","WEL"},{"well","WEL"},{"wells","WEL"},{"WEL","WEL"},
                {"排水","DRN"},{"drain","DRN"},{"DRN","DRN"},{"河流","RIV"},{"river","RIV"},{"RIV","RIV"},{"蒸发","EVT"},{"evaporation","EVT"},{"EVT","EVT"},
                {"定水头","SHB"},{"specified head","SHB"},{"SHB","SHB"},{"通用水头","GHB"},{"general head","GHB"},{"GHB","GHB"},
                {"屏障","HFB"},{"barrier","HFB"},{"HFB","HFB"},{"季节河","STR"},{"stream","STR"},{"STR","STR"},{"水库","RES"},{"reservoir","RES"},{"RES","RES"},
                {"湖泊","LAK"},{"lake","LAK"},{"LAK","LAK"},{"夹层","IBS"},{"interbed","IBS"},{"IBS","IBS"},{"沉降","SUB"},{"subsidence","SUB"},{"SUB","SUB"}
            };
            string boundary=null;var latest=-1;
            foreach(var pair in aliases){var at=LastTermIndex(text,pair.Key);if(at>latest){latest=at;boundary=pair.Value;}}
            if(boundary==null)return args;
            args["boundary"]=boundary;int period;
            if(TryIndex(text,"期","period",out period))args["period"]=period;
            var allPeriods=!args.ContainsKey("period")&&ContainsAny(text,"全部应力期","所有应力期","每个应力期","各个应力期","全部期间","所有期间","所有期","全部期","各期","全期","all periods","every period");
            if(allPeriods)args["all_periods"]=true;
            if(IsReadOnlyQuestion(text)&&!HasFeatureWriteIntent(text))return args;
            var disabling=ContainsAny(text,"禁用","关闭","disable","turn off");
            var enabling=ContainsAny(text,"启用","开启","enable","turn on");
            if(disabling||enabling)
            {
                var value=!disabling;
                if(args.ContainsKey("period")||allPeriods){args["period_enabled"]=value;if(value)args["enabled"]=true;}
                else args["enabled"]=value;
            }
            var mode=LastMatch(text,@"(?:mode|方式)\s*[=:：]?\s*([12])",RegexOptions.IgnoreCase);
            if(mode.Success)args["mode"]=int.Parse(mode.Groups[1].Value);
            else if(ContainsAny(text,"最上层有效","最上层有效网格","topmost active"))args["mode"]=2;
            else if(ContainsAny(text,"指定层","specified layer"))args["mode"]=1;
            var segments=LastMatch(text,@"(?:evt_num_segments|分段数|蒸发分段)\s*(?:为|是|=|:|：)?\s*(\d+)",RegexOptions.IgnoreCase);
            if(segments.Success)args["evt_num_segments"]=int.Parse(segments.Groups[1].Value);
            return args;
        }
        private static Dictionary<string,object> LakeModelArgs(string text,bool readOnly)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            if(!ContainsAny(text,"湖泊")&&!HasTerm(text,"lake")&&!HasTerm(text,"LAK"))return args;
            if(ContainsAny(text,"导入","import",".out","输出文件","output file","导出","export"))return args;
            var id=LastMatch(text,@"(?:第\s*(\d+)\s*个?湖泊|湖泊\s*(?:编号|id)?\s*[=:：]?\s*(\d+)|\b(?:lake_id|lake)\s*[=:：]?\s*(\d+))",RegexOptions.IgnoreCase);
            if(id.Success)
            {
                for(var group=1;group<=3;group++)if(id.Groups[group].Success){args["lake_id"]=int.Parse(id.Groups[group].Value);break;}
            }
            int index;
            if(TryIndex(text,"期","period",out index))args["period"]=index;
            if(TryIndex(text,"层","layer",out index))args["layer"]=index;
            if(TryIndex(text,"行","row",out index))args["row"]=index;
            if(TryIndex(text,"列","col(?:umn)?",out index))args["col"]=index;
            if(args.ContainsKey("period")&&(args.ContainsKey("layer")||args.ContainsKey("row")||args.ContainsKey("col")))args["mixed_scope"]=true;
            var values=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var groups=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var aliases=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase)
            {
                {"STRID",new[]{"STRID","关联河段编号"}},{"DIVSID",new[]{"DIVSID","分流河段编号"}},{"DIVSAT",new[]{"DIVSAT","分流位置编号"}},
                {"BETA",new[]{"BETA","湖泊BETA系数"}},{"INIHLEV",new[]{"INIHLEV","初始湖水位"}},{"DEADHLEV",new[]{"DEADHLEV","死水位"}},
                {"EVEXP",new[]{"EVEXP","湖泊蒸发指数"}},{"EVMAXD",new[]{"EVMAXD","最大蒸发深度"}},{"STRBED",new[]{"STRBED","关联河床高程"}},
                {"STRWDT",new[]{"STRWDT","关联河道宽度"}},{"STRNDC",new[]{"STRNDC","关联河床导水系数"}},{"STRSLP",new[]{"STRSLP","关联河床坡度"}},
                {"PCP",new[]{"PCP","湖泊降水量"}},{"RNFCOF",new[]{"RNFCOF","湖泊径流系数"}},{"PRHCOF",new[]{"PRHCOF","湖泊降水系数"}},
                {"ET0",new[]{"ET0","湖泊参考蒸散发"}},{"EVWBCOF",new[]{"EVWBCOF","湖泊蒸发水量系数"}},{"GEVCOF",new[]{"GEVCOF","湖泊地下水蒸发系数"}},
                {"WATDIV",new[]{"WATDIV","湖泊引水量"}},{"WATUSE",new[]{"WATUSE","湖泊用水量"}},
                {"BTM",new[]{"BTM","湖底高程","湖底","底板"}},{"LNK",new[]{"LNK","湖底连通系数"}},
                {"SC1",new[]{"SC1","湖泊SC1系数"}},{"SC2",new[]{"SC2","湖泊SC2系数"}}
            };
            foreach(var pair in aliases)
            {
                double number;if(!TryNamedNumber(text,pair.Value,out number))continue;
                values[pair.Key]=number;
                groups.Add(new[]{"BTM","LNK","SC1","SC2"}.Contains(pair.Key)?"cell":
                    new[]{"PCP","RNFCOF","PRHCOF","ET0","EVWBCOF","GEVCOF","WATDIV","WATUSE"}.Contains(pair.Key)?"period":"control");
            }
            args["values"]=values;
            if(readOnly)
            {
                if(ContainsAny(text,"湖泊列表","有哪些湖泊","所有湖泊","全部湖泊","list lakes","all lakes"))args["include_lakes"]=true;
                if(!args.ContainsKey("lake_id")&&!args.ContainsKey("include_lakes")&&ContainsAny(text,"有哪些","有什么","如何","怎么","what","how"))return new Dictionary<string,object>();
                if(ContainsAny(text,"各期","全部期","所有期","各单元","全部单元","所有单元","湖泊列表","list periods","list cells","all periods","all cells"))args["include_rows"]=true;
                var pageSize=LastMatch(text,@"(?:limit|每页|前)\s*[=:：]?\s*(\d+)",RegexOptions.IgnoreCase);
                int pagingNumber;if(pageSize.Success&&int.TryParse(pageSize.Groups[1].Value,out pagingNumber))args["limit"]=pagingNumber;
                var pageOffset=LastMatch(text,@"(?:offset|偏移)\s*[=:：]?\s*(\d+)",RegexOptions.IgnoreCase);
                if(pageOffset.Success&&int.TryParse(pageOffset.Groups[1].Value,out pagingNumber))args["offset"]=pagingNumber;
                return args;
            }
            var createLake=ContainsAny(text,"创建","新建","添加")||HasTerm(text,"create")||HasTerm(text,"add");
            var deleteLake=ContainsAny(text,"删除","移除","删掉","remove","delete")&&!args.ContainsKey("period")&&
                !args.ContainsKey("layer")&&!args.ContainsKey("row")&&!args.ContainsKey("col")&&!ContainsAny(text,"单元","网格","cell");
            var periodToggle=args.ContainsKey("period")&&ContainsAny(text,"启用","禁用","开启","关闭","enable","disable");
            var removeLakeCell=ContainsAny(text,"删除","移除","remove")&&
                (ContainsAny(text,"单元","网格","cell")||(args.ContainsKey("layer")&&args.ContainsKey("row")&&args.ContainsKey("col")));
            if(!HasFeatureWriteIntent(text)&&!periodToggle&&!createLake&&!deleteLake&&!removeLakeCell)return new Dictionary<string,object>();
            if(groups.Count>1)args["mixed_fields"]=true;
            var explicitOperation=LastMatch(text,@"(?:operation|操作)\s*[=:：]\s*(create|delete|control|period|disable_period|cell|remove_cell)",RegexOptions.IgnoreCase);
            if(explicitOperation.Success)args["operation"]=explicitOperation.Groups[1].Value.ToLowerInvariant();
            else if(periodToggle&&ContainsAny(text,"禁用","关闭","disable"))args["operation"]="disable_period";
            else if(removeLakeCell)args["operation"]="remove_cell";
            else if(deleteLake)args["operation"]="delete";
            else if(createLake)args["operation"]="create";
            else if(periodToggle)args["operation"]="period";
            else if(groups.Count==1)args["operation"]=groups.First();
            else if(ContainsAny(text,"控制参数","湖泊参数","lake control"))args["operation"]="control";
            else if(args.ContainsKey("period")||ContainsAny(text,"应力期","期间","lake period"))args["operation"]="period";
            else if(args.ContainsKey("layer")||args.ContainsKey("row")||args.ContainsKey("col"))args["operation"]="cell";
            return args;
        }
        private static Dictionary<string,object> ReservoirModelArgs(string text,bool readOnly)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            if(!ContainsAny(text,"水库")&&!HasTerm(text,"reservoir")&&!HasTerm(text,"RES"))return args;
            if(ContainsAny(text,"导入","import",".out","输出文件","output file","导出","export"))return args;
            var id=LastMatch(text,@"(?:第\s*(\d+)\s*个?水库|水库\s*(?:编号|id)?\s*[=:：]?\s*(\d+)|\b(?:reservoir_id|reservoir)\s*[=:：]?\s*(\d+))",RegexOptions.IgnoreCase);
            if(id.Success)
            {
                for(var group=1;group<=3;group++)if(id.Groups[group].Success){args["reservoir_id"]=int.Parse(id.Groups[group].Value);break;}
            }
            int index;
            if(TryIndex(text,"期","period",out index))args["period"]=index;
            if(TryIndex(text,"层","layer",out index))args["layer"]=index;
            if(TryIndex(text,"行","row",out index))args["row"]=index;
            if(TryIndex(text,"列","col(?:umn)?",out index))args["col"]=index;
            if(args.ContainsKey("period")&&(args.ContainsKey("layer")||args.ContainsKey("row")||args.ContainsKey("col")))args["mixed_scope"]=true;
            var values=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var groups=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var aliases=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase)
            {
                {"EVEXP",new[]{"EVEXP","水库蒸发指数"}},{"EVMAXD",new[]{"EVMAXD","水库最大蒸发深度"}},{"NUMPT",new[]{"NUMPT","水位库容曲线点数"}},
                {"SHEAD",new[]{"SHEAD","期初水位","水库期初水位"}},{"EHEAD",new[]{"EHEAD","期末水位","水库期末水位"}},
                {"RCHRG",new[]{"RCHRG","水库补给量"}},{"GEVT",new[]{"GEVT","水库蒸发量"}},
                {"BTM",new[]{"BTM","库底高程","水库底板高程"}},{"BVK",new[]{"BVK","库底垂向渗透系数"}},{"BTK",new[]{"BTK","库底厚度"}}
            };
            foreach(var pair in aliases)
            {
                double number;if(!TryNamedNumber(text,pair.Value,out number))continue;
                values[pair.Key]=number;
                groups.Add(new[]{"BTM","BVK","BTK"}.Contains(pair.Key)?"cell":
                    new[]{"SHEAD","EHEAD","RCHRG","GEVT"}.Contains(pair.Key)?"period":"control");
            }
            args["values"]=values;
            if(readOnly)
            {
                if(ContainsAny(text,"水库列表","有哪些水库","所有水库","全部水库","list reservoirs","all reservoirs"))args["include_reservoirs"]=true;
                if(!args.ContainsKey("reservoir_id")&&!args.ContainsKey("include_reservoirs")&&ContainsAny(text,"有哪些","有什么","如何","怎么","what","how"))return new Dictionary<string,object>();
                if(ContainsAny(text,"各期","全部期","所有期","各单元","全部单元","所有单元","水库列表","list periods","list cells","all periods","all cells"))args["include_rows"]=true;
                var pageSize=LastMatch(text,@"(?:limit|每页|前)\s*[=:：]?\s*(\d+)",RegexOptions.IgnoreCase);
                int pagingNumber;if(pageSize.Success&&int.TryParse(pageSize.Groups[1].Value,out pagingNumber))args["limit"]=pagingNumber;
                var pageOffset=LastMatch(text,@"(?:offset|偏移)\s*[=:：]?\s*(\d+)",RegexOptions.IgnoreCase);
                if(pageOffset.Success&&int.TryParse(pageOffset.Groups[1].Value,out pagingNumber))args["offset"]=pagingNumber;
                return args;
            }
            var createReservoir=ContainsAny(text,"创建","新建","添加")||HasTerm(text,"create")||HasTerm(text,"add");
            var deleteReservoir=ContainsAny(text,"删除","移除","删掉","remove","delete")&&!args.ContainsKey("period")&&
                !args.ContainsKey("layer")&&!args.ContainsKey("row")&&!args.ContainsKey("col")&&!ContainsAny(text,"单元","网格","cell");
            var periodToggle=args.ContainsKey("period")&&ContainsAny(text,"启用","禁用","开启","关闭","enable","disable");
            var removeReservoirCell=ContainsAny(text,"删除","移除","remove")&&
                (ContainsAny(text,"单元","网格","cell")||(args.ContainsKey("layer")&&args.ContainsKey("row")&&args.ContainsKey("col")));
            if(!HasFeatureWriteIntent(text)&&!periodToggle&&!createReservoir&&!deleteReservoir&&!removeReservoirCell)return new Dictionary<string,object>();
            if(groups.Count>1)args["mixed_fields"]=true;
            var explicitOperation=LastMatch(text,@"(?:operation|操作)\s*[=:：]\s*(create|delete|control|period|disable_period|cell|remove_cell)",RegexOptions.IgnoreCase);
            if(explicitOperation.Success)args["operation"]=explicitOperation.Groups[1].Value.ToLowerInvariant();
            else if(periodToggle&&ContainsAny(text,"禁用","关闭","disable"))args["operation"]="disable_period";
            else if(removeReservoirCell)args["operation"]="remove_cell";
            else if(deleteReservoir)args["operation"]="delete";
            else if(createReservoir)args["operation"]="create";
            else if(periodToggle)args["operation"]="period";
            else if(groups.Count==1)args["operation"]=groups.First();
            else if(ContainsAny(text,"控制参数","水库参数","reservoir control"))args["operation"]="control";
            else if(args.ContainsKey("period")||ContainsAny(text,"应力期","期间","reservoir period"))args["operation"]="period";
            else if(args.ContainsKey("layer")||args.ContainsKey("row")||args.ContainsKey("col"))args["operation"]="cell";
            return args;
        }
        private static Dictionary<string,object> StreamModelArgs(string text,bool readOnly)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            if(!ContainsAny(text,"季节河","季节性河流")&&!HasTerm(text,"stream")&&!HasTerm(text,"STR"))return args;
            if(ContainsAny(text,"导入","import",".out","输出文件","output file","导出","export"))return args;
            var id=LastMatch(text,@"(?:第\s*(\d+)\s*(?:个|段)?(?:季节河|季节性河流)(?:河段)?|(?:季节河|季节性河流)(?:河段)?\s*(?:编号|id)?\s*[=:：]?\s*(\d+)|\b(?:segment_id|stream(?:\s+segment)?)\s*[=:：]?\s*(\d+))",RegexOptions.IgnoreCase);
            if(id.Success)
            {
                for(var group=1;group<=3;group++)if(id.Groups[group].Success){args["segment_id"]=int.Parse(id.Groups[group].Value);break;}
            }
            int index;
            if(TryIndex(text,"期","period",out index))args["period"]=index;
            if(TryIndex(text,"层","layer",out index))args["layer"]=index;
            if(TryIndex(text,"行","row",out index))args["row"]=index;
            if(TryIndex(text,"列","col(?:umn)?",out index))args["col"]=index;
            if(args.ContainsKey("period")&&(args.ContainsKey("layer")||args.ContainsKey("row")||args.ContainsKey("col")))args["mixed_scope"]=true;
            var values=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var groups=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var drainageArea=ContainsAny(text,"排水区","排水区域","drainage area");
            var waterUseArea=ContainsAny(text,"用水区","用水区域","water use area");
            var aliases=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase)
            {
                {"NEXTID",new[]{"NEXTID","下游河段编号"}},{"NEXTAT",new[]{"NEXTAT","下游连接位置选项"}},
                {"DIVSID",new[]{"DIVSID","分流河段编号"}},{"DIVSAT",new[]{"DIVSAT","分流连接位置选项"}},
                {"DIVTPOPT",new[]{"DIVTPOPT","分流方式选项"}},{"WUTPOPT",new[]{"WUTPOPT","用水方式选项"}},
                {"WUREGID",new[]{"WUREGID","用水区域编号"}},{"WUBKOPT",new[]{"WUBKOPT","用水回归选项WUBKOPT"}},
                {"DRNOPT",new[]{"DRNOPT","排水选项"}},
                {"HCALOPT",new[]{"HCALOPT","水位计算选项"}},{"USLEV",new[]{"USLEV","上游起始水位"}},
                {"UELEV",new[]{"UELEV","上游结束水位"}},{"DSLEV",new[]{"DSLEV","下游起始水位"}},
                {"DELEV",new[]{"DELEV",drainageArea?"排水高程":"下游结束水位"}},
                {"WATPNT",new[]{"WATPNT","点位入流WATPNT"}},{"WATWAY",new[]{"WATWAY","沿程入流WATWAY"}},
                {"WATDIV",new[]{"WATDIV","分流量"}},{"WATUSE",new[]{"WATUSE","用水量"}},
                {"EVRATE",new[]{"EVRATE","蒸发速率"}},{"RCHCOE",new[]{"RCHCOE","补给系数RCHCOE"}},
                {"WBKCOE",new[]{"WBKCOE","水量系数WBKCOE"}},
                {"CELLID",new[]{"CELLID","河道单元编号"}},{"LEN",new[]{"LEN","河道单元长度"}},
                {"BTM",new[]{"BTM","河床底高程","河道底板","底板"}},{"BWDT",new[]{"BWDT","河道宽度"}},
                {"SIZH1",new[]{"SIZH1","横断面尺寸1"}},{"SIZH2",new[]{"SIZH2","横断面尺寸2"}},
                {"BVK",new[]{"BVK","河床垂向渗透系数"}},{"BTK",new[]{"BTK","河床厚度"}},
                {"SLP",new[]{"SLP","河床坡度"}},{"NDC",new[]{"NDC","河道NDC参数"}},
                {"RATIO",new[]{"RATIO","用水比例"}},{"COND",new[]{"COND","排水导水系数"}}
            };
            foreach(var pair in aliases)
            {
                double number;if(!TryNamedNumber(text,pair.Value,out number))continue;
                values[pair.Key]=number;
                groups.Add(pair.Key=="RATIO"?"water_use":pair.Key=="COND"||(pair.Key=="DELEV"&&drainageArea)?"drainage":
                    new[]{"CELLID","LEN","BTM","BWDT","SIZH1","SIZH2","BVK","BTK","SLP","NDC"}.Contains(pair.Key)?"cell":
                    new[]{"HCALOPT","USLEV","UELEV","DSLEV","DELEV","WATPNT","WATWAY","WATDIV","WATUSE","EVRATE","RCHCOE","WBKCOE"}.Contains(pair.Key)?"period":"control");
            }
            args["values"]=values;
            if(readOnly)
            {
                if(ContainsAny(text,"季节河列表","有哪些季节河","所有季节河","全部季节河","季节性河流列表","list streams","all streams"))args["include_segments"]=true;
                if(!args.ContainsKey("segment_id")&&!args.ContainsKey("include_segments")&&ContainsAny(text,"有哪些","有什么","如何","怎么","what","how"))return new Dictionary<string,object>();
                if(ContainsAny(text,"各期","全部期","所有期","各单元","全部单元","所有单元","季节河列表","用水区","排水区","list periods","list cells","all periods","all cells"))args["include_rows"]=true;
                var pageSize=LastMatch(text,@"(?:limit|每页|前)\s*[=:：]?\s*(\d+)",RegexOptions.IgnoreCase);
                int pagingNumber;if(pageSize.Success&&int.TryParse(pageSize.Groups[1].Value,out pagingNumber))args["limit"]=pagingNumber;
                var pageOffset=LastMatch(text,@"(?:offset|偏移)\s*[=:：]?\s*(\d+)",RegexOptions.IgnoreCase);
                if(pageOffset.Success&&int.TryParse(pageOffset.Groups[1].Value,out pagingNumber))args["offset"]=pagingNumber;
                return args;
            }
            var createStream=ContainsAny(text,"创建","新建","添加")||HasTerm(text,"create")||HasTerm(text,"add");
            var deleteStream=ContainsAny(text,"删除","移除","删掉","remove","delete")&&!args.ContainsKey("period")&&
                !args.ContainsKey("layer")&&!args.ContainsKey("row")&&!args.ContainsKey("col")&&!ContainsAny(text,"单元","网格","cell");
            var periodToggle=args.ContainsKey("period")&&ContainsAny(text,"启用","禁用","开启","关闭","enable","disable");
            var removeStreamCell=ContainsAny(text,"删除","移除","remove")&&!drainageArea&&!waterUseArea&&
                (ContainsAny(text,"单元","网格","cell")||(args.ContainsKey("layer")&&args.ContainsKey("row")&&args.ContainsKey("col")));
            var removeStreamArea=ContainsAny(text,"删除","移除","remove")&&(drainageArea||waterUseArea);
            if(!HasFeatureWriteIntent(text)&&!periodToggle&&!createStream&&!deleteStream&&!removeStreamCell&&!removeStreamArea)return new Dictionary<string,object>();
            if(groups.Count>1)args["mixed_fields"]=true;
            var explicitOperation=LastMatch(text,@"(?:operation|操作)\s*[=:：]\s*(create|delete|control|period|disable_period|cell|remove_cell|water_use|remove_water_use|drainage|remove_drainage)",RegexOptions.IgnoreCase);
            if(explicitOperation.Success)args["operation"]=explicitOperation.Groups[1].Value.ToLowerInvariant();
            else if(periodToggle&&ContainsAny(text,"禁用","关闭","disable"))args["operation"]="disable_period";
            else if(ContainsAny(text,"删除","移除","remove")&&waterUseArea)args["operation"]="remove_water_use";
            else if(ContainsAny(text,"删除","移除","remove")&&drainageArea)args["operation"]="remove_drainage";
            else if(removeStreamCell)args["operation"]="remove_cell";
            else if(deleteStream)args["operation"]="delete";
            else if(createStream)args["operation"]="create";
            else if(periodToggle)args["operation"]="period";
            else if(groups.Count==1)args["operation"]=groups.First();
            else if(waterUseArea)args["operation"]="water_use";
            else if(drainageArea)args["operation"]="drainage";
            else if(ContainsAny(text,"控制参数","季节河参数","stream control"))args["operation"]="control";
            else if(args.ContainsKey("period")||ContainsAny(text,"应力期","期间","stream period"))args["operation"]="period";
            else if(args.ContainsKey("layer")||args.ContainsKey("row")||args.ContainsKey("col"))args["operation"]="cell";
            return args;
        }
        private static Dictionary<string,object> IbsModelArgs(string text,bool readOnly)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            if(!ContainsAny(text,"夹层","层间贮水")&&!HasTerm(text,"IBS")&&!ContainsAny(text,"interbed storage"))return args;
            if(ContainsAny(text,"导入","import",".out","输出文件","output file","导出","export"))return args;
            int index;
            if(TryIndex(text,"层","layer",out index))args["layer"]=index;
            if(TryIndex(text,"行","row",out index))args["row"]=index;
            if(TryIndex(text,"列","col(?:umn)?",out index))args["col"]=index;
            if(TryIndex(text,"期","period",out index))args["invalid_period"]=index;
            var values=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var aliases=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase)
            {
                {"HC",new[]{"HC","预固结水头","夹层HC参数"}},
                {"SFE",new[]{"SFE","弹性骨架贮水系数","夹层SFE参数"}},
                {"SFV",new[]{"SFV","非弹性骨架贮水系数","夹层SFV参数"}},
                {"COM",new[]{"COM","初始压密量","夹层COM参数"}}
            };
            foreach(var pair in aliases)
            {
                double number;if(TryNamedNumber(text,pair.Value,out number))values[pair.Key]=number;
            }
            args["values"]=values;
            if(readOnly)
            {
                if(!args.ContainsKey("layer")&&!args.ContainsKey("row")&&!args.ContainsKey("col")&&
                    ContainsAny(text,"如何","怎么","设置方式","what","how","原理"))return new Dictionary<string,object>();
                if(ContainsAny(text,"全部单元","所有单元","夹层分布","各单元","all cells","list cells","distribution"))args["include_rows"]=true;
                if(ContainsAny(text,"夹层单元数量","多少个夹层","how many IBS","IBS cell count"))args["count_only"]=true;
                var pageSize=LastMatch(text,@"(?:limit|每页|前)\s*[=:：]?\s*(\d+)",RegexOptions.IgnoreCase);
                int page;if(pageSize.Success&&int.TryParse(pageSize.Groups[1].Value,out page))args["limit"]=page;
                var pageOffset=LastMatch(text,@"(?:offset|偏移)\s*[=:：]?\s*(\d+)",RegexOptions.IgnoreCase);
                if(pageOffset.Success&&int.TryParse(pageOffset.Groups[1].Value,out page))args["offset"]=page;
                return args;
            }
            var remove=ContainsAny(text,"删除","移除","清除","remove","delete");
            if(!HasFeatureWriteIntent(text)&&!remove)return new Dictionary<string,object>();
            args["operation"]=remove?"remove_cell":"cell";
            return args;
        }
        private static Dictionary<string,object> SubModelArgs(string text,bool readOnly)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            if(!ContainsAny(text,"地面沉降","沉降","subsidence")&&!HasTerm(text,"SUB"))return args;
            if(ContainsAny(text,".out","输出文件","output file","导出","export","SUB.out","沉降结果","沉降输出"))return args;
            var noDelay=ContainsAny(text,"无延迟","非延迟","non-delayed","no delay","no-delay","non delay","NNDB","INDB","SubNoDelay");
            var delay=ContainsAny(text,"有延迟","延迟","delayed","delay","NDB","IDB","SubDelay")&&!noDelay;
            var media=ContainsAny(text,"介质带","介质区","media zone","media tape","media band","SubMz","MZVK","MZSFE","MZSFV","IMZ")&&!noDelay&&!delay;
            var controlCue=ContainsAny(text,"控制参数","control parameter","control settings","SubCtrlPars");
            var layerCue=ContainsAny(text,"层位","所在层","对应层","system layer","interbed layer","SubNoDelayLayer","SubDelayLayer");
            var cellCue=ContainsAny(text,"网格","单元","cell","grid","SubNoDelayGrid","SubDelayGrid");
            var values=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var control=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase)
            {
                {"NNDB",new[]{"NNDB","无延迟夹层体数量","无延迟系统数量","non-delayed interbeds","no-delay systems"}},
                {"NDB",new[]{"NDB","有延迟夹层体数量","延迟系统数量","delayed interbeds","delay systems"}},
                {"NMZ",new[]{"NMZ","介质带数量","media zone count","number of media zones"}},
                {"NN",new[]{"NN","半厚度离散点数","夹层半厚度离散点数","half-thickness nodes"}},
                {"ACC",new[]{"ACC","模拟加速参数","acceleration factor"}},
                {"ITMIN",new[]{"ITMIN","最小迭代次数","minimum iterations"}},
                {"DSHOPT",new[]{"DSHOPT","初始水头选项","initial head option"}}
            };
            var mediaFields=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase)
            {
                {"MZVK",new[]{"MZVK","介质带垂向渗透系数","介质带垂直渗透系数","media vertical K","vertical K"}},
                {"MZSFE",new[]{"MZSFE","介质带弹性贮水系数","media elastic Ss","elastic Ss"}},
                {"MZSFV",new[]{"MZSFV","介质带非弹性贮水系数","media inelastic Ss","inelastic Ss"}}
            };
            var noDelayFields=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase)
            {
                {"HC",new[]{"HC","无延迟预固结水头","no-delay preconsolidation head"}},
                {"SFE",new[]{"SFE","无延迟弹性骨架贮水系数","no-delay elastic storage"}},
                {"SFV",new[]{"SFV","无延迟非弹性骨架贮水系数","no-delay inelastic storage"}},
                {"COM",new[]{"COM","无延迟初始压密量","no-delay initial compaction"}}
            };
            var delayFields=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase)
            {
                {"RNB",new[]{"RNB","延迟夹层数","delayed interbed count"}},
                {"DSH",new[]{"DSH","延迟初始水头","delayed initial head"}},
                {"DHC",new[]{"DHC","延迟预固结水头","delayed preconsolidation head"}},
                {"DCOM",new[]{"DCOM","延迟初始压密量","delayed initial compaction"}},
                {"DZ",new[]{"DZ","延迟夹层厚度","delayed thickness"}},
                {"IMZ",new[]{"IMZ","介质带编号","介质带 ID","media zone id"}}
            };
            var groupCount=0;string fieldGroup=null;
            foreach(var entry in new[]{new KeyValuePair<string,Dictionary<string,string[]>>("control",control),new KeyValuePair<string,Dictionary<string,string[]>>("media",mediaFields),new KeyValuePair<string,Dictionary<string,string[]>>("no_delay_cell",noDelayFields),new KeyValuePair<string,Dictionary<string,string[]>>("delay_cell",delayFields)})
            {
                var matched=false;
                foreach(var pair in entry.Value)
                {
                    double number;if(pair.Key=="IMZ"&&media)continue;
                    if(TryNamedNumber(text,pair.Value,out number)){values[pair.Key]=number;matched=true;}
                }
                if(matched){groupCount++;fieldGroup=entry.Key;}
            }
            if(groupCount>1)args["mixed_fields"]=true;
            args["values"]=values;
            int index;
            if(TryIndex(text,"行","row",out index))args["row"]=index;
            if(TryIndex(text,"列","col(?:umn)?",out index))args["col"]=index;
            if(TryIndex(text,"层","layer",out index))args["layer"]=index;
            var idMatch=LastMatch(text,media?@"(?<![A-Za-z0-9_])(?:IMZ|media_id|zone_id|id)\s*[=:：]\s*(\d+)|第\s*(\d+)\s*(?:个)?\s*介质带":@"(?<![A-Za-z0-9_])(?:INDB|IDB|system_id|id)\s*[=:：]\s*(\d+)|第\s*(\d+)\s*(?:个)?\s*(?:无延迟|非延迟|有延迟|延迟)?\s*(?:夹层体|系统)",RegexOptions.IgnoreCase);
            if(idMatch.Success)args["id"]=int.Parse(idMatch.Groups[1].Success?idMatch.Groups[1].Value:idMatch.Groups[2].Value);
            else
            {
                var trailing=LastMatch(text,@"(?:无延迟|非延迟|有延迟|延迟|no-delay|delayed|media zone)\s*(?:夹层体|系统|interbed|system)?\s*(\d+)",RegexOptions.IgnoreCase);
                if(trailing.Success)args["id"]=int.Parse(trailing.Groups[1].Value);
            }
            var preview=ContainsAny(text,"预览删除","删除预览","删除影响","删除行数","preview delete","deletion preview","preview removal");
            var remove=ContainsAny(text,"删除","移除","清除","remove","delete");
            var wholeSystem=(noDelay||delay||media)&&!args.ContainsKey("row")&&!args.ContainsKey("col")&&
                !ContainsAny(text,"网格单元","grid cell")&&ContainsAny(text,"系统","夹层体","介质带","system","interbed","media zone","media band");
            if(preview&&wholeSystem)args["preview_delete"]=media?"media_zone":noDelay?"no_delay_system":"delay_system";
            if(readOnly||preview)
            {
                string table=null;
                if(controlCue||new[]{"NNDB","NDB","NMZ","ITMIN","DSHOPT"}.Any(field=>HasTerm(text,field)))table="SubCtrlParsBoundary";
                else if(media||ContainsAny(text,"MZVK","MZSFE","MZSFV"))table="SubMzBoundary";
                else if(layerCue)table=noDelay?"SubNoDelayLayerBoundary":"SubDelayLayerBoundary";
                else if(cellCue||fieldGroup=="no_delay_cell"||fieldGroup=="delay_cell")table=noDelay?"SubNoDelayGridBoundary":"SubDelayGridBoundary";
                if(table!=null)args["table"]=table;
                var pageSize=LastMatch(text,@"(?:limit|每页|前)\s*[=:：]?\s*(\d+)",RegexOptions.IgnoreCase);
                int page;if(pageSize.Success&&int.TryParse(pageSize.Groups[1].Value,out page))args["limit"]=page;
                var pageOffset=LastMatch(text,@"(?:offset|偏移)\s*[=:：]?\s*(\d+)",RegexOptions.IgnoreCase);
                if(pageOffset.Success&&int.TryParse(pageOffset.Groups[1].Value,out page))args["offset"]=page;
                return args;
            }
            if(!HasFeatureWriteIntent(text)&&!remove)return new Dictionary<string,object>();
            if(remove&&wholeSystem)
            {
                args["operation"]=media?"delete_media_zone":noDelay?"delete_no_delay_system":"delete_delay_system";
                if(ContainsAny(text,"确认删除","确认移除","confirm delete","confirm removal","confirm_delete=true"))args["confirm_delete"]=true;
                double count;
                if(TryNamedNumber(text,new[]{"expected_layer_rows","预览层位行数","预览层表行数"},out count)&&count==Math.Floor(count))args["expected_layer_rows"]=(int)count;
                if(TryNamedNumber(text,new[]{"expected_cell_rows","预览网格行数","预览单元行数"},out count)&&count==Math.Floor(count))args["expected_cell_rows"]=(int)count;
                if(TryNamedNumber(text,new[]{"expected_media_rows","预览介质行数","预览介质带行数"},out count)&&count==Math.Floor(count))args["expected_media_rows"]=(int)count;
                if(TryNamedNumber(text,new[]{"expected_referenced_cells","预览引用单元数","预览引用网格数"},out count)&&count==Math.Floor(count))args["expected_referenced_cells"]=(int)count;
                return args;
            }
            if(layerCue&&!cellCue)args["operation"]=noDelay?"no_delay_layer":"delay_layer";
            else if(media||fieldGroup=="media")args["operation"]="media";
            else if(controlCue||fieldGroup=="control")args["operation"]="control";
            else if(cellCue||fieldGroup=="no_delay_cell"||fieldGroup=="delay_cell")args["operation"]=remove?(noDelay?"remove_no_delay_cell":"remove_delay_cell"):(noDelay?"no_delay_cell":"delay_cell");
            return args;
        }
        private static Dictionary<string,object> StressPeriodArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            if(!ContainsAny(text,"应力期","模拟期","stress period"))return args;
            int period;if(TryIndex(text,"期","period",out period))args["period"]=period;
            var namedPeriod=LastMatch(text,@"第\s*(\d+)\s*(?:应力期|模拟期)",RegexOptions.IgnoreCase);
            if(namedPeriod.Success&&int.TryParse(namedPeriod.Groups[1].Value,out period))args["period"]=period;
            double value;
            if(TryNamedNumber(text,new[]{"PERLEN","期长","持续时间","period length"},out value))args["perlen"]=value;
            if(TryNamedNumber(text,new[]{"NSTEP","时间步数","步数","time steps"},out value))args["nstep"]=value;
            if(TryNamedNumber(text,new[]{"MULTR","步长倍率","步长系数","time multiplier"},out value))args["multr"]=value;
            return args;
        }
        private static Dictionary<string,object> StressPeriodPageArgs(string text,out string tool)
        {
            tool=null;
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            if(!ContainsAny(text,"应力期","模拟期","stress period"))return args;
            var fileCue=ContainsAny(text,"应力期文件","应力期表","模拟期文件","模拟期表","stress period file","stress period table");
            var import=fileCue&&ContainsAny(text,"导入","上传","import","upload");
            var export=fileCue&&ContainsAny(text,"导出","下载","export","download");
            var remove=ContainsAny(text,"删除应力期","删除最后一个应力期","删掉应力期","移除应力期","delete stress period","remove stress period")||
                Regex.IsMatch(text,@"(?:删除|移除|删掉|delete|remove)\s*(?:第\s*\d+\s*(?:个)?|最后(?:一个)?)\s*(?:应力期|模拟期|stress period)",RegexOptions.IgnoreCase);
            if(!import&&!export&&!remove)return args;
            if(import)
            {
                tool="IMPORT_STRESS_PERIOD_FILE";
                var source=ExplicitSourcePath(text);
                if(!string.IsNullOrWhiteSpace(source))args["source_path"]=source;
                var sheet=LastMatch(text,@"sheet_name\s*[=:：]\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase);
                if(sheet.Success)args["sheet_name"]=sheet.Groups[1].Success?sheet.Groups[1].Value:(sheet.Groups[2].Success?sheet.Groups[2].Value:sheet.Groups[3].Value);
            }
            else if(export)
            {
                tool="EXPORT_STRESS_PERIOD_FILE";
                if(Regex.IsMatch(text,@"(?<![A-Za-z0-9_])format\s*[=:：]\s*csv\b",RegexOptions.IgnoreCase))args["format"]="csv";
            }
            else
            {
                tool="PREVIEW_STRESS_PERIOD_DELETE";
                int period;if(TryIndex(text,"期","period",out period))args["period"]=period;
            }
            if(ContainsAny(text,"连同关联数据","同时删除关联数据","删除关联边界数据","delete dependent data","delete boundary data")||
                Regex.IsMatch(text,@"delete_boundary_data\s*[=:：]\s*true\b",RegexOptions.IgnoreCase))args["delete_boundary_data"]=true;
            return args;
        }
        private static Dictionary<string,object> GridIdwArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var target=LastMatch(text,@"(?<![A-Za-z0-9_])field\s*[=:：]\s*(TOP|BOTTOM|SHEAD)\b",RegexOptions.IgnoreCase);
            if(target.Success)args["field"]=target.Groups[1].Value.ToUpperInvariant();
            else if(ContainsAny(text,"初始水头","起始水头","initial head","starting head","SHEAD"))args["field"]="SHEAD";
            else if(ContainsAny(text,"底板","bottom"))args["field"]="BOTTOM";
            else if(ContainsAny(text,"顶板","top"))args["field"]="TOP";
            int layer;if(TryIndex(text,"层","layer",out layer))args["layer"]=layer;
            var source=ExplicitSourcePath(text);
            if(!string.IsNullOrWhiteSpace(source))args["source_path"]=source;
            var sheet=LastMatch(text,@"sheet_name\s*[=:：]\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase);
            if(sheet.Success)args["sheet_name"]=sheet.Groups[1].Success?sheet.Groups[1].Value:(sheet.Groups[2].Success?sheet.Groups[2].Value:sheet.Groups[3].Value);
            return args;
        }
        private static Dictionary<string,object> GridMatrixArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var named=LastMatch(text,@"(?<![A-Za-z0-9_])field\s*[=:：]\s*(?:COMUS_)?([A-Za-z][A-Za-z0-9_]*)\b",RegexOptions.IgnoreCase);
            if(named.Success)args["field"]=named.Groups[1].Value.ToUpperInvariant();
            else
            {
                var property=GridPropertyArgs(text);object field;
                if(property.TryGetValue("field",out field))args["field"]=field;
                else
                {
                    var surface=GridIdwArgs(text);
                    if(surface.TryGetValue("field",out field))args["field"]=field;
                }
            }
            var view=LastMatch(text,@"(?<![A-Za-z0-9_])view\s*[=:：]\s*(layer|row|col|column)\b",RegexOptions.IgnoreCase);
            string selected=view.Success?view.Groups[1].Value.ToLowerInvariant():null;
            if(selected==null)
                selected=ContainsAny(text,"层视图","layer view","按层")?"layer":
                    ContainsAny(text,"行视图","row view","按行")?"row":
                    ContainsAny(text,"列视图","column view","col view","按列")?"col":null;
            if(selected==null)
            {
                int position;
                var hasLayer=TryIndex(text,"层","layer",out position);
                var hasRow=TryIndex(text,"行","row",out position);
                var hasCol=TryIndex(text,"列","col(?:umn)?",out position);
                if((hasLayer?1:0)+(hasRow?1:0)+(hasCol?1:0)==1)
                    selected=hasLayer?"layer":hasRow?"row":"col";
            }
            if(selected=="column")selected="col";
            if(selected!=null)args["view"]=selected;
            var explicitIndex=LastMatch(text,@"(?<![A-Za-z0-9_])index\s*[=:：]\s*(\d+)\b",RegexOptions.IgnoreCase);
            int index;
            if(explicitIndex.Success&&int.TryParse(explicitIndex.Groups[1].Value,out index))args["index"]=index;
            else if(selected!=null&&TryIndex(text,selected=="layer"?"层":selected=="row"?"行":"列",selected=="layer"?"layer":selected=="row"?"row":"col(?:umn)?",out index))args["index"]=index;
            var source=ExplicitSourcePath(text);if(!string.IsNullOrWhiteSpace(source))args["source_path"]=source;
            var sheet=LastMatch(text,@"sheet_name\s*[=:：]\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase);
            if(sheet.Success)args["sheet_name"]=sheet.Groups[1].Success?sheet.Groups[1].Value:(sheet.Groups[2].Success?sheet.Groups[2].Value:sheet.Groups[3].Value);
            return args;
        }
        private static Dictionary<string,object> BoundaryMatrixImportArgs(string text)
        {
            var args=GridMatrixArgs(text);
            var boundary=ModelMatrixCopyArgs(text);
            object value;
            if(boundary.TryGetValue("family",out value))args["boundary"]=value;
            if(boundary.TryGetValue("field",out value))args["field"]=value;
            if(boundary.TryGetValue("period",out value))args["period"]=value;
            return args;
        }
        private static Dictionary<string,object> ComplexMatrixImportArgs(string text)
        {
            var args=GridMatrixArgs(text);
            var model=ModelMatrixCopyArgs(text);
            foreach(var key in new[]{"family","field","period","entity_id"})if(model.ContainsKey(key))args[key]=model[key];
            double companion;
            if(TryNamedNumber(text,new[]{"companion_value"},out companion))args["companion_value"]=companion;
            var companionPath=LastMatch(text,@"(?<![A-Za-z0-9_])companion_source_path\s*[=:：]\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase);
            if(companionPath.Success)args["companion_source_path"]=companionPath.Groups[1].Success?companionPath.Groups[1].Value:
                companionPath.Groups[2].Success?companionPath.Groups[2].Value:companionPath.Groups[3].Value;
            object family;
            if(args.TryGetValue("family",out family)&&Convert.ToString(family).StartsWith("SUB_",StringComparison.OrdinalIgnoreCase))
            {
                args["view"]="system";
                int system;
                if(TryIndex(text,"系统","system",out system))args["index"]=system;
            }
            int period;
            if(!args.ContainsKey("period")&&TryIndex(text,"期","period",out period))args["period"]=period;
            if(!args.ContainsKey("entity_id"))
            {
                var package=ComplexPackageImportArgs(text);
                object entity;
                if(package.TryGetValue("entity_id",out entity))args["entity_id"]=entity;
                else
                {
                    var explicitId=LastMatch(text,@"(?<![A-Za-z0-9_])entity_id\s*[=:：]\s*(\d+)\b",RegexOptions.IgnoreCase);
                    int id;if(explicitId.Success&&int.TryParse(explicitId.Groups[1].Value,out id))args["entity_id"]=id;
                }
            }
            return args;
        }
        private static Dictionary<string,object> ComplexPackageImportArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var family=LastMatch(text,@"(?<![A-Za-z0-9_])family\s*[=:：]\s*(LAK|RES|STR)\b",RegexOptions.IgnoreCase);
            if(family.Success)args["family"]=family.Groups[1].Value.ToUpperInvariant();
            else if(ContainsAny(text,"季节河","seasonal stream","stream","STR"))args["family"]="STR";
            else if(ContainsAny(text,"水库","reservoir","RES"))args["family"]="RES";
            else if(ContainsAny(text,"湖泊","lake","LAK"))args["family"]="LAK";
            var section=LastMatch(text,@"(?<![A-Za-z0-9_])section\s*[=:：]\s*(control|period)\b",RegexOptions.IgnoreCase);
            if(section.Success)args["section"]=section.Groups[1].Value.ToLowerInvariant();
            else if(ContainsAny(text,"控制表","控制参数文件","control table"))args["section"]="control";
            else if(ContainsAny(text,"期间表","期间文件","period table"))args["section"]="period";
            var source=ExplicitSourcePath(text);if(!string.IsNullOrWhiteSpace(source))args["source_path"]=source;
            var sheet=LastMatch(text,@"sheet_name\s*[=:：]\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase);
            if(sheet.Success)args["sheet_name"]=sheet.Groups[1].Success?sheet.Groups[1].Value:(sheet.Groups[2].Success?sheet.Groups[2].Value:sheet.Groups[3].Value);
            var entity=LastMatch(text,@"(?<![A-Za-z0-9_])(?:entity_id|lake_id|reservoir_id|segment_id)\s*[=:：]\s*(\d+)\b",RegexOptions.IgnoreCase);
            int id;
            if(entity.Success&&int.TryParse(entity.Groups[1].Value,out id))args["entity_id"]=id;
            else
            {
                var named=LastMatch(text,@"(?:第\s*(\d+)\s*(?:个|号)?\s*(?:湖泊|水库|季节河|河段)|(?:湖泊|水库|季节河|河段)\s*(\d+)\s*号?)",RegexOptions.IgnoreCase);
                if(named.Success&&int.TryParse(named.Groups[1].Success?named.Groups[1].Value:named.Groups[2].Value,out id))args["entity_id"]=id;
            }
            if(Regex.IsMatch(text,@"(?<![A-Za-z0-9_])replace_existing\s*[=:：]\s*(?:true|1)\b",RegexOptions.IgnoreCase)||
               ContainsAny(text,"替换全部期间","覆盖全部期间","替换已有期间","replace all periods","replace existing periods","overwrite all periods"))
                args["replace_existing"]=true;
            return args;
        }
        private static string ExplicitSourcePath(string text)
        {
            var named=LastMatch(text,@"(?<![A-Za-z0-9_])source_path\s*[=:：]\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase);
            if(named.Success)return named.Groups[1].Success?named.Groups[1].Value:(named.Groups[2].Success?named.Groups[2].Value:named.Groups[3].Value.TrimEnd('。','？','?'));
            return ExternalDataAnalysisTool.ExtractPath(text);
        }
        private static Dictionary<string,object> LayerPropertyArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            if(!ContainsAny(text,"含水层属性","层属性","layer property","LYRTYPE","LYRCBD","LYRIBS","LYRCON","LYRTRPY"))return args;
            int layer;if(TryIndex(text,"层","layer",out layer))args["layer"]=layer;
            var updates=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);double value;
            foreach(var field in new[]{"LYRTYPE","LYRCBD","LYRIBS","LYRCON","LYRTRPY"})
                if(TryNamedNumber(text,new[]{field},out value))updates[field]=value;
            args["updates"]=updates;
            return args;
        }
        private static Dictionary<string,object> GridSpacingArgs(string text)
        {
            var args=new Dictionary<string,object>();
            var axis=ContainsAny(text,"行间距","行宽","row spacing")?"row":(ContainsAny(text,"列间距","列宽","column spacing","col spacing")?"col":null);
            if(axis==null)return args;
            args["axis"]=axis;int index;
            if(TryIndex(text,axis=="row"?"行":"列",axis=="row"?"row":"col(?:umn)?",out index))args["index"]=index;
            return args;
        }
        private static Dictionary<string,object> GridOutputArgs(string text,out string tool)
        {
            tool=null;
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var explicitFile=Regex.Match(text,@"\b(CELLHH|CELLDD|CELLFL|CELLBD)(?:\.out)?\b",RegexOptions.IgnoreCase);
            string itemFile=null,itemLabel=null;
            var mappedItem=ContainsAny(text,"结果","输出","提取","导出","save all","grid output","model output","extract","export")&&GridExtractItemMapper.Resolve(text,out itemFile,out itemLabel);
            var chineseFile=ContainsAny(text,"网格单元_水位降深输出表")?"CELLDD.out":
                ContainsAny(text,"网格单元_水位输出表")?"CELLHH.out":
                ContainsAny(text,"网格单元_流量输出表")?"CELLFL.out":
                ContainsAny(text,"网格单元_水量平衡输出表")?"CELLBD.out":null;
            var listing=ContainsAny(text,"记录头","记录列表","列出记录","有哪些记录","list records","list record headers");
            var budget=ContainsAny(text,"单元水量收支","网格水量收支","cell budget","cell-by-cell budget");
            var head=ContainsAny(text,"模拟水头","计算水头","输出水头","modelled head","modeled head","simulated head")||
                (ContainsAny(text,"水位")&&ContainsAny(text,"原生 TXT","文本格式","native text","text format")&&
                 ContainsAny(text,"保存","导出","save","export")&&!ContainsAny(text,"水位图","水位剖面图","水位曲线","chart"));
            var drawdown=ContainsAny(text,"模拟降深","计算降深","输出降深","drawdown");
            var gridResult=explicitFile.Success||budget||head||drawdown||mappedItem||chineseFile!=null;
            if(!gridResult)return args;
            if(ContainsAny(text,"初始水头","定水头","边界水头","initial head","constant head","boundary head")&&!explicitFile.Success)return args;
            if(listing)tool="LIST_MODEL_GRID_RECORDS";
            else if(budget)tool="SUMMARIZE_CELL_BUDGET";
            else tool="EXTRACT_MODEL_GRID";
            var file=explicitFile.Success?explicitFile.Groups[1].Value.ToUpperInvariant()+".out":
                (chineseFile??(mappedItem?itemFile:(budget?"CELLBD.out":(drawdown?"CELLDD.out":"CELLHH.out"))));
            args["file"]=file;
            if(mappedItem)args["label"]=itemLabel;
            foreach(Match m in Regex.Matches(text,@"(?<![A-Za-z0-9_])(directory|label|period|step|layer|row|column|limit|no_flow_value)\s*=\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase))
            {
                var key=m.Groups[1].Value.ToLowerInvariant();
                var value=m.Groups[2].Success?m.Groups[2].Value:(m.Groups[3].Success?m.Groups[3].Value:m.Groups[4].Value.TrimEnd('?','？','!','！','。'));
                args[key]=value;
            }
            int index;
            if(!args.ContainsKey("period")&&TryIndex(text,"期","period",out index))args["period"]=index;
            if(!args.ContainsKey("step")&&TryIndex(text,"步","step",out index))args["step"]=index;
            if(!args.ContainsKey("layer")&&TryIndex(text,"层","layer",out index))args["layer"]=index;
            if(!args.ContainsKey("row")&&TryIndex(text,"行","row",out index))args["row"]=index;
            if(!args.ContainsKey("column")&&TryIndex(text,"列","col(?:umn)?",out index))args["column"]=index;
            return args;
        }
        private static Dictionary<string,object> NativeGridTxtArgs(string text,Dictionary<string,object> outputArgs)
        {
            var args=new Dictionary<string,object>(outputArgs,StringComparer.OrdinalIgnoreCase);
            var scope=LastMatch(text,@"(?<![A-Za-z0-9_])scope\s*[=:：]\s*(save_all|save)\b",RegexOptions.IgnoreCase);
            args["scope"]=scope.Success?scope.Groups[1].Value.ToLowerInvariant():
                ContainsAny(text,"Save All","保存全部","全部保存","导出全部","全部导出","所有记录","all records")?"save_all":"save";
            var view=LastMatch(text,@"(?<![A-Za-z0-9_])view\s*[=:：]\s*(layer|row|col|column)\b",RegexOptions.IgnoreCase);
            string selected=null;
            if(view.Success)selected=view.Groups[1].Value.ToLowerInvariant();
            else
            {
                var coordinates=new[]{"layer","row","column"}.Where(key=>args.ContainsKey(key)).ToArray();
                if(coordinates.Length==1)selected=coordinates[0];
            }
            if(selected=="col")selected="column";
            if(selected!=null)
            {
                args["view"]=selected;
                if(args.ContainsKey(selected))args["index"]=args[selected];
            }
            var explicitIndex=LastMatch(text,@"(?<![A-Za-z0-9_])index\s*[=:：]\s*(\d+)\b",RegexOptions.IgnoreCase);
            int parsedIndex;
            if(explicitIndex.Success&&int.TryParse(explicitIndex.Groups[1].Value,out parsedIndex))args["index"]=parsedIndex;
            foreach(var key in new[]{"layer","row","column","limit","no_flow_value"})args.Remove(key);
            var recordMode=LastMatch(text,@"(?<![A-Za-z0-9_])record_mode\s*[=:：]\s*(auto|time_step|period_end)\b",RegexOptions.IgnoreCase);
            if(recordMode.Success)args["record_mode"]=recordMode.Groups[1].Value.ToLowerInvariant();
            var target=LastMatch(text,@"(?<![A-Za-z0-9_])output_path\s*[=:：]\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase);
            if(target.Success)args["output_path"]=target.Groups[1].Success?target.Groups[1].Value:(target.Groups[2].Success?target.Groups[2].Value:target.Groups[3].Value);
            return args;
        }
        private static Dictionary<string,object> SpatialImportArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            foreach(Match m in Regex.Matches(text,@"(?<![A-Za-z0-9_])(path|source_path|field|layer|source_field|band|allow_partial|aggregation)\s*=\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase))
            {
                var key=m.Groups[1].Value.ToLowerInvariant();
                if(key=="source_path")key="path";
                args[key]=m.Groups[2].Success?m.Groups[2].Value:(m.Groups[3].Success?m.Groups[3].Value:m.Groups[4].Value);
            }
            if(!args.ContainsKey("path"))
            {
                var path=ExternalDataAnalysisTool.ExtractPath(text);
                if(!string.IsNullOrWhiteSpace(path))args["path"]=path;
            }
            if(!args.ContainsKey("field"))
            {
                var property=GridPropertyArgs(text);object field;
                if(property.TryGetValue("field",out field))args["field"]=field;
            }
            if(!args.ContainsKey("source_field"))
            {
                var sourceField=LastMatch(text,@"(?:source\s+field\s*[=:：]?\s*([A-Za-z][A-Za-z0-9_]*)|([A-Za-z][A-Za-z0-9_]*)\s*字段)",RegexOptions.IgnoreCase);
                if(sourceField.Success)args["source_field"]=sourceField.Groups[1].Success?sourceField.Groups[1].Value:sourceField.Groups[2].Value;
            }
            int layer;
            if(!args.ContainsKey("layer")&&TryIndex(text,"层","layer",out layer))args["layer"]=layer;
            if(!args.ContainsKey("aggregation")&&ContainsAny(text,"叠置","叠加","相交","overlay","intersect")&&
                args.ContainsKey("path")&&Convert.ToString(args["path"]).EndsWith(".shp",StringComparison.OrdinalIgnoreCase))
                args["aggregation"]="largest_overlap";
            return args;
        }
        private static Dictionary<string,object> PseudoThreeDimImportArgs(string text)
        {
            var spatial=SpatialImportArgs(text);
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            foreach(var key in new[]{"path","layer","allow_partial"})if(spatial.ContainsKey(key))args[key]=spatial[key];
            foreach(var key in new[]{"vkcb_source_field","tkcb_source_field"})
            {
                var named=LastMatch(text,@"(?<![A-Za-z0-9_])"+key+@"\s*[=:：]\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase);
                if(named.Success)args[key]=named.Groups[1].Success?named.Groups[1].Value:(named.Groups[2].Success?named.Groups[2].Value:named.Groups[3].Value);
            }
            return args;
        }
        private static Dictionary<string,object> GridLayerCopyArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            foreach(Match m in Regex.Matches(text,@"(?<![A-Za-z0-9_])(field|source_layer|target_layer)\s*=\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase))
                args[m.Groups[1].Value.ToLowerInvariant()]=m.Groups[2].Success?m.Groups[2].Value:(m.Groups[3].Success?m.Groups[3].Value:m.Groups[4].Value);
            if(!args.ContainsKey("field"))
            {
                var property=GridPropertyArgs(text);object field;
                if(property.TryGetValue("field",out field))args["field"]=field;
                else if(ContainsAny(text,"底板","bottom"))args["field"]="BOTTOM";
            }
            var layers=IndexMentions(text,"层","layer");
            if(layers.Count>=2)
            {
                if(!args.ContainsKey("source_layer"))args["source_layer"]=layers[0];
                if(!args.ContainsKey("target_layer"))args["target_layer"]=layers[1];
            }
            return args;
        }
        private static Dictionary<string,object> GridSliceCopyArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var namedField=LastMatch(text,@"(?<![A-Za-z0-9_])field\s*[=:：]\s*(?:COMUS_)?([A-Za-z][A-Za-z0-9_]*)\b",RegexOptions.IgnoreCase);
            if(namedField.Success)args["field"]=namedField.Groups[1].Value.ToUpperInvariant();
            else
            {
                var property=GridPropertyArgs(text);object field;
                if(property.TryGetValue("field",out field))args["field"]=field;
                else {var surface=GridIdwArgs(text);if(surface.TryGetValue("field",out field))args["field"]=field;}
            }
            var namedScope=LastMatch(text,@"(?<![A-Za-z0-9_])scope\s*[=:：]\s*(row|col|column)\b",RegexOptions.IgnoreCase);
            var scope=namedScope.Success?namedScope.Groups[1].Value.ToLowerInvariant():
                ContainsAny(text,"行","row")?"row":ContainsAny(text,"列","column","col")?"col":null;
            if(scope=="column")scope="col";
            if(scope!=null)args["scope"]=scope;
            foreach(var key in new[]{"source_index","target_index"})
            {
                var match=LastMatch(text,@"(?<![A-Za-z0-9_])"+key+@"\s*[=:：]\s*(\d+)\b",RegexOptions.IgnoreCase);
                int value;if(match.Success&&int.TryParse(match.Groups[1].Value,out value))args[key]=value;
            }
            if(scope!=null&&(!args.ContainsKey("source_index")||!args.ContainsKey("target_index")))
            {
                var indices=IndexMentions(text,scope=="row"?"行":"列",scope=="row"?"row":"col(?:umn)?");
                if(indices.Count>=2)
                {
                    if(!args.ContainsKey("source_index"))args["source_index"]=indices[0];
                    if(!args.ContainsKey("target_index"))args["target_index"]=indices[1];
                }
            }
            return args;
        }
        private static Dictionary<string,object> ModelMatrixCopyArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var namedFamily=LastMatch(text,@"(?<![A-Za-z0-9_])family\s*[=:：]\s*(RCH|WEL|DRN|RIV|GHB|SHB|EVT|HFB|IBS|LAK|RES|STR_DRAINAGE|STR_WATER_USE|STR|SUB_NO_DELAY|SUB_DELAY)\b",RegexOptions.IgnoreCase);
            if(namedFamily.Success)args["family"]=namedFamily.Groups[1].Value.ToUpperInvariant();
            else
            {
                var aliases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase)
                {
                    {"面上补给","RCH"},{"补给","RCH"},{"recharge","RCH"},{"RCH","RCH"},
                    {"井","WEL"},{"well","WEL"},{"WEL","WEL"},{"排水","DRN"},{"drain","DRN"},{"DRN","DRN"},
                    {"河流","RIV"},{"river","RIV"},{"RIV","RIV"},{"通用水头","GHB"},{"GHB","GHB"},
                    {"定水头","SHB"},{"SHB","SHB"},{"蒸发","EVT"},{"EVT","EVT"},
                    {"水平流屏障","HFB"},{"屏障","HFB"},{"HFB","HFB"},{"夹层","IBS"},{"IBS","IBS"},
                    {"湖泊","LAK"},{"LAK","LAK"},{"水库","RES"},{"RES","RES"},
                    {"季节河排水区","STR_DRAINAGE"},{"河道排水区","STR_DRAINAGE"},
                    {"季节河用水区","STR_WATER_USE"},{"河道用水区","STR_WATER_USE"},
                    {"季节河","STR"},{"STR","STR"},
                    {"无延迟沉降","SUB_NO_DELAY"},{"有延迟沉降","SUB_DELAY"}
                };
                int latestEnd=-1,matchedLength=-1;string family=null;
                foreach(var pair in aliases)
                {var at=LastTermIndex(text,pair.Key);var end=at<0?-1:at+pair.Key.Length;
                    if(end>latestEnd||end==latestEnd&&pair.Key.Length>matchedLength)
                    {latestEnd=end;matchedLength=pair.Key.Length;family=pair.Value;}}
                if(family!=null)args["family"]=family;
            }
            var namedField=LastMatch(text,@"(?<![A-Za-z0-9_])field\s*[=:：]\s*([A-Za-z][A-Za-z0-9_]*)(?![A-Za-z0-9_])",RegexOptions.IgnoreCase);
            if(namedField.Success)args["field"]=namedField.Groups[1].Value.ToUpperInvariant();
            else
            {
                var field=LastMatch(text,@"(?<![A-Za-z0-9_])(RECHR|WELLR|SATTHR|COND|DELEV|RIVBTM|SHEAD|EHEAD|ETEXP|ETSURF|ETRATE|ETMXD|POS|HCDW|HC|SFE|SFV|COM|BTM|LNK|SC1|SC2|BVK|BTK|CELLID|LEN|BWDT|SIZH1|SIZH2|SLP|NDC|WUREGID|SEGMID|RATIO|RNB|DSH|DHC|DCOM|DZ|IMZ)(?![A-Za-z0-9_])",RegexOptions.IgnoreCase);
                if(field.Success)args["field"]=field.Groups[1].Value.ToUpperInvariant();
                else if(args.ContainsKey("family")&&Convert.ToString(args["family"])=="HFB"&&ContainsAny(text,"屏障位置","屏障方向","barrier position","barrier orientation"))args["field"]="POS";
                else if(args.ContainsKey("family")&&Convert.ToString(args["family"])=="HFB"&&ContainsAny(text,"屏障导水系数","屏障导水能力","barrier conductance"))args["field"]="HCDW";
                else if(ContainsAny(text,"用水区域编号","取水区编号","water use region id"))args["field"]="WUREGID";
                else if(ContainsAny(text,"河段编号","排水区归属编号","stream segment id"))args["field"]="SEGMID";
            }
            if(!args.ContainsKey("field")&&args.ContainsKey("family")&&ContainsAny(text,"归属编号","区域编号","owner id"))
            {
                var area=Convert.ToString(args["family"]);
                if(area=="STR_WATER_USE")args["field"]="WUREGID";
                else if(area=="STR_DRAINAGE")args["field"]="SEGMID";
            }
            var namedAxis=LastMatch(text,@"(?<![A-Za-z0-9_])axis\s*[=:：]\s*(layer|row|col|column|system)\b",RegexOptions.IgnoreCase);
            var axis=namedAxis.Success?namedAxis.Groups[1].Value.ToLowerInvariant():
                ContainsAny(text,"层","layer")?"layer":ContainsAny(text,"行","row")?"row":
                ContainsAny(text,"列","column","col")?"column":ContainsAny(text,"系统","system")?"system":null;
            if(axis=="col")axis="column";if(axis!=null)args["axis"]=axis;
            foreach(var key in new[]{"source_index","target_index","period","entity_id"})
            {
                var match=LastMatch(text,@"(?<![A-Za-z0-9_])"+key+@"\s*[=:：]\s*(\d+)\b",RegexOptions.IgnoreCase);
                int value;if(match.Success&&int.TryParse(match.Groups[1].Value,out value))args[key]=value;
            }
            if(axis!=null&&(!args.ContainsKey("source_index")||!args.ContainsKey("target_index")))
            {
                var noun=axis=="layer"?"层":axis=="row"?"行":axis=="column"?"列":"系统";
                var english=axis=="column"?"col(?:umn)?":axis;
                var indices=IndexMentions(text,noun,english);
                if(indices.Count>=2)
                {
                    if(!args.ContainsKey("source_index"))args["source_index"]=indices[0];
                    if(!args.ContainsKey("target_index"))args["target_index"]=indices[1];
                }
            }
            int period;if(!args.ContainsKey("period")&&TryIndex(text,"期","period",out period))args["period"]=period;
            if(!args.ContainsKey("entity_id"))
            {
                var entity=LastMatch(text,@"(?<![A-Za-z0-9_])(?:lake_id|reservoir_id|segment_id|wureg_id|system_id)\s*[=:：]\s*(\d+)(?![0-9])",RegexOptions.IgnoreCase);
                int id;if(entity.Success&&int.TryParse(entity.Groups[1].Value,out id))args["entity_id"]=id;
            }
            return args;
        }
        private static Dictionary<string,object> ModelMatrixUniformArgs(string text)
        {
            var parsed=ModelMatrixCopyArgs(text);
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            foreach(var key in new[]{"family","field","axis","period","entity_id"})if(parsed.ContainsKey(key))args[key]=parsed[key];
            var named=LastMatch(text,@"(?<![A-Za-z0-9_])index\s*[=:：]\s*(\d+)\b",RegexOptions.IgnoreCase);
            int index;
            if(named.Success&&int.TryParse(named.Groups[1].Value,out index))args["index"]=index;
            else if(args.ContainsKey("axis"))
            {
                var axis=Convert.ToString(args["axis"]);
                var noun=axis=="layer"?"层":axis=="row"?"行":axis=="column"?"列":"系统";
                var english=axis=="column"?"col(?:umn)?":axis;
                if(TryIndex(text,noun,english,out index))args["index"]=index;
            }
            double value;
            if(TryNamedNumber(text,new[]{"value","设为","设置为","改为","统一为","同值为","数值"},out value))args["value"]=value;
            if(TryNamedNumber(text,new[]{"companion_value"},out value))args["companion_value"]=value;
            return args;
        }
        private static Dictionary<string,object> BoundaryPeriodCopyArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            foreach(Match m in Regex.Matches(text,@"(?<![A-Za-z0-9_])(boundary|source_period|target_period)\s*=\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase))
                args[m.Groups[1].Value.ToLowerInvariant()]=m.Groups[2].Success?m.Groups[2].Value:(m.Groups[3].Success?m.Groups[3].Value:m.Groups[4].Value);
            if(!args.ContainsKey("boundary"))
            {
                var aliases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase)
                {
                    {"定水头","SHB"},{"specified head","SHB"},{"SHB","SHB"},{"通用水头","GHB"},{"general head","GHB"},{"GHB","GHB"},
                    {"面上补给","RCH"},{"补给","RCH"},{"recharge","RCH"},{"RCH","RCH"},{"井","WEL"},{"well","WEL"},{"WEL","WEL"},
                    {"排水","DRN"},{"drain","DRN"},{"DRN","DRN"},{"河流","RIV"},{"river","RIV"},{"RIV","RIV"},
                    {"蒸发","EVT"},{"evaporation","EVT"},{"EVT","EVT"}
                };
                var latest=-1;string boundary=null;
                foreach(var pair in aliases){var at=LastTermIndex(text,pair.Key);if(at>latest){latest=at;boundary=pair.Value;}}
                if(boundary!=null)args["boundary"]=boundary;
            }
            var periods=Regex.Matches(text,@"(?:第\s*(\d+)\s*期|\bperiod\s*[=:：]?\s*(\d+))",RegexOptions.IgnoreCase);
            if(periods.Count>=2)
            {
                if(!args.ContainsKey("source_period"))args["source_period"]=periods[0].Groups[1].Success?periods[0].Groups[1].Value:periods[0].Groups[2].Value;
                if(!args.ContainsKey("target_period"))args["target_period"]=periods[1].Groups[1].Success?periods[1].Groups[1].Value:periods[1].Groups[2].Value;
            }
            return args;
        }
        private static Dictionary<string,object> BoundaryRenderArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var aliases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase)
            {
                {"定水头","SHB"},{"specified head","SHB"},{"SHB","SHB"},{"通用水头","GHB"},{"general head","GHB"},{"GHB","GHB"},
                {"面上补给","RCH"},{"补给","RCH"},{"recharge","RCH"},{"RCH","RCH"},{"井","WEL"},{"well","WEL"},{"WEL","WEL"},
                {"排水","DRN"},{"drain","DRN"},{"DRN","DRN"},{"河流","RIV"},{"river","RIV"},{"RIV","RIV"},
                {"蒸发","EVT"},{"evaporation","EVT"},{"EVT","EVT"},{"季节河","STR"},{"stream","STR"},{"STR","STR"},
                {"水库","RES"},{"reservoir","RES"},{"RES","RES"},{"湖泊","LAK"},{"lake","LAK"},{"LAK","LAK"},
                {"夹层","IBS"},{"interbed","IBS"},{"IBS","IBS"},{"沉降","SUB"},{"subsidence","SUB"},{"SUB","SUB"}
            };
            var latest=-1;string boundary=null;
            foreach(var pair in aliases){var at=LastTermIndex(text,pair.Key);if(at>latest){latest=at;boundary=pair.Value;}}
            if(boundary!=null)args["boundary"]=boundary;
            var explicitBoundary=LastMatch(text,@"(?<![A-Za-z0-9_])boundary\s*[=:：]\s*(SHB|GHB|RCH|WEL|DRN|RIV|EVT|STR|RES|LAK|IBS|SUB)\b",RegexOptions.IgnoreCase);
            if(explicitBoundary.Success)args["boundary"]=explicitBoundary.Groups[1].Value.ToUpperInvariant();
            foreach(Match m in Regex.Matches(text,@"(?<![A-Za-z0-9_])([RGB])\s*[=:：]\s*(\d{1,3})\b",RegexOptions.IgnoreCase))args[m.Groups[1].Value.ToLowerInvariant()]=int.Parse(m.Groups[2].Value);
            var rgb=LastMatch(text,@"\bRGB\s*[=:：]\s*(\d{1,3})\s*[,，]\s*(\d{1,3})\s*[,，]\s*(\d{1,3})",RegexOptions.IgnoreCase);
            if(rgb.Success){args["r"]=int.Parse(rgb.Groups[1].Value);args["g"]=int.Parse(rgb.Groups[2].Value);args["b"]=int.Parse(rgb.Groups[3].Value);}
            if(ContainsAny(text,"红色","red")){args["r"]=255;args["g"]=0;args["b"]=0;}
            else if(ContainsAny(text,"绿色","green")){args["r"]=0;args["g"]=128;args["b"]=0;}
            else if(ContainsAny(text,"蓝色","blue")){args["r"]=0;args["g"]=0;args["b"]=255;}
            var enabled=LastMatch(text,@"(?<![A-Za-z0-9_])enabled\s*[=:：]\s*(true|false|1|0)\b",RegexOptions.IgnoreCase);
            if(enabled.Success)args["enabled"]=enabled.Groups[1].Value=="1"||enabled.Groups[1].Value.Equals("true",StringComparison.OrdinalIgnoreCase);
            else if(ContainsAny(text,"启用渲染","开启渲染","显示边界","show boundary","enable render"))args["enabled"]=true;
            else if(ContainsAny(text,"禁用渲染","关闭渲染","隐藏边界","hide boundary","disable render"))args["enabled"]=false;
            return args;
        }
        private static Dictionary<string,object> BoundaryRegionArgs(string text)
        {
            var scope=ContainsAny(text,"整行","全行","entire row")?"row":(ContainsAny(text,"整列","全列","entire column")?"col":
                (ContainsAny(text,"整层","全层","entire layer")?"layer":(ContainsAny(text,"全部网格","所有网格","所有单元","全模型","all cells","全域","分布","区域统计","distribution","spatial summary")?"all":null)));
            if(scope==null)return new Dictionary<string,object>();
            var cell=BoundaryArgs(text);
            if(!cell.ContainsKey("boundary"))return new Dictionary<string,object>();
            var boundary=Convert.ToString(cell["boundary"]).ToUpperInvariant();
            if(!new[]{"RCH","WEL","DRN","RIV","GHB","SHB","EVT"}.Contains(boundary))return new Dictionary<string,object>();
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase){{"boundary",boundary},{"scope",scope}};
            foreach(var key in new[]{"period","layer","row","col"})if(cell.ContainsKey(key))args[key]=cell[key];
            if(scope=="all"&&args.ContainsKey("layer")&&ContainsAny(text,"分布","区域统计","distribution","spatial summary"))args["scope"]="layer";
            var columnNames=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase)
            {
                {"rch","RECHR"},{"wellr","WELLR"},{"satthr","SATTHR"},{"cond","COND"},{"delev","DELEV"},
                {"rivbtm","RIVBTM"},{"shead","SHEAD"},{"ehead","EHEAD"},{"etexp","ETEXP"},{"etsurf","ETSURF"},
                {"etrate","ETRATE"},{"etmxd","ETMXD"}
            };
            var values=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            foreach(var pair in cell){string column;if(columnNames.TryGetValue(pair.Key,out column))values[column]=pair.Value;}
            args["values"]=values;
            return args;
        }
        private static Dictionary<string,object> BoundaryImportArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var render=BoundaryRenderArgs(text);object boundary;
            if(render.TryGetValue("boundary",out boundary)&&new[]{"SHB","GHB","RCH","WEL","DRN","RIV","EVT"}.Contains(Convert.ToString(boundary)))args["boundary"]=boundary;
            var source=LastMatch(text,@"(?<![A-Za-z0-9_])(?:source_path|path)\s*[=:：]\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase);
            if(source.Success)args["source_path"]=source.Groups[1].Success?source.Groups[1].Value:(source.Groups[2].Success?source.Groups[2].Value:source.Groups[3].Value);
            else
            {
                var path=ExternalDataAnalysisTool.ExtractPath(text);
                if(!string.IsNullOrWhiteSpace(path))args["source_path"]=path;
            }
            var sheet=LastMatch(text,@"(?<![A-Za-z0-9_])sheet_name\s*[=:：]\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase);
            if(sheet.Success)args["sheet_name"]=sheet.Groups[1].Success?sheet.Groups[1].Value:(sheet.Groups[2].Success?sheet.Groups[2].Value:sheet.Groups[3].Value);
            var periods=LastMatch(text,@"(?<![A-Za-z0-9_])periods\s*[=:：]\s*\[?\s*(\d+(?:\s*[,，]\s*\d+)*)\s*\]?",RegexOptions.IgnoreCase);
            if(periods.Success)args["periods"]=periods.Groups[1].Value.Split(new[]{',','，'},StringSplitOptions.RemoveEmptyEntries).Select(value=>int.Parse(value.Trim())).ToArray();
            if(ContainsAny(text,"全部应力期","所有应力期","每个应力期","全部期间","所有期间","全部期","所有期","全期","all periods","every period"))args["all_periods"]=true;
            return args;
        }
        private static Dictionary<string,object> BoundaryShapefileImportArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var boundary=BoundaryRenderArgs(text);object name;
            if(boundary.TryGetValue("boundary",out name)&&new[]{"SHB","GHB","RCH","WEL","DRN","EVT","RIV"}.Contains(Convert.ToString(name)))args["boundary"]=name;
            var sourceArgs=BoundaryImportArgs(text);object sourceValue;
            var source=sourceArgs.TryGetValue("source_path",out sourceValue)?Convert.ToString(sourceValue):ExplicitSourcePath(text);
            if(!string.IsNullOrWhiteSpace(source))args["path"]=source;
            int value;
            if(TryIndex(text,"期","period",out value))args["period"]=value;
            if(TryIndex(text,"层","layer",out value))args["layer"]=value;
            return args;
        }
        private static Dictionary<string,object> StorageShapefileImportArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var named=LastMatch(text,@"(?<![A-Za-z0-9_])package\s*[=:：]\s*(IBS|SUB_NO_DELAY|SUB_DELAY)\b",RegexOptions.IgnoreCase);
            if(named.Success)args["package"]=named.Groups[1].Value.ToUpperInvariant();
            else if(ContainsAny(text,"无延迟沉降","no-delay subsidence","non-delay subsidence","SUB_NO_DELAY"))args["package"]="SUB_NO_DELAY";
            else if(ContainsAny(text,"有延迟沉降","delayed subsidence","SUB_DELAY"))args["package"]="SUB_DELAY";
            else if(ContainsAny(text,"夹层","IBS","interbed"))args["package"]="IBS";
            var sourceArgs=BoundaryImportArgs(text);object sourceValue;
            var source=sourceArgs.TryGetValue("source_path",out sourceValue)?Convert.ToString(sourceValue):ExplicitSourcePath(text);
            if(!string.IsNullOrWhiteSpace(source))args["path"]=source;
            int index;
            if(args.ContainsKey("package")&&Convert.ToString(args["package"])=="IBS")
            {
                if(TryIndex(text,"层","layer",out index))args["layer"]=index;
            }
            else
            {
                var explicitSystem=LastMatch(text,@"(?<![A-Za-z0-9_])system_id\s*[=:：]\s*(\d+)\b",RegexOptions.IgnoreCase);
                if(explicitSystem.Success&&int.TryParse(explicitSystem.Groups[1].Value,out index))args["system_id"]=index;
                else if(TryIndex(text,"系统","system",out index))args["system_id"]=index;
            }
            return args;
        }
        private static Dictionary<string,object> StreamShapefileImportArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var sourceArgs=BoundaryImportArgs(text);object sourceValue;
            var source=sourceArgs.TryGetValue("source_path",out sourceValue)?Convert.ToString(sourceValue):ExplicitSourcePath(text);
            if(!string.IsNullOrWhiteSpace(source))args["path"]=source;
            if(Regex.IsMatch(text,@"(?<![A-Za-z0-9_])replace_existing\s*[=:：]\s*(?:true|1)\b",RegexOptions.IgnoreCase)||
               ContainsAny(text,"替换现有季节河","替换已有季节河","覆盖原有季节河","重建整个季节河网络","replace existing stream network"))
                args["replace_existing"]=true;
            return args;
        }
        private static Dictionary<string,object> ChartArgs(string text,bool contour)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            if(ContainsAny(text,"当前结果","当前模拟结果","最新结果","current results","latest results","up-to-date results")||Regex.IsMatch(text,@"\brequire_current\s*[=:：]\s*true\b",RegexOptions.IgnoreCase))args["require_current"]=true;
            int value;
            if(TryIndex(text,"(?:应力期|模拟期|期)",@"(?:stress\s+)?period",out value))args["period"]=value;
            var step=LastMatch(text,@"(?<![A-Za-z0-9_])step\s*[=:：]\s*(-?\d+)",RegexOptions.IgnoreCase);
            if(step.Success)args["step"]=int.Parse(step.Groups[1].Value);
            else if(TryIndex(text,"步","step",out value))args["step"]=value;
            else if(ContainsAny(text,"期汇总","期末","period summary","end of period","period-end"))args["step"]=-1;
            var view=LastMatch(text,@"(?<![A-Za-z0-9_])view\s*[=:：]\s*(layer|row|col|column)\b",RegexOptions.IgnoreCase);
            if(view.Success)args["view"]=view.Groups[1].Value.Equals("column",StringComparison.OrdinalIgnoreCase)||view.Groups[1].Value.Equals("col",StringComparison.OrdinalIgnoreCase)?(contour?"column":"col"):view.Groups[1].Value.ToLowerInvariant();
            else if(TryIndex(text,"行","row",out value))args["view"]="row";
            else if(TryIndex(text,"列","col(?:umn)?",out value))args["view"]=contour?"column":"col";
            else if(contour)args["view"]="layer";
            else args["view"]="row";
            var selected=Convert.ToString(args["view"]);
            if(selected=="row"&&TryIndex(text,"行","row",out value))args["index"]=value;
            else if((selected=="col"||selected=="column")&&TryIndex(text,"列","col(?:umn)?",out value))args["index"]=value;
            else if(selected=="layer"&&TryIndex(text,"层","layer",out value))args["index"]=value;
            var explicitIndex=LastMatch(text,@"(?<![A-Za-z0-9_])index\s*[=:：]\s*(\d+)",RegexOptions.IgnoreCase);
            if(explicitIndex.Success)args["index"]=int.Parse(explicitIndex.Groups[1].Value);
            foreach(var name in new[]{"width","height","contour_count","line_width","decimal_places"})
            {
                var match=LastMatch(text,@"(?<![A-Za-z0-9_])"+name+@"\s*[=:：]\s*(\d+)",RegexOptions.IgnoreCase);
                if(match.Success)args[name]=int.Parse(match.Groups[1].Value);
            }
            foreach(var name in new[]{"line_color","marker_color"})
            {
                var match=LastMatch(text,@"(?<![A-Za-z0-9_])"+name+@"\s*[=:：]\s*#?([0-9A-F]{6})\b",RegexOptions.IgnoreCase);
                if(match.Success)args[name]="#"+match.Groups[1].Value;
            }
            if(!contour)
            {
                var line=LastMatch(text,@"(?:线条颜色|线颜色|line color)\s*[=:：]?\s*#?([0-9A-F]{6})\b",RegexOptions.IgnoreCase);
                if(line.Success)args["line_color"]="#"+line.Groups[1].Value;
                // The native RealWaterLevel.LabelColor is applied to OxyPlot.MarkerFill.
                var label=LastMatch(text,@"(?:标签颜色|标记颜色|点颜色|label color|marker color)\s*[=:：]?\s*#?([0-9A-F]{6})\b",RegexOptions.IgnoreCase);
                if(label.Success)args["marker_color"]="#"+label.Groups[1].Value;
            }
            if(contour)
            {
                foreach(var pair in new[]{Tuple.Create("start_color","起始颜色"),Tuple.Create("end_color","终止颜色")})
                {
                    var color=LastMatch(text,@"(?<![A-Za-z0-9_])(?:"+pair.Item1+"|"+pair.Item2+@")\s*[=:：]?\s*([#A-Za-z0-9]+)\b",RegexOptions.IgnoreCase);
                    if(color.Success)args[pair.Item1]=color.Groups[1].Value;
                }
                var method=LastMatch(text,@"(?<![A-Za-z0-9_])method\s*[=:：]\s*(linear|fill|both)\b",RegexOptions.IgnoreCase);
                if(method.Success)args["method"]=method.Groups[1].Value.ToLowerInvariant();
                else if(ContainsAny(text,"填充等值线","filled contour"))args["method"]="fill";
                else if(ContainsAny(text,"线性等值线","line contour"))args["method"]="linear";
                var target=LastMatch(text,@"(?<![A-Za-z0-9_])output_path\s*[=:：]\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase);
                if(target.Success)args["output_path"]=target.Groups[1].Success?target.Groups[1].Value:(target.Groups[2].Success?target.Groups[2].Value:target.Groups[3].Value);
            }
            return args;
        }
        private static Dictionary<string,object> HeadSeriesArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            if(ContainsAny(text,"当前结果","当前模拟结果","最新结果","current results","latest results","up-to-date results")||Regex.IsMatch(text,@"\brequire_current\s*[=:：]\s*true\b",RegexOptions.IgnoreCase))args["require_current"]=true;
            int value;
            if(TryIndex(text,"行","row",out value))args["row"]=value;
            if(TryIndex(text,"列","col(?:umn)?",out value))args["column"]=value;
            if(TryIndex(text,"层","layer",out value))args["layer"]=value;
            foreach(var name in new[]{"width","height"})
            {
                var match=LastMatch(text,@"(?<![A-Za-z0-9_])"+name+@"\s*[=:：]\s*(\d+)",RegexOptions.IgnoreCase);
                if(match.Success)args[name]=int.Parse(match.Groups[1].Value);
            }
            var mode=LastMatch(text,@"(?<![A-Za-z0-9_])mode\s*[=:：]\s*(auto|period|step)\b",RegexOptions.IgnoreCase);
            if(mode.Success)args["mode"]=mode.Groups[1].Value.ToLowerInvariant();
            else if(ContainsAny(text,"逐期","按期","每期","period mode","per period"))args["mode"]="period";
            else if(ContainsAny(text,"逐步","按步","每步","step mode","per step"))args["mode"]="step";
            return args;
        }
        private static Dictionary<string,object> ZoneBudgetArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            foreach(Match match in Regex.Matches(text,@"(?<![A-Za-z0-9_])(scheme_id|scheme_name|region_id|region_name|scope|layer|row|column|source_layer|target_layer|source_index|target_index|axis|view|index|source_path|source_field|region_name_field|output_path|sheet_name|limit|offset)\s*[=:：]\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase))
                args[match.Groups[1].Value.ToLowerInvariant()]=match.Groups[2].Success?match.Groups[2].Value:(match.Groups[3].Success?match.Groups[3].Value:match.Groups[4].Value.TrimEnd('。','？','?'));
            var viewCopy=ContainsAny(text,"复制","拷贝","copy")&&ContainsAny(text,"层","行","列","layer","row","column","col");
            if(viewCopy)
            {
                if(!args.ContainsKey("axis"))args["axis"]=ContainsAny(text,"行","row")?"row":ContainsAny(text,"列","column","col")?"column":"layer";
                var axis=Convert.ToString(args["axis"]);var chinese=axis=="row"?"行":axis=="column"||axis=="col"?"列":"层";
                var english=axis=="row"?"row":axis=="column"||axis=="col"?"col(?:umn)?":"layer";
                if(!args.ContainsKey("source_index"))
                {
                    var match=Regex.Match(text,@"(?:从|源|from|source)\s*(?:第)?\s*(\d+)\s*(?:"+chinese+"|"+english+@")",RegexOptions.IgnoreCase);
                    if(match.Success)args["source_index"]=match.Groups[1].Value;
                    else {match=Regex.Match(text,@"(?:from|source)\s*"+english+@"\s*(\d+)",RegexOptions.IgnoreCase);if(match.Success)args["source_index"]=match.Groups[1].Value;}
                }
                if(!args.ContainsKey("target_index"))
                {
                    var match=Regex.Match(text,@"(?:到|至|目标|to|target)\s*(?:第)?\s*(\d+)\s*(?:"+chinese+"|"+english+@")",RegexOptions.IgnoreCase);
                    if(match.Success)args["target_index"]=match.Groups[1].Value;
                    else {match=Regex.Match(text,@"(?:to|target)\s*"+english+@"\s*(\d+)",RegexOptions.IgnoreCase);if(match.Success)args["target_index"]=match.Groups[1].Value;}
                }
            }
            if(ContainsAny(text,"导出","export")&&ContainsAny(text,"txt","三列","矩阵视图","matrix view","matrix txt"))
            {
                if(!args.ContainsKey("view"))args["view"]=ContainsAny(text,"行","row")?"row":ContainsAny(text,"列","column","col")?"col":"layer";
                if(!args.ContainsKey("index"))
                {
                    var view=Convert.ToString(args["view"]);var cn=view=="row"?"行":view=="col"||view=="column"?"列":"层";
                    var en=view=="row"?"row":view=="col"||view=="column"?"col(?:umn)?":"layer";
                    var match=Regex.Match(text,@"(?:第\s*)?(\d+)\s*"+cn,RegexOptions.IgnoreCase);
                    if(match.Success)args["index"]=match.Groups[1].Value;
                    else {match=Regex.Match(text,@"\b"+en+@"\s*(\d+)",RegexOptions.IgnoreCase);if(match.Success)args["index"]=match.Groups[1].Value;}
                }
            }
            if(!args.ContainsKey("scheme_id"))
            {
                var match=Regex.Match(text,@"(?:第\s*(\d+)\s*(?:个)?\s*(?:统计分区)?方案|(?:统计分区|分区统计|水量平衡分区)?方案\s*(\d+)|\bscheme\s*(\d+))",RegexOptions.IgnoreCase);
                if(match.Success)args["scheme_id"]=match.Groups.Cast<Group>().Skip(1).First(group=>group.Success).Value;
            }
            if(!args.ContainsKey("region_id"))
            {
                var match=Regex.Match(text,@"(?:第\s*(\d+)\s*(?:个)?\s*(?:区域|分区)|(?:区域|分区|zone|region)\s*(\d+))",RegexOptions.IgnoreCase);
                if(match.Success)args["region_id"]=match.Groups[1].Success?match.Groups[1].Value:match.Groups[2].Value;
            }
            if(!args.ContainsKey("scheme_name"))
            {
                var match=Regex.Match(text,@"方案名\s*[=:：]\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase);
                if(match.Success)args["scheme_name"]=match.Groups[1].Success?match.Groups[1].Value:(match.Groups[2].Success?match.Groups[2].Value:match.Groups[3].Value);
            }
            if(!args.ContainsKey("region_name"))
            {
                var match=Regex.Match(text,@"(?:区域名|分区名)\s*[=:：]\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase);
                if(match.Success)args["region_name"]=match.Groups[1].Success?match.Groups[1].Value:(match.Groups[2].Success?match.Groups[2].Value:match.Groups[3].Value);
            }
            if(!args.ContainsKey("source_layer"))
            {
                var match=Regex.Match(text,@"(?:从|源|from|source)\s*(?:第)?\s*(\d+)\s*(?:层|layer)",RegexOptions.IgnoreCase);
                if(match.Success)args["source_layer"]=match.Groups[1].Value;
            }
            if(!args.ContainsKey("target_layer"))
            {
                var match=Regex.Match(text,@"(?:到|至|目标|to|target)\s*(?:第)?\s*(\d+)\s*(?:层|layer)",RegexOptions.IgnoreCase);
                if(match.Success)args["target_layer"]=match.Groups[1].Value;
            }
            int index;
            if(!args.ContainsKey("layer")&&TryIndex(text,"层","layer",out index))args["layer"]=index;
            if(!args.ContainsKey("row")&&TryIndex(text,"行","row",out index))args["row"]=index;
            if(!args.ContainsKey("column")&&TryIndex(text,"列","col(?:umn)?",out index))args["column"]=index;
            if(!args.ContainsKey("scope"))args["scope"]=ContainsAny(text,"整层","全层","entire layer")?"layer":ContainsAny(text,"整行","全行","entire row")?"row":ContainsAny(text,"整列","全列","entire column")?"column":ContainsAny(text,"全模型","所有网格","全部网格","all cells")?"all":"cell";
            if(!args.ContainsKey("source_path")&&ContainsAny(text,"导入","上传","import","upload","叠置","相交","intersect","overlay"))
            {var path=ExternalDataAnalysisTool.ExtractPath(text);if(!string.IsNullOrWhiteSpace(path))args["source_path"]=path;}
            var renameZone=ContainsAny(text,"重命名","改名","rename")||ContainsAny(text,"修改方案名","修改分区名");
            var deleteZone=ContainsAny(text,"删除","移除","delete","remove");
            args["action"]=renameZone&&args.ContainsKey("region_id")?"rename_region":
                renameZone?"rename_scheme":
                deleteZone&&args.ContainsKey("region_id")?"delete_region":
                deleteZone?"delete_scheme":
                ContainsAny(text,"复制","拷贝","copy layer","copy zone")&&ContainsAny(text,"层","layer")?"copy_layer":"assign";
            if(Convert.ToString(args["action"])=="copy_layer"&&(!args.ContainsKey("source_layer")||!args.ContainsKey("target_layer")))
            {
                var layers=Regex.Matches(text,@"(?:第\s*)?(\d+)\s*层");
                if(layers.Count>=2)
                {
                    if(!args.ContainsKey("source_layer"))args["source_layer"]=layers[0].Groups[1].Value;
                    if(!args.ContainsKey("target_layer"))args["target_layer"]=layers[layers.Count-1].Groups[1].Value;
                }
            }
            if(viewCopy&&Convert.ToString(args["axis"])=="layer")
            {
                if(!args.ContainsKey("source_index")&&args.ContainsKey("source_layer"))args["source_index"]=args["source_layer"];
                if(!args.ContainsKey("target_index")&&args.ContainsKey("target_layer"))args["target_index"]=args["target_layer"];
            }
            return args;
        }
        private static string OtherOutputFileAlias(string text)
        {
            // Chinese TXT output names are emitted by the original SkyCoMuS writer.
            // Keep the physical name when it is explicit so a nearby English file
            // cannot silently replace the requested source.
            var physicalNames=new[]{
                "地下水系统水量平衡输出表.out","含水层水量平衡输出表.out",
                "湖泊_水量平衡输出表.out","湖泊_水位库容曲线数据输出表.out",
                "季节性河流_河道单元水量平衡输出表.out","季节性河流_河段单元水量平衡输出表.out","季节性河流_模拟次序输出表.out",
                "水库_水位库容曲线数据输出表.out","地面沉降_网格单元输出表.out",
                "地面沉降_无延迟夹层体输出表.out","地面沉降_有延迟夹层体输出表.out",
                "统计分区_流量关系输出表.out","统计分区_水量平衡输出表.out",
                "夹层体输出表.out","地面沉降量输出表.out"
            };
            foreach(var name in physicalNames)
                if(text.IndexOf(name.Substring(0,name.Length-4),StringComparison.OrdinalIgnoreCase)>=0)return name;
            var names=new[]{
                new[]{"地下水系统水量平衡输出","GDWBD.out"},new[]{"含水层水量平衡输出","LYRBD.out"},
                new[]{"湖泊水量平衡输出","LAKBD.out"},new[]{"湖泊水位库容曲线","LAKSEG.out"},
                new[]{"河道单元水量平衡输出","SEGMBD.out"},new[]{"河段单元水量平衡输出","RECHBD.out"},
                new[]{"季节性河流模拟次序","SIMORD.out"},new[]{"水库水位库容曲线","RESSEG.out"},
                new[]{"地面沉降无延迟夹层体输出","NDB.out"},new[]{"地面沉降有延迟夹层体输出","DB.out"},
                new[]{"地面沉降网格单元输出","SUB.out"},new[]{"地面沉降夹层体输出","IBS.out"},
                new[]{"统计分区流量关系输出","REGFR.out"},new[]{"统计分区水量平衡输出","REGBD.out"},
                new[]{"地面沉降量输出","GSOT.out"}
            };
            foreach(var pair in names)if(text.IndexOf(pair[0],StringComparison.OrdinalIgnoreCase)>=0)return pair[1];
            return null;
        }
        private static Dictionary<string,object> OtherOutputArgs(string text,Match fileMatch,string alias)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            if(fileMatch.Success)args["file"]=fileMatch.Groups[1].Value.ToUpperInvariant()+".out";
            else if(alias!=null)args["file"]=alias;
            foreach(Match match in Regex.Matches(text,@"(?<![A-Za-z0-9_])([A-Za-z][A-Za-z0-9_]{0,31})\s*[=:：]\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase))
            {
                var key=match.Groups[1].Value.ToLowerInvariant();
                var value=match.Groups[2].Success?match.Groups[2].Value:(match.Groups[3].Success?match.Groups[3].Value:match.Groups[4].Value.TrimEnd('?','？','。'));
                if(key=="file"||key=="directory"||key=="output_path"||key=="field"||key=="limit"||key=="offset"||key=="require_current"||key=="period"||key=="step"||key=="layer"||key=="row"||key=="column"||Regex.IsMatch(key,@"^[a-z][a-z0-9_]{1,30}$"))args[key]=value;
            }
            int index;
            if(!args.ContainsKey("period")&&TryIndex(text,"期","period",out index))args["period"]=index;
            if(!args.ContainsKey("step")&&TryIndex(text,"步","step",out index))args["step"]=index;
            if(!args.ContainsKey("layer")&&TryIndex(text,"层","layer",out index))args["layer"]=index;
            if(!args.ContainsKey("row")&&TryIndex(text,"行","row",out index))args["row"]=index;
            if(!args.ContainsKey("column")&&TryIndex(text,"列","col(?:umn)?",out index))args["column"]=index;
            if(!args.ContainsKey("lakeid")&&TryIndex(text,"湖泊","lake",out index))args["lakeid"]=index;
            if(!args.ContainsKey("segmid")&&TryIndex(text,"河道","segment",out index))args["segmid"]=index;
            if(ContainsAny(text,"当前结果","当前模拟结果","最新结果","current results","latest results")&&!args.ContainsKey("require_current"))args["require_current"]=true;
            return args;
        }
        private static Dictionary<string,object> ComparisonArgs(string text,string tool)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var allowed=new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "observed_path","simulated_path","before_path","after_path","key_column","value_column",
                "unit_column","quantity_column","observed_key_column","simulated_key_column","before_key_column","after_key_column",
                "observed_value_column","simulated_value_column","before_value_column","after_value_column",
                "observed_unit","simulated_unit","before_unit","after_unit","observed_quantity","simulated_quantity","before_quantity","after_quantity","unit","quantity"
            };
            foreach(Match match in Regex.Matches(text,@"(?<![A-Za-z0-9_])([A-Za-z_]+)\s*=\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase))
            {
                var key=match.Groups[1].Value;
                if(allowed.Contains(key))args[key]=match.Groups[2].Success?match.Groups[2].Value:(match.Groups[3].Success?match.Groups[3].Value:match.Groups[4].Value);
            }
            var left=tool=="CALCULATE_HEAD_CHANGE"?"before":"observed";
            var right=tool=="CALCULATE_HEAD_CHANGE"?"after":"simulated";
            object shared;
            if(args.TryGetValue("unit",out shared)){args[left+"_unit"]=shared;args[right+"_unit"]=shared;args.Remove("unit");}
            if(args.TryGetValue("quantity",out shared)){args[left+"_quantity"]=shared;args[right+"_quantity"]=shared;args.Remove("quantity");}
            var paths=Regex.Matches(text,@"[""']([^""']+\.(?:csv|tsv))[""']",RegexOptions.IgnoreCase);
            if(paths.Count>=2)
            {
                if(!args.ContainsKey(left+"_path"))args[left+"_path"]=paths[0].Groups[1].Value;
                if(!args.ContainsKey(right+"_path"))args[right+"_path"]=paths[1].Groups[1].Value;
            }
            return args;
        }
        private static bool HasTerm(string text,string term)
        {
            return LastTermIndex(text,term)>=0;
        }
        private static int LastTermIndex(string text,string term)
        {
            if(string.IsNullOrEmpty(text)||string.IsNullOrEmpty(term))return -1;
            if(!Regex.IsMatch(term,@"[A-Za-z]"))return text.LastIndexOf(term,StringComparison.OrdinalIgnoreCase);
            var matches=Regex.Matches(text,@"(?<![A-Za-z])"+Regex.Escape(term)+@"(?![A-Za-z])",RegexOptions.IgnoreCase);
            return matches.Count==0?-1:matches[matches.Count-1].Index;
        }
        private static bool IsGreeting(string t){var s=(t??string.Empty).Trim().Trim('。','！','!','?','？','.',',','，');return string.Equals(s,"你好",StringComparison.OrdinalIgnoreCase)||string.Equals(s,"您好",StringComparison.OrdinalIgnoreCase)||string.Equals(s,"hello",StringComparison.OrdinalIgnoreCase)||string.Equals(s,"hi",StringComparison.OrdinalIgnoreCase)||string.Equals(s,"hey",StringComparison.OrdinalIgnoreCase)||string.Equals(s,"嗨",StringComparison.OrdinalIgnoreCase);}
        private static bool IsReadOnlyQuestion(string t){return ContainsAny(t,"什么","如何","怎么","有哪些","有什么","是否","情况","状态","查询","读取","查看","解释","介绍","多少","了吗","怎么样","为何","为什么","原因","吗","?","？","what ","how ","why ","reason ","which ","show ","list ","describe ","explain ","status");}
        private static bool IsRunRequest(string t)
        {
            if(IsReadOnlyQuestion(t)&&!ContainsAny(t,"请运行","帮我运行","请开始运行","please run","can you run"))return false;
            var text=t??string.Empty;
            if(ContainsAny(text,"不要运行","不运行","无需运行","不要模拟","不模拟","don't run","do not run","without running"))return false;
            // A file path can contain a directory such as "loopback-run" or
            // "execute-data". Remove absolute path tokens before checking the
            // standalone English command so external-data requests cannot be
            // expanded into a model-run pipeline.
            var commandText=Regex.Replace(text,@"(?:[A-Za-z]:\\|\\\\)[^\r\n""'，；;]+"," ");
            return ContainsAny(text,"运行当前模型","运行模型","开始运行","重新运行","开始模拟","重新模拟","执行模拟","执行模型")||
                Regex.IsMatch(commandText,@"\b(?:please\s+)?(?:run|simulate|execute)\b",RegexOptions.IgnoreCase)&&
                !ContainsAny(text,"run status","run result","simulation result","运行状态","模拟结果","运行结果");
        }
        private static bool IsCreate(string t){return (ContainsAny(t,"创建","新建")||HasTerm(t,"create")||HasTerm(t,"new"))&&(ContainsAny(t,"工程","项目")||HasTerm(t,"project"));}
        internal static Dictionary<string,object> ExtractParameterUpdates(string t)
        {
            var d=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase); Match m;
            // A question containing a possible value is still a question. For
            // example, "迭代次数设为 100 是否合理？" must never become a write plan.
            if(IsReadOnlyQuestion(t))return d;
            // Singular layer/row/col words are coordinate selectors. Require
            // plural dimension wording here so a matrix request never mutates
            // NUMROW/NUMCOL/NUMLYR as a side effect.
            m=LastMatch(t,@"(?:行数|\brows\b)\s*(?:设置|设|改|调整)?\s*(?:为|是|成|到|=|:|to)?\s*(\d+)",RegexOptions.IgnoreCase);if(m.Success)d["NUMROW"]=int.Parse(m.Groups[1].Value);
            m=LastMatch(t,@"(?:列数|\bcols\b|\bcolumns\b)\s*(?:设置|设|改|调整)?\s*(?:为|是|成|到|=|:|to)?\s*(\d+)",RegexOptions.IgnoreCase);if(m.Success)d["NUMCOL"]=int.Parse(m.Groups[1].Value);
            m=LastMatch(t,@"(?:层数|\blayers\b|\bnumber\s+of\s+layers\b)\s*(?:设置|设|改|调整)?\s*(?:为|是|成|到|=|:|to)?\s*(\d+)",RegexOptions.IgnoreCase);if(m.Success)d["NUMLYR"]=int.Parse(m.Groups[1].Value);
            m=LastMatch(t,@"(?:网格尺寸|网格大小|grid\s*(?:size|dimensions?))\s*(?:为|是|等于|to|=|:)?\s*(\d+)\s*[x×,，]\s*(\d+)(?:\s*[x×,，]\s*(\d+))?",RegexOptions.IgnoreCase);if(m.Success){d["NUMROW"]=int.Parse(m.Groups[1].Value);d["NUMCOL"]=int.Parse(m.Groups[2].Value);if(m.Groups[3].Success)d["NUMLYR"]=int.Parse(m.Groups[3].Value);}
            m=LastMatch(t,@"(?:迭代次数|最大迭代|iterations?|maxit)\s*(?:设置|设|改|调整)?\s*(?:为|是|成|到|=|to|:)?\s*(\d+)",RegexOptions.IgnoreCase);if(m.Success)d["MAXIT"]=int.Parse(m.Groups[1].Value);
            var controlFields=new HashSet<string>(new[]{"NUMROW","NUMCOL","NUMLYR","XSTCORD","YSTCORD","INTBLKM","SIMTYPE","DIMUNIT","TIMEUNIT","MAXIT","SIMMTHD","LAMBDA","ISOLVE","DAMP","HCLOSE","RCLOSE","IRELAX","THETA","GAMMA","AKAPPA","NITER","HNOFLO","ICHFLG","IWDFLG","WETFCT","IWETIT","IHDWET","IREGSTA","IMULTD","NUMTD"},StringComparer.OrdinalIgnoreCase);
            foreach(Match item in Regex.Matches(t,@"(?<![A-Za-z0-9_])([A-Za-z][A-Za-z0-9_]*)\s*[=:：]\s*(?:""([^""]+)""|'([^']+)'|([^\s,，;；]+))",RegexOptions.IgnoreCase))
            {
                var key=item.Groups[1].Value.ToUpperInvariant();
                if(controlFields.Contains(key))d[key]=item.Groups[2].Success?item.Groups[2].Value:(item.Groups[3].Success?item.Groups[3].Value:item.Groups[4].Value);
            }
            var numericAliases=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase)
            {
                {"DAMP",new[]{"阻尼系数"}},{"HCLOSE",new[]{"水头收敛阈值"}},{"RCLOSE",new[]{"残差收敛阈值"}},
                {"LAMBDA",new[]{"加速因子"}},{"HNOFLO",new[]{"无流单元水头标志值"}},{"WETFCT",new[]{"复湿系数"}},
                {"IWETIT",new[]{"复湿迭代间隔"}},{"NUMTD",new[]{"时间步长数量"}},{"NITER",new[]{"松弛迭代次数"}},
                {"THETA",new[]{"水头变化权重","水头权重","head change weight"}},{"GAMMA",new[]{"流量变化权重","flow change weight"}},
                {"AKAPPA",new[]{"松弛系数","relaxation coefficient"}},{"XSTCORD",new[]{"网格原点X","网格原点 X","grid origin X"}},
                {"YSTCORD",new[]{"网格原点Y","网格原点 Y","grid origin Y"}}
            };
            foreach(var pair in numericAliases)
            {
                double value;if(TryNamedNumber(t,pair.Value,out value))d[pair.Key]=value;
            }
            var switches=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase)
            {
                {"IWDFLG",new[]{"干湿转换"}},{"IRELAX",new[]{"松弛"}},{"ICHFLG",new[]{"定水头单元流量计算"}},
                {"IREGSTA",new[]{"分区统计"}},{"IMULTD",new[]{"多时间步长"}}
            };
            foreach(var pair in switches)
            {
                foreach(var alias in pair.Value)
                {
                    if(ContainsAny(t,"启用"+alias,"开启"+alias))d[pair.Key]=1;
                    if(ContainsAny(t,"禁用"+alias,"关闭"+alias))d[pair.Key]=0;
                }
            }
            if(Regex.IsMatch(t,@"(?:层间导水方式|含水层参数方式|网格参数方式|aquifer parameter mode|grid parameter mode|INTBLKM)\D{0,18}\bBCF\b|\bBCF\b\D{0,18}(?:层间导水方式|含水层参数方式|网格参数方式|aquifer parameter mode|grid parameter mode)",RegexOptions.IgnoreCase))d["INTBLKM"]=1;
            if(Regex.IsMatch(t,@"(?:层间导水方式|含水层参数方式|网格参数方式|aquifer parameter mode|grid parameter mode|INTBLKM)\D{0,18}\bLPF\b|\bLPF\b\D{0,18}(?:层间导水方式|含水层参数方式|网格参数方式|aquifer parameter mode|grid parameter mode)",RegexOptions.IgnoreCase))d["INTBLKM"]=2;
            if(Regex.IsMatch(t,@"(?:切换|改用|采用|设置为|设置成|设成|改成|switch\s+to|use)\s*(?:到|为|成|to)?\s*(?<![A-Za-z])BCF(?![A-Za-z])",RegexOptions.IgnoreCase))d["INTBLKM"]=1;
            if(Regex.IsMatch(t,@"(?:切换|改用|采用|设置为|设置成|设成|改成|switch\s+to|use)\s*(?:到|为|成|to)?\s*(?<![A-Za-z])LPF(?![A-Za-z])",RegexOptions.IgnoreCase))d["INTBLKM"]=2;
            if(Regex.IsMatch(t,@"(?:模拟类型|水流类型|simulation type|flow type|SIMTYPE)\D{0,18}(?:非稳定流|非稳态|瞬态|unsteady|transient)",RegexOptions.IgnoreCase))d["SIMTYPE"]=2;
            else if(Regex.IsMatch(t,@"(?:模拟类型|水流类型|simulation type|flow type|SIMTYPE)\D{0,18}(?:稳定流|稳态|steady)",RegexOptions.IgnoreCase))d["SIMTYPE"]=1;
            if(Regex.IsMatch(t,@"(?:模拟方法|计算方法|simulation method|calculation method|SIMMTHD)\D{0,18}(?:\bAAC\b|\bACC\b)",RegexOptions.IgnoreCase))d["SIMMTHD"]=1;
            if(Regex.IsMatch(t,@"(?:模拟方法|计算方法|simulation method|calculation method|SIMMTHD)\D{0,18}\bMODFLOW\b",RegexOptions.IgnoreCase))d["SIMMTHD"]=2;
            if(Regex.IsMatch(t,@"(?:求解器|求解方法|solver|solution method|ISOLVE)\D{0,18}\bSIP\b",RegexOptions.IgnoreCase))d["ISOLVE"]=1;
            if(Regex.IsMatch(t,@"(?:求解器|求解方法|solver|solution method|ISOLVE)\D{0,18}\bPCG\b",RegexOptions.IgnoreCase))d["ISOLVE"]=2;
            var lengthUnit=LastMatch(t,@"(?:长度单位|空间单位|length unit|spatial unit|DIMUNIT)\s*(?:设置|设|改|调整|set|change)?\s*(?:为|是|成|到|=|:|：|to)?\s*(毫米|厘米|分米|千米|公里|米|mm|cm|dm|km|m)(?![A-Za-z])",RegexOptions.IgnoreCase);
            if(lengthUnit.Success)
            {
                var unit=lengthUnit.Groups[1].Value.ToLowerInvariant();
                d["DIMUNIT"]=unit=="毫米"?"mm":unit=="厘米"?"cm":unit=="分米"?"dm":unit=="千米"||unit=="公里"?"km":unit=="米"?"m":unit;
            }
            var timeUnit=LastMatch(t,@"(?:时间单位|time unit|TIMEUNIT)\s*(?:设置|设|改|调整|set|change)?\s*(?:为|是|成|到|=|:|：|to)?\s*(秒|分钟|小时|天|日|月|年|second|minute|hour|day|month|year)(?![A-Za-z])",RegexOptions.IgnoreCase);
            if(timeUnit.Success)
            {
                var unit=timeUnit.Groups[1].Value.ToLowerInvariant();
                d["TIMEUNIT"]=unit=="秒"?"second":unit=="分钟"?"minute":unit=="小时"?"hour":unit=="天"||unit=="日"?"day":unit=="月"?"month":unit=="年"?"year":unit;
            }
            return d;
        }
        private static Dictionary<string,object> ModelTableArgs(string text)
        {
            var result=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var table=LastMatch(text,@"(?:\btable|数据表|表)\s*[=:：]\s*([A-Za-z][A-Za-z0-9_]*)",RegexOptions.IgnoreCase);
            if(!table.Success)return result;
            result["table"]=table.Groups[1].Value;
            var scoped=text.Substring(table.Index);
            var mode=LastMatch(scoped,@"(?:\bmode|模式)\s*[=:：]\s*(update|upsert|insert|replace)\b",RegexOptions.IgnoreCase);
            result["mode"]=mode.Success?mode.Groups[1].Value.ToLowerInvariant():"update";
            var values=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            foreach(Match item in Regex.Matches(scoped,@"(?<![A-Za-z0-9_])([A-Za-z][A-Za-z0-9_]*)\s*=\s*(?:""([^""]*)""|'([^']*)'|(-?\d+(?:\.\d+)?))",RegexOptions.IgnoreCase))
            {
                var key=item.Groups[1].Value;
                if(string.Equals(key,"table",StringComparison.OrdinalIgnoreCase)||string.Equals(key,"mode",StringComparison.OrdinalIgnoreCase))continue;
                if(item.Groups[2].Success)values[key]=item.Groups[2].Value;
                else if(item.Groups[3].Success)values[key]=item.Groups[3].Value;
                else if(item.Groups[4].Value.IndexOf('.')>=0)values[key]=double.Parse(item.Groups[4].Value,System.Globalization.CultureInfo.InvariantCulture);
                else values[key]=long.Parse(item.Groups[4].Value,System.Globalization.CultureInfo.InvariantCulture);
            }
            result["values"]=values;
            return result;
        }
        private static Dictionary<string,object> ProjectArgs(string t)
        {
            var d=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var quoted=LastMatch(t, "[\\\"'](?<quoted>[A-Za-z]:\\\\[^\\\"']+)[\\\"']", RegexOptions.IgnoreCase);
            var plain=LastMatch(t, @"(?<![""'])(?<plain>[A-Za-z]:\\[^,，;；。！？\r\n]+?)(?=\s+(?:(?:项目名称|工程名称|项目名|工程名|叫做|叫|命名为|创建|新建|项目|工程)|(?:project\s*name|named|create)\b)|[,，;；。！？]|$)", RegexOptions.IgnoreCase);
            var p=quoted.Success&&(!plain.Success||quoted.Index>plain.Index)?quoted:plain;
            if(p.Success) { var path=p.Groups["quoted"].Success?p.Groups["quoted"].Value:p.Groups["plain"].Value; d["workspace_path"]=path.Trim().TrimEnd('\\'); }
            var n=LastMatch(t, @"(?:项目名称|工程名称|项目名|工程名|名字叫|命名为|叫做|叫|project\s*name|name\s+it|named)\s*(?:为|是|[:=：])?\s*([A-Za-z0-9_\-一-龥]+)", RegexOptions.IgnoreCase);
            if(n.Success) d["project_name"]=n.Groups[1].Value;
            return d;
        }
        private static Dictionary<string,object> ProjectLifecycleArgs(string text)
        {
            var args=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
            var quoted=LastMatch(text,"[\\\"'](?<path>[A-Za-z]:\\\\[^\\\"']+?\\.mxd)[\\\"']",RegexOptions.IgnoreCase);
            var plain=LastMatch(text,@"(?<path>[A-Za-z]:\\[^\r\n""']+?\.mxd)\b",RegexOptions.IgnoreCase);
            var match=quoted.Success&&(!plain.Success||quoted.Index>=plain.Index)?quoted:plain;
            if(match.Success)args["mxd_path"]=match.Groups["path"].Value.Trim();
            return args;
        }
        private static Dictionary<string,object> BoundaryArgs(string t)
        {
            var d=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase); string b=null;
            if(ContainsAny(t,"季节河","季节性河流")||HasTerm(t,"seasonal river")||HasTerm(t,"stream"))return d;
            var map=new Dictionary<string,string>{{"补给","rch"},{"recharge","rch"},{"RCH","rch"},{"井","wel"},{"well","wel"},{"wells","wel"},{"WEL","wel"},{"排水","drn"},{"drain","drn"},{"DRN","drn"},{"河流","riv"},{"river","riv"},{"RIV","riv"},{"通用水头","ghb"},{"general head","ghb"},{"GHB","ghb"},{"定水头","shb"},{"specified head","shb"},{"SHB","shb"},{"蒸发","evt"},{"evaporation","evt"},{"EVT","evt"},{"屏障","hfb"},{"barrier","hfb"},{"HFB","hfb"},{"夹层","ibs"},{"interbed","ibs"},{"IBS","ibs"}};
            var latest=-1;foreach(var x in map){var at=LastTermIndex(t,x.Key);if(at>latest){latest=at;b=x.Value;}}if(b==null)return d;d["boundary"]=b;
            int index;
            if(TryIndex(t,"期","period",out index))d["period"]=index;
            if(TryIndex(t,"层","layer",out index))d["layer"]=index;
            if(TryIndex(t,"行","row",out index))d["row"]=index;
            if(TryIndex(t,"列","col(?:umn)?",out index))d["col"]=index;
            Match m;
            m=LastMatch(t,@"(?:值|数值|value|rate|流量|补给量|设为|设置为|设置成|改为|改成)\s*[=:：]?\s*(-?\d+(?:\.\d+)?)",RegexOptions.IgnoreCase);
            if(m.Success){double v=double.Parse(m.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture);if(b=="rch")d["rch"]=v;else if(b=="wel")d["wellr"]=v;else if(b=="shb")d["shead"]=v;}
            foreach(var field in BoundaryRequiredFields(b))
            {
                if(field=="period"||field=="layer"||field=="row"||field=="col")continue;
                double number;
                if(TryNamedNumber(t,BoundaryFieldAliases(field),out number))d[field]=number;
            }
            if(b=="hfb")
            {
                if(IsHfbRemoval(t))d["pos"]=0;
                else if(!d.ContainsKey("pos"))
                {
                    var direction=LastMatch(t,@"(?:屏障方向|屏障位置|方向|朝向|朝|向|barrier orientation|barrier position|POS)\s*(?:设为|设置为|为|=|:|：|to)?\s*(北|东|南|西|north|east|south|west)",RegexOptions.IgnoreCase);
                    if(direction.Success)
                    {
                        var name=direction.Groups[1].Value.ToLowerInvariant();
                        d["pos"]=name=="北"||name=="north"?1:name=="东"||name=="east"?2:name=="南"||name=="south"?3:4;
                    }
                }
            }
            return d;
        }
        private static string[] BoundaryFieldAliases(string field)
        {
            switch(field)
            {
                case "rch": return new[]{"RECHR","RCH","补给量","补给率"};
                case "wellr": return new[]{"WELLR","井流量","抽水量","流量"};
                case "satthr": return new[]{"SATTHR","饱和厚度阈值"};
                case "cond": return new[]{"COND","导水系数","水力传导系数"};
                case "delev": return new[]{"DELEV","排水高程"};
                case "rivbtm": return new[]{"RIVBTM","河底高程","河床底板"};
                case "shead": return new[]{"SHEAD","起始水头","初始水头"};
                case "ehead": return new[]{"EHEAD","结束水头","末水头"};
                case "etexp": return new[]{"ETEXP","蒸发指数"};
                case "etsurf": return new[]{"ETSURF","蒸发面高程","蒸发面"};
                case "etrate": return new[]{"ETRATE","蒸发率","蒸散发率"};
                case "etmxd": return new[]{"ETMXD","最大蒸发深度","蒸发极限深度"};
                case "pos": return new[]{"POS","屏障位置","屏障方向","barrier position","barrier orientation"};
                case "hcdw": return new[]{"HCDW","屏障导水系数","屏障导水能力","导水系数","barrier conductance"};
                case "hc": return new[]{"HC","夹层压缩系数"};
                case "sfe": return new[]{"SFE","弹性贮水系数"};
                case "sfv": return new[]{"SFV","非弹性贮水系数"};
                case "com": return new[]{"COM","夹层初始水头"};
                default: return new[]{field.ToUpperInvariant()};
            }
        }
        private static bool TryNamedNumber(string text,IEnumerable<string> aliases,out double value)
        {
            value=0;var latest=-1;
            foreach(var alias in aliases)
            {
                var token=Regex.IsMatch(alias,@"[A-Za-z]")?@"(?<![A-Za-z])"+Regex.Escape(alias)+@"(?![A-Za-z])":Regex.Escape(alias);
                foreach(Match match in Regex.Matches(text,token+@"\s*(?:设置|设|改|调整|set|change|adjust|uniformly|uniform)?\s*(?:为|是|成|到|to|=|:|：)?\s*([-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][-+]?\d+)?)(?![A-Za-z0-9_.])",RegexOptions.IgnoreCase))
                {
                    double parsed;
                    if(match.Index>latest&&double.TryParse(match.Groups[1].Value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out parsed)){latest=match.Index;value=parsed;}
                }
            }
            return latest>=0;
        }
        private static IEnumerable<string> BoundaryRequiredFields(string boundary)
        {
            switch(boundary)
            {
                case "rch": return new[]{"period","layer","row","col","rch"};
                case "wel": return new[]{"period","layer","row","col","wellr","satthr"};
                case "drn": return new[]{"period","layer","row","col","cond","delev"};
                case "riv": return new[]{"period","layer","row","col","cond","rivbtm","shead","ehead"};
                case "ghb": return new[]{"period","layer","row","col","cond","shead","ehead"};
                case "shb": return new[]{"period","layer","row","col","shead","ehead"};
                case "evt": return new[]{"period","layer","row","col","etexp","etsurf","etrate","etmxd"};
                case "hfb": return new[]{"period","layer","row","col","pos","hcdw"};
                case "ibs": return new[]{"layer","row","col","hc","sfe","sfv","com"};
                default: return new string[0];
            }
        }
        private static bool TryIndex(string text,string chinese,string englishRegex,out int value)
        {
            const string number=@"[0-9零〇一二两三四五六七八九十百]+";
            var match=LastMatch(text,@"(?:第\s*("+number+@")\s*"+chinese+@"|(?:"+chinese+"|"+englishRegex+@")\s*[=:：]?\s*("+number+@")|\b(first|second|third|fourth|fifth|sixth|seventh|eighth|ninth|tenth)\s+(?:"+englishRegex+@")\b)",RegexOptions.IgnoreCase);
            value=0;
            if(!match.Success)return false;
            if(match.Groups[3].Success)
            {
                var words=new[]{"first","second","third","fourth","fifth","sixth","seventh","eighth","ninth","tenth"};
                value=Array.FindIndex(words,word=>word.Equals(match.Groups[3].Value,StringComparison.OrdinalIgnoreCase))+1;
                return value>0;
            }
            var token=match.Groups[1].Success?match.Groups[1].Value:match.Groups[2].Value;
            if(int.TryParse(token,out value))return value>0;
            var digits=new Dictionary<char,int>{{'零',0},{'〇',0},{'一',1},{'二',2},{'两',2},{'三',3},{'四',4},{'五',5},{'六',6},{'七',7},{'八',8},{'九',9}};
            var total=0;var current=0;
            foreach(var character in token)
            {
                if(character=='百'){total+=(current==0?1:current)*100;current=0;}
                else if(character=='十'){total+=(current==0?1:current)*10;current=0;}
                else if(digits.ContainsKey(character))current=digits[character];
                else return false;
            }
            value=total+current;
            return value>0;
        }
        private static List<int> IndexMentions(string text,string chinese,string englishRegex)
        {
            var indices=new List<int>();
            const string numeral=@"[0-9零〇一二两三四五六七八九十百]+";
            var pattern=@"(?:第\s*"+numeral+@"\s*"+chinese+@"|"+chinese+@"\s*[=:：]?\s*"+numeral+
                @"|\b(?:first|second|third|fourth|fifth|sixth|seventh|eighth|ninth|tenth)\s+(?:"+englishRegex+@")\b|\b(?:"+englishRegex+@")\s*[=:：]?\s*[0-9]+\b)";
            foreach(Match match in Regex.Matches(text??string.Empty,pattern,RegexOptions.IgnoreCase))
            {
                int index;if(TryIndex(match.Value,chinese,englishRegex,out index))indices.Add(index);
            }
            return indices;
        }
        private static Dictionary<string,object> SurfaceArgs(string t)
        {
            var d=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase); string surface=null;
            var top=Math.Max(LastTermIndex(t,"顶板"),LastTermIndex(t,"top"));
            var bottom=Math.Max(LastTermIndex(t,"底板"),LastTermIndex(t,"bottom"));
            if(top<0&&bottom<0)return d;surface=top>bottom?"top":"bottom";d["surface"]=surface;
            int index;
            if(TryIndex(t,"层","layer",out index))d["layer"]=index;
            if(TryIndex(t,"行","row",out index))d["row"]=index;
            if(TryIndex(t,"列","col(?:umn)?",out index))d["col"]=index;
            var m=LastMatch(t,@"(?:值|数值|value|elevation|高程|设为|设置为|设置成|改为|改成)\s*[=:：]?\s*(-?\d+(?:\.\d+)?)",RegexOptions.IgnoreCase);
            if(m.Success)d["value"]=double.Parse(m.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture);
            return d;
        }
        private static Dictionary<string,object> DomainArgs(string t)
        {
            var d=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase); string domain=null;
            var domainTerms=new Dictionary<string,string>{{"季节河","stream_grid"},{"季节性河流","stream_grid"},{"河道","stream_grid"},{"stream","stream_grid"},{"seasonal river","stream_grid"},{"湖泊","lake_grid"},{"lake","lake_grid"},{"水库","reservoir_grid"},{"reservoir","reservoir_grid"},{"沉降","subsidence_no_delay_grid"},{"地面沉降","subsidence_no_delay_grid"},{"subsidence","subsidence_no_delay_grid"}};
            var latest=-1;foreach(var pair in domainTerms){var at=LastTermIndex(t,pair.Key);if(at>latest){latest=at;domain=pair.Value;}}
            if(domain=="subsidence_no_delay_grid"&&(ContainsAny(t,"延迟")||HasTerm(t,"delay")))domain="subsidence_delay_grid";
            if(domain==null)return d;
            if(ContainsAny(t,"控制参数","control parameter","simulation control")) domain=domain.Split('_')[0]+"_control";
            else if(ContainsAny(t,"期间参数","period parameter","period settings") && !ContainsAny(t,"行","row","列","col")) domain=domain.Split('_')[0]+"_period";
            else if(domain.StartsWith("stream",StringComparison.OrdinalIgnoreCase) && ContainsAny(t,"用水","water use")) domain="stream_rch";
            else if(domain.StartsWith("stream",StringComparison.OrdinalIgnoreCase) && ContainsAny(t,"排水","drainage")) domain="stream_drainage";
            var values=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase); Match m; int index;
            if(TryIndex(t,"期","period",out index)) values["IPER"]=index;
            if(TryIndex(t,"层","layer",out index)) values["ILYR"]=index;
            if(TryIndex(t,"行","row",out index)) values["IROW"]=index;
            if(TryIndex(t,"列","col(?:umn)?",out index)) values["ICOL"]=index;
            m=LastMatch(t, @"(?:第\s*(\d+)\s*(?:段|个湖泊|个水库)|(?:段|segment|湖泊|水库|编号|id)\s*[=:：]?\s*(\d+))", RegexOptions.IgnoreCase);
            if(m.Success) { var id=int.Parse(m.Groups[1].Success?m.Groups[1].Value:m.Groups[2].Value); if(domain=="stream_rch")values["WUREGID"]=id; else if(domain.StartsWith("stream",StringComparison.OrdinalIgnoreCase)) values["SEGMID"]=id; else if(domain.StartsWith("lake",StringComparison.OrdinalIgnoreCase)) values["LAKEID"]=id; else if(domain.StartsWith("reservoir",StringComparison.OrdinalIgnoreCase)) values["RESID"]=id; }
            m=LastMatch(t, @"(?:单元|cell)\s*(?:编号|id)?\s*[=:：]?\s*(\d+)", RegexOptions.IgnoreCase); if(m.Success && domain.EndsWith("_grid",StringComparison.OrdinalIgnoreCase)) values["CELLID"]=int.Parse(m.Groups[1].Value);
            m=LastMatch(t, @"(?:值|数值|value|系数|流量|conductance|cond|导水系数|设为|设置为|设置成|改为|改成)\s*[=:：]?\s*(-?\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);
            if(m.Success) { var v=double.Parse(m.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture); if(domain=="stream_rch") values["HCDW"]=v; else if(domain=="stream_drainage") values["COND"]=v; else if(domain.EndsWith("_grid",StringComparison.OrdinalIgnoreCase)&&!domain.StartsWith("subsidence",StringComparison.OrdinalIgnoreCase)) values["BTM"]=v; else if(domain.IndexOf("period",StringComparison.OrdinalIgnoreCase)>=0) values["RCHCOE"]=v; else if(!domain.StartsWith("subsidence",StringComparison.OrdinalIgnoreCase)) values["HC"]=v; }
            foreach(Match fm in Regex.Matches(t, @"([A-Za-z][A-Za-z0-9_]*)\s*[=:：]\s*(-?\d+(?:\.\d+)?)", RegexOptions.IgnoreCase)) { double v; if(double.TryParse(fm.Groups[2].Value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out v)) values[fm.Groups[1].Value]=v; }
            d["domain"]=domain; d["values"]=values; return d;
        }
        private static IEnumerable<string> DomainRequiredKeys(string domain)
        {
            switch(domain)
            {
                case "stream_grid": return new[]{"SEGMID","CELLID","ILYR","IROW","ICOL"};
                case "stream_period": return new[]{"IPER","SEGMID"};
                case "stream_control": return new[]{"SEGMID"};
                case "stream_rch": return new[]{"WUREGID","ILYR","IROW","ICOL"};
                case "stream_drainage": return new[]{"SEGMID","ILYR","IROW","ICOL"};
                case "lake_grid": return new[]{"LAKEID","ILYR","IROW","ICOL"};
                case "lake_period": return new[]{"IPER","LAKEID"};
                case "lake_control": return new[]{"LAKEID"};
                case "reservoir_grid": return new[]{"RESID","ILYR","IROW","ICOL"};
                case "reservoir_period": return new[]{"IPER","RESID"};
                case "reservoir_control": return new[]{"RESID"};
                case "subsidence_media": return new[]{"IMZ"};
                case "subsidence_no_delay_layer": return new[]{"INDB","ILYR"};
                case "subsidence_delay_layer": return new[]{"IDB","ILYR"};
                case "subsidence_no_delay_grid": return new[]{"INDB","IROW","ICOL"};
                case "subsidence_delay_grid": return new[]{"IDB","IROW","ICOL"};
                default: return new string[0];
            }
        }
        private static bool IsOptions(string t){return ContainsAny(t,"设置方式","有哪些方式","options","scheme");}
        private static string Detect(string t)
        {
            if(!ContainsAny(t,"打开","显示","设置","配置","创建","新建","修改","编辑","运行","提取","生成","请","帮我")&&!HasTerm(t,"open")&&!HasTerm(t,"show")&&!HasTerm(t,"set")&&!HasTerm(t,"create")&&!HasTerm(t,"edit")&&!HasTerm(t,"build"))return null;
            var rules=new Dictionary<string,string>{{"网格","CREATE_GRID"},{"grid","CREATE_GRID"},{"顶板","SET_TOP_BOTTOM"},{"底板","SET_TOP_BOTTOM"},{"补给","SET_RECHARGE"},{"recharge","SET_RECHARGE"},{"井","SET_WELLS"},{"well","SET_WELLS"},{"排水","SET_DRAIN"},{"drain","SET_DRAIN"},{"河流","SET_RIVER"},{"river","SET_RIVER"},{"kx","SET_KX_KY_KZ"},{"渗透系数","SET_KX_KY_KZ"},{"迭代","SET_CONTROL_PARAMETERS"},{"iteration","SET_CONTROL_PARAMETERS"}};
            foreach(var pair in rules)if(HasTerm(t,pair.Key))return pair.Value;
            ExistingCommandDescriptor descriptor;if(ExistingCommandCatalog.TryMatch(t,out descriptor)&&descriptor.Aliases.Any(alias=>HasTerm(t,alias)))return descriptor.ToolName;
            return null;
        }
    }
}
