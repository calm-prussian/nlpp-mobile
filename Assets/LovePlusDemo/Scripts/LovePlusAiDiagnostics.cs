using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LovePlus.Demo
{
    // Session-only diagnostics, deliberately not forwarded to Unity logs or disk.
    public sealed class LovePlusAiDiagnostics
    {
        private readonly Queue<string> entries = new Queue<string>();
        private readonly string[] secrets;
        private int length;
        public LovePlusAiDiagnostics(params string[] secrets) { this.secrets = secrets; }
        public string Text => entries.Count == 0 ? "本次会话暂无日志。" : string.Join("\n\n", entries);
        public void Add(string title, object detail)
        {
            var value = detail is string text ? text : JsonConvert.SerializeObject(detail, Formatting.Indented);
            // Request extensions may themselves contain credentials. Never retain those fields.
            try { var token = JToken.Parse(value); Redact(token); value = token.ToString(Formatting.Indented); } catch (JsonException) { }
            foreach (var secret in secrets)
                if (!string.IsNullOrEmpty(secret)) value = value.Replace(secret, "[已隐藏]");
            value = Regex.Replace(value, @"(?i)Bearer\s+[^\s""\\]+", "Bearer [已隐藏]");
            if (value.Length > 10000) value = value.Substring(0, 10000) + "\n[内容已截断]";
            var entry = DateTime.Now.ToString("HH:mm:ss.fff") + " " + title + "\n" + value;
            entries.Enqueue(entry); length += entry.Length;
            while (entries.Count > 40 || length > 12000) length -= entries.Dequeue().Length;
        }
        private static void Redact(JToken token)
        {
            if (token is JObject obj)
                foreach (var property in obj.Properties())
                {
                    if (Regex.IsMatch(property.Name, @"(?i)(api.?key|authorization|secret|password|access.?token|refresh.?token|session.?token|x-tc-token)"))
                        property.Value = "[已隐藏]";
                    else Redact(property.Value);
                }
            else if (token is JArray array) foreach (var item in array) Redact(item);
        }
    }
}
