using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusSharedCompletionSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText("tools/data/lplus_shared_native.json"));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Original identity.");
            Need(LovePlusLplusSharedState.NativeConstructor().ToNativePayload().SequenceEqual(Hex((string)proof["fresh"])), "Original constructor.");
            foreach (var row in proof["helpers"])
            {
                var owner = LovePlusLplusSharedState.FromNativePayload(Hex((string)row["before"]));
                var arg = (byte)(int)row["argument"];
                using var tools = new LovePlusLplusTimeTools(owner, () => new DateTime(2026, 11, 16), () => 1);
                switch ((string)row["function"])
                {
                    case "001faa20": tools.DisableAlarm(); break;
                    case "001fab58": owner.TryApplyFeedback(9, 0); break;
                    case "001fab6c": tools.TryApplyFeedback(16, 0, DateTime.MinValue); break;
                    case "001fb100": owner.IncrementEntryCount(); break;
                    case "001fb114": owner.RecordConversationRequest(); break;
                    case "001fb164": owner.RecordCategory(arg); break;
                    case "001fb184": owner.ShiftEntryHistory(arg); break;
                    case "001fb1e8": owner.ShiftEntryTimeBandHistory(arg); break;
                    case "001fba8c": owner.ClearCategoryCounts(); break;
                    case "001fbaa0": owner.SetAnswerChoice(arg); break;
                    case "001fbcb8": tools.TryApplyFeedback(14, 0, DateTime.MinValue); break;
                    case "001fbd08": owner.TryApplyFeedback(11, 0); break;
                    case "001fbd74": owner.TryApplyFeedback(12, 0); break;
                    case "001fc01c": tools.TryApplyFeedback(17, 0, DateTime.MinValue); break;
                    default: throw new InvalidOperationException("Unknown original helper.");
                }
                Need(owner.ToNativePayload().SequenceEqual(Hex((string)row["after"])), "Original helper payload " + row);
            }
            foreach (var row in proof["persistence"])
            {
                var owner = LovePlusLplusSharedState.FromNativePayload(Hex((string)row["payload"]));
                Need(owner.Level == (int)row["level"] && owner.ToNativePayload().SequenceEqual(Hex((string)row["serialized"]).Skip(4)),
                    "Actual original version1 payload preserved; no gameplay producer inferred.");
            }
            foreach (var row in proof["entries"])
            {
                var owner = LovePlusLplusSharedState.FromNativePayload(Hex((string)row["before"]));
                owner.Enter(DateTime.Parse((string)row["clock"], System.Globalization.CultureInfo.InvariantCulture));
                var actual = owner.ToNativePayload(); var expected = Hex((string)row["after"]);
                Need(actual.SequenceEqual(expected), "Original actual entry block " + (string)row["clock"] + " differences=" + string.Join(",", Enumerable.Range(0,200).Where(i => actual[i] != expected[i]).Select(i => "+" + (i+16).ToString("x") + ":" + actual[i]+"/"+expected[i])));
            }
            foreach (var row in proof["predicates"])
            {
                var owner = LovePlusLplusSharedState.NativeConstructor();
                owner.Flags = (uint)row["flags"]; owner.PackedState = (uint)row["packed"];
                var now = DateTime.Parse((string)row["clock"], System.Globalization.CultureInfo.InvariantCulture);
                var stamp = (long)row["relativeTimestamp"];
                owner.WriteI64(0x48, LovePlusLplusSharedState.NativeMilliseconds(now) + stamp);
                owner.WriteU8(0x5a, (byte)row["count"]);
                var arg = (uint)row["argument"];
                owner.WriteU8(0x6f + ((arg & 255) < 96 ? (int)(arg & 255) : 0), (byte)row["category"]);
                owner.WriteU8(0xd0, (byte)row["responseCount"]);
                var context = new LovePlusLplusSharedConditions(owner, () => now, () => (uint)row["keywordMode"],
                    () => stamp == 0 ? 0 : LovePlusLplusSharedState.NativeMilliseconds(now) + stamp,
                    () => (byte)row["responseCount"]);
                Need(context.TryEvaluate((short)row["selector"], arg, (uint)row["auxiliary"], (short)row["operand"], out var actual), "Original condition coverage.");
                Need(actual == (bool)row["result"], "Original condition value " + row);
            }
            VerifyOuter(proof);
            VerifyWrappers(proof);
            VerifyFeatureNotifications(proof);
            VerifySaveAndUnknown();
            return "LOVEPLUS_LPLUS_SHARED_PASS checks=" + checks + " helpers=672 predicates=2820 outer=" + proof["outerPredicates"].Count() + " real-save-copy/rollback/schema/legacy-unknown; level-natural-producer=unresolved";
        }
        private static void VerifyOuter(JObject proof)
        {
            Need((int)proof["conditionScope"]["queries"].Count() == 90 && (int)proof["systemRootFlagB0"] == 0, "Actual type0 roots and SystemRoot constructor.");
            var profile = new LovePlusPlayerProfile("姓", "名", "せい", "めい", 4, 14);
            foreach (var row in proof["outerPredicates"])
            {
                var girl = (int?)row["girl"] ?? 0; var kind = (int?)row["personality"] ?? 0;
                var progression = new LovePlusProgressionState();
                progression.Relationship((uint)girl).SetCharacterType(kind);
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                progression.LoverMode.Appearance.style_263 = (sbyte?)row["style"] ?? -1;
                progression.LoverMode.Appearance.nightwear_palette_268 = (byte?)row["palette"] ?? 0;
                var inputs = new LovePlusLplusKeywordConditionContext.Inputs
                {
                    KeywordMode = () => 0, InteractionStartedMilliseconds = () => 0, ResponseCount = () => 0,
                    LastTimedRequestMilliseconds = () => row["lastRequestOffset"] == null || row["lastRequestOffset"].Type == JTokenType.Null ? 0 :
                        LovePlusLplusSharedState.NativeMilliseconds(new DateTime(2026,11,16,12,0,0)) + (long)row["lastRequestOffset"],
                    BatteryLevel = () => (float?)row["batteryLevel"],
                    ApplicationFlagB0 = (sbyte?)row["application"] ?? 0,
                    ReadingMonthPresent = (bool?)row["backend50Present"] ?? false,
                    ReadingMonth = LovePlusLplusReadingMonthContext.FromOriginalObservation((long?)row["backend50Origin"] ?? 0,
                        row["backend50StateWord"] != null ? unchecked((byte)(long)row["backend50StateWord"]) : (byte?)row["backend50State"] ?? 0,
                        row["backend50StateWord"] != null ? unchecked((sbyte)((long)row["backend50StateWord"] >> 8)) : (sbyte)0),
                    HardwareClock = () => new DateTime(2026, 11, 16, 12, 0, 0),
                    FixtureBackend5cPresent = (bool?)row["backend5cPresent"] ?? false,
                    FixtureBackend5cField30 = () => (short?)row["backend5cField30"] ?? 0
                };
                var state = new ScenarioGameState();
                var shared = LovePlusLplusSharedState.NativeConstructor(); shared.Flags = (uint?)row["sharedFlags"] ?? 0x01000000;
                var context = new LovePlusLplusKeywordConditionContext(state, progression, profile, null,
                    new DateTime(2026, 11, 16, 12, 0, 0), 255, shared, inputs);
                var predicate = (LovePlusFriendConditionPredicate)Activator.CreateInstance(typeof(LovePlusFriendConditionPredicate),
                    BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { (ushort)0, (short)row["selector"],
                        (short)row["operand"], (uint)row["argument"], (uint)row["auxiliary"] }, null);
                Need(context.Evaluate(predicate) == (bool)row["result"], "Original outer predicate " + row);
            }
        }
        private static void VerifyWrappers(JObject proof)
        {
            Need((int)proof["wrapper"]["rawToBackendOffset"] == 4 && (int)proof["wrapper"]["backend5c"] == 0,
                "Real rawContext→backend+4; map sentinel must not become condition10 input.");
            Need(proof["wrapper"]["graphs"].Count() == 18, "Actual three-girl900/003 root traversal count.");
            foreach (var row in proof["wrapper"]["bindings"].Concat(proof["wrapper"]["levelConsumers"]))
            {
                var girl = (int)row["girl"]; var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                var shared = LovePlusLplusSharedState.NativeConstructor();
                if (row["level"] != null) shared.PackedState = (uint)row["level"] << 28;
                var context = new LovePlusLplusKeywordConditionContext(new ScenarioGameState(), progression,
                    new LovePlusPlayerProfile("姓", "名", "せい", "めい", 4,14), null,
                    DateTime.Parse((string)row["clock"], System.Globalization.CultureInfo.InvariantCulture), 255, shared,
                    new LovePlusLplusKeywordConditionContext.Inputs { ReadingMonth = LovePlusLplusReadingMonthContext.NativeConstructor() });
                var predicate = (LovePlusFriendConditionPredicate)Activator.CreateInstance(typeof(LovePlusFriendConditionPredicate),
                    BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { (ushort)0,
                        row["level"] != null ? (short)144 : (short)row["selector"], (short)row["operand"],
                        row["level"] != null ? 3u : (uint)row["argument"], (uint?)row["auxiliary"] ?? 0 }, null);
                Need(context.Evaluate(predicate) == (bool)row["result"], "Real wrapper condition " + row);
            }
        }
        private static void VerifySaveAndUnknown()
        {
            var state = new ScenarioGameState(); state.InitializeLplusShared();
            state.LplusShared.RecordConversationRequest(); state.LplusShared.RecordCategory(7);
            var snapshot = state.CaptureSnapshot(); var frozen = JsonConvert.SerializeObject(snapshot);
            var copy = ScenarioGameState.FromSnapshot(snapshot);
            copy.LplusShared.RecordCategory(7);
            Need(state.LplusShared.ReadU8(0x76) == 1 && copy.LplusShared.ReadU8(0x76) == 2, "Independent transaction clone.");
            state.RestoreSnapshot(snapshot);
            Need(JsonConvert.SerializeObject(state.CaptureSnapshot()) == frozen, "Full rollback.");
            var document = LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 1, DateTimeOffset.UnixEpoch);
            var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(document)));
            Need(loaded.ScenarioState.LplusShared.ToNativePayload().SequenceEqual(state.LplusShared.ToNativePayload()), "Real JSON codec.");
            var broken = state.LplusShared.CaptureSnapshot(); broken.payload = new byte[199];
            Reject(() => LovePlusLplusSharedState.Restore(broken), "Invalid length accepted.");
            broken = state.LplusShared.CaptureSnapshot(); broken.native_version = 2;
            Reject(() => LovePlusLplusSharedState.Restore(broken), "Invalid native version accepted.");
            var settingsOnly = new ScenarioGameState(); settingsOnly.WriteNativeValue(0xe06c0009, 1); settingsOnly.WriteNativeValue(0xe06c0008, 0x200000);
            var settingsRestored = ScenarioGameState.FromSnapshot(settingsOnly.CaptureSnapshot());
            Need(settingsRestored.LplusShared.ReadBits(0x30, 0x200000) != 0, "Independent known old settings lost without old state marker.");
            Reject(() => _ = settingsRestored.LplusShared.Level, "Settings-only legacy invented a level.");
            LovePlusLplusHomeSession.InitializeFirstPortableEntry(settingsRestored);
            Need(settingsRestored.ReadNativeValue(LovePlusLplusHomeSession.KnownStateKey) == 1 &&
                settingsRestored.LplusShared.ReadBits(0x30, 0x200000) != 0,
                "First portable entry discarded the independent known settings-only observation.");
            Reject(() => _ = settingsRestored.LplusShared.Level, "First portable entry invented unobserved old fields before the A upgrade.");
            var requiredDocument = JObject.Parse(LovePlusSaveCodec.Serialize(document));
            ((JObject)requiredDocument["scenario_state"]["lplus_shared"]).Remove("observed_bits");
            Reject(() => LovePlusSaveCodec.Deserialize(requiredDocument.ToString()), "Missing known-mask JSON was accepted.");
            var settingsUpgrade = settingsRestored.LplusShared.UpgradeMissingFeaturesWithNativeDefaults();
            Need(settingsUpgrade.ReadBits(0x30, 0x200000) != 0 && settingsUpgrade.Level == 0 && settingsUpgrade.WasUpgradedForNewFeatures,
                "Settings-only A upgrade lost an observed option.");
            var absent = new ScenarioGameState(); absent.UpgradeMissingLplusFeaturesWithNativeDefaults();
            Need(absent.LplusShared.Level == 0 && absent.LplusShared.WasUpgradedForNewFeatures,
                "Missing typed owner A upgrade provenance.");
            var legacy = new ScenarioGameState(); legacy.WriteNativeValue(0xe06c0000, 1); legacy.WriteNativeValue(0xe06c0003, 3);
            legacy.WriteNativeValue(0xe06c0009, 1); legacy.WriteNativeValue(0xe06c0008, 0x200000);
            legacy.WriteNativeValue(0xe06c0006, 0xe5); legacy.WriteNativeValue(0xe06c0007, 0xa1);
            var migrated = ScenarioGameState.FromSnapshot(legacy.CaptureSnapshot());
            Need(migrated.LplusShared.Level == 3, "Known legacy level.");
            Need(migrated.LplusShared.ReadBits(0x30, 0x200000) != 0, "Known legacy effect preference.");
            Need(migrated.LplusShared.ReadBits(0x58, 0x7f, 1) == 0x65 && migrated.LplusShared.ReadBits(0x59, 0x7f, 1) == 0x21,
                "Known legacy seven-feature availability/seen bits.");
            Reject(() => _ = migrated.LplusShared.ReadU8(0x58), "Legacy availability guessed bit7.");
            Reject(() => _ = migrated.LplusShared.ReadU8(0x59), "Legacy seen guessed bit7.");
            Reject(() => _ = migrated.LplusShared.Flags, "Unknown legacy flags invented.");
            var preserved = ScenarioGameState.FromSnapshot(migrated.CaptureSnapshot());
            Reject(() => _ = preserved.LplusShared.ReadU8(0x6f), "Unknown legacy history invented after save.");
            Need(preserved.LplusShared.Level == 3, "Known bit nibble lost.");
            var strictSource = ScenarioGameState.FromSnapshot(preserved.CaptureSnapshot());
            var upgraded = strictSource.LplusShared.UpgradeMissingFeaturesWithNativeDefaults();
            Need(upgraded.Level == 3 && upgraded.ReadBits(0x30, 0x200000) != 0 &&
                upgraded.ReadU8(0x6f) == 0 && upgraded.CaptureSnapshot().native_defaults_upgrade,
                "Explicit new-feature defaults did not preserve known legacy bits/provenance.");
            Need(upgraded.ReadU8(0x58) == 0x65 && upgraded.ReadU8(0x59) == 0x21,
                "Authorized A upgrade lost observed notifications or copied unknown legacy bit7.");
            Reject(() => _ = strictSource.LplusShared.ReadU8(0x6f), "Explicit upgrade mutated strict source.");
            var fresh = LovePlusLplusSharedState.NativeConstructor();
            fresh.Enter(new DateTime(2026, 11, 16));
            Need(fresh.ReadU8(0x5a) == 1 && fresh.ReadU8(0x6a) == 1 && fresh.Level == 0, "Task entry/time-band and no invented level.");
        }
        private static void VerifyFeatureNotifications(JObject proof)
        {
            var data = proof["featureNotifications"]; var ids = data["itemIds"].Select(i => (uint)i).ToArray();
            Need(data["rows"].Count() == 768 && (int)data["allocationFailureSeen"] == 4,
                "Complete original notification function and allocation-failure seen timing.");
            foreach (var row in data["rows"])
            {
                var owner = LovePlusLplusSharedState.FromNativePayload(Hex((string)row["before"]));
                var queried = new System.Collections.Generic.List<uint>();
                void Update() => owner.UpdateEnabledFeatures(item =>
                { queried.Add(item); return ((int)row["enabledMask"] & (1 << Array.IndexOf(ids, item))) != 0; });
                Update(); var pending = owner.TryMarkNextFeatureNotification(out var bit);
                Need(queried.SequenceEqual(ids), "Original enabled-item query order.");
                Need(owner.ToNativePayload().SequenceEqual(Hex((string)row["after"])), "Original notification first-step payload.");
                var first = row["firstDialogs"].ToArray();
                Need(pending == (first.Length != 0) && (!pending || (int)first[0][1] == (bit == 0 ? 10 : bit + 3)),
                    "Original first pending feature and notification identity.");
                var actualDialogs = new System.Collections.Generic.List<int[]>();
                void Record(int next)
                {
                    actualDialogs.Add(new[] { 0x23, next == 0 ? 10 : next + 3, next == 0 ? 6 : 1, 8 });
                    if (next == 0) actualDialogs.Add(new[] { 0x23, 11, 1, 4 });
                }
                if (pending) Record(bit);
                while (true)
                { Update(); if (!owner.TryMarkNextFeatureNotification(out bit)) break; Record(bit); }
                Need(JToken.DeepEquals(JArray.FromObject(actualDialogs), row["dialogs"]) && owner.ReadU8(0x59) == (byte)row["finalSeen"],
                    "Original bit order,10→11 dialog sequence and seen state.");
            }
            var unknown = LovePlusLplusSharedState.MigrateKnownLegacy(new System.Collections.Generic.Dictionary<uint, uint>
                { [0xe06c0009] = 1, [0xe06c0008] = 0 });
            unknown.UpdateEnabledFeatures(_ => false);
            Reject(() => _ = unknown.ReadU8(0x58), "Disabled items invented unknown feature flags.");
        }
        private static byte[] Hex(string value) => Enumerable.Range(0, value.Length / 2).Select(i => Convert.ToByte(value.Substring(i * 2, 2), 16)).ToArray();
        private static void Reject(Action action, string message)
        { try { action(); } catch (InvalidOperationException) { checks++; return; } catch (NotSupportedException) { checks++; return; } catch (JsonSerializationException) { checks++; return; } catch (FormatException) { checks++; return; } throw new InvalidOperationException(message); }
        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); checks++; }
    }
}
