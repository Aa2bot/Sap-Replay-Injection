using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using MelonLoader;

namespace SapReplayInjector
{
    internal static class CalculatorReplayConverter
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = true
        };

        internal static bool IsCalculatorPayload(JsonNode node)
        {
            return node is JsonObject obj && obj.ContainsKey("playerPets");
        }

        internal static bool TryConvert(JsonNode node, out string replayJson, out string error)
        {
            replayJson = string.Empty;
            error = string.Empty;

            if (!CalculatorMaps.TryLoad(out var maps, out error))
                return false;

            try
            {
                var root = node as JsonObject ?? throw new InvalidOperationException("Expected object");
                var playerPets = (root["playerPets"] as JsonArray)?.Select(ToPet).Where(p => p != null).ToList() ?? new List<CalcPet>();
                var opponentPets = (root["opponentPets"] as JsonArray)?.Select(ToPet).Where(p => p != null).ToList() ?? new List<CalcPet>();

                if (playerPets.Count == 0 && opponentPets.Count == 0)
                    throw new InvalidOperationException("Calculator payload contains no pets.");

                var packName = root["playerPack"]?.GetValue<string>() ?? "turtle";
                var oppPackName = root["opponentPack"]?.GetValue<string>() ?? packName;
                var packId = maps.PackIdsByName.TryGetValue(Normalize(packName), out var pid) ? pid : maps.DefaultPackId;
                var oppPackId = maps.PackIdsByName.TryGetValue(Normalize(oppPackName), out var opid) ? opid : packId;

                var userBoard = BuildBoard("Calculator", playerPets, maps, packId);
                var oppBoard = BuildBoard("Opponent", opponentPets, maps, oppPackId);

                // Build root with insertion order matching replay format
                var output = new JsonObject();
                output.Add("EndResult", Random.Shared.NextInt64(int.MinValue, int.MaxValue));
                output.Add("Id", Guid.NewGuid().ToString());
                var oppObj = new JsonObject();
                oppObj.Add("DisplayName", "Calculator Opponent");
                oppObj.Add("Id", Guid.NewGuid().ToString());
                output.Add("Opponent", oppObj);
                output.Add("OpponentBoard", oppBoard);
                output.Add("Outcome", 1);
                output.Add("ResolvedOn", DateTime.UtcNow.ToString("o"));
                output.Add("Seed", Random.Shared.Next());
                var userObj = new JsonObject();
                userObj.Add("DisplayName", "Calculator Player");
                userObj.Add("Id", Guid.NewGuid().ToString());
                output.Add("User", userObj);
                output.Add("UserBoard", userBoard);
                output.Add("WatchedOn", DateTime.UtcNow.ToString("o"));

                // annotate pack IDs already applied in BuildBoard
                SetPropertyIgnoreCase(userBoard, "Pack", packId);
                SetPropertyIgnoreCase(oppBoard, "Pack", oppPackId);

                replayJson = output.ToJsonString(JsonOptions);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Best-effort pipeline that cleans raw text, parses JSON, converts calculator payloads when present,
        /// and returns a replay-ready JSON string.
        /// </summary>
        internal static bool TryConvertRaw(string rawText, out string replayJson, out string error)
        {
            replayJson = string.Empty;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(rawText))
            {
                error = "Empty clipboard";
                return false;
            }

            try
            {
                var decoded = MaybeDecodeShareCode(rawText);
                var cleaned = CleanToJsonObject(decoded);
                var node = JsonNode.Parse(cleaned) as JsonObject;
                if (node == null)
                {
                    error = "Input is not a JSON object.";
                    return false;
                }

                if (IsCalculatorPayload(node))
                {
                    if (TryConvert(node, out var converted, out error))
                    {
                        replayJson = converted;
                        return true;
                    }
                    return false;
                }

                // Already replay-shaped
                replayJson = cleaned.Trim();
                return true;
            }
            catch (Exception ex)
            {
                error = $"Parse failed: {ex.Message}";
                return false;
            }
        }

        private static string CleanToJsonObject(string text)
        {
            var first = text.IndexOf('{');
            var last = text.LastIndexOf('}');
            if (first >= 0 && last > first)
                return text.Substring(first, last - first + 1);
            return text;
        }

        private static string MaybeDecodeShareCode(string text)
        {
            var trimmed = text.Trim();
            // SAP Calculator share codes look like "SAPC1:<base64>"
            if (trimmed.StartsWith("SAPC", StringComparison.OrdinalIgnoreCase))
            {
                var colon = trimmed.IndexOf(':');
                if (colon >= 0 && colon + 1 < trimmed.Length)
                    trimmed = trimmed.Substring(colon + 1);

                try
                {
                    var normalized = trimmed.Replace('-', '+').Replace('_', '/');
                    var padding = normalized.Length % 4;
                    if (padding != 0)
                        normalized = normalized.PadRight(normalized.Length + (4 - padding), '=');

                    var bytes = Convert.FromBase64String(normalized);
                    var decoded = System.Text.Encoding.UTF8.GetString(bytes);
                    return decoded;
                }
                catch (Exception ex)
                {
                    MelonLogger.Warning($"[ReplayInjector/Maps] Base64 decode of share code failed: {ex.Message}");
                }
            }

            return text;
        }

        private static JsonObject BuildBoard(string adj, List<CalcPet> pets, CalculatorMaps.Maps maps, int packId)
        {
            var boardId = Guid.NewGuid().ToString();
            // Flip order so front stays front relative to game (calculator lists front-left first)
            var orderedPets = pets.Take(5).Reverse().ToList();

            var mins = new JsonArray();
            for (var i = 0; i < orderedPets.Count; i++)
            {
                var pet = orderedPets[i];
                var petKey = Normalize(pet.Name);
                maps.PetIdsByName.TryGetValue(petKey, out var petId);

                var abilityId = 0;
                if (petId != 0 && maps.AbilityIdsByPetId.TryGetValue(petId, out var abilities) && abilities.Length > 0)
                    abilityId = abilities[0];

                var perkId = 0;
                if (!string.IsNullOrEmpty(pet.Equipment))
                {
                    maps.PerkIdsByName.TryGetValue(Normalize(pet.Equipment), out perkId);
                }

                var lvl = DeriveLevel(pet.Exp);
                var min = new JsonObject();
                min.Add("AFro", false);
                min.Add("AbDi", false);
                var abilArr = new JsonArray();
                if (abilityId > 0)
                {
                    var abil = new JsonObject();
                    abil.Add("AIML", false);
                    abil.Add("AcCo", 0);
                    abil.Add("Char", null);
                    abil.Add("Dis", false);
                    abil.Add("DisT", false);
                    abil.Add("Dur", 0);
                    abil.Add("Enu", abilityId);
                    abil.Add("Grop", 0);
                    abil.Add("IgRe", false);
                    abil.Add("Lvl", lvl);
                    abil.Add("Nat", true);
                    abil.Add("TrCo", 0);
                    abilArr.Add(abil);
                }
                min.Add("Abil", abilArr);
                var at = new JsonObject(); at.Add("Max", null); at.Add("Perm", pet.Attack); at.Add("Temp", 0); min.Add("At", at);
                min.Add("AtkC", 0);
                min.Add("CoBr", null);
                min.Add("Cosm", 0);
                min.Add("Cou", null);
                min.Add("DeBy", null);
                min.Add("Dead", false);
                min.Add("Dest", false);
                min.Add("Enu", petId);
                min.Add("Exp", pet.Exp);
                min.Add("Fro", false);
                var hp = new JsonObject(); hp.Add("Max", null); hp.Add("Perm", pet.Health); hp.Add("Temp", 0); min.Add("Hp", hp);
                min.Add("HrtC", 0);
                var idObj = new JsonObject(); idObj.Add("BoId", boardId); idObj.Add("Uni", 100 + i); min.Add("Id", idObj);
                min.Add("LaPP", null);
                min.Add("LastTargetsThisTurn", null);
                min.Add("Link", null);
                min.Add("Loc", 1);
                min.Add("Lvl", lvl);
                min.Add("Mana", pet.Mana);
                min.Add("MiMs", null);
                min.Add("OlTs", null);
                min.Add("Own", 1);
                min.Add("PeBo", false);
                min.Add("PeDM", null);
                min.Add("PeDr", 0);
                min.Add("PeDu", null);
                min.Add("PeMu", null);
                min.Add("Perk", perkId == 0 ? JsonValue.Create((int?)null) : perkId);
                var poi = new JsonObject(); poi.Add("x", i); poi.Add("y", 0); min.Add("Poi", poi);
                min.Add("Pow", JsonNode.Parse("{\"SabertoothTigerAbility\":0}"));
                min.Add("Pri", 3);
                min.Add("Rwds", 0);
                min.Add("Rwrd", false);
                min.Add("SeV", null);
                min.Add("SpCT", 0);
                min.Add("SpMe", null);
                min.Add("Tri", null);
                min.Add("WFro", false);

                mins.Add(min);
            }

            var board = new JsonObject();
            board.Add("Adj", adj);
            board.Add("Awar", null);
            board.Add("Back", 0);
            board.Add("BoCa", 99);
            var bul = new JsonObject(); bul.Add("Items", null); var bulSize = new JsonObject(); bulSize.Add("x", 0); bulSize.Add("y", 0); bul.Add("Size", bulSize); board.Add("Bul", bul);
            board.Add("Choi", null);
            board.Add("Clon", false);
            board.Add("CoMa", null);
            board.Add("Cosm", 0);
            board.Add("Deck", null);
            board.Add("Diff", 0);
            board.Add("Entr", 0);
            board.Add("FrRo", 0);
            board.Add("FuCh", null);
            board.Add("FuGo", null);
            board.Add("FuRo", null);
            board.Add("Go", 0);
            board.Add("GoGa", 0);
            board.Add("GoSp", 10);
            board.Add("Hash", Random.Shared.Next());
            board.Add("Id", boardId);
            board.Add("IsBa", null);
            board.Add("LCa", null);
            board.Add("LPM", 4);
            board.Add("LiMa", 6);
            board.Add("LoPs", 5);
            board.Add("Los", 0);
            var msbo = new JsonArray(); var msboItem = new JsonObject(); msboItem.Add("At", 1); msboItem.Add("Hp", 1); msboItem.Add("Mi", null); msboItem.Add("Ti", null); msbo.Add(msboItem); board.Add("MSBo", msbo);
            board.Add("MSFL", 0);
            board.Add("Masc", maps.DefaultMascotId);
            board.Add("MiPl", 0);
            board.Add("MiSC", 5);
            board.Add("MiSh", new JsonArray());
            board.Add("MiSu", 0);
            var minsObj = new JsonObject(); minsObj.Add("Items", mins); var minsSize = new JsonObject(); minsSize.Add("x", 5); minsSize.Add("y", 1); minsObj.Add("Size", minsSize); board.Add("Mins", minsObj);
            board.Add("Mode", 0);
            board.Add("Nou", "Replay");
            board.Add("Pack", packId);
            board.Add("Pcks", false);
            board.Add("PrES", new JsonArray());
            board.Add("PrES2", new JsonArray());
            board.Add("PrEn", BuildPrEn(orderedPets, maps));
            board.Add("PrOu", 1);
            board.Add("Rec", null);
            var rel = new JsonObject(); var relItems = new JsonArray(); relItems.Add(null); relItems.Add(null); rel.Add("Items", relItems); var relSize = new JsonObject(); relSize.Add("x", 2); relSize.Add("y", 1); rel.Add("Size", relSize); board.Add("Rel", rel);
            board.Add("Rold", 1);
            board.Add("SPow", null);
            board.Add("ShRe", null);
            board.Add("SpCo", null);
            board.Add("SpPl", new JsonArray());
            board.Add("SpSC", 2);
            board.Add("SpSh", new JsonArray());
            board.Add("Sta", 4);
            board.Add("Taut", null);
            board.Add("Ti", 6);
            board.Add("TiMi", null);
            board.Add("TrTT", 0);
            board.Add("Trum", 0);
            board.Add("Tur", 16);
            board.Add("UNC", 305);
            board.Add("ViMa", null);
            board.Add("Vic", 0);
            board.Add("WMPb", false);
            board.Add("WMPs", null);
            board.Add("Wacky", null);
            return board;
        }

        private static void SetPropertyIgnoreCase(JsonObject obj, string name, object value)
        {
            var match = obj.FirstOrDefault(kvp => string.Equals(kvp.Key, name, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(match.Key))
                obj[match.Key] = JsonValue.Create(value);
            else
                obj[name] = JsonValue.Create(value);
        }

        private static JsonArray BuildPrEn(List<CalcPet> pets, CalculatorMaps.Maps maps)
        {
            var arr = new JsonArray();
            foreach (var pet in pets)
            {
                var key = Normalize(pet.Name);
                maps.PetIdsByName.TryGetValue(key, out var petId);
                arr.Add(petId);
            }
            return arr;
        }

        private static int DeriveLevel(int exp)
        {
            if (exp >= 5) return 3;
            if (exp >= 2) return 2;
            return 1;
        }

        private static string Normalize(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var span = value.ToLowerInvariant().ToCharArray();
            var buf = new List<char>(span.Length);
            foreach (var c in span)
            {
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
                    buf.Add(c);
            }
            return new string(buf.ToArray());
        }

        private static CalcPet ToPet(JsonNode node)
        {
            if (node is not JsonObject obj) return null;
            return new CalcPet
            {
                Name = obj["name"]?.GetValue<string>() ?? string.Empty,
                Attack = obj["attack"]?.GetValue<int>() ?? 0,
                Health = obj["health"]?.GetValue<int>() ?? 0,
                Exp = obj["exp"]?.GetValue<int>() ?? 0,
                Equipment = obj["equipment"]?["name"]?.GetValue<string>(),
                Mana = obj["mana"]?.GetValue<int>() ?? 0
            };
        }

        private sealed class CalcPet
        {
            internal string Name { get; init; } = string.Empty;
            internal int Attack { get; init; }
            internal int Health { get; init; }
            internal int Exp { get; init; }
            internal string Equipment { get; init; }
            internal int Mana { get; init; }
        }
    }

    internal static class CalculatorMaps
    {
        internal sealed record Maps(
            Dictionary<string, int> PetIdsByName,
            Dictionary<string, int> PerkIdsByName,
            Dictionary<string, int> PackIdsByName,
            Dictionary<int, int[]> AbilityIdsByPetId,
            int DefaultMascotId,
            int DefaultPackId);

        private static Maps _maps;
        private static string _error;

        internal static bool TryLoad(out Maps maps, out string error)
        {
            if (_maps != null)
            {
                maps = _maps;
                error = string.Empty;
                return true;
            }

            var baseDir = AppDomain.CurrentDomain.BaseDirectory ?? string.Empty;
            try
            {
                var js = LoadEmbeddedMaps() ?? LoadNearbyFile(baseDir);
                if (js == null)
                    throw new InvalidOperationException("calculator_maps.js not found as embedded resource or on disk.");

                var start = js.IndexOf('{');
                var end = js.LastIndexOf('}');
                if (start < 0 || end <= start)
                    throw new InvalidOperationException("Invalid calculator_maps.js content.");

                var json = js.Substring(start, end - start + 1);
                var root = JsonNode.Parse(json) as JsonObject ?? throw new InvalidOperationException("Parse failed.");

                var petIds = ReadStringIntMap(root["petIdsByName"] as JsonObject);
                var perkIds = ReadStringIntMap(root["perkIdsByName"] as JsonObject);
                var packIds = ReadStringIntMap(root["packIdsByName"] as JsonObject);
                var abilityIds = ReadAbilityMap(root["abilityIdsByPetId"] as JsonObject);

                var defaults = root["defaults"] as JsonObject;
                var mascotId = defaults?["mascotId"]?.GetValue<int>() ?? 18;
                var packId = defaults?["packId"]?.GetValue<int>() ?? 0;

                _maps = new Maps(petIds, perkIds, packIds, abilityIds, mascotId, packId);
                maps = _maps;
                error = string.Empty;
                MelonLogger.Msg($"[ReplayInjector/Maps] Loaded calculator_maps.js (embedded or disk).");
                return true;
            }
            catch (Exception ex)
            {
                _error = ex.Message;
                maps = null;
                error = _error;
                return false;
            }
        }

        private static string LoadEmbeddedMaps()
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                var resName = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("calculator_maps.js", StringComparison.OrdinalIgnoreCase));
                if (resName == null) return null;

                using var stream = asm.GetManifestResourceStream(resName);
                if (stream == null) return null;
                using var reader = new StreamReader(stream);
                return reader.ReadToEnd();
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[ReplayInjector/Maps] Embedded load failed: {ex.Message}");
                return null;
            }
        }

        private static string LoadNearbyFile(string baseDir)
        {
            var pathCandidates = new[]
            {
                Path.Combine(baseDir, "calculator_maps.js"),
                Path.Combine(baseDir, "..", "calculator_maps.js"),
                Path.Combine(baseDir, "..", "..", "calculator_maps.js")
            };

            var path = pathCandidates.FirstOrDefault(File.Exists);
            if (path == null) return null;

            try
            {
                return File.ReadAllText(path);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[ReplayInjector/Maps] Disk load failed: {ex.Message}");
                return null;
            }
        }

        private static Dictionary<string, int> ReadStringIntMap(JsonObject obj)
        {
            var dict = new Dictionary<string, int>();
            if (obj == null) return dict;

            foreach (var kvp in obj)
            {
                if (int.TryParse(kvp.Value?.ToString(), out var value))
                    dict[Normalize(kvp.Key)] = value;
            }
            return dict;
        }

        private static Dictionary<int, int[]> ReadAbilityMap(JsonObject obj)
        {
            var dict = new Dictionary<int, int[]>();
            if (obj == null) return dict;

            foreach (var kvp in obj)
            {
                if (!int.TryParse(kvp.Key, out var petId)) continue;
                if (kvp.Value is JsonArray arr)
                {
                    var vals = arr.Select(v => v?.GetValue<int>() ?? 0).Where(v => v != 0).ToArray();
                    dict[petId] = vals;
                }
            }

            return dict;
        }

        private static string Normalize(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var span = value.ToLowerInvariant().ToCharArray();
            var buf = new List<char>(span.Length);
            foreach (var c in span)
            {
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
                    buf.Add(c);
            }
            return new string(buf.ToArray());
        }
    }
}
