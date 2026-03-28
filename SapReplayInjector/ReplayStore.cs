using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MelonLoader;

namespace SapReplayInjector
{
    internal static class ReplayStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = false,
            PropertyNameCaseInsensitive = true
        };

        private static string _rawJson = string.Empty;
        private static JsonNode _parsed;

        internal static string LastError { get; private set; } = string.Empty;
        internal static bool HasActive => _parsed != null;
        internal static bool InjectionEnabled { get; set; } = false;

        internal static string ModsReplayPath
        {
            get
            {
                var dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? string.Empty, "Mods", "Replays");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "last.json");
            }
        }

        internal static bool TrySetActive(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                LastError = "Replay JSON is empty";
                return false;
            }

            try
            {
                var node = JsonNode.Parse(json);
                if (node == null || node is not JsonObject)
                {
                    LastError = "Replay JSON must be an object";
                    return false;
                }

                // Auto-convert calculator payloads into replay JSON when detected
                if (CalculatorReplayConverter.IsCalculatorPayload(node))
                {
                    if (!CalculatorReplayConverter.TryConvert(node, out var replayJson, out var error))
                    {
                        LastError = $"Calculator payload conversion failed: {error}";
                        return false;
                    }

                    json = replayJson;
                    node = JsonNode.Parse(json);
                }

                _parsed = node;
                _rawJson = json.Trim();
                LastError = string.Empty;
                return true;
            }
            catch (Exception ex)
            {
                // Try a lenient salvage: strip leading/trailing non-JSON text
                try
                {
                    var text = json;
                    var first = text.IndexOf('{');
                    var last = text.LastIndexOf('}');
                    if (first >= 0 && last > first)
                    {
                        var slice = text.Substring(first, last - first + 1);
                        var node = JsonNode.Parse(slice);
                        if (node is JsonObject)
                        {
                            // Re-run with cleaned JSON
                            return TrySetActive(slice);
                        }
                    }
                }
                catch { /* ignore salvage failure */ }

                LastError = $"JSON parse failed: {ex.Message}";
                return false;
            }
        }

        internal static bool TrySetActiveFromRaw(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                LastError = "Replay text is empty";
                return false;
            }

            if (CalculatorReplayConverter.TryConvertRaw(raw, out var finalJson, out var error))
            {
                return TrySetActive(finalJson);
            }

            LastError = error;
            return false;
        }

        internal static bool TryLoadFromDisk()
        {
            try
            {
                if (!File.Exists(ModsReplayPath))
                {
                    LastError = "Mods/Replays/last.json not found";
                    return false;
                }

                var json = File.ReadAllText(ModsReplayPath, Encoding.UTF8);
                return TrySetActive(json);
            }
            catch (Exception ex)
            {
                LastError = $"Load failed: {ex.Message}";
                return false;
            }
        }

        internal static bool TrySaveToDisk()
        {
            try
            {
                if (_rawJson == string.Empty)
                {
                    LastError = "Nothing to save";
                    return false;
                }
                File.WriteAllText(ModsReplayPath, _rawJson, Encoding.UTF8);
                LastError = string.Empty;
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"Save failed: {ex.Message}";
                return false;
            }
        }

        internal static void Clear()
        {
            _parsed = null;
            _rawJson = string.Empty;
            LastError = "Cleared";
        }

        internal static bool IsReplayUrl(string url, out string code)
        {
            code = "";
            if (string.IsNullOrEmpty(url)) return false;

            var lowered = url.ToLowerInvariant();
            if (!(lowered.Contains("/api/battle/get/") || lowered.Contains("/api/replay/get/") || lowered.Contains("/api/replay/create")))
                return false;

            // Attempt to pull last path segment as replay code when present
            var parts = url.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            code = parts.LastOrDefault() ?? "injected";
            return true;
        }

        internal static string GetPatchedJson(string code)
        {
            if (_parsed == null)
                return string.Empty;

            try
            {
                var clone = JsonNode.Parse(_parsed.ToJsonString(JsonOptions));
                if (clone is JsonObject obj)
                {
                    SetPropertyIgnoreCase(obj, "Id", code);
                    SetPropertyIgnoreCase(obj, "ReplayId", code);
                    SetPropertyIgnoreCase(obj, "ReplayID", code);
                }
                return clone.ToJsonString(JsonOptions);
            }
            catch (Exception ex)
            {
                LastError = $"Patch failed: {ex.Message}";
                return string.Empty;
            }
        }

        private static void SetPropertyIgnoreCase(JsonObject obj, string name, string value)
        {
            var kvp = obj.FirstOrDefault(k => string.Equals(k.Key, name, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(kvp.Key))
                obj[kvp.Key] = value;
            else
                obj[name] = value;
        }
    }
}
