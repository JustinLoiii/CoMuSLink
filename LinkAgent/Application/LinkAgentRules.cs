using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
namespace LinkAgent.Application
{
    internal static class LinkAgentRules
    {
        private static readonly Dictionary<string, int[]> FieldSections = new Dictionary<string, int[]>(StringComparer.Ordinal)
        {
            { "top", new[] { 0 } }, { "bottom", new[] { 0, 1 } }, { "ibound", new[] { 2, 12 } },
            { "kx", new[] { 3 } }, { "ky", new[] { 4 } }, { "kz", new[] { 5 } },
            { "confining_bed", new[] { 6, 7 } }, { "storage", new[] { 8 } }, { "yield", new[] { 9 } },
            { "wetting", new[] { 10 } }, { "initial_head", new[] { 11 } }
        };
        private static readonly Dictionary<string, string> TableSections = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "layers", "LpfLyr" }, { "periods", "PerAttr" }, { "rch", "RCH" }, { "ghb", "GHB" },
            { "stream_control", "STRCtrl" }, { "stream_grid", "STRGrd" }, { "stream_periods", "STRPer" },
            { "stream_water_use", "STRWatUse" }, { "stream_drainage", "STRWatDrn" },
            { "lake_control", "LAKCtrl" }, { "lake_grid", "LAKGrd" }, { "lake_periods", "LAKPer" }
        };

        internal static bool SupportsSection(string section)
        { return section != null && (section == "control" || section == "outputs" || FieldSections.ContainsKey(section) || TableSections.ContainsKey(section)); }
        internal static bool Handles(string family,string field)
        {return (string.Equals(family,"STR_WATER_USE",StringComparison.OrdinalIgnoreCase)&&string.Equals(field,"WUREGID",StringComparison.OrdinalIgnoreCase))||
            (string.Equals(family,"STR_DRAINAGE",StringComparison.OrdinalIgnoreCase)&&string.Equals(field,"SEGMID",StringComparison.OrdinalIgnoreCase));}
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
        private static bool ContainsAny(string t,params string[] xs){foreach(var x in xs)if(t.IndexOf(x,StringComparison.OrdinalIgnoreCase)>=0)return true;return false;}
        private static Match LastMatch(string text,string pattern,RegexOptions options)
        {
            var match=Regex.Match(text,pattern,options);
            while(match.Success){var next=match.NextMatch();if(!next.Success)break;match=next;}
            return match;
        }
        private static bool IsReadOnlyQuestion(string t){return ContainsAny(t,"什么","如何","怎么","有哪些","有什么","是否","情况","状态","查询","读取","查看","解释","介绍","多少","了吗","怎么样","为何","为什么","原因","吗","?","？","what ","how ","why ","reason ","which ","show ","list ","describe ","explain ","status");}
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
    }
}
