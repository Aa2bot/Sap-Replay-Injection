using System;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MelonLoader;

namespace SapReplayInjector
{
    internal static class LocalReplayServer
    {
        private static HttpListener _listener;
        private static int _port = 37845;
        private static CancellationTokenSource _cts;
        private const string Tag = "LocalReplayServer";

        internal static string BaseUrl => $"http://127.0.0.1:{_port}/";

        internal static void Start()
        {
            try
            {
                if (_listener != null) return;
                _listener = new HttpListener();
                _listener.Prefixes.Add(BaseUrl);
                _cts = new CancellationTokenSource();
                _listener.Start();
                Task.Run(() => Loop(_cts.Token));
                MelonLogger.Msg($"[{Tag}] Started on {BaseUrl}");
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"[{Tag}] Failed to start: {ex}");
                Stop();
            }
        }

        internal static void Stop()
        {
            try
            {
                _cts?.Cancel();
                _listener?.Stop();
            }
            catch { }
            _listener = null;
            _cts = null;
        }

        private static async Task Loop(CancellationToken token)
        {
            while (!token.IsCancellationRequested && _listener != null)
            {
                HttpListenerContext ctx = null;
                try
                {
                    ctx = await _listener.GetContextAsync();
                }
                catch
                {
                    if (token.IsCancellationRequested) break;
                }
                if (ctx == null) continue;
                _ = Task.Run(() => Handle(ctx), token);
            }
        }

        private static void Handle(HttpListenerContext ctx)
        {
            try
            {
                var path = ctx.Request.Url.AbsolutePath.ToLowerInvariant();
                string body = null;
                if (path.Contains("/history/fetch"))
                {
                    if (BattleOverrideStore.HasOverride || BattleOverrideStore.TryLoad())
                        body = BattleOverrideStore.GetResponseJson();
                }
                else if (path.Contains("/replay/") && ctx.Request.Url.Segments.Length > 2)
                {
                    var token = ctx.Request.Url.Segments[^1].TrimEnd('/');
                    if (LocalJsonCache.TryGet(token, out var cached))
                        body = cached;
                }
                else if (ReplayStore.HasActive && (path.Contains("/battle/get/") || path.Contains("/replay/get/") || path.Contains("/replay/create")))
                {
                    var code = ctx.Request.Url.Segments.Length > 0 ? ctx.Request.Url.Segments[^1].TrimEnd('/') : "injected";
                    body = ReplayStore.GetPatchedJson(code);
                }

                MelonLogger.Msg($"[{Tag}] Request {ctx.Request.HttpMethod} {ctx.Request.Url} -> {(body != null ? "200 (override)" : "404")}");

                if (string.IsNullOrEmpty(body))
                {
                    ctx.Response.StatusCode = (int)HttpStatusCode.NotFound;
                    ctx.Response.Close();
                    return;
                }

                var bytes = Encoding.UTF8.GetBytes(body);
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "application/json";
                ctx.Response.ContentLength64 = bytes.Length;
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                ctx.Response.Close();
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[{Tag}] Handle failed: {ex.Message}");
            }
        }
    }
}
