using HarmonyLib;
using MelonLoader;
using Il2CppBestHTTP;
using Il2CppSystem;

namespace SapReplayInjector
{
    // Patch instance Send()
    [HarmonyPatch(typeof(HTTPRequest), nameof(HTTPRequest.Send))]
    internal static class HttpRequestSendPatch
    {
        private const string Tag = "ReplayInjector/BestHTTP";

        static void Prefix(HTTPRequest __instance)
        {
            if (__instance == null) return;
            BestHttpRedirect.Redirect(__instance, __instance.Uri?.AbsoluteUri ?? string.Empty, Tag);
        }
    }

    // Patch static HTTPManager.SendRequest(HTTPRequest)
    [HarmonyPatch(typeof(HTTPManager), nameof(HTTPManager.SendRequest), typeof(HTTPRequest))]
    internal static class HttpManagerSendPatch
    {
        private const string Tag = "ReplayInjector/BestHTTP";

        static void Prefix(HTTPRequest request)
        {
            if (request == null) return;
            BestHttpRedirect.Redirect(request, request.Uri?.AbsoluteUri ?? string.Empty, Tag);
        }
    }

    internal static class BestHttpRedirect
    {
        internal static void Redirect(HTTPRequest req, string url, string tag)
        {
            if (string.IsNullOrEmpty(url)) return;
            if (!ReplayStore.InjectionEnabled) return;

            // history fetch -> battle_override
            if (url.Contains("/api/history/fetch"))
            {
                ReplayUiController.ForceShow("BestHTTP history fetch detected");
                if (BattleOverrideStore.HasOverride || BattleOverrideStore.TryLoad())
                {
                    var json = BattleOverrideStore.GetResponseJson();
                    if (!string.IsNullOrEmpty(json))
                    {
                        var token = Guid.NewGuid().ToString("N");
                        LocalJsonCache.Set(token, json);
                        req.Uri = new Uri($"{LocalReplayServer.BaseUrl}history/fetch/{token}");
                        MelonLogger.Msg($"[{tag}] Redirected history fetch to {req.Uri}");
                    }
                }
                return;
            }

            if (!ReplayStore.HasActive) return;
            if (!ReplayStore.IsReplayUrl(url, out var code)) return;

            var replayJson = ReplayStore.GetPatchedJson(code);
            if (string.IsNullOrEmpty(replayJson)) return;

            var replayToken = Guid.NewGuid().ToString("N");
            LocalJsonCache.Set(replayToken, replayJson);
            req.Uri = new Uri($"{LocalReplayServer.BaseUrl}replay/{replayToken}");
            MelonLogger.Msg($"[{tag}] Redirected replay to {req.Uri}");
        }
    }
}
