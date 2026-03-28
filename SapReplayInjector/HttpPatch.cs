using HarmonyLib;
using MelonLoader;
using UnityEngine.Networking;
using System;

namespace SapReplayInjector
{
    [HarmonyPatch(typeof(UnityWebRequest), nameof(UnityWebRequest.SendWebRequest))]
    internal static class UnityWebRequest_SendWebRequest_Patch
    {
        private const string Tag = "ReplayInjector";

        static void Prefix(UnityWebRequest __instance)
        {
            if (__instance.url != null && __instance.url.Contains("/api/history/fetch"))
            {
                ReplayUiController.ForceShow("History fetch detected — serving battle_override if present.");

                if (BattleOverrideStore.HasOverride || BattleOverrideStore.TryLoad())
                {
                    var overrideJson = BattleOverrideStore.GetResponseJson();
                    if (!string.IsNullOrEmpty(overrideJson))
                    {
                        RedirectToLocal(__instance, overrideJson, "history/fetch");
                        MelonLogger.Msg($"[{Tag}] Served battle_override.json for history fetch. Redirected to {__instance.url}");
                        return;
                    }
                }

                MelonLogger.Msg($"[{Tag}] Detected history fetch: {__instance.url}; no override found, overlay forced visible.");
            }
            else
            {
                if (__instance.url != null && __instance.url.Contains("api/teamwood.games"))
                    MelonLogger.Msg($"[{Tag}] Saw TeamWood request: {__instance.url}");
            }

            if (!ReplayStore.InjectionEnabled || !ReplayStore.HasActive) return;
            if (!ReplayStore.IsReplayUrl(__instance.url, out var code)) return;

            var json = ReplayStore.GetPatchedJson(code);
            if (string.IsNullOrEmpty(json))
            {
                MelonLogger.Warning($"[{Tag}] Active replay missing or invalid; letting request pass through.");
                return;
            }

            RedirectToLocal(__instance, json, "replay");
            MelonLogger.Msg($"[{Tag}] Injected replay for code '{code}'. Redirected to {__instance.url}");
        }

        private static void RedirectToLocal(UnityWebRequest request, string json, string label)
        {
            var token = Guid.NewGuid().ToString("N");
            LocalJsonCache.Set(token, json);
            // keep scheme same as original to avoid mixed content issues; swap host only
            try
            {
                var orig = new Uri(request.url);
                var scheme = orig.Scheme; // usually https
                var hostPort = $"{orig.Host}:{orig.Port}";
            }
            catch { }

            request.url = $"{LocalReplayServer.BaseUrl}{label}/{token}";
            request.method = UnityWebRequest.kHttpVerbGET;
            request.downloadHandler = new DownloadHandlerBuffer();
        }
    }
}
