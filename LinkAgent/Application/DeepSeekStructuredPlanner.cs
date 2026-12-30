using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using LinkAgent.Tools;

namespace LinkAgent.Application
{
    /// <summary>
    /// An untrusted model proposal. The host must pass it through the normal
    /// plan validation, missing-field and confirmation state machine. This
    /// class deliberately has no Execute method.
    /// </summary>
    public sealed class StructuredToolCandidate
    {
        public bool Used { get; set; }
        public bool Accepted { get; set; }
        public string ToolName { get; set; }
        public string Permission { get; set; }
        public Dictionary<string, object> Arguments { get; set; }
        public string ErrorCode { get; set; }
        public string ErrorMessage { get; set; }
    }

    public sealed class DeepSeekStructuredPlanner
    {
        private readonly LinkAgentSettings _settings;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 1024 * 1024 };
        private static readonly Regex Number = new Regex(@"(?<![A-Za-z0-9_.])[-+]?\d+(?:\.\d+)?(?:[eE][-+]?\d+)?(?![A-Za-z0-9_.])",RegexOptions.Compiled);
        private static readonly Regex FilePath = new Regex(@"[A-Za-z]:\\[^\r\n]+?\.(?:mxd|db|gdb|txt|csv|tsv|xlsx?|shp|tiff?|img|json|prj|png|pdf)(?=$|[\s，,；;。])",RegexOptions.IgnoreCase|RegexOptions.Compiled);
        private static readonly Regex WriteWord = new Regex(@"设置|修改|创建|删除|导入|上传|复制|拷贝|运行|模拟|执行|导出|保存|生成|添加|移除|改变|设为|设成|赋值|分配|重命名|替换|覆盖|(?<![A-Za-z])(?:set|change|create|delete|import|upload|copy|run|execute|export|save|generate|add|remove|assign|rename|replace|overwrite)(?![A-Za-z])",RegexOptions.IgnoreCase|RegexOptions.Compiled);
        private static readonly Regex Question = new Regex(@"[?？]|什么|哪些|如何|怎么|是否|能否|(?<![A-Za-z])(?:what|which|how|whether|can)(?![A-Za-z])",RegexOptions.IgnoreCase|RegexOptions.Compiled);
        private static readonly Regex Imperative = new Regex(@"请|帮我|给我|把|直接|为我|(?<![A-Za-z])(?:please|set|change|create|delete|import|upload|copy|run|execute|export|save|generate|add|remove)(?![A-Za-z])",RegexOptions.IgnoreCase|RegexOptions.Compiled);
        private static readonly HashSet<string> Forbidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "EXECUTE_PROJECT_PYTHON","INSTALL_ARCGIS_PYTHON_PACKAGE","UNINSTALL_ARCGIS_PYTHON_PACKAGE","INVOKE_UI_BUTTON",
            "SWITCH_MODEL_FORMULATION"
        };

        public DeepSeekStructuredPlanner(LinkAgentSettings settings) { _settings=settings; }

        public StructuredToolCandidate Propose(string userText,string language,ToolRegistry registry)
        {
            if(_settings==null||string.IsNullOrWhiteSpace(_settings.DeepSeekApiKey))return Fail("DEEPSEEK_NOT_CONFIGURED","DeepSeek key is not configured.");
            if(registry==null||string.IsNullOrWhiteSpace(userText))return Fail("PLANNING_INPUT_REQUIRED","User request and tool registry are required.");
            if(userText.Length>8192)return Fail("PLANNING_INPUT_TOO_LONG","Request exceeds the planning limit.");
            try
            {
                var catalog=CatalogFor(registry);
                var system="Select at most one LinkGIS tool from the supplied catalog for the user's current request. " +
                    "Return exactly one JSON object: {\"tool_name\":\"NAME\",\"arguments\":{...}}. " +
                    "For a general conversation or when no listed tool fits, set tool_name to null and arguments to {}. " +
                    "Only extract argument values explicitly stated by the user. Omit unknown or ambiguous values; never invent paths, numbers, units, layer/row/column, IDs, or consent. " +
                    "A question about a command is a read request, not permission to execute it. " +
                    "Never select Python execution, package installation, or UI invocation. No code or multiple steps. " +
                    "Catalog: "+_json.Serialize(catalog);
                var messages=new object[]{new Dictionary<string,object>{{"role","system"},{"content",system}},
                    new Dictionary<string,object>{{"role","user"},{"content",userText}}};
                var body=new Dictionary<string,object>{{"model",string.IsNullOrWhiteSpace(_settings.DeepSeekModel)?"deepseek-chat":_settings.DeepSeekModel},
                    {"messages",messages},{"stream",false},{"temperature",0.0},{"max_tokens",900},
                    {"response_format",new Dictionary<string,object>{{"type","json_object"}}}};
                var endpoint=(_settings.DeepSeekBaseUrl??"https://api.deepseek.com").TrimEnd('/')+"/chat/completions";
                var request=(HttpWebRequest)WebRequest.Create(endpoint);
                request.Method="POST";request.ContentType="application/json; charset=utf-8";request.Accept="application/json";
                request.Headers[HttpRequestHeader.Authorization]="Bearer "+_settings.DeepSeekApiKey;
                request.Timeout=Math.Min(30000,Math.Max(5000,(_settings.RequestTimeoutSeconds<=0?90:_settings.RequestTimeoutSeconds)*1000));
                request.ReadWriteTimeout=request.Timeout;
                var bytes=Encoding.UTF8.GetBytes(_json.Serialize(body));request.ContentLength=bytes.Length;
                using(var stream=request.GetRequestStream())stream.Write(bytes,0,bytes.Length);
                using(var response=(HttpWebResponse)request.GetResponse())using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8))
                {
                    var payload=_json.Deserialize<Dictionary<string,object>>(reader.ReadToEnd());
                    object choicesRaw;if(payload==null||!payload.TryGetValue("choices",out choicesRaw))return Fail("DEEPSEEK_INVALID_RESPONSE","Missing choices.");
                    var choices=choicesRaw as IList;var first=choices!=null&&choices.Count>0?choices[0] as Dictionary<string,object>:null;
                    object messageRaw;var message=first!=null&&first.TryGetValue("message",out messageRaw)?messageRaw as Dictionary<string,object>:null;
                    object contentRaw;var content=message!=null&&message.TryGetValue("content",out contentRaw)?contentRaw as string:null;
                    return Validate(userText,content,registry);
                }
            }
            catch(WebException ex){return Fail("DEEPSEEK_REQUEST_FAILED",ex.Message);}
            catch(Exception ex){return Fail("DEEPSEEK_PLANNING_FAILED",ex.Message);}
        }

        /// <summary>Builds a grounded model catalog from the embedded MCP contract.</summary>
        public static List<Dictionary<string,object>> CatalogFor(ToolRegistry registry)
        {
            if(registry==null)throw new ArgumentNullException("registry");
            var resource=Assembly.GetExecutingAssembly().GetManifestResourceStream("LinkAgent.Mcp.ToolCatalog");
            if(resource==null)throw new InvalidOperationException("The embedded MCP tool catalog is missing.");
            Dictionary<string,object> manifest;
            using(resource)using(var reader=new StreamReader(resource,Encoding.UTF8))
                manifest=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(reader.ReadToEnd());
            object raw;if(manifest==null||!manifest.TryGetValue("tools",out raw))throw new InvalidDataException("MCP catalog lacks tools.");
            var items=raw as IList;if(items==null)throw new InvalidDataException("MCP tools must be an array.");
            var metadata=new Dictionary<string,Dictionary<string,object>>(StringComparer.OrdinalIgnoreCase);
            foreach(var item in items)
            {
                var record=item as Dictionary<string,object>;object nameRaw;
                if(record==null||!record.TryGetValue("name",out nameRaw)||!(nameRaw is string))throw new InvalidDataException("MCP catalog contains an unnamed tool.");
                var name=(string)nameRaw;if(metadata.ContainsKey(name))throw new InvalidDataException("MCP catalog contains duplicate tool: "+name);
                metadata.Add(name,record);
            }
            var catalog=new List<Dictionary<string,object>>();
            foreach(var tool in registry.All.OrderBy(t=>t.Name,StringComparer.Ordinal))
            {
                if(Forbidden.Contains(tool.Name)||tool.Name.StartsWith("UI_COMMAND_",StringComparison.OrdinalIgnoreCase)||
                    tool is ILinkAgentDialogTool||!StructuredToolPlanFactory.VerifiedNames.Contains(tool.Name,StringComparer.OrdinalIgnoreCase))continue;
                Dictionary<string,object> record;if(!metadata.TryGetValue(tool.Name,out record))
                    throw new InvalidDataException("Registered tool is absent from MCP catalog: "+tool.Name);
                object permission;if(!record.TryGetValue("permission",out permission)||
                    !string.Equals(Convert.ToString(permission,CultureInfo.InvariantCulture),tool.Permission,StringComparison.Ordinal))
                    throw new InvalidDataException("MCP permission differs from registered tool: "+tool.Name);
                object requires;record.TryGetValue("requires",out requires);
                catalog.Add(new Dictionary<string,object>{{"name",tool.Name},{"permission",tool.Permission},
                    {"purpose",tool.Name.Replace('_',' ').ToLowerInvariant()},
                    {"requires",requires==null?"Omit unknown values; host validates required fields.":Convert.ToString(requires,CultureInfo.InvariantCulture)}});
            }
            return catalog;
        }

        public static StructuredToolCandidate Validate(string userText,string rawJson,ToolRegistry registry)
        {
            if(registry==null||string.IsNullOrWhiteSpace(userText))return Fail("PLANNING_INPUT_REQUIRED","User request and tool registry are required.");
            if(string.IsNullOrWhiteSpace(rawJson)||rawJson.Length>16384)return Fail("DEEPSEEK_INVALID_PLAN","Empty or oversized model proposal.");
            Dictionary<string,object> proposal;
            try{proposal=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(rawJson);}
            catch{return Fail("DEEPSEEK_INVALID_PLAN","Model proposal is not a JSON object.");}
            if(proposal==null||proposal.Keys.Except(new[]{"tool_name","arguments"},StringComparer.Ordinal).Any())
                return Fail("DEEPSEEK_INVALID_PLAN","Model proposal has unsupported fields.");
            object toolRaw,argsRaw;
            if(!proposal.TryGetValue("tool_name",out toolRaw)||toolRaw==null)return Fail("NO_TOOL_PROPOSED","No tool selected.");
            var name=toolRaw as string;
            if(string.IsNullOrWhiteSpace(name)||Forbidden.Contains(name)||name.StartsWith("UI_COMMAND_",StringComparison.OrdinalIgnoreCase))return Fail("TOOL_NOT_ALLOWED","Model selected an unavailable tool.");
            ILinkAgentTool tool;if(!registry.TryGet(name,out tool))return Fail("TOOL_NOT_FOUND","Model selected a tool outside the registry.");
            if(tool is ILinkAgentDialogTool)return Fail("TOOL_NOT_ALLOWED","Native dialog commands require the deterministic UI path.");
            if(!proposal.TryGetValue("arguments",out argsRaw))return Fail("DEEPSEEK_INVALID_PLAN","Arguments object is missing.");
            var args=argsRaw as Dictionary<string,object>;
            if(args==null||args.Count>32||args.Keys.Any(k=>!Regex.IsMatch(k,@"\A[a-z][a-z0-9_]{0,63}\z",RegexOptions.IgnoreCase)))
                return Fail("DEEPSEEK_INVALID_PLAN","Arguments must be a small object with named fields.");
            if(tool.Permission!="READ_ONLY"&&tool.Permission!="WRITE"&&tool.Permission!="RUN")
                return Fail("TOOL_PERMISSION_INVALID","Registry has an unsupported permission.");
            if(tool.Permission!="READ_ONLY"&&(!WriteWord.IsMatch(userText)||Question.IsMatch(userText)&&!Imperative.IsMatch(userText)))
                return Fail("WRITE_INTENT_NOT_GROUNDED","A model proposal cannot turn a question into a write action.");
            foreach(var pair in args)
            {
                if(pair.Key.IndexOf("confirm",StringComparison.OrdinalIgnoreCase)>=0||pair.Key.IndexOf("allow_network",StringComparison.OrdinalIgnoreCase)>=0)
                    return Fail("CONSENT_NOT_MODEL_GENERATED","Consent must be obtained through the host.");
                if(name.Equals("SET_MODEL_PARAMETERS",StringComparison.OrdinalIgnoreCase)&&pair.Key.Equals("updates",StringComparison.OrdinalIgnoreCase))
                {
                    var proposed=pair.Value as Dictionary<string,object>;
                    var grounded=LinkAgentRules.ExtractParameterUpdates(userText);
                    if(proposed==null||proposed.Count==0||proposed.Count>30||proposed.Any(update=>
                    {
                        object expected;
                        if(!grounded.TryGetValue(update.Key,out expected)||update.Value==null)return true;
                        double actualNumber,expectedNumber;
                        if(double.TryParse(Convert.ToString(update.Value,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out actualNumber)&&
                           double.TryParse(Convert.ToString(expected,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out expectedNumber))
                            return double.IsNaN(actualNumber)||double.IsInfinity(actualNumber)||actualNumber!=expectedNumber;
                        return !string.Equals(Convert.ToString(update.Value,CultureInfo.InvariantCulture),Convert.ToString(expected,CultureInfo.InvariantCulture),StringComparison.OrdinalIgnoreCase);
                    }))return Fail("ARGUMENT_NOT_GROUNDED","Control parameter update differs from values explicitly requested by the user.");
                    continue;
                }
                if(!Grounded(userText,pair.Key,pair.Value))return Fail("ARGUMENT_NOT_GROUNDED","Model argument is absent from the user's request: "+pair.Key);
            }
            return new StructuredToolCandidate{Used=true,Accepted=true,ToolName=tool.Name,Permission=tool.Permission,Arguments=args};
        }

        private static bool Grounded(string original,string key,object value)
        {
            if(value==null)return false;
            var nested=value as Dictionary<string,object>;
            if(nested!=null)
            {
                if(!key.Equals("updates",StringComparison.OrdinalIgnoreCase)&&!key.Equals("values",StringComparison.OrdinalIgnoreCase)||
                    nested.Count==0||nested.Count>32)return false;
                foreach(var pair in nested)
                {
                    var alias=pair.Key.Equals("MAXIT",StringComparison.OrdinalIgnoreCase)&&
                        Regex.IsMatch(original,@"迭代次数|最大迭代|maximum iterations",RegexOptions.IgnoreCase)||
                        pair.Key.Equals("RECHR",StringComparison.OrdinalIgnoreCase)&&
                        Regex.IsMatch(original,@"面上补给|补给量|recharge",RegexOptions.IgnoreCase);
                    if(!alias&&original.IndexOf(pair.Key,StringComparison.OrdinalIgnoreCase)<0)return false;
                    if((pair.Key.Equals("DIMUNIT",StringComparison.OrdinalIgnoreCase)||pair.Key.Equals("TIMEUNIT",StringComparison.OrdinalIgnoreCase))&&
                        !Regex.IsMatch(original,@"(?<![A-Za-z])"+Regex.Escape(Convert.ToString(pair.Value,CultureInfo.InvariantCulture))+@"(?![A-Za-z])",RegexOptions.IgnoreCase))return false;
                    if(!Grounded(original,pair.Key,pair.Value))return false;
                }
                return true;
            }
            var list=value as IList;if(list!=null){if(list.Count>256)return false;foreach(var item in list)if(!Grounded(original,key,item))return false;return true;}
            if(value is bool)
            {
                var enabled=(bool)value;
                if(key.Equals("all_periods",StringComparison.OrdinalIgnoreCase))
                    return enabled&&Regex.IsMatch(original,@"所有(?:应力)?期|全部(?:应力)?期|all periods",RegexOptions.IgnoreCase);
                if(key.Equals("period_enabled",StringComparison.OrdinalIgnoreCase))
                    return Regex.IsMatch(original,@"期|period",RegexOptions.IgnoreCase)&&
                        Regex.IsMatch(original,enabled?@"启用|打开|开启|enable|turn on":@"禁用|关闭|停用|disable|turn off",RegexOptions.IgnoreCase);
                if(key.Equals("remove",StringComparison.OrdinalIgnoreCase))
                    return enabled&&Regex.IsMatch(original,@"删除|移除|remove|delete",RegexOptions.IgnoreCase);
                if(key.Equals("replace_existing",StringComparison.OrdinalIgnoreCase))
                    return Regex.IsMatch(original,enabled?@"替换现有|覆盖现有|替换已有|replace existing|overwrite existing":
                        @"保留现有|不替换|不覆盖|keep existing|do not replace",RegexOptions.IgnoreCase);
                if(key.Equals("allow_partial",StringComparison.OrdinalIgnoreCase))
                    return Regex.IsMatch(original,enabled?@"允许部分|局部覆盖|allow partial":@"不允许部分|完整覆盖|no partial",RegexOptions.IgnoreCase);
                return enabled?Regex.IsMatch(original,@"启用|打开|开启|允许|enable|turn on|true",RegexOptions.IgnoreCase):
                    Regex.IsMatch(original,@"禁用|关闭|停用|不启用|disable|turn off|false",RegexOptions.IgnoreCase);
            }
            var word=Convert.ToString(value,CultureInfo.InvariantCulture);
            if(string.IsNullOrWhiteSpace(word)||word.Length>4096)return false;
            if(value is int||value is long||value is double||value is decimal||value is float)
            {
                var withoutPaths=FilePath.Replace(original," ");
                if(!Number.Matches(withoutPaths).Cast<Match>().Any(m=>NumericEqual(m.Value,word)))return false;
                var n=Regex.Escape(word);string label=null;
                if(key.Equals("period",StringComparison.OrdinalIgnoreCase))label=@"期|period";
                else if(key.Equals("layer",StringComparison.OrdinalIgnoreCase))label=@"层|layer";
                else if(key.Equals("row",StringComparison.OrdinalIgnoreCase))label=@"行|row";
                else if(key.Equals("col",StringComparison.OrdinalIgnoreCase)||key.Equals("column",StringComparison.OrdinalIgnoreCase))label=@"列|col|column";
                if(label!=null)
                    return Regex.IsMatch(withoutPaths,@"第\s*"+n+@"\s*(?:"+label+@")|(?:"+label+@")\s*[:：=#]?\s*"+n+@"(?![0-9.])",RegexOptions.IgnoreCase);
                if(key.Equals("index",StringComparison.OrdinalIgnoreCase))
                    return Regex.IsMatch(withoutPaths,@"第\s*"+n+@"\s*(?:层|行|列|个?系统)|(?:index|序号|层|行|列|系统)\s*[:：=#]?\s*"+n+@"(?![0-9.])",RegexOptions.IgnoreCase);
                if(key.Equals("rows",StringComparison.OrdinalIgnoreCase))label=@"行|rows?";
                else if(key.Equals("cols",StringComparison.OrdinalIgnoreCase))label=@"列|cols?|columns?";
                else if(key.Equals("layers",StringComparison.OrdinalIgnoreCase))label=@"层|layers?";
                if(label!=null)
                    return Regex.IsMatch(withoutPaths,@"(?<![0-9])"+n+@"\s*(?:"+label+@")|(?:"+label+@")\s*[:：=#]?\s*"+n+@"(?![0-9.])",RegexOptions.IgnoreCase);
                if(key.Equals("source_index",StringComparison.OrdinalIgnoreCase)||key.Equals("target_index",StringComparison.OrdinalIgnoreCase))
                {
                    var role=key.Equals("source_index",StringComparison.OrdinalIgnoreCase)?@"source_index|source|from|源|从|由":
                        @"target_index|target|to|目标|到|至";
                    return Regex.IsMatch(withoutPaths,@"(?:"+role+@")\D{0,9}(?<![0-9])"+n+@"(?![0-9.])",RegexOptions.IgnoreCase);
                }
                if(key.Equals("source_layer",StringComparison.OrdinalIgnoreCase)||key.Equals("target_layer",StringComparison.OrdinalIgnoreCase)||
                    key.Equals("source_period",StringComparison.OrdinalIgnoreCase)||key.Equals("target_period",StringComparison.OrdinalIgnoreCase))
                {
                    var source=key.StartsWith("source",StringComparison.OrdinalIgnoreCase);
                    var role=source?@"source|from|源|从|由":@"target|to|目标|到|至";
                    var unit=key.EndsWith("layer",StringComparison.OrdinalIgnoreCase)?@"层|layer":@"期|period";
                    return Regex.IsMatch(withoutPaths,@"(?:"+role+@")\D{0,9}(?<![0-9])"+n+@"\s*(?:"+unit+@")|(?:"+role+@")\D{0,9}(?:"+unit+@")\s*"+n+@"(?![0-9.])",RegexOptions.IgnoreCase);
                }
                if(key.Equals("entity_id",StringComparison.OrdinalIgnoreCase))
                    return Regex.IsMatch(withoutPaths,@"(?:entity_id|ID|编号|湖泊|水库|河段|实体)\D{0,6}(?<![0-9])"+n+@"(?![0-9.])",RegexOptions.IgnoreCase);
                if(key.Equals("system_id",StringComparison.OrdinalIgnoreCase))
                    return Regex.IsMatch(withoutPaths,@"(?:第\s*"+n+@"\s*个?系统|(?:system_id|系统|system)\s*[:：=#]?\s*"+n+@"(?![0-9.]))",RegexOptions.IgnoreCase);
                if(key.Equals("id",StringComparison.OrdinalIgnoreCase))
                    return Regex.IsMatch(withoutPaths,@"第\s*"+n+@"\s*(?:个?系统|介质区)|(?:系统|介质区|ID|编号)\s*[:：=#]?\s*"+n+@"(?![0-9.])",RegexOptions.IgnoreCase);
                if(key.Equals("scheme_id",StringComparison.OrdinalIgnoreCase)||key.Equals("region_id",StringComparison.OrdinalIgnoreCase))
                {
                    var role=key.Equals("scheme_id",StringComparison.OrdinalIgnoreCase)?@"方案|scheme":@"分区|区域|region|zone";
                    return Regex.IsMatch(withoutPaths,@"第\s*"+n+@"\s*(?:"+role+@")|(?:"+role+@")\s*(?:ID|编号)?\s*[:：=#]?\s*"+n+@"(?![0-9.])",RegexOptions.IgnoreCase);
                }
                return true;
            }
            if(FilePath.IsMatch(word))return original.IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0;
            if(original.IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0)return true;
            if(key.Equals("mode",StringComparison.OrdinalIgnoreCase))
            {
                if(word.Equals("step",StringComparison.OrdinalIgnoreCase))return Regex.IsMatch(original,@"逐步|按步|每步|step mode|per step",RegexOptions.IgnoreCase);
                if(word.Equals("period",StringComparison.OrdinalIgnoreCase))return Regex.IsMatch(original,@"逐期|按期|每期|period mode|per period",RegexOptions.IgnoreCase);
            }
            if(key.Equals("axis",StringComparison.OrdinalIgnoreCase)||key.Equals("view",StringComparison.OrdinalIgnoreCase)||
                key.Equals("scope",StringComparison.OrdinalIgnoreCase))
            {
                var axis=word.ToLowerInvariant();
                if(axis=="layer")return Regex.IsMatch(original,@"层|layer",RegexOptions.IgnoreCase);
                if(axis=="row")return Regex.IsMatch(original,@"行|row",RegexOptions.IgnoreCase);
                if(axis=="col"||axis=="column")return Regex.IsMatch(original,@"列|column|\bcol\b",RegexOptions.IgnoreCase);
                if(axis=="system")return Regex.IsMatch(original,@"系统|system",RegexOptions.IgnoreCase);
                if(axis=="all")return Regex.IsMatch(original,@"全部|所有|全模型|all",RegexOptions.IgnoreCase);
                if(axis=="cell")return Regex.IsMatch(original,@"单元格|网格|cell",RegexOptions.IgnoreCase);
            }
            if(key.Equals("action",StringComparison.OrdinalIgnoreCase))
            {
                var actions=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
                    {"assign","分配|赋值|设置|assign"},{"rename_scheme","重命名.*方案|方案.*重命名|rename.*scheme"},
                    {"rename_region","重命名.*(?:分区|区域)|(?:分区|区域).*重命名|rename.*region"},
                    {"delete_scheme","删除.*方案|delete.*scheme"},{"delete_region","删除.*(?:分区|区域)|delete.*region"},
                    {"copy_layer","复制.*层|copy.*layer"}};
                string pattern;if(actions.TryGetValue(word,out pattern))return Regex.IsMatch(original,pattern,RegexOptions.IgnoreCase);
            }
            if(key.Equals("operation",StringComparison.OrdinalIgnoreCase))
            {
                var sub=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
                    {"control","沉降.*控制|SUB.*控制|control"},{"media","介质区|media"},
                    {"no_delay_layer","无延迟.*层|无滞后.*层|no.delay.*layer"},{"delay_layer","有延迟.*层|有滞后.*层|delay.*layer"},
                    {"no_delay_cell","无延迟.*(?:网格|单元)|无滞后.*(?:网格|单元)|no.delay.*cell"},
                    {"delay_cell","有延迟.*(?:网格|单元)|有滞后.*(?:网格|单元)|delay.*cell"},
                    {"remove_no_delay_cell","(?:移除|删除).*无延迟.*(?:网格|单元)|remove.*no.delay.*cell"},
                    {"remove_delay_cell","(?:移除|删除).*有延迟.*(?:网格|单元)|remove.*delay.*cell"}};
                string pattern;if(sub.TryGetValue(word,out pattern))return Regex.IsMatch(original,pattern,RegexOptions.IgnoreCase);
            }
            if(key.Equals("field",StringComparison.OrdinalIgnoreCase)||key.Equals("surface",StringComparison.OrdinalIgnoreCase))
            {
                var fields=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
                    {"TOP","顶板|top"},{"BOTTOM","底板|bottom"},{"SHEAD","初始水头|initial head"},
                    {"RECHR","面上补给|补给量|recharge"},{"WELLR","井流量|抽水量|well rate"},
                    {"COND","水力传导系数|导水系数|conductance"},{"KX","水平渗透系数|KX"},
                    {"KY","Y向渗透系数|KY"},{"KZ","垂向渗透系数|KZ"}};
                string fieldPattern;if(fields.TryGetValue(word,out fieldPattern))return Regex.IsMatch(original,fieldPattern,RegexOptions.IgnoreCase);
            }
            if(key.Equals("boundary",StringComparison.OrdinalIgnoreCase)||key.Equals("family",StringComparison.OrdinalIgnoreCase)||
                key.Equals("package",StringComparison.OrdinalIgnoreCase))
            {
                if(word.Equals("SUB_NO_DELAY",StringComparison.OrdinalIgnoreCase))
                    return Regex.IsMatch(original,@"SUB|沉降|subsidence",RegexOptions.IgnoreCase)&&
                        Regex.IsMatch(original,@"无延迟|无滞后|no.delay|nondelay|no delay|SUB_NO_DELAY",RegexOptions.IgnoreCase);
                if(word.Equals("SUB_DELAY",StringComparison.OrdinalIgnoreCase))
                    return Regex.IsMatch(original,@"SUB|沉降|subsidence",RegexOptions.IgnoreCase)&&
                        Regex.IsMatch(original,@"有延迟|有滞后|delay|SUB_DELAY",RegexOptions.IgnoreCase);
                if(word.Equals("STR_DRAINAGE",StringComparison.OrdinalIgnoreCase))
                    return Regex.IsMatch(original,@"STR|季节河|stream",RegexOptions.IgnoreCase)&&
                        Regex.IsMatch(original,@"排水|drainage|STR_DRAINAGE",RegexOptions.IgnoreCase);
                if(word.Equals("STR_WATER_USE",StringComparison.OrdinalIgnoreCase))
                    return Regex.IsMatch(original,@"STR|季节河|stream",RegexOptions.IgnoreCase)&&
                        Regex.IsMatch(original,@"取用水|用水|water use|STR_WATER_USE",RegexOptions.IgnoreCase);
                var aliases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
                    {"RCH","面上补给|补给|recharge"},{"WEL","井|well"},{"DRN","排水|drain"},
                    {"RIV","河流|river"},{"GHB","通用水头|general.head"},{"SHB","定水头|specified.head"},
                    {"EVT","蒸发|evaporation"},{"HFB","水平流屏障|barrier"},{"IBS","夹层|interbed"},
                    {"LAK","湖泊|lake"},{"RES","水库|reservoir"},{"STR","季节河|stream"},{"SUB","沉降|subsidence"}};
                string pattern;if(aliases.TryGetValue(word,out pattern))return Regex.IsMatch(original,pattern,RegexOptions.IgnoreCase);
            }
            return false;
        }
        private static bool NumericEqual(string a,string b)
        {decimal x,y;return decimal.TryParse(a,NumberStyles.Float,CultureInfo.InvariantCulture,out x)&&
            decimal.TryParse(b,NumberStyles.Float,CultureInfo.InvariantCulture,out y)&&x==y;}
        private static StructuredToolCandidate Fail(string code,string message)
        {return new StructuredToolCandidate{Used=false,Accepted=false,ErrorCode=code,ErrorMessage=message};}
    }
}
