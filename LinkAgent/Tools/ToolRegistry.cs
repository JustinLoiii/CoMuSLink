using System;
using System.Collections.Generic;
using System.Threading;
using LinkAgent.Contracts;
using LinkAgent.Application;

namespace LinkAgent.Tools
{
    public interface ILinkAgentTool
    {
        string Name { get; }
        string Permission { get; }
        bool RequiresArcMapThread { get; }
        ToolResult Execute(Dictionary<string, object> arguments, ToolExecutionContext context);
    }

    public interface ILinkAgentDialogTool : ILinkAgentTool { }

    public sealed class ToolExecutionContext
    {
        public string ThreadId { get; set; }
        public string PlanId { get; set; }
        public string TraceId { get; set; }
        public Action<LinkAgentEvent> Emit { get; set; }
        public object Application { get; set; }
        public LinkAgentSettings Settings { get; set; }
        public CancellationToken CancellationToken { get; set; }
        public Func<bool> CancelCurrentRun { get; set; }
        public Func<string,bool> CancelRun { get; set; }
    }

    public sealed class ToolRegistry
    {
        private readonly Dictionary<string, ILinkAgentTool> _tools = new Dictionary<string, ILinkAgentTool>(StringComparer.OrdinalIgnoreCase);
        public void Register(ILinkAgentTool tool) { if (tool == null) throw new ArgumentNullException("tool"); _tools[tool.Name] = tool; }
        public bool TryGet(string name, out ILinkAgentTool tool) { return _tools.TryGetValue(name, out tool); }
        public IEnumerable<ILinkAgentTool> All { get { return _tools.Values; } }
    }
}
