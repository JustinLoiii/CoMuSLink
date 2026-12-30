using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace LinkAgent.Application
{
    public sealed class LinkAgentSettings
    {
        public string KeyFilePath { get; set; }
        public string DeepSeekApiKey { get; set; }
        public string DeepSeekBaseUrl { get; set; }
        public string DeepSeekModel { get; set; }
        public int RequestTimeoutSeconds { get; set; }
        public int ModelRunTimeoutSeconds { get; set; }
        public string AllowedExternalDataRoot { get; set; }
        // Set by an explicit licensed standalone host on its STA dispatcher.
        // The ArcMap host and ordinary lightweight loopback probes leave it unset.
        public string StandaloneWorkspace { get; set; }
        public string StandaloneSolverPath { get; set; }
        public string EventLogPath { get; set; }
        public string PlanLogPath { get; set; }

        public static LinkAgentSettings Load(string keyFilePath)
        {
            if (string.IsNullOrEmpty(keyFilePath)) throw new ArgumentNullException("keyFilePath");
            if (!File.Exists(keyFilePath)) throw new FileNotFoundException("DeepSeek key file was not found.", keyFilePath);
            var serializer = new JavaScriptSerializer();
            var raw = serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(keyFilePath));
            object key;
            if (raw == null || !raw.TryGetValue("deepseek", out key) || key == null || string.IsNullOrWhiteSpace(Convert.ToString(key)))
                throw new InvalidDataException("Key.json must contain a non-empty 'deepseek' value.");
            return new LinkAgentSettings
            {
                KeyFilePath = keyFilePath,
                DeepSeekApiKey = Convert.ToString(key),
                DeepSeekBaseUrl = "https://api.deepseek.com",
                DeepSeekModel = "deepseek-chat",
                RequestTimeoutSeconds = 120,
                ModelRunTimeoutSeconds = 86400,
                AllowedExternalDataRoot = null
                , EventLogPath = Path.Combine(Path.GetDirectoryName(keyFilePath) ?? string.Empty, "AgentData", "events.jsonl")
                , PlanLogPath = Path.Combine(Path.GetDirectoryName(keyFilePath) ?? string.Empty, "AgentData", "plans.jsonl")
            };
        }
    }
}
