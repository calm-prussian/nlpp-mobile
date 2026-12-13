using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusLoverLegacyMailVisibilitySmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_LEGACY_MAIL_VISIBILITY_OK: " + Verify());
        public static int Verify()
        {
            var catalog = LovePlusFriendMailNativeCatalog.Parse(
                File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/Mail/condition.bytes"),
                File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/Mail/sendinfo.bytes"));
            var text = LovePlusFriendMailTextCatalog.Parse(File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/Mail/textresource_jpn.bytes"));
            var checks = 0;
            var rows = JObject.Parse(File.ReadAllText("tools/data/lover_result_mail_native.json"))["rows"]
                .Concat(JObject.Parse(File.ReadAllText("tools/data/lover_legacy_result_mail_native.json"))["rows"])
                .Where(row => (int)row["received"] > 0 && !(bool)row["full"] && (int)row["kind"] >= 5 && (int)row["kind"] <= 14);
            foreach (var row in rows)
            {
                var girl = (int)row["girl"]; var kind = (byte)row["kind"];
                var progression = new LovePlusProgressionState();
                progression.Relationship((uint)girl).SetCharacterType((int)row["character"]);
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                progression.LoverMode.ApplyClockFeeling((int)row["feeling"]);
                var state = new ScenarioGameState();
                var snapshot = state.CaptureSnapshot();
                snapshot.random_state_words = new uint[] { 123456789, 362436069, 521288629, (uint)row["seed"] };
                state.RestoreSnapshot(snapshot);
                LovePlusLoverDateMailRequests.InitializeNewSave(state);
                LovePlusLoverResultMailDelivery.InitializeNewSave(state);
                var now = new DateTime(2012, 4, (int)row["day"], (int)row["hour"], (int)row["minute"], 0);
                var received = new LovePlusLoverResultMailDelivery(state, progression, catalog).AttemptRequest(
                    new LovePlusLoverDateMailRequests.Request { girl = (byte)girl, kind = kind }, now, now.DayOfWeek == DayOfWeek.Sunday, false).Received;
                Require(received != null, "Actual receipt fixture failed for kind " + kind + " girl " + girl);
                Require(LovePlusLoverMailInbox.IsVisible(received, new LovePlusLoverMailDateEffects(state)),
                    "A real received native result letter was hidden by the production inbox.");
                Require(!received.IsRead && !string.IsNullOrEmpty(text.ResolveIncoming(girl, received.NativeMailId)),
                    "Inbox eligibility fabricated read state or lacks original letter text.");
                Require(!LovePlusLoverMailInbox.IsVisible(received, new LovePlusLoverMailDateEffects(new ScenarioGameState())),
                    "Inbox accepted a result without its actual saved per-mail effect owner.");
                progression.FriendMode.Communications.MarkRead(received.Id);
                Require(LovePlusLoverMailInbox.IsVisible(received, new LovePlusLoverMailDateEffects(state)),
                    "Reading a legitimate result letter removed it from the inbox.");
                checks += 4;
            }
            return checks;
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
