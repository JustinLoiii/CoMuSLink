using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using LinkAgent.Tools;

namespace LinkAgent.Application
{
    /// <summary>Validated data only. Orchestrator must register confirmation before execution.</summary>
    public sealed class StructuredPlanDraft
    {
        public string ToolName { get; set; }
        public string Permission { get; set; }
        public Dictionary<string,object> Arguments { get; set; }
        public List<string> MissingFields { get; set; }
        public bool RequiresConfirmation { get { return MissingFields.Count==0&&Permission!="READ_ONLY"; } }
    }

    /// <summary>
    /// Machine-readable preflight for model-selected calls. Tools without a
    /// reviewed contract are rejected, even if they are in the MCP manifest.
    /// Execution-time project state checks remain in the original tool.
    /// </summary>
    public static class StructuredToolPlanFactory
    {
        private sealed class Contract
        {
            public string Permission;
            public Dictionary<string,string> Fields;
            public string[] Required;
            public Func<Dictionary<string,object>,List<string>> Conditional;
        }
        private static readonly Dictionary<string,Contract> Contracts=new Dictionary<string,Contract>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> ComplexFieldNames=new HashSet<string>(
            ("STRID DIVSID DIVSAT BETA INIHLEV DEADHLEV EVEXP EVMAXD STRBED STRWDT STRNDC STRSLP " +
            "PCP RNFCOF PRHCOF ET0 EVWBCOF GEVCOF WATDIV WATUSE BTM LNK SC1 SC2 " +
            "NUMPT SHEAD EHEAD RCHRG GEVT BVK BTK NEXTID NEXTAT DIVTPOPT WUTPOPT WUREGID WUBKOPT DRNOPT " +
            "HCALOPT USLEV UELEV DSLEV DELEV WATPNT WATWAY EVRATE RCHCOE WBKCOE CELLID LEN BWDT SIZH1 SIZH2 SLP NDC RATIO COND " +
            "NNDB NDB NMZ NN ACC ITMIN DSHOPT MZVK MZSFE MZSFV RNB DSH DHC DCOM DZ IMZ").Split(' '),StringComparer.OrdinalIgnoreCase);
        static StructuredToolPlanFactory()
        {
            foreach(var name in new[]{"READ_PROJECT_CONTEXT","READ_MODEL_CONTEXT","READ_PARAMETER_STATUS","VALIDATE_MODEL_PROJECT",
                "LIST_INPUT_FILES","LIST_OUTPUT_FILES","LIST_MAP_LAYERS","DESCRIBE_BOUNDARY_OPTIONS",
                "COMPILE_MODEL_INPUT","RUN_SKYCOMUS","VERIFY_MODEL_OUTPUT"})
                Add(name,name=="COMPILE_MODEL_INPUT"||name=="RUN_SKYCOMUS"?"RUN":"READ_ONLY","","");
            Add("READ_MODEL_PARAMETER","READ_ONLY","name:string","");
            Add("LIST_ARCGIS_PYTHON_PACKAGES","READ_ONLY","","");
            Add("CREATE_LINKGIS_PROJECT","WRITE","workspace_path:path,project_name:string","workspace_path,project_name");
            Add("OPEN_LINKGIS_PROJECT","WRITE","mxd_path:path","mxd_path");
            Add("IMPORT_NATIVE_LPF_STAGE","WRITE","source_path:path,section:word","source_path,section",
                a => a.ContainsKey("section") && !LinkAgentRules.SupportsSection(Convert.ToString(a["section"]).ToLowerInvariant())
                    ? new List<string> { "section" } : new List<string>());
            Add("DELETE_LINKGIS_PROJECT","WRITE","mxd_path:path","mxd_path");
            Add("CREATE_GRID","WRITE","rows:int,cols:int,layers:int,total_length:positive, total_width:positive,origin_x:number,origin_y:number,angle:number,prj_path:path,wkid:int,row_spacings:numbers,col_spacings:numbers",
                "rows,cols,layers,total_length,total_width,origin_x,origin_y",a=>OneOf(a,"prj_path","wkid"));
            Add("SET_GRID_PROPERTY_CELL","WRITE","field:word,layer:int,row:int,col:int,value:number","field,layer,row,col,value");
            Add("READ_GRID_PROPERTY_CELL","READ_ONLY","field:word,layer:int,row:int,col:int","field,layer,row,col");
            Add("READ_MODEL_CELL_SUMMARY","READ_ONLY","layer:int,row:int,col:int","layer,row,col");
            Add("SET_GRID_SURFACE_CELL","WRITE","surface:word,layer:int,row:int,col:int,value:number","surface,layer,row,col,value");
            Add("READ_GRID_SURFACE_CELL","READ_ONLY","surface:word,layer:int,row:int,col:int","surface,layer,row,col");
            Add("SET_BOUNDARY_GRID_CELL","WRITE","boundary:word,period:int,layer:int,row:int,col:int,rechr:number,wellr:number,satthr:number,cond:number,delev:number,rivbtm:number,shead:number,ehead:number,etexp:number,etsurf:number,etrate:number,etmxd:number,pos:int,hcdw:number,hc:number,sfe:number,sfv:number,com:number,remove:bool",
                "boundary,layer,row,col",BoundaryCell);
            Add("READ_BOUNDARY_GRID_CELL","READ_ONLY","boundary:word,period:int,layer:int,row:int,col:int","boundary,layer,row,col",BoundaryPeriod);
            Add("COPY_MODEL_MATRIX_VIEW","WRITE","family:word,field:word,axis:axis,source_index:int,target_index:int,period:int,entity_id:int",
                "family,field,axis,source_index,target_index",MatrixCopy);
            Add("SET_MODEL_MATRIX_VIEW_UNIFORM","WRITE","family:word,field:word,axis:axis,index:int,value:number,period:int,entity_id:int,companion_value:number",
                "family,field,axis,index,value",MatrixUniform);
            Add("SET_MODEL_PARAMETERS","WRITE","updates:updates","updates");
            Add("PREVIEW_MODEL_FORMULATION_SWITCH","READ_ONLY","mode:word","mode");
            // Destructive formulation changes are host-gated by a separate preview
            // token, but they still need a first-class contract so the registry
            // coverage report does not treat the real tool as an unknown surface.
            Add("SWITCH_MODEL_FORMULATION","WRITE","mode:int,confirm:bool,preview_token:string",
                "mode,confirm,preview_token",FormulationMode);
            Add("SET_GRID_PROPERTY_REGION","WRITE","field:word,scope:scope,layer:int,row:int,col:int,value:number",
                "field,scope,value",ScopeCoordinate);
            Add("READ_GRID_PROPERTY_REGION","READ_ONLY","field:word,scope:scope,layer:int,row:int,col:int",
                "field,scope",ScopeCoordinate);
            Add("SET_GRID_SURFACE_REGION","WRITE","surface:word,scope:scope,layer:int,row:int,col:int,value:number",
                "surface,scope,value",ScopeCoordinate);
            Add("READ_GRID_SURFACE_REGION","READ_ONLY","surface:word,scope:scope,layer:int,row:int,col:int",
                "surface,scope",ScopeCoordinate);
            Add("COPY_GRID_PROPERTY_LAYER","WRITE","field:word,source_layer:int,target_layer:int",
                "field,source_layer,target_layer");
            Add("COPY_GRID_PROPERTY_SLICE","WRITE","field:word,scope:scope,source_index:int,target_index:int",
                "field,scope,source_index,target_index",a=>ScopeMustBe(a,"row","col"));
            Add("READ_GRID_SPACING","READ_ONLY","axis:axis,index:int","axis,index");
            Add("READ_LAYER_PROPERTY_RECORD","READ_ONLY","layer:int","layer");
            Add("SET_LAYER_PROPERTY_RECORD","WRITE","layer:int,updates:layer_updates","layer,updates");
            Add("SET_BOUNDARY_GRID_REGION","WRITE","boundary:word,period:int,scope:scope,layer:int,row:int,col:int,values:values",
                "boundary,period,scope,values",ScopeCoordinate);
            Add("READ_BOUNDARY_GRID_REGION","READ_ONLY","boundary:word,period:int,scope:scope,layer:int,row:int,col:int",
                "boundary,period,scope",ScopeCoordinate);
            Add("COPY_BOUNDARY_STRESS_PERIOD","WRITE","boundary:word,source_period:int,target_period:int",
                "boundary,source_period,target_period");
            Add("READ_BOUNDARY_CONFIGURATION","READ_ONLY","boundary:word,period:int,all_periods:bool","boundary");
            Add("READ_BOUNDARY_RENDER_STYLE","READ_ONLY","boundary:word","");
            Add("READ_STRESS_PERIOD_RECORD","READ_ONLY","period:int","period");
            Add("SET_STRESS_PERIOD_RECORD","WRITE","period:int,perlen:positive,nstep:int,multr:positive",
                "period",a=>a.ContainsKey("perlen")||a.ContainsKey("nstep")||a.ContainsKey("multr")?new List<string>():new List<string>{"perlen|nstep|multr"});
            Add("IMPORT_BOUNDARY_STRESS_PERIODS","WRITE","boundary:word,source_path:path,sheet_name:string,periods:integers,all_periods:bool",
                "boundary,source_path");
            Add("INTERPOLATE_GRID_IDW","WRITE","field:word,layer:int,source_path:path,sheet_name:string",
                "field,layer,source_path");
            Add("IMPORT_GRID_MATRIX_FILE","WRITE","field:word,view:view,index:int,source_path:path,sheet_name:string",
                "field,view,index,source_path");
            Add("IMPORT_BOUNDARY_MATRIX_FILE","WRITE","boundary:word,period:int,field:word,view:view,index:int,source_path:path,sheet_name:string",
                "boundary,period,field,view,index,source_path");
            Add("IMPORT_COMPLEX_MATRIX_FILE","WRITE","family:word,field:word,view:view,index:int,source_path:path,period:int,entity_id:int,sheet_name:string,companion_value:number,companion_source_path:path",
                "family,field,view,index,source_path",MatrixConditional);
            Add("IMPORT_COMPLEX_PACKAGE_FILE","WRITE","family:word,section:word,source_path:path,entity_id:int,sheet_name:string,replace_existing:bool",
                "family,section,source_path",a=>a.ContainsKey("section")&&Convert.ToString(a["section"]).Equals("period",StringComparison.OrdinalIgnoreCase)&&!a.ContainsKey("entity_id")?
                    new List<string>{"entity_id"}:new List<string>());
            Add("EXPORT_MODEL_MATRIX_TXT","READ_ONLY","family:word,field:word,view:view,index:int,period:int,entity_id:int",
                "family,field,view,index",MatrixConditional);
            Add("EXPORT_GRID_MATRIX_FILE","READ_ONLY","field:word,view:view,index:int","field,view,index");
            Add("IMPORT_BOUNDARY_SHAPEFILE","WRITE","boundary:word,period:int,layer:int,path:path",
                "boundary,period,layer,path");
            Add("IMPORT_SPATIAL_GRID_VALUES","WRITE","path:path,field:word,layer:int,source_field:word,aggregation:word,allow_partial:bool,band:int",
                "path,field,layer");
            Add("IMPORT_PSEUDOTHREEDIM_SHAPEFILE","WRITE","path:path,layer:int,vkcb_source_field:word,tkcb_source_field:word,allow_partial:bool",
                "path,layer");
            Add("SET_BOUNDARY_CONFIGURATION","WRITE","boundary:word,enabled:bool,period_enabled:bool,mode:int,evt_num_segments:int,period:int,all_periods:bool",
                "boundary",BoundaryConfiguration);
            Add("SET_BOUNDARY_RENDER_STYLE","WRITE","boundary:word,enabled:bool,r:byte,g:byte,b:byte",
                "boundary",a=>a.ContainsKey("enabled")||a.ContainsKey("r")&&a.ContainsKey("g")&&a.ContainsKey("b")?
                    new List<string>():new List<string>{"enabled|r,g,b"});
            Add("LIST_OTHER_MODEL_OUTPUTS","READ_ONLY","directory:path","");
            Add("QUERY_OTHER_MODEL_OUTPUT","READ_ONLY","file:string,directory:path","file");
            Add("EXPORT_OTHER_MODEL_OUTPUT_CSV","WRITE","file:string,directory:path,output_path:path","file");
            Add("ANALYZE_MODEL_SCIENCE","READ_ONLY","directory:path","");
            Add("DIAGNOSE_MODEL_ERRORS","READ_ONLY","directory:path","");
            Add("GENERATE_MODEL_REPORT","WRITE","language:word,title:string,directory:path","");
            Add("READ_ZONE_BUDGET_CONFIG","READ_ONLY","scheme_id:int","");
            Add("SET_ZONE_BUDGET_CONFIG","WRITE","scheme_id:int,action:zone_action,scheme_name:string,region_id:int,region_name:string,scope:zone_scope,layer:int,row:int,column:int,source_layer:int,target_layer:int",
                "scheme_id",ZoneBudgetAction);
            Add("IMPORT_ZONE_BUDGET_FILE","WRITE","scheme_id:int,source_path:path,sheet_name:string,scheme_name:string,region_id:int,region_name:string",
                "scheme_id,source_path");
            Add("IMPORT_ZONE_BUDGET_SHAPEFILE","WRITE","scheme_id:int,scheme_name:string,layer:int,source_path:path,source_field:word,region_name_field:word",
                "scheme_id,scheme_name,layer,source_path");
            Add("EXPORT_ZONE_BUDGET_CSV","WRITE","scheme_id:int,output_path:path","scheme_id");
            Add("COPY_ZONE_BUDGET_VIEW","WRITE","scheme_id:int,axis:zone_axis,source_index:int,target_index:int",
                "scheme_id,axis,source_index,target_index");
            Add("EXPORT_ZONE_BUDGET_MATRIX_TXT","READ_ONLY","scheme_id:int,view:view,index:int",
                "scheme_id,view,index");
            Add("SUMMARIZE_CELL_BUDGET","READ_ONLY","label:word","label");
            Add("READ_LAKE_MODEL","READ_ONLY","lake_id:int,include_lakes:bool,period:int,layer:int,row:int,col:int,include_rows:bool,limit:int,offset:nonnegative","",a=>ReadEntity(a,"lake_id","include_lakes"));
            Add("READ_RESERVOIR_MODEL","READ_ONLY","reservoir_id:int,include_reservoirs:bool,period:int,layer:int,row:int,col:int,include_rows:bool,limit:int,offset:nonnegative","",a=>ReadEntity(a,"reservoir_id","include_reservoirs"));
            Add("READ_STREAM_MODEL","READ_ONLY","segment_id:int,include_segments:bool,period:int,layer:int,row:int,col:int,include_rows:bool,limit:int,offset:nonnegative","",a=>ReadEntity(a,"segment_id","include_segments"));
            Add("READ_IBS_MODEL","READ_ONLY","layer:int,row:int,col:int,include_rows:bool,limit:int,offset:nonnegative","");
            Add("READ_SUB_MODEL","READ_ONLY","table:word,limit:int,offset:nonnegative,preview_delete:word,id:int","");
            Add("OPERATE_SUB_MODEL","WRITE","operation:sub_operation,id:int,layer:int,row:int,col:int,values:sub_values",
                "operation",SubOperation);
            Add("OPERATE_LAKE_MODEL","WRITE","operation:word,lake_id:int,period:int,layer:int,row:int,col:int,values:complex_values",
                "operation,lake_id",a=>ComplexOperation(a,"lake"));
            Add("OPERATE_RESERVOIR_MODEL","WRITE","operation:word,reservoir_id:int,period:int,layer:int,row:int,col:int,values:complex_values",
                "operation,reservoir_id",a=>ComplexOperation(a,"reservoir"));
            Add("OPERATE_STREAM_MODEL","WRITE","operation:word,segment_id:int,period:int,layer:int,row:int,col:int,values:complex_values",
                "operation,segment_id",a=>ComplexOperation(a,"stream"));
            Add("OPERATE_IBS_MODEL","WRITE","operation:word,layer:int,row:int,col:int,values:ibs_values",
                "operation,layer,row,col",IbsOperation);
            Add("ANALYZE_MODEL_OUTPUT","READ_ONLY","no_flow_value:number","");
            Add("READ_MODEL_CELL_AT_COORDINATE","READ_ONLY","x:number,y:number,layer:int,coordinate_system:word,wkid:int",
                "x,y,layer");
            // CRS confirmation is supplied by the host after checking the source;
            // the model candidate may provide the path but cannot attest CRS.
            Add("INTERSECT_WITH_MODEL_GRID","READ_ONLY","path:path",
                "path");
            Add("SAMPLE_RASTER_TO_GRID","WRITE","path:path",
                "path");
            Add("MANAGE_STRESS_PERIOD_PAGE","WRITE","action:word,period:int,confirm_delete:bool,expected_period:int,expected_dependent_rows:nonnegative,delete_boundary_data:bool,preview_token:string",
                "action,confirm_delete,expected_period,expected_dependent_rows,preview_token",
                StressPeriodPage);
            Add("EXPORT_ANALYSIS_CSV","WRITE","path:path,data:analysis_data","path,data");
            Add("EXPORT_ANALYSIS_JSON","WRITE","path:path,data:analysis_data","path,data");
            Add("CANCEL_SKYCOMUS","RUN","run_id:string","run_id");
            Add("READ_OTHER_MODEL_OUTPUT_RAW","READ_ONLY","file:string,directory:path,max_chars:int,require_current:bool","file");
            Add("LIST_MODEL_GRID_RECORDS","READ_ONLY","directory:path,file:word,period:int,step:integer,label:word,limit:int","");
            Add("LIST_GRID_EXTRACT_ITEMS","READ_ONLY","directory:path","");
            Add("EXTRACT_MODEL_GRID","READ_ONLY","directory:path,file:word,period:int,step:integer,layer:int,row:int,column:int,label:word,limit:int","");
            Add("EXPORT_MODEL_GRID_CSV","WRITE","directory:path,file:word,period:int,step:integer,layer:int,row:int,column:int,label:word,output_path:path,no_flow_value:number","");
            Add("EXPORT_MODEL_GRID_TXT","WRITE","directory:path,file:word,label:word,scope:save_scope,period:int,step:integer,view:view,index:int,record_mode:word,output_path:path",
                "",NativeGridText);
            Add("DESCRIBE_LAYER","READ_ONLY","name:string","");
            Add("ADD_RESULT_LAYER","WRITE","path:path","path");
            foreach(var name in new[]{"ANALYZE_EXTERNAL_DATA","INSPECT_CSV","INSPECT_EXCEL","INSPECT_SHP","INSPECT_RASTER",
                "PROFILE_EXTERNAL_TIME_SERIES","INSPECT_FILE_GDB","VALIDATE_GEOMETRY","CHECK_SPATIAL_REFERENCE",
                "PROFILE_EXTERNAL_TABLE","CALCULATE_BASIC_STATISTICS"})
                Add(name,"READ_ONLY","path:path","path");
            Add("CALCULATE_WATER_BALANCE_SUMMARY","READ_ONLY","directory:path","");
            Add("MAP_LAYER_SUMMARY","READ_ONLY","","");
            Add("PROJECT_EXTERNAL_DATA","WRITE","path:path","path");
            Add("LIST_UI_COVERAGE","READ_ONLY","","");
            Add("PREVIEW_STRESS_PERIOD_DELETE","READ_ONLY","period:int","");
            Add("IMPORT_STRESS_PERIOD_FILE","WRITE","source_path:path,sheet_name:string","source_path");
            Add("EXPORT_STRESS_PERIOD_FILE","WRITE","format:export_format","");
            Add("IMPORT_STORAGE_SHAPEFILE","WRITE","package:storage_package,path:path,layer:int,system_id:int",
                "package,path",StoragePackage);
            Add("IMPORT_STREAM_SHAPEFILE","WRITE","path:path,replace_existing:bool","path");
            Add("BUILD_WATER_LEVEL_CHART","WRITE","directory:path,file:head_file,period:int,step:integer,view:section_view,index:int,width:int,height:int,line_color:word,marker_color:word",
                "period,index");
            Add("BUILD_HEAD_TIME_SERIES_CHART","WRITE","directory:path,file:head_file,row:int,column:int,layer:int,mode:time_mode,width:int,height:int",
                "row,column");
            Add("EXPORT_HEAD_TIME_SERIES_TXT","WRITE","directory:path,file:head_file,layer:int,row:int,column:int,mode:time_mode,require_current:bool",
                "layer,row,column");
            Add("BUILD_CONTOUR","WRITE","directory:path,view:view,index:int,period:int,step:integer,method:contour_method,contour_count:int,line_width:int,start_color:word,end_color:word,decimal_places:nonnegative,scientific:bool,width:int,height:int,output_path:path","");
            Add("COMPARE_OBSERVED_SIMULATED","READ_ONLY","observed_path:path,simulated_path:path,observed_unit:word,simulated_unit:word,observed_quantity:word,simulated_quantity:word,observed_key_column:word,simulated_key_column:word,observed_value_column:word,simulated_value_column:word,observed_unit_column:word,simulated_unit_column:word,observed_quantity_column:word,simulated_quantity_column:word",
                "observed_path,simulated_path");
            Add("CALCULATE_HEAD_CHANGE","READ_ONLY","before_path:path,after_path:path,before_unit:word,after_unit:word,before_quantity:word,after_quantity:word,before_key_column:word,after_key_column:word,before_value_column:word,after_value_column:word,before_unit_column:word,after_unit_column:word,before_quantity_column:word,after_quantity_column:word",
                "before_path,after_path");
            Add("CALCULATE_SPATIAL_SUMMARY","READ_ONLY","path:path","path");
        }
        private static void Add(string name,string permission,string fields,string required,Func<Dictionary<string,object>,List<string>> conditional=null)
        {
            var map=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(var part in fields.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries))
            {
                var pair=part.Trim().Split(':');if(pair.Length!=2)throw new InvalidOperationException("Invalid contract field: "+part);
                map.Add(pair[0].Trim(),pair[1].Trim());
            }
            Contracts.Add(name,new Contract{Permission=permission,Fields=map,
                Required=required.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries).Select(s=>s.Trim()).ToArray(),Conditional=conditional});
        }
        public static IEnumerable<string> VerifiedNames { get { return Contracts.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray(); } }
        public static bool TryDraft(StructuredToolCandidate candidate,ToolRegistry registry,out StructuredPlanDraft draft,out string code)
        {
            draft=null;code=null;
            if(candidate==null||!candidate.Accepted||registry==null){code="CANDIDATE_NOT_VALIDATED";return false;}
            ILinkAgentTool tool;if(!registry.TryGet(candidate.ToolName,out tool)){code="TOOL_NOT_FOUND";return false;}
            Contract contract;if(!Contracts.TryGetValue(candidate.ToolName,out contract)){code="SCHEMA_UNVERIFIED";return false;}
            if(tool.Permission!=contract.Permission||candidate.Permission!=contract.Permission){code="PERMISSION_MISMATCH";return false;}
            var args=candidate.Arguments??new Dictionary<string,object>();
            if(args.Keys.Any(key=>!contract.Fields.ContainsKey(key))){code="UNKNOWN_ARGUMENT";return false;}
            foreach(var pair in args)
                if(!ValidType(pair.Value,contract.Fields[pair.Key])){code="INVALID_ARGUMENT_TYPE";return false;}
            var missing=contract.Required.Where(key=>!args.ContainsKey(key)).ToList();
            if(contract.Conditional!=null)missing.AddRange(contract.Conditional(args));
            if(candidate.ToolName=="SET_BOUNDARY_GRID_CELL"&&args.ContainsKey("boundary")&&
                !HasBoundaryValue(args)){missing.Add("boundary_value_or_remove");}
            draft=new StructuredPlanDraft{ToolName=tool.Name,Permission=tool.Permission,
                Arguments=new Dictionary<string,object>(args,StringComparer.OrdinalIgnoreCase),MissingFields=missing.Distinct(StringComparer.OrdinalIgnoreCase).ToList()};
            return true;
        }
        public static string Coverage(ToolRegistry registry)
        {
            if(registry==null)throw new ArgumentNullException("registry");
            var all=registry.All.ToArray();var verified=all.Count(t=>Contracts.ContainsKey(t.Name));
            return "registered="+all.Length+";verified="+verified+";rejected_unverified="+(all.Length-verified);
        }
        /// <summary>Host-only GIS contract. A model candidate cannot supply the CRS attestation.</summary>
        public static bool TryHostSpatialArguments(string toolName,string sourcePath,out Dictionary<string,object> arguments,out string code)
        {
            arguments=null;code=null;
            if(toolName!="INTERSECT_WITH_MODEL_GRID"&&toolName!="SAMPLE_RASTER_TO_GRID")
            {code="HOST_SPATIAL_TOOL_INVALID";return false;}
            if(string.IsNullOrWhiteSpace(sourcePath)||!ValidType(sourcePath,"path"))
            {code="SOURCE_PATH_REQUIRED";return false;}
            var extension=Path.GetExtension(sourcePath).ToLowerInvariant();
            if(toolName=="INTERSECT_WITH_MODEL_GRID"&&!new[]{".csv",".tsv",".txt"}.Contains(extension)||
               toolName=="SAMPLE_RASTER_TO_GRID"&&extension!=".asc")
            {code="SPATIAL_SOURCE_FORMAT_INVALID";return false;}
            arguments=new Dictionary<string,object>{{"path",sourcePath},{"same_crs_confirmed",true}};
            return true;
        }
        /// <summary>Host-only export contract: data must come from a successful retained tool result.</summary>
        public static bool TryHostAnalysisExportArguments(string outputPath,Dictionary<string,object> verifiedData,
            out string toolName,out Dictionary<string,object> arguments,out string code)
        {
            toolName=null;arguments=null;code=null;
            if(!ValidType(outputPath,"path")){code="OUTPUT_PATH_REQUIRED";return false;}
            var extension=Path.GetExtension(outputPath).ToLowerInvariant();
            if(extension!=".csv"&&extension!=".json"){code="ANALYSIS_FORMAT_INVALID";return false;}
            if(verifiedData==null||verifiedData.Count==0||verifiedData.Count>256)
            {code="VERIFIED_ANALYSIS_REQUIRED";return false;}
            toolName=extension==".csv"?"EXPORT_ANALYSIS_CSV":"EXPORT_ANALYSIS_JSON";
            arguments=new Dictionary<string,object>{{"path",outputPath},{"data",new Dictionary<string,object>(verifiedData)}};
            return true;
        }
        private static bool ValidType(object value,string type)
        {
            if(value==null)return false;
            var text=Convert.ToString(value,CultureInfo.InvariantCulture);
            int whole;double number;
            switch(type)
            {
                case "int":return int.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out whole)&&whole>0;
                case "integer":return int.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out whole);
                case "nonnegative":return int.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out whole)&&whole>=0;
                case "byte":return int.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out whole)&&whole>=0&&whole<=255;
                case "number":return double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out number)&&!double.IsNaN(number)&&!double.IsInfinity(number);
                case "positive":return double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out number)&&number>0&&!double.IsInfinity(number);
                case "path":return value is string&&Path.IsPathRooted(text)&&text.IndexOfAny(new[]{'\r','\n'})<0;
                case "string":return value is string&&!string.IsNullOrWhiteSpace(text)&&text.Length<=512;
                case "word":return value is string&&!string.IsNullOrWhiteSpace(text)&&text.Length<=80;
                case "axis":return value is string&&new[]{"layer","row","column","system"}.Contains(text.ToLowerInvariant());
                case "zone_axis":return value is string&&new[]{"layer","row","column"}.Contains(text.ToLowerInvariant());
                case "view":return value is string&&new[]{"layer","row","col","column","system"}.Contains(text.ToLowerInvariant());
                case "scope":return value is string&&new[]{"all","layer","row","col","column"}.Contains(text.ToLowerInvariant());
                case "zone_scope":return value is string&&new[]{"all","layer","row","column","cell"}.Contains(text.ToLowerInvariant());
                case "zone_action":return value is string&&new[]{"assign","rename_scheme","rename_region","delete_scheme","delete_region","copy_layer"}.Contains(text.ToLowerInvariant());
                case "sub_operation":return value is string&&new[]{"control","media","no_delay_layer","delay_layer","no_delay_cell","delay_cell","remove_no_delay_cell","remove_delay_cell"}.Contains(text.ToLowerInvariant());
                case "save_scope":return value is string&&new[]{"save","save_all"}.Contains(text.ToLowerInvariant());
                case "export_format":return value is string&&new[]{"txt","csv"}.Contains(text.ToLowerInvariant());
                case "storage_package":return value is string&&new[]{"IBS","SUB_NO_DELAY","SUB_DELAY"}.Contains(text.ToUpperInvariant());
                case "head_file":return value is string&&text.Equals("CELLHH.out",StringComparison.OrdinalIgnoreCase);
                case "section_view":return value is string&&new[]{"row","col","column"}.Contains(text.ToLowerInvariant());
                case "time_mode":return value is string&&new[]{"auto","period","step"}.Contains(text.ToLowerInvariant());
                case "contour_method":return value is string&&new[]{"linear","fill","both"}.Contains(text.ToLowerInvariant());
                case "bool":return value is bool;
                case "integers":
                    var integers=value as System.Collections.IList;return integers!=null&&integers.Count>0&&integers.Count<=10000&&
                        integers.Cast<object>().All(x=>ValidType(x,"int"));
                case "numbers":
                    var list=value as System.Collections.IList;return list!=null&&list.Count>0&&list.Count<=100000&&
                        list.Cast<object>().All(x=>ValidType(x,"positive"));
                case "updates":
                    var updates=value as Dictionary<string,object>;return updates!=null&&updates.Count>0&&updates.Count<=32&&
                        updates.All(x=>AllowedUpdate(x.Key)&&x.Value!=null&&
                            (x.Key.Equals("DIMUNIT",StringComparison.OrdinalIgnoreCase)||x.Key.Equals("TIMEUNIT",StringComparison.OrdinalIgnoreCase)
                                ?ValidType(x.Value,"word"):ValidType(x.Value,"number")));
                case "layer_updates":
                    var layerUpdates=value as Dictionary<string,object>;return layerUpdates!=null&&layerUpdates.Count>0&&layerUpdates.Count<=6&&
                        layerUpdates.All(x=>new[]{"LYRCON","LYRTRPY","LYRIBS","LYRTYPE","LYRCBD"}.Contains(x.Key,StringComparer.OrdinalIgnoreCase)&&ValidType(x.Value,"number"));
                case "values":
                    var values=value as Dictionary<string,object>;return values!=null&&values.Count>0&&values.Count<=16&&
                        values.All(x=>new[]{"RECHR","WELLR","SATTHR","COND","DELEV","RIVBTM","SHEAD","EHEAD","ETEXP","ETSURF","ETRATE","ETMXD"}.Contains(x.Key,StringComparer.OrdinalIgnoreCase)&&ValidType(x.Value,"number"));
                case "complex_values":
                    var complex=value as Dictionary<string,object>;return complex!=null&&complex.Count>0&&complex.Count<=24&&
                        complex.All(x=>ComplexFieldNames.Contains(x.Key)&&ValidType(x.Value,"number"));
                case "ibs_values":
                    var ibs=value as Dictionary<string,object>;return ibs!=null&&ibs.Count>0&&ibs.Count<=4&&
                        ibs.All(x=>new[]{"HC","SFE","SFV","COM"}.Contains(x.Key,StringComparer.OrdinalIgnoreCase)&&ValidType(x.Value,"number"));
                case "sub_values":
                    var sub=value as Dictionary<string,object>;return sub!=null&&sub.Count>0&&sub.Count<=10&&
                        sub.All(x=>new[]{"NNDB","NDB","NMZ","NN","ACC","ITMIN","DSHOPT","MZVK","MZSFE","MZSFV",
                            "HC","SFE","SFV","COM","RNB","DSH","DHC","DCOM","DZ","IMZ"}.Contains(x.Key,StringComparer.OrdinalIgnoreCase)&&ValidType(x.Value,"number"));
                case "analysis_data":
                    return IsAnalysisData(value);
                default:return false;
            }
        }
        private static bool IsAnalysisData(object value)
        {
            var root=value as Dictionary<string,object>;
            if(root==null||root.Count==0||root.Count>256)return false;
            var nodes=0;
            foreach(var pair in root)
            {
                if(!ValidType(pair.Key,"word")||!ValidAnalysisValue(pair.Value,0,ref nodes))return false;
            }
            return nodes<=2048;
        }
        private static bool ValidAnalysisValue(object value,int depth,ref int nodes)
        {
            if(value==null||depth>4||++nodes>2048)return false;
            if(value is string||value is bool)return Convert.ToString(value,CultureInfo.InvariantCulture).Length<=4096;
            if(value is byte||value is short||value is int||value is long||value is float||value is double||value is decimal)
            {
                double numeric; return double.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out numeric)&&!double.IsNaN(numeric)&&!double.IsInfinity(numeric);
            }
            var dict=value as System.Collections.IDictionary;
            if(dict!=null)
            {
                if(dict.Count==0||dict.Count>256)return false;
                foreach(System.Collections.DictionaryEntry entry in dict)
                    if(!ValidType(Convert.ToString(entry.Key,CultureInfo.InvariantCulture),"word")||!ValidAnalysisValue(entry.Value,depth+1,ref nodes))return false;
                return true;
            }
            var list=value as System.Collections.IList;
            if(list!=null)
            {
                if(list.Count>1024)return false;
                foreach(var item in list)if(!ValidAnalysisValue(item,depth+1,ref nodes))return false;
                return true;
            }
            return false;
        }
        private static bool AllowedUpdate(string key)
        {return new HashSet<string>("NUMROW NUMCOL NUMLYR XSTCORD YSTCORD INTBLKM SIMTYPE DIMUNIT TIMEUNIT MAXIT SIMMTHD LAMBDA ISOLVE DAMP HCLOSE RCLOSE IRELAX THETA GAMMA AKAPPA NITER HNOFLO ICHFLG IWDFLG WETFCT IWETIT IHDWET IREGSTA IMULTD NUMTD".Split(' '),StringComparer.OrdinalIgnoreCase).Contains(key);}
        private static List<string> OneOf(Dictionary<string,object> a,string one,string two)
        {return a.ContainsKey(one)||a.ContainsKey(two)?new List<string>():new List<string>{one+"|"+two};}
        private static List<string> ScopeCoordinate(Dictionary<string,object> a)
        {
            object raw;if(!a.TryGetValue("scope",out raw))return new List<string>();
            var scope=Convert.ToString(raw,CultureInfo.InvariantCulture).ToLowerInvariant();
            if(scope=="all")return new List<string>();
            var key=scope=="column"?"col":scope;
            return a.ContainsKey(key)?new List<string>():new List<string>{key};
        }
        private static List<string> ScopeMustBe(Dictionary<string,object> a,string one,string two)
        {object raw;if(!a.TryGetValue("scope",out raw))return new List<string>();var scope=Convert.ToString(raw,CultureInfo.InvariantCulture);
            return scope.Equals(one,StringComparison.OrdinalIgnoreCase)||scope.Equals(two,StringComparison.OrdinalIgnoreCase)||
                scope.Equals("column",StringComparison.OrdinalIgnoreCase)&&two=="col"?new List<string>():new List<string>{"scope="+one+"|"+two};}
        private static List<string> BoundaryConfiguration(Dictionary<string,object> a)
        {
            var missing=new List<string>();
            if(!new[]{"enabled","period_enabled","mode","evt_num_segments"}.Any(a.ContainsKey))missing.Add("enabled|period_enabled|mode|evt_num_segments");
            if(a.ContainsKey("period_enabled")&&!a.ContainsKey("period")&&
                (!a.ContainsKey("all_periods")||!Convert.ToBoolean(a["all_periods"],CultureInfo.InvariantCulture)))missing.Add("period|all_periods=true");
            if(a.ContainsKey("all_periods")&&!a.ContainsKey("period_enabled"))missing.Add("period_enabled");
            if(a.ContainsKey("all_periods")&&a.ContainsKey("period"))missing.Add("period_or_all_periods");
            return missing;
        }
        private static List<string> StressPeriodPage(Dictionary<string,object> a)
        {
            var missing=new List<string>(); object raw;
            if(!a.TryGetValue("action",out raw)||!string.Equals(Convert.ToString(raw,CultureInfo.InvariantCulture),"delete_last",StringComparison.OrdinalIgnoreCase))
                missing.Add("action=delete_last");
            if(a.ContainsKey("confirm_delete")&&!Convert.ToBoolean(a["confirm_delete"],CultureInfo.InvariantCulture))missing.Add("confirm_delete=true");
            return missing;
        }
        private static List<string> FormulationMode(Dictionary<string,object> a)
        {
            object raw;
            if(!a.TryGetValue("mode",out raw))return new List<string>();
            int mode; return int.TryParse(Convert.ToString(raw,CultureInfo.InvariantCulture),NumberStyles.Integer,CultureInfo.InvariantCulture,out mode)&&
                (mode==1||mode==2)?new List<string>():new List<string>{"mode=1|2"};
        }
        private static List<string> ReadEntity(Dictionary<string,object> a,string id,string list)
        {return a.ContainsKey(id)||a.ContainsKey(list)&&Convert.ToBoolean(a[list],CultureInfo.InvariantCulture)?
            new List<string>():new List<string>{id+"|"+list+"=true"};}
        private static List<string> ComplexOperation(Dictionary<string,object> a,string family)
        {
            var missing=new List<string>();object raw;if(!a.TryGetValue("operation",out raw))return missing;
            var op=Convert.ToString(raw,CultureInfo.InvariantCulture).ToLowerInvariant();
            var allowed=new[]{"create","delete","control","period","disable_period","cell","remove_cell"};
            var streamExtra=new[]{"water_use","remove_water_use","drainage","remove_drainage"};
            if(!allowed.Contains(op)&&!(family=="stream"&&streamExtra.Contains(op))){missing.Add("supported_operation");return missing;}
            if(op=="period"||op=="disable_period")if(!a.ContainsKey("period"))missing.Add("period");
            if(op=="cell"||op=="remove_cell"||streamExtra.Contains(op))
                foreach(var key in new[]{"layer","row","col"})if(!a.ContainsKey(key))missing.Add(key);
            var noValues=new[]{"delete","disable_period","remove_cell","remove_water_use","remove_drainage"}.Contains(op);
            if(noValues&&a.ContainsKey("values"))missing.Add("values_not_allowed");
            if(!noValues&&op!="period"&&!a.ContainsKey("values"))missing.Add("values");
            if(a.ContainsKey("values"))
            {
                var values=(Dictionary<string,object>)a["values"];
                string fields;
                if(op=="create"||op=="control")fields=family=="lake"?"STRID DIVSID DIVSAT BETA INIHLEV DEADHLEV EVEXP EVMAXD STRBED STRWDT STRNDC STRSLP":
                    family=="reservoir"?"EVEXP EVMAXD NUMPT":"NEXTID NEXTAT DIVSID DIVSAT DIVTPOPT WUTPOPT WUREGID WUBKOPT DRNOPT";
                else if(op=="period")fields=family=="lake"?"PCP RNFCOF PRHCOF ET0 EVWBCOF GEVCOF WATDIV WATUSE":
                    family=="reservoir"?"SHEAD EHEAD RCHRG GEVT":"HCALOPT USLEV UELEV DSLEV DELEV WATPNT WATWAY WATDIV WATUSE EVRATE RCHCOE WBKCOE";
                else if(op=="water_use")fields="RATIO";
                else if(op=="drainage")fields="DELEV COND";
                else fields=family=="lake"?"BTM LNK SC1 SC2":family=="reservoir"?"BTM BVK BTK":"CELLID LEN BTM BWDT SIZH1 SIZH2 BVK BTK SLP NDC";
                var valid=new HashSet<string>(fields.Split(' '),StringComparer.OrdinalIgnoreCase);
                if(values.Keys.Any(key=>!valid.Contains(key)))missing.Add("values_for_"+op);
            }
            return missing;
        }
        private static List<string> IbsOperation(Dictionary<string,object> a)
        {
            var missing=new List<string>();object raw;if(!a.TryGetValue("operation",out raw))return missing;
            var op=Convert.ToString(raw,CultureInfo.InvariantCulture).ToLowerInvariant();
            if(op!="cell"&&op!="remove_cell")missing.Add("operation=cell|remove_cell");
            if(op=="cell"&&!a.ContainsKey("values"))missing.Add("values");
            if(op=="remove_cell"&&a.ContainsKey("values"))missing.Add("values_not_allowed");
            return missing;
        }
        private static List<string> NativeGridText(Dictionary<string,object> a)
        {
            var missing=new List<string>();object raw;
            var scope=a.TryGetValue("scope",out raw)?Convert.ToString(raw,CultureInfo.InvariantCulture).ToLowerInvariant():"save";
            if(scope=="save")foreach(var key in new[]{"period","step","view","index"})if(!a.ContainsKey(key))missing.Add(key);
            if(scope=="save_all"&&new[]{"period","step","view","index"}.Any(a.ContainsKey))missing.Add("save_all_excludes_selection");
            if(a.TryGetValue("file",out raw)&&new[]{"CELLFL.out","CELLBD.out"}.Contains(Convert.ToString(raw),StringComparer.OrdinalIgnoreCase)&&
                !a.ContainsKey("label"))missing.Add("label");
            return missing;
        }
        private static List<string> StoragePackage(Dictionary<string,object> a)
        {object raw;if(!a.TryGetValue("package",out raw))return new List<string>();
            var ibs=Convert.ToString(raw,CultureInfo.InvariantCulture).Equals("IBS",StringComparison.OrdinalIgnoreCase);
            var expected=ibs?"layer":"system_id";var forbidden=ibs?"system_id":"layer";
            if(a.ContainsKey(forbidden))return new List<string>{forbidden+"_not_allowed"};
            return a.ContainsKey(expected)?new List<string>():new List<string>{expected};}
        private static List<string> ZoneBudgetAction(Dictionary<string,object> a)
        {
            var missing=new List<string>();object raw;
            var action=a.TryGetValue("action",out raw)?Convert.ToString(raw,CultureInfo.InvariantCulture).ToLowerInvariant():"assign";
            string[] required;
            switch(action)
            {
                case "assign":required=new[]{"scheme_name","region_id","region_name"};break;
                case "rename_scheme":required=new[]{"scheme_name"};break;
                case "rename_region":required=new[]{"region_id","region_name"};break;
                case "delete_scheme":required=new string[0];break;
                case "delete_region":required=new[]{"region_id"};break;
                case "copy_layer":required=new[]{"source_layer","target_layer"};break;
                default:return new List<string>{"supported_zone_action"};
            }
            foreach(var key in required)if(!a.ContainsKey(key))missing.Add(key);
            if(action=="assign")
            {
                var scope=a.TryGetValue("scope",out raw)?Convert.ToString(raw,CultureInfo.InvariantCulture).ToLowerInvariant():"cell";
                if(scope=="cell")
                {
                    foreach(var key in new[]{"layer","row","column"})if(!a.ContainsKey(key))missing.Add(key);
                }
                else if(scope=="layer"||scope=="row"||scope=="column")
                {
                    if(!a.ContainsKey(scope))missing.Add(scope);
                }
            }
            return missing;
        }
        private static List<string> SubOperation(Dictionary<string,object> a)
        {
            var missing=new List<string>();object raw;if(!a.TryGetValue("operation",out raw))return missing;
            var op=Convert.ToString(raw,CultureInfo.InvariantCulture).ToLowerInvariant();
            bool control=op=="control",media=op=="media",layer=op.EndsWith("_layer",StringComparison.Ordinal),
                cell=op.EndsWith("_cell",StringComparison.Ordinal),remove=op.StartsWith("remove_",StringComparison.Ordinal);
            if(!control&&!media&&!layer&&!cell)return new List<string>{"supported_sub_operation"};
            if(!control&&!a.ContainsKey("id"))missing.Add("id");
            if(layer&&!a.ContainsKey("layer"))missing.Add("layer");
            if(cell)foreach(var key in new[]{"row","col"})if(!a.ContainsKey(key))missing.Add(key);
            if(!remove&&!layer&&!a.ContainsKey("values"))missing.Add("values");
            if((remove||layer)&&a.ContainsKey("values"))missing.Add("values_not_allowed");
            if(a.ContainsKey("values"))
            {
                var values=(Dictionary<string,object>)a["values"];
                var fields=control?"NNDB NDB NMZ NN ACC ITMIN DSHOPT":media?"MZVK MZSFE MZSFV":
                    op.EndsWith("no_delay_cell",StringComparison.Ordinal)?"HC SFE SFV COM":"RNB DSH DHC DCOM DZ IMZ";
                var allowed=new HashSet<string>(fields.Split(' '),StringComparer.OrdinalIgnoreCase);
                if(values.Keys.Any(key=>!allowed.Contains(key)))missing.Add("values_for_"+op);
            }
            return missing;
        }
        private static List<string> BoundaryPeriod(Dictionary<string,object> a)
        {return a.ContainsKey("boundary")&&new[]{"RCH","WEL","DRN","RIV","GHB","SHB","EVT","HFB","recharge","well","drain","river","evaporation"}.Contains(Convert.ToString(a["boundary"]),StringComparer.OrdinalIgnoreCase)&&!a.ContainsKey("period")?
            new List<string>{"period"}:new List<string>();}
        private static List<string> BoundaryCell(Dictionary<string,object> a)
        {return BoundaryPeriod(a);}
        private static bool HasBoundaryValue(Dictionary<string,object> a)
        {return a.ContainsKey("remove")||(new[]{"rechr","wellr","satthr","cond","delev","rivbtm","shead","ehead","etexp","etsurf","etrate","etmxd","pos","hcdw","hc","sfe","sfv","com"}).Any(a.ContainsKey);}
        private static List<string> MatrixCopy(Dictionary<string,object> a)
        {return MatrixConditional(a);}
        private static List<string> MatrixUniform(Dictionary<string,object> a)
        {return MatrixConditional(a);}
        private static List<string> MatrixConditional(Dictionary<string,object> a)
        {
            var missing=new List<string>();object raw;if(!a.TryGetValue("family",out raw))return missing;
            var family=Convert.ToString(raw).ToUpperInvariant();
            if(new[]{"RCH","WEL","DRN","RIV","GHB","SHB","EVT","HFB"}.Contains(family)&&!a.ContainsKey("period"))missing.Add("period");
            if(new[]{"LAK","RES","STR","STR_DRAINAGE","STR_WATER_USE"}.Contains(family)&&
               !LinkAgentRules.Handles(family,a.ContainsKey("field")?Convert.ToString(a["field"]):"")&&
               !a.ContainsKey("entity_id"))missing.Add("entity_id");
            var viewKey=a.ContainsKey("axis")?"axis":a.ContainsKey("view")?"view":null;
            if(viewKey!=null&&(family=="SUB_NO_DELAY"||family=="SUB_DELAY")&&
                !string.Equals(Convert.ToString(a[viewKey]),"system",StringComparison.OrdinalIgnoreCase))missing.Add(viewKey+"=system");
            return missing;
        }
    }
}
