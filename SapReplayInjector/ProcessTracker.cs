using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using MelonLoader;

namespace SapReplayInjector
{
    internal static class ProcessTracker
    {
        private const string DllName = "LibraryUploader.dll";

        internal static int? TryGetSapPid()
        {
            // Attempt external helper first
            try
            {
                var helper = LoadHelperIfPresent();
                if (helper != null)
                {
                    var pid = helper();
                    if (pid > 0) return pid;
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"Process helper failed: {ex.Message}");
            }

            try
            {
                var proc = Process.GetProcessesByName("SuperAutoPets").FirstOrDefault();
                return proc?.Id;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"PID fallback failed: {ex.Message}");
            }
            return null;
        }

        private static Func<int> LoadHelperIfPresent()
        {
            var modDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? string.Empty, "Mods");
            var candidate = Path.Combine(modDir, DllName);
            if (!File.Exists(candidate)) return null;

            try
            {
                var asm = Assembly.LoadFile(candidate);
                var type = asm.GetTypes().FirstOrDefault(t => t.GetMethod("GetActivePid", BindingFlags.Public | BindingFlags.Static) != null);
                var method = type?.GetMethod("GetActivePid", BindingFlags.Public | BindingFlags.Static);
                if (method == null) return null;
                return () => (int)method.Invoke(null, null);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"Failed to load {DllName}: {ex.Message}");
                return null;
            }
        }
    }
}
