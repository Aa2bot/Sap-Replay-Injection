using System.Collections.Concurrent;

namespace SapReplayInjector
{
    internal static class LocalJsonCache
    {
        private static readonly ConcurrentDictionary<string, string> Cache = new();

        internal static void Set(string key, string json) => Cache[key] = json;

        internal static bool TryGet(string key, out string json) => Cache.TryGetValue(key, out json);
    }
}
