using System;
using System.Collections.Generic;
using LinkAgent.Application;
using LinkAgent.Tools;
using LinkAgent.Contracts;

internal static class Offline
{
    private sealed class Definition : ILinkAgentTool
    {
        public string Name { get; set; }
        public string Permission { get; set; }
        public bool RequiresArcMapThread { get { return false; } }
        public ToolResult Execute(Dictionary<string,object> args, ToolExecutionContext context)
        {
            throw new InvalidOperationException("Validation must never execute tools.");
        }
    }
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("PASS " + name);
    }
    public static void Main()
    {
        var registry = new ToolRegistry();
        registry.Register(new Definition { Name="READ_MODEL_CONTEXT", Permission="READ_ONLY" });
        registry.Register(new Definition { Name="SET_MODEL_PARAMETERS", Permission="WRITE" });
        registry.Register(new Definition { Name="CREATE_LINKGIS_PROJECT", Permission="WRITE" });
        registry.Register(new Definition { Name="EXECUTE_PROJECT_PYTHON", Permission="RUN" });
        Check(DeepSeekStructuredPlanner.CatalogFor(registry).Count==3, "catalogue matches declared tools and excludes scripts");
        var cfg = new LinkAgentSettings();
        Check(new DeepSeekStructuredPlanner(cfg).Propose("Read the grid","en",registry).ErrorCode=="DEEPSEEK_NOT_CONFIGURED","key required");
        const string set = "{\"tool_name\":\"SET_MODEL_PARAMETERS\",\"arguments\":{\"updates\":{\"MAXIT\":250}}}";
        var plan = DeepSeekStructuredPlanner.Validate("Set iterations to 250", set, registry);
        StructuredPlanDraft draft;
        string code;
        Check(plan.Accepted && StructuredToolPlanFactory.TryDraft(plan,registry,out draft,out code) && draft.RequiresConfirmation,"confirmed parameter edit required");
        Check(DeepSeekStructuredPlanner.Validate("将迭代次数设置为250",set,registry).Accepted,"Chinese request");
        Check(!DeepSeekStructuredPlanner.Validate("Set iterations to 500",set,registry).Accepted,"unrequested value blocked");
        Check(!DeepSeekStructuredPlanner.Validate("How many iterations?",set,registry).Accepted,"question cannot write");
        var create = DeepSeekStructuredPlanner.Validate("Create a LinkGIS project","{\"tool_name\":\"CREATE_LINKGIS_PROJECT\",\"arguments\":{}}",registry);
        Check(StructuredToolPlanFactory.TryDraft(create,registry,out draft,out code) && draft.MissingFields.Contains("workspace_path") && draft.MissingFields.Contains("project_name"),"project clarification");
        Check(!DeepSeekStructuredPlanner.Validate("Execute","{\"tool_name\":\"EXECUTE_PROJECT_PYTHON\",\"arguments\":{}}",registry).Accepted,"scripts excluded");
    }
}
