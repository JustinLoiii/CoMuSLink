using System;
using System.Collections.Generic;

namespace LinkAgent.Contracts
{
    public sealed class LinkAgentRequest
    {
        public string ThreadId { get; set; }
        public string Content { get; set; }
        public string Locale { get; set; }
        public bool Streaming { get; set; }
    }

    public sealed class LinkAgentPlan
    {
        public string PlanId { get; set; }
        public string ThreadId { get; set; }
        public string Intent { get; set; }
        public string Summary { get; set; }
        public List<LinkAgentStep> Steps { get; set; }
        public List<string> MissingFields { get; set; }
        public bool RequiresConfirmation { get; set; }
        public string InputSnapshotHash { get; set; }
    }

    public sealed class LinkAgentStep
    {
        public string StepId { get; set; }
        public string ToolName { get; set; }
        public string Permission { get; set; }
        public Dictionary<string, object> Arguments { get; set; }
    }

    public sealed class ToolResult
    {
        public bool Ok { get; set; }
        public string Code { get; set; }
        public string Message { get; set; }
        public Dictionary<string, object> Data { get; set; }
        public List<ArtifactRef> Artifacts { get; set; }
        public List<string> Warnings { get; set; }
        public string TraceId { get; set; }
    }

    public sealed class ArtifactRef
    {
        public string ArtifactId { get; set; }
        public string Path { get; set; }
        public string Kind { get; set; }
        public long Size { get; set; }
        public string Sha256 { get; set; }
    }

    public sealed class LinkAgentEvent
    {
        public string EventId { get; set; }
        public long Sequence { get; set; }
        public string EventType { get; set; }
        public DateTime OccurredAtUtc { get; set; }
        public string ThreadId { get; set; }
        public string PlanId { get; set; }
        public Dictionary<string, object> Data { get; set; }
    }

    public sealed class ProjectContextSnapshot
    {
        public string MxdPath { get; set; }
        public string DbPath { get; set; }
        public string GdbPath { get; set; }
        public string ModelDirectory { get; set; }
        public string DataInDirectory { get; set; }
        public string DataOutDirectory { get; set; }
        public string CoordinateSystem { get; set; }
        public string LengthUnit { get; set; }
        public string TimeUnit { get; set; }
        public int Rows { get; set; }
        public int Cols { get; set; }
        public int Layers { get; set; }
        public double Intblkm { get; set; }
        public double Simtype { get; set; }
        public List<string> InputFiles { get; set; }
        public List<string> OutputFiles { get; set; }
        public Dictionary<string, bool> ParameterStatus { get; set; }
    }
}
