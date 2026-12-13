using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class TravelKeepSwimwearSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/travel_keep_swimwear_native.json"));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Wrong original shopping evidence.");
            foreach (var row in proof["cases"])
            {
                var owner = LovePlusLoverAppearanceState.CreateNew();
                if ((bool)row["unlocked"]) owner.clothing_unlock_2bc = new[] { uint.MaxValue, uint.MaxValue };
                var cache = new LovePlusShoppingSwimwear.Cache();
                var draws = new Queue<JToken>(row["draws"]);
                var before = JsonConvert.SerializeObject(owner);
                var ownership = (string)row["ownership"];
                LovePlusShoppingSwimwear.Generate((uint)row["girl"], (byte)row["query"], cache, owner,
                    item => ownership == "all" || ownership == "alternating" && item % 2 == 0,
                    bound =>
                    {
                        Need(draws.Count != 0, "Portable shopping consumed an extra original RNG draw.");
                        var draw = draws.Dequeue();
                        Need(bound == (uint)draw[0], "Portable shopping changed candidate ordering/count.");
                        return (uint)draw[1];
                    });
                Need(draws.Count == 0 && cache.Capture().Select(g => new[] { (int)g.Selector, g.Variant })
                    .Zip(row["after"], (a, b) => a.SequenceEqual(b.Values<int>())).All(v => v), "Original160 candidate result differs.");
                Need(JsonConvert.SerializeObject(owner) == before, "Generating candidates changed persistent appearance.");
            }
            foreach (var row in proof["preview_seen"])
            {
                var owner = LovePlusLoverAppearanceState.CreateNew();
                LovePlusShoppingSwimwear.ObservePreview((uint)row["girl"],
                    new LovePlusShoppingSwimwear.Garment((short)row["selector"], (byte)row["variant"]), owner);
                Need(owner.clothing_seen_298.SequenceEqual(row["seen"].Values<uint>()),
                    "Original161 setter clothing seen side effects differ.");
            }
            VerifyNativePersistence(proof);
            VerifyNativeUniqueRandom();
            foreach (uint girl in new uint[] { 0, 1, 2 })
                foreach (byte replay in new byte[] { 0, 1, 2 }) VerifyCommands(girl, replay);
            Debug.Log("LOVEPLUS_TRAVEL_KEEP_SWIMWEAR_PASS checks=" + checks +
                " original160 pools/RNG; real160->161/162->1116; shared unique random; copy/JSON/save/restore; original319 day behavior; return; no new UI; natural_scene=0");
        }

        private static void VerifyNativeUniqueRandom()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/shopping_voice_native.json"));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Wrong original163/164 evidence.");
            foreach (var row in proof["rows"])
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
                var clock = row["clock"].Values<int>().ToArray();
                var birthday = row["birthday"].Values<int>().ToArray();
                runtime.BindScriptInputs(new DateTime(clock[0], clock[1], clock[2], clock[3], clock[4], clock[5]),
                    new LovePlusPlayerProfile("A", "B", "a", "b", birthday[0], birthday[1]));
                using (var binding = new LovePlusShoppingSwimwearCommands(commands, runtime, (byte)row["replay"], _ => null, () => true))
                {
                    Need(Execute(runtime, Call(163, row["args"].Values<uint>().ToArray())) == (uint)row["result"] &&
                        Execute(runtime, Call(164)) == 0, "Original163 arity or164 no-argument behavior differs.");
                    foreach (var draw in row["results"])
                        Need(Execute(runtime, Call(164, (uint)draw[0])) == (uint)draw[1], "Original163/164 seeded sequence differs.");
                    Need(Execute(runtime, Call(748, 19)) == (uint)row["via748"], "163/164 and748 did not share one history.");
                    Execute(runtime, Call(849));
                    Need(Execute(runtime, Call(164, 19)) == 0, "849 did not release163's original selector.");
                }
            }
        }

        private static void VerifyNativePersistence(JObject proof)
        {
            foreach (uint girl in new uint[] { 0, 1, 2 })
            {
                var owner = LovePlusLoverAppearanceState.CreateNew();
                var cache = new LovePlusShoppingSwimwear.Cache();
                var word = girl + 7;
                LovePlusShoppingSwimwear.Generate(girl, 2, cache, owner, _ => false, bound =>
                { word = unchecked(word * 1664525 + 1013904223); return bound == 0 ? word & 65535 : word % bound; });
                foreach (var row in proof["persistence"].Where(r => (uint)r["girl"] == girl))
                {
                    owner.special_clothing_322 = -1; owner.special_clothing_variant_324 = 0;
                    owner.gift_clothing_secondary_314 = -1; owner.gift_clothing_secondary_variant_316 = 0;
                    owner.gift_clothing_secondary_cooldown_319 = 0; owner.flags_20c = 16;
                    Need(cache.Capture().Select(g => new[] { (int)g.Selector, g.Variant })
                        .Zip(row["candidates"], (a, b) => a.SequenceEqual(b.Values<int>())).All(v => v), "Persistence fixture did not use original160-produced candidates.");
                    LovePlusShoppingSwimwear.Keep(cache, (uint)row["slot"], owner);
                    Need(owner.special_clothing_322 == (short)row["kept"][0] && owner.special_clothing_variant_324 == (byte)row["kept"][1], "Original420404 keep differs.");
                    LovePlusShoppingSwimwear.Buy(girl, cache, (uint)row["slot"], owner, _ => false);
                    Need(owner.gift_clothing_secondary_314 == (short)row["bought"][0] &&
                        owner.gift_clothing_secondary_variant_316 == (byte)row["bought"][1] &&
                        owner.gift_clothing_secondary_cooldown_319 == (byte)row["cooldown"] && owner.flags_20c == (uint)row["flags"] &&
                        owner.clothing_unlock_2bc.SequenceEqual(row["after_unlock"].Values<uint>()), "Original72e3cc gift/unlock fields differ.");
                }
            }
            foreach (var row in proof["daily319"])
            {
                var owner = LovePlusLoverAppearanceState.CreateNew(); owner.gift_clothing_secondary_cooldown_319 = (byte)row["before"];
                owner.AdvanceDays((int)row["days"], (bool)row["lover"], false);
                Need(owner.gift_clothing_secondary_cooldown_319 == (byte)row["after"], "Invented a319 countdown absent from original425984.");
            }
            var old = JObject.FromObject(LovePlusLoverAppearanceState.CreateNew()); old.Remove("gift_clothing_secondary_cooldown_319");
            var legacy = old.ToObject<LovePlusLoverAppearanceState>(); legacy.AdvanceDays(1, true, false);
            Need(!legacy.gift_clothing_secondary_cooldown_319.HasValue && !legacy.Copy().gift_clothing_secondary_cooldown_319.HasValue,
                "Legacy319 absence was manufactured as zero.");
        }

        private static void VerifyCommands(uint girl, byte replay)
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession((int)girl, progression.Relationship(girl),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var lover = progression.LoverMode;
            var state = new ScenarioGameState(); state.WriteNativeValue(1116, 99);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var clock = new DateTime(2012, 5, 3, 12, 34, 56);
            var profile = new LovePlusPlayerProfile("A", "B", "a", "b", 4, 14);
            runtime.BindScriptInputs(clock, profile);
            var caches = new[] { new LovePlusShoppingSwimwear.Cache(), new LovePlusShoppingSwimwear.Cache(), new LovePlusShoppingSwimwear.Cache() };
            var previews = new List<LovePlusShoppingSwimwear.Garment>();
            var current = true;
            using (var binding = new LovePlusShoppingSwimwearCommands(commands, runtime, replay, requested => requested >= 3 ? null :
                new LovePlusShoppingSwimwearCommands.Owner
                {
                    Cache = caches[requested],
                    AcquireAppearance = () =>
                    {
                        if (requested != girl) return null;
                        lover.Appearance.EnsureInitializedForFashion(girl, (uint)lover.CharacterType.Value);
                        return lover.Appearance;
                    },
                    OwnsSecondary = item => lover.Inventory.TryReadSecondaryOwned(item, out var value) ? value :
                        throw new NotSupportedException("Fixture inventory is unavailable."),
                    Preview = previews.Add
                }, () => current))
            {
                Need(Execute(runtime, Call(160, 2, girl)) == 2, "160 changed opcode arity.");
                var produced = caches[girl].Capture();
                Need(produced.All(g => g.Selector >= 0) && produced.Distinct().Count() == 3, "The actual160 producer did not create three distinct candidates.");
                Need(Execute(runtime, Call(161, 1, girl)) == 2 && previews.Last().Equals(produced[0]), "161 did not preview the candidate slot.");
                var seed = new ScenarioUniqueRandom.Seed(clock, profile.BirthMonth, profile.BirthDay);
                var reference = new ScenarioUniqueRandom(); reference.Initialize(9, seed);
                Need(Execute(runtime, Call(163)) == 0 && Execute(runtime, Call(164)) == 0 &&
                    Execute(runtime, Call(164, 19)) == reference.Next(19) &&
                    Execute(runtime, Call(748, 19)) == reference.Next(19), "163/164 did not share the actual747/748 history or consumed a no-argument draw.");
                var source = JsonConvert.SerializeObject(state.CaptureSnapshot());
                Need(Execute(runtime, Call(1116, 1, girl)) == 2, "1116 changed opcode arity.");
                Need(JsonConvert.SerializeObject(state.CaptureSnapshot()) == source, "1116 changed global RNG/save keys.");
                Need(lover.Appearance.special_clothing_322 == (replay == 1 ? (short)-1 : produced[0].Selector), "1116 replay gate or selected cache differs.");
                Need(Execute(runtime, Call(162, 1, girl)) == 2 && Execute(runtime, Call(164, 19)) == 0,
                    "162 did not clear the shared unique selector.");
                Need(lover.Appearance.gift_clothing_secondary_314 == produced[0].Selector &&
                    lover.Appearance.gift_clothing_secondary_cooldown_319 == 30, "162 did not retain the original gift fields.");
                if (replay != 1)
                {
                    var swim = new LovePlusLoverSwimsuit.Cache();
                    Need(LovePlusLoverSwimsuit.Resolve((int)girl, lover.CharacterType.Value, 0, false, lover.Appearance,
                        swim, _ => false, _ => throw new InvalidOperationException("Keep consumer unexpectedly drew RNG."), 1, 0, false) == produced[0].Selector &&
                        swim.Variant == produced[0].Variant, "Subsequent special swimsuit selection did not consume1116's actual retained candidate.");
                }
                var document = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch);
                var restored = LovePlusSaveCodec.Restore(JsonConvert.DeserializeObject<LovePlusSaveDocument>(JsonConvert.SerializeObject(document)));
                Need(restored.Progression.LoverMode.Appearance.special_clothing_322 == lover.Appearance.special_clothing_322 &&
                    restored.Progression.LoverMode.Appearance.special_clothing_variant_324 == lover.Appearance.special_clothing_variant_324 &&
                    restored.Progression.LoverMode.Appearance.gift_clothing_secondary_cooldown_319 == 30,
                    "Actual save/JSON/restore lost retained swimsuit fields.");
                var archive = LovePlusLoverTravelState.CreateNew();
                var outfit = new LovePlusCoordinateAppearance { Cloth = new[] { (int)produced[0].Selector, -1, -1, -1 }, Hair = 0 };
                var index = archive.Begin((int)girl, 1, clock, new LovePlusLoverDiaryContextSnapshot { girl = (int)girl },
                    null, outfit, outfit.Copy());
                LovePlusLoverTravelReturn.Apply(state, lover.Appearance, archive, (int)girl, index, 1, clock, false, false, false, false);
                Need(lover.Appearance.special_clothing_322 == -1 && lover.Appearance.special_clothing_variant_324 == 0,
                    "The existing real travel return failed to release the retained swimsuit.");
                Execute(runtime, Call(163, 9)); Need(Execute(runtime, Call(162, 0, girl)) == 2 && Execute(runtime, Call(164, 19)) == 0,
                    "Invalid162 slot failed to retire the actual unique selector.");
                current = false;
                try { Execute(runtime, Call(1116, 1, girl)); throw new Exception("Retired shopping binding accepted a command."); }
                catch (InvalidOperationException) { checks++; }
            }
        }

        private static void Need(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); checks++; }
    }
}
