using System;
using System.IO;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class KissDontCountSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("tools/data/kiss_dont_count_native.json"));
            Need((string)fixture["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Wrong native269 source");
            var count = 0;
            foreach (var row in fixture["rows"])
            {
                var depth = (int)row["depth"];
                // Both default runtime dispatch and explicitly configured process
                // must agree with the original opcode87 result and owner writes.
                foreach (var explicitBinding in new[] { false, true })
                {
                    var state = new ScenarioGameState();
                    LovePlusKissDontCount.InitializeNewPlayer(state);
                    state.WriteNativeValue(LovePlusKissDontCount.TotalKey, (uint)row["before"]);
                    var commands = LovePlusNativeCommands.CreateDefault(null);
                    var owner = depth >= 2 ? new Owner { Child = depth >= 3, Player = depth >= 4 } : null;
                    var process = depth >= 1 ? new LovePlusLoverScriptProcessState((byte)row["replay"], owner) : null;
                    if (explicitBinding) process?.Configure(commands);
                    var runtime = new ScenarioRuntime(state, commands) { LoverScriptProcess = process };
                    Need(Execute(runtime, Call(269, row["arguments"].ToObject<uint[]>())) == (uint)row["result"], "Native269 return: " + row);
                    Need(LovePlusKissDontCount.TryRead(state, out var total) && total == (ushort)row["after"], "Native269 owner: " + row);
                    Need(commands.GetImplementationStatus(269) == NativeCommandImplementationStatus.Verified, "269 still uses generic compatibility");
                    count++;
                }
            }
            VerifyLiveControl();
            VerifyPersistenceAndUnknown();
            VerifyOwnerClassificationAndCompatibility();
            Debug.Log("LOVEPLUS_KISS_DONT_COUNT_OK: " + count + " original VM comparisons; live control, persistence, unknown history and Player ownership verified");
        }

        private static void VerifyLiveControl()
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            foreach (var date in new[] { false, true })
            {
                var state = new ScenarioGameState(); LovePlusRenewalKissStatistics.InitializeNewPlayer(state);
                using var control = new LovePlusLoverSkinshipControlOwner(progression.LoverMode,
                    date ? new LovePlusLoverDateScriptState() : null, _ => { });
                var process = new LovePlusLoverScriptProcessState(2, control);
                var commands = LovePlusNativeCommands.CreateDefault(null); process.Configure(commands);
                Need(Execute(new ScenarioRuntime(state, commands), Call(269, 0)) == 1 &&
                    LovePlusKissDontCount.TryRead(state, out var value) && value == 1,
                    "Real control counter should work without D6, with/without DatePlay, even during replay");
            }
        }

        private static void VerifyPersistenceAndUnknown()
        {
            var fresh = new ScenarioGameState(); LovePlusRenewalKissStatistics.InitializeNewPlayer(fresh);
            Need(LovePlusKissDontCount.TryRead(fresh, out var initial) && initial == 0, "New player counter missing");
            LovePlusKissDontCount.Record(fresh);
            var restored = new ScenarioGameState();
            restored.RestoreSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(JsonConvert.SerializeObject(fresh.CaptureSnapshot())));
            Need(LovePlusKissDontCount.TryRead(restored, out var total) && total == 1, "Counter lost in save roundtrip");
            var unknown = new ScenarioGameState();
            LovePlusKissDontCount.Record(unknown); LovePlusKissDontCount.Record(unknown);
            Need(!LovePlusKissDontCount.TryRead(unknown, out _) && LovePlusKissDontCount.ReadKnownAdditional(unknown) == 2,
                "Unknown old history became a fabricated total");
            restored.RestoreSnapshot(unknown.CaptureSnapshot());
            Need(!LovePlusKissDontCount.TryRead(restored, out _) && LovePlusKissDontCount.ReadKnownAdditional(restored) == 2,
                "Unknown total/delta lost during save");
            try { LovePlusKissDontCount.InitializeNewPlayer(unknown); throw new Exception("Initializer overwrote observed old history"); }
            catch (InvalidOperationException) { }
        }

        private static void VerifyOwnerClassificationAndCompatibility()
        {
            for (uint key = 0xa5f67100; key <= LovePlusKissDontCount.AdditionalKey; key++)
                Need(LovePlusRetrospectState.IsOwnerKey(key), "Retrospect leaks Player counter " + key.ToString("x"));
            Need(!LovePlusRetrospectState.IsOwnerKey(0xa5f670ff) &&
                !LovePlusRetrospectState.IsOwnerKey(LovePlusKissDontCount.AdditionalKey + 1), "Player key range captured unrelated state");
            var compatibility = typeof(LovePlusProgressionState).Assembly.GetType("LovePlus.Scenario.LovePlusFirstRelationshipCompatibility")
                .GetMethod("InitializeMissingOwners", BindingFlags.Static | BindingFlags.NonPublic);
            var progression = new LovePlusProgressionState(); progression.FriendMode.Complete(0);
            var empty = new ScenarioGameState(); compatibility.Invoke(null, new object[] { progression, empty });
            Need(LovePlusKissDontCount.TryRead(empty, out var initial) && initial == 0, "First accepted confession did not initialize absent player");
            for (uint key = 0xa5f6710c; key <= LovePlusKissDontCount.AdditionalKey; key++)
            {
                var partial = new ScenarioGameState(); partial.WriteNativeValue(key, key == LovePlusKissDontCount.AdditionalKey ? 3u : 0u);
                compatibility.Invoke(null, new object[] { progression, partial });
                Need(!partial.SnapshotNativeValues().ContainsKey(0xa5f67100) &&
                    !LovePlusKissDontCount.TryRead(partial, out _) && partial.ReadNativeValue(key) == (key == LovePlusKissDontCount.AdditionalKey ? 3u : 0u),
                    "Compatibility treated an existing partial/delta-only owner as absent: " + key.ToString("x"));
            }
        }

        private sealed class Owner : LovePlusLoverScriptProcessState.IInteractionOwner,
            LovePlusLoverScriptProcessState.IInteractionKissCounterOwner
        {
            public bool Child, Player;
            public uint RecordDontKiss(ScenarioGameState state)
            { if (!Child) return 0; if (Player) LovePlusKissDontCount.Record(state); return 1; }
            public void SetSituation(uint situation) { }
            public void InitializeInterrupt() { }
            public void EnableInterrupt(bool? secondArgument) { }
            public void DisableInterrupt(bool specialExit) { }
            public uint ChangeSkinshipSituation(sbyte situation) => 0;
            public uint ReadKissBootMode() => 0;
            public int ReadModePoint(byte mode) => 0;
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
