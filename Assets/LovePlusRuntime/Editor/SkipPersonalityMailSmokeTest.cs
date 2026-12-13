#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class SkipPersonalityMailSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_SKIP_PERSONALITY_MAIL_SMOKE_PASS: 1728 original cases, receipt origin and save restore");
        }
        public static void RunAll(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/skip_personality_mail_native.json")));
            var catalog = LovePlusFriendMailNativeCatalog.Parse(
                File.ReadAllBytes(Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/Mail/condition.bytes")),
                File.ReadAllBytes(Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/Mail/sendinfo.bytes")));
            foreach (var row in proof["rows"])
            {
                var progression = new LovePlusProgressionState(); var girl = (uint)row["girl"];
                progression.Relationship(girl).SetCharacterType((int)row["new"]);
                progression.FriendMode.Complete((int)girl);
                progression.LoverMode.CompleteConfession((int)girl, progression.Relationship(girl), progression.Calendar.OriginalDate);
                progression.LoverMode.ApplyClockFeeling((int)row["feeling"]);
                var document = LovePlusSaveCodec.Capture(progression, new ScenarioGameState(), 0);
                document.scenario_state.random_state_words = new[] {123456789u,362436069u,521288629u,(uint)row["seed"]};
                var restored = LovePlusSaveCodec.Restore(document);
                var state = restored.ScenarioState; progression = restored.Progression;
                LovePlusLoverDateMailRequests.InitializeNewSave(state);
                LovePlusLoverResultMailDelivery.InitializeNewSave(state);
                var result = new LovePlusLoverResultMailDelivery(state, progression, catalog).DeliverSkipPersonalityChange(
                    (int)row["old"], (int)row["new"], new DateTime(2012,4,9,18,0,0), (byte)row["slot"], (byte)row["weekday"]);
                Need(result.SelectedId == (int)row["selected"] && (result.Received != null) == ((int)row["received"] != 0) &&
                    progression.LoverMode.Feeling == (int)row["after_feeling"] && state.CaptureRandomState().SequenceEqual(row["rng"].Values<uint>()),
                    "Original Skip personality mail differs: " + row);
                if (result.Received == null) continue;
                Need(result.Received.NativeBodyStyle == (int)row["style"] && result.Received.NativeRealtimeReceipt == (((byte)row["flags"] & 128) != 0),
                    "Original Skip receipt style/origin differs: " + row);
                Need(new LovePlusLoverMailDateEffects(state).TryReadDateReplyEnabled(result.Received, out var reply) && reply, "Skip personality reply bit was lost.");
                var saved = LovePlusSaveCodec.Capture(progression, state, 1);
                var loaded = LovePlusSaveCodec.Restore(saved);
                Need(loaded.Progression.FriendMode.Communications.Mail.Single().NativeRealtimeReceipt == false,
                    "Skip receipt origin did not survive save restore.");
                saved.progression.friend_mode.mail[0].native_realtime_receipt = null;
                Need(LovePlusSaveCodec.Restore(saved).Progression.FriendMode.Communications.Mail.Single().NativeRealtimeReceipt == null,
                    "Legacy receipt origin was fabricated.");
            }
        }
        private static void Need(bool value,string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
#endif
