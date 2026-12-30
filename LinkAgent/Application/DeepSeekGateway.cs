using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace LinkAgent.Application
{
    public sealed class DeepSeekReply
    {
        public bool Used { get; set; }
        public string Answer { get; set; }
        public string Reasoning { get; set; }
        public string ErrorCode { get; set; }
        public string ErrorMessage { get; set; }
    }

    public sealed class DeepSeekPlanningReply
    {
        public bool Used { get; set; }
        public string NormalizedRequest { get; set; }
        public string ErrorCode { get; set; }
    }

    /// <summary>Small .NET 4.5 compatible DeepSeek Chat Completions client.</summary>
    public sealed class DeepSeekGateway
    {
        private readonly LinkAgentSettings _settings; private readonly JavaScriptSerializer _json = new JavaScriptSerializer();
        public DeepSeekGateway(LinkAgentSettings settings) { _settings = settings; }
        /// <summary>
        /// Normalize the user's modelling instruction before the deterministic,
        /// permission checked planner extracts tool arguments. This call has no
        /// authority to select or execute a tool.
        /// </summary>
        public DeepSeekPlanningReply NormalizeForPlanning(string userText, string language)
        {
            if (_settings == null || string.IsNullOrWhiteSpace(_settings.DeepSeekApiKey))
                return new DeepSeekPlanningReply { ErrorCode = "DEEPSEEK_NOT_CONFIGURED" };
            if (string.IsNullOrWhiteSpace(userText) || userText.IndexOf("```", StringComparison.Ordinal) >= 0)
                return new DeepSeekPlanningReply { ErrorCode = "PLANNING_NORMALIZATION_SKIPPED" };
            try
            {
                var system = "You normalize a user's LinkGIS groundwater modelling request for a separate, deterministic tool planner. " +
                    "Return exactly one JSON object with key normalized_request. Preserve the user's requested action, numbers, units, file paths, field names, boundaries, layers, rows, columns, and uncertainty exactly. " +
                    "Do not invent missing values, infer a write operation from a question, add unrelated actions, or answer the question. " +
                    "Use explicit LinkGIS terms when the user's wording is colloquial. Keep the output in the user's language. " +
                    "If the request is already precise, copy it without changes.";
                var messages = new List<Dictionary<string, object>>
                {
                    new Dictionary<string, object> { { "role", "system" }, { "content", system } },
                    new Dictionary<string, object> { { "role", "user" }, { "content", userText } }
                };
                var body = new Dictionary<string, object> { { "model", string.IsNullOrEmpty(_settings.DeepSeekModel) ? "deepseek-chat" : _settings.DeepSeekModel }, { "messages", messages }, { "stream", false }, { "temperature", 0.0 }, { "max_tokens", 500 }, { "response_format", new Dictionary<string, object> { { "type", "json_object" } } } };
                var request = (HttpWebRequest)WebRequest.Create((_settings.DeepSeekBaseUrl ?? "https://api.deepseek.com").TrimEnd('/') + "/chat/completions");
                request.Method = "POST"; request.ContentType = "application/json; charset=utf-8"; request.Accept = "application/json";
                request.Headers["Authorization"] = "Bearer " + _settings.DeepSeekApiKey;
                request.Timeout = Math.Min(20000, Math.Max(5000, (_settings.RequestTimeoutSeconds <= 0 ? 90 : _settings.RequestTimeoutSeconds) * 1000));
                request.ReadWriteTimeout = request.Timeout;
                var bytes = Encoding.UTF8.GetBytes(_json.Serialize(body)); request.ContentLength = bytes.Length;
                using (var stream = request.GetRequestStream()) stream.Write(bytes, 0, bytes.Length);
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    var payload = _json.Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
                    var message = ChoiceMessage(payload, "message");
                    var content = Value(message, "content");
                    if (string.IsNullOrWhiteSpace(content)) return new DeepSeekPlanningReply { ErrorCode = "DEEPSEEK_EMPTY_PLAN" };
                    var normalized = _json.Deserialize<Dictionary<string, object>>(content);
                    object value;
                    if (normalized == null || !normalized.TryGetValue("normalized_request", out value) || !(value is string))
                        return new DeepSeekPlanningReply { ErrorCode = "DEEPSEEK_INVALID_PLAN" };
                    var requestText = ((string)value).Trim();
                    if (requestText.Length == 0 || requestText.Length > 4096 || requestText.IndexOf("```", StringComparison.Ordinal) >= 0)
                        return new DeepSeekPlanningReply { ErrorCode = "DEEPSEEK_INVALID_PLAN" };
                    return new DeepSeekPlanningReply { Used = true, NormalizedRequest = requestText };
                }
            }
            catch (Exception) { return new DeepSeekPlanningReply { ErrorCode = "DEEPSEEK_PLANNING_FAILED" }; }
        }
        public DeepSeekReply Complete(string userText, IList<Dictionary<string, string>> history, string context, string language)
        { return Complete(userText, history, context, language, null, null); }

        public DeepSeekReply Complete(string userText, IList<Dictionary<string, string>> history, string context, string language, Action<string> reasoningDelta, Action<string> answerDelta)
        {
            if (_settings == null || string.IsNullOrWhiteSpace(_settings.DeepSeekApiKey)) return Disabled("DEEPSEEK_NOT_CONFIGURED", "DeepSeek key is not configured.");
            try
            {
                var messages = new List<Dictionary<string, object>>();
                messages.Add(new Dictionary<string, object> { { "role", "system" }, { "content", language != null && language.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "You are the SkyCoMuS CS modelling assistant. Answer the user's current question directly and stay on its topic. Use concise, user-facing Markdown with headings and bullets when useful. Include the current model overview only when relevant. Interpret persisted ParameterStatus according to the selected model: false optional or inactive packages are not evidence that the whole model is incomplete. Distinguish files existing in Data.in and Data.out from independent scientific validation. If result evidence says a tool failed, report that failure and do not infer an empty project. Do not dump JSON, dictionaries, internal field names, null values, trace data, or provider parameters. Never claim a tool changed the project unless execution evidence says so. Tool execution is controlled by the host; do not output executable code." : "你是 SkyCoMuS CS 建模助手。请先直接回答用户当前问题，始终围绕用户问题作答。使用简洁、面向用户的中文 Markdown。仅在相关时补充模型概况。依据当前模型类型解释数据库中的参数状态：未启用或不适用的可选项为 false，不等于整个模型未完成。明确区分 Data.in、Data.out 文件存在与科学有效性验证；若工具失败，应说明读取失败，不能推断工程为空。禁止倾倒 JSON、字典、内部字段名、null、追踪数据或供应商参数。只有执行证据明确存在时，才能声称工具修改工程或完成计算。工具由宿主受控执行，不要输出可执行代码。" } });
                messages.Add(new Dictionary<string, object> { { "role", "system" }, { "content", language != null && language.StartsWith("en", StringComparison.OrdinalIgnoreCase)
                    ? "When asked which modes a setting has, use only the modes returned by DESCRIBE_BOUNDARY_OPTIONS. Do not replace the software's modes with general groundwater modelling techniques."
                    : "用户询问某项设置有哪些方式时，只依据 DESCRIBE_BOUNDARY_OPTIONS 返回的原软件选项回答；不要用一般地下水建模方法替代软件中的方式。" } });
                if (history != null) foreach (var turn in history) if (turn != null && turn.ContainsKey("role") && turn.ContainsKey("content")) messages.Add(new Dictionary<string, object> { { "role", turn["role"] }, { "content", turn["content"] } });
                messages.Add(new Dictionary<string, object> { { "role", "user" }, { "content", userText + "\n\n" + (context ?? string.Empty) } });
                var streaming = reasoningDelta != null || answerDelta != null;
                var model = string.IsNullOrEmpty(_settings.DeepSeekModel) ? "deepseek-chat" : _settings.DeepSeekModel;
                var body = new Dictionary<string, object> { { "model", model }, { "messages", messages }, { "stream", streaming }, { "temperature", 0.3 } };
                // DeepSeek's separate reasoning channel is a capability of reasoner
                // models. Sending the `thinking` object to deepseek-chat causes some
                // compatible gateways to reject the whole request, so keep the wire
                // contract capability-aware instead of assuming every model supports it.
                if (model.IndexOf("reasoner", StringComparison.OrdinalIgnoreCase) >= 0)
                    body["thinking"] = new Dictionary<string, object> { { "type", "enabled" } };
                var request = (HttpWebRequest)WebRequest.Create((_settings.DeepSeekBaseUrl ?? "https://api.deepseek.com").TrimEnd('/') + "/chat/completions"); request.Method = "POST"; request.ContentType = "application/json; charset=utf-8"; request.Accept = streaming ? "text/event-stream" : "application/json"; request.Headers["Authorization"] = "Bearer " + _settings.DeepSeekApiKey; request.Timeout = Math.Max(5000, (_settings.RequestTimeoutSeconds <= 0 ? 90 : _settings.RequestTimeoutSeconds) * 1000); request.ReadWriteTimeout = request.Timeout;
                var json = _json.Serialize(body); var bytes = Encoding.UTF8.GetBytes(json); request.ContentLength = bytes.Length; using (var stream = request.GetRequestStream()) stream.Write(bytes, 0, bytes.Length);
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    if (streaming && response.ContentType != null && response.ContentType.IndexOf("text/event-stream", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        var answer = new StringBuilder(); var reasoning = new StringBuilder(); string line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
                            var data = line.Substring(5).Trim(); if (data == "[DONE]") break;
                            Dictionary<string, object> chunk; try { chunk = _json.Deserialize<Dictionary<string, object>>(data); } catch { continue; }
                            var delta = ChoiceMessage(chunk, "delta"); if (delta == null) continue;
                            var thought = Value(delta, "reasoning_content") ?? Value(delta, "reasoning");
                            var content = Value(delta, "content");
                            if (!string.IsNullOrEmpty(thought)) { reasoning.Append(thought); if (reasoningDelta != null) reasoningDelta(thought); }
                            if (!string.IsNullOrEmpty(content)) { answer.Append(content); if (answerDelta != null) answerDelta(content); }
                        }
                        return !string.IsNullOrWhiteSpace(answer.ToString()) ? new DeepSeekReply { Used = true, Answer = answer.ToString(), Reasoning = reasoning.ToString() } : Disabled("DEEPSEEK_EMPTY_STREAM", "DeepSeek stream ended without an answer.");
                    }
                    var payload = _json.Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
                    var message = ChoiceMessage(payload, "message");
                    if (message == null) return Disabled("DEEPSEEK_INVALID_RESPONSE", "DeepSeek response did not contain a message.");
                    var completedAnswer = Value(message, "content");
                    return !string.IsNullOrWhiteSpace(completedAnswer) ? new DeepSeekReply { Used = true, Answer = completedAnswer, Reasoning = Value(message, "reasoning_content") ?? Value(message, "reasoning") } : Disabled("DEEPSEEK_EMPTY_RESPONSE", "DeepSeek response did not contain an answer.");
                }
            }
            catch (WebException ex) { return Disabled("DEEPSEEK_REQUEST_FAILED", ex.Message); }
            catch (Exception ex) { return Disabled("DEEPSEEK_RESPONSE_FAILED", ex.Message); }
        }
        private static Dictionary<string, object> ChoiceMessage(Dictionary<string, object> payload, string property)
        {
            object raw; if (payload == null || !payload.TryGetValue("choices", out raw)) return null;
            var choices = raw as System.Collections.IList;
            var first = choices != null && choices.Count > 0 ? choices[0] as Dictionary<string, object> : null;
            return first != null && first.ContainsKey(property) ? first[property] as Dictionary<string, object> : null;
        }
        private static string Value(Dictionary<string, object> map, string key) { object v; return map != null && map.TryGetValue(key, out v) && v != null ? Convert.ToString(v) : null; }
        private static DeepSeekReply Disabled(string code, string message) { return new DeepSeekReply { Used = false, ErrorCode = code, ErrorMessage = message }; }
    }
}
