using System;
using System.IO;
using System.Text;
using MelonLoader;

namespace SapReplayInjector
{
    internal static class BattleOverrideStore
    {
        private const string FileName = "battle_override.json";
        private static string _rawJson = string.Empty;
        internal static string LastError { get; private set; } = string.Empty;

        internal static string FilePath
        {
            get
            {
                var dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? string.Empty, "Mods");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, FileName);
            }
        }

        internal static bool HasOverride => !string.IsNullOrEmpty(_rawJson);

        internal static bool TryLoad()
        {
            try
            {
                if (!File.Exists(FilePath))
                {
                    LastError = $"{FileName} not found";
                    return false;
                }
                _rawJson = File.ReadAllText(FilePath, Encoding.UTF8);
                LastError = string.Empty;
                MelonLogger.Msg($"[BattleOverride] Loaded {FileName}");
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"Load failed: {ex.Message}";
                MelonLogger.Warning(LastError);
                return false;
            }
        }

        internal static string GetResponseJson(string replayCode = null)
        {
            if (string.IsNullOrEmpty(_rawJson))
                return string.Empty;

            try
            {
                // simple replace to keep IDs unique per request
                var guid = Guid.NewGuid().ToString();
                var json = _rawJson.Replace("00000000-0000-0000-0000-000000000000", guid);
                if (!string.IsNullOrEmpty(replayCode))
                    json = json.Replace("00000000-0000-0000-0000-000000000000", replayCode);
                return json;
            }
            catch (Exception ex)
            {
                LastError = $"Prepare failed: {ex.Message}";
                MelonLogger.Warning(LastError);
                return string.Empty;
            }
        }
    }
}
