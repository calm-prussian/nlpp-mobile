using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateParentReturnSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_date_parent_return_native.json"));
            foreach (var row in proof["closures"])
            {
                var state = new ScenarioGameState();
                var owner = new LovePlusLoverDateParentReturn(state);
                owner.ObserveFlags((uint)row["bank"], (uint)row["bank"]);
                owner.ObserveRecentCall((byte)row["before_priority"], 123456789);
                var manager = Manager((byte)row["status"], (byte)row["condition"], (byte)row["incoming"], (ulong)proof["now"]);
                var before = JsonConvert.SerializeObject(manager);
                var after = owner.CloseTelephone(manager);
                Need(JsonConvert.SerializeObject(manager) == before, "Parent cleanup mutated input manager");
                Verify(owner, after, row["after"]);
            }
            foreach (var row in proof["writes"])
            {
                var owner = new LovePlusLoverDateParentReturn(new ScenarioGameState());
                owner.ObserveFlags((uint)row["bank"], (uint)row["bank"]);
                if ((bool)row["present"]) owner.SetFlag((int)row["index"], (uint)row["value"]);
                VerifyFlags(owner, row["flags"]);
            }
            foreach (var row in proof["returns"])
            {
                var owner = new LovePlusLoverDateParentReturn(new ScenarioGameState());
                owner.ObserveFlags((uint)row["bank"], (uint)row["bank"]); owner.ObserveRecentCall(0, 123456789);
                var after = owner.CompleteDate(Manager((byte)row["status"], 2, 4, (ulong)proof["now"]),
                    (int)row["date_flags"][0], (int)row["date_flags"][1], (int)row["date_flags"][2], (uint)row["grade"]);
                Verify(owner, after, row["after"]);
                Need(LovePlusLoverDateParentReturn.ResumeMailTask(255) == (byte)row["mail_pause"], "Mail task pause differs");
            }
            VerifyLifecycle(proof);
            VerifyAnswerphoneLifecycle((ulong)proof["now"]);
            VerifyLegacyAndSave();
            Debug.Log("LOVEPLUS_LOVER_DATE_PARENT_RETURN_OK: 3240 original phone cleanup cases,192 flag writes,240 original parent blocks,12 outgoing lifecycle cases and 6 answerphone priorities; constructor/clone/stale guards, legacy atomicity and save restore. Audio-host restoration is separate.");
        }

        private static void VerifyAnswerphoneLifecycle(ulong expectedClock)
        {
            var now = new DateTime(2012, 4, 15, 12, 34, 56, 789);
            for (byte priority = 1; priority <= 6; priority++)
            {
                var live = new ScenarioGameState();
                var liveRecord = new LovePlusLoverDateParentReturn(live);
                liveRecord.ObserveRecentCall(priority, 123456789);
                liveRecord.ObserveTimeBand(7);
                var transaction = ScenarioGameState.FromSnapshot(live.CaptureSnapshot());
                var record = new LovePlusLoverDateParentReturn(transaction);
                var host = LovePlusLoverTelephoneManagerSession.For(live);
                var call = host.BeginAnswerphone(transaction, now, 0x1403bb0000000000ul);
                var manager = call.Capture();
                Need(manager.state_44 == 4 && manager.outgoing_46 == 0 && manager.incoming_47 == 0,
                    "Original answerphone manager start differs.");
                Need(record.TryReadRecentCall(out var before, out var clock) && before == priority && clock == 123456789 &&
                    record.TryReadTimeBand(out var band) && band == 7, "Starting answerphone consumed history or changed the time band.");
                Need(host.Revision == 0 && host.Capture(now).state_44 == 0, "Starting answerphone published a staged manager.");
                call.CompleteOriginalScript(transaction, false);
                Need(record.TryReadRecentCall(out var after, out clock) && after == 0 && clock == expectedClock &&
                    record.TryReadTimeBand(out band) && band == 7, "Original answerphone completion differs.");
                Need(liveRecord.TryReadRecentCall(out var livePriority, out _) && livePriority == priority,
                    "Unpublished answerphone completion changed live history.");
                live.RestoreSnapshot(transaction.CaptureSnapshot());
                call.Publish();
                Need(host.Revision == 1 && host.Capture(now).state_44 == 0 &&
                    liveRecord.TryReadRecentCall(out livePriority, out clock) && livePriority == 0 && clock == expectedClock,
                    "Published answerphone completion did not update both owners.");
            }
        }

        private static void VerifyLifecycle(JObject proof)
        {
            var now = new DateTime(2012, 4, 15, 12, 34, 56, 789);
            foreach (var row in proof["lifecycle"])
            {
                var live = new ScenarioGameState(); var transaction = ScenarioGameState.FromSnapshot(live.CaptureSnapshot());
                var owner = new LovePlusLoverDateParentReturn(transaction);
                owner.ObserveFlags((uint)row["bank"], (uint)row["bank"]); owner.ObserveRecentCall(0, 123456789);
                var host = LovePlusLoverTelephoneManagerSession.For(live);
                var initial = host.Capture(now);
                var dateRevision = host.Revision;
                host.ValidateRevision(dateRevision);
                Need(initial.state_44 == (byte)proof["constructor"]["manager"][0] && initial.condition_45 == 0 &&
                    initial.outgoing_46 == 0 && initial.incoming_47 == 0 && initial.clock == (ulong)proof["now"], "Original process constructor differs");
                var call = host.BeginOutgoing(transaction, (byte)row["outgoing"], now, Convert.ToUInt64((string)row["token"], 16));
                Need(call.Capture().state_44 == (byte)row["started"][0] && call.Capture().outgoing_46 == (byte)row["started"][2] &&
                    owner.TryReadTimeBand(out var band) && band == (uint)row["band"], "Telephone startup state differs");
                Need(host.Capture(now).state_44 == 0 && ReferenceEquals(host, LovePlusLoverTelephoneManagerSession.For(live)),
                    "Telephone transaction leaked or lost its real process owner");
                call.CompleteOriginalScript(transaction, (bool)row["committed"]);
                Verify(owner, call.Capture(), row["after"]);
                call.Publish();
                var staleDateRejected = false;
                try { host.ValidateRevision(dateRevision); } catch (InvalidOperationException) { staleDateRejected = true; }
                Need(staleDateRejected, "Date return overwrote a newer telephone owner revision");
                host.ValidateRevision(host.Revision);
                Need(host.Capture(now).state_44 == 0, "Completed telephone host is not idle");
                var rejected = false;
                try { call.Publish(); } catch (InvalidOperationException) { rejected = true; }
                Need(rejected, "Telephone host published twice");
                Need(!ReferenceEquals(host, LovePlusLoverTelephoneManagerSession.For(ScenarioGameState.FromSnapshot(live.CaptureSnapshot()))),
                    "Restored process inherited an old telephone task owner");
            }
        }

        private static LovePlusLoverDateParentReturn.TelephoneManager Manager(byte state, byte condition, byte incoming, ulong clock)
            => new LovePlusLoverDateParentReturn.TelephoneManager
            { state_44 = state, condition_45 = condition, outgoing_46 = 7, incoming_47 = incoming, clock = clock };

        private static void Verify(LovePlusLoverDateParentReturn owner, LovePlusLoverDateParentReturn.TelephoneManager manager, JToken expected)
        {
            VerifyFlags(owner, expected["flags"]);
            Need(owner.TryReadRecentCall(out var priority, out var clock) && priority == (byte)expected["priority"] && clock == (ulong)expected["clock"],
                "Original telephone pending-call record differs: " + expected);
            Need(manager.state_44 == (byte)expected["manager"][0] && manager.condition_45 == (byte)expected["manager"][1] &&
                manager.outgoing_46 == (byte)expected["manager"][2] && manager.incoming_47 == (byte)expected["manager"][3],
                "Original telephone manager cleanup differs");
        }

        private static void VerifyFlags(LovePlusLoverDateParentReturn owner, JToken words)
        {
            for (var bit = 0; bit < 64; bit++)
                Need(owner.TryReadFlag(bit, out var value) && value == (((uint)words[bit / 32] & (1u << (bit % 32))) != 0),
                    "Original telephone bit differs: " + bit);
        }

        private static void VerifyLegacyAndSave()
        {
            var game = new ScenarioGameState(); var owner = new LovePlusLoverDateParentReturn(game);
            var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
            var rejected = false;
            try { owner.CompleteDate(Manager(2, 2, 4, 77), 1, 1, 1, 4); }
            catch (NotSupportedException) { rejected = true; }
            Need(rejected && JsonConvert.SerializeObject(game.CaptureSnapshot()) == before, "Unknown priority partially mutated legacy state");
            owner.CompleteDate(Manager(0, 0, 0, 77), 1, 1, 1, 3);
            Need(owner.TryReadFlag(41, out var called) && called && owner.TryReadFlag(25, out var best) && !best &&
                !owner.TryReadFlag(0, out _) && !owner.TryReadRecentCall(out _, out _), "Legacy partial availability was invented");
            game = new ScenarioGameState();
            owner = new LovePlusLoverDateParentReturn(game);
            owner.InitializeNewSave(); owner.CompleteDate(Manager(3, 2, 4, 387808496789), 1, 0, 1, 4);
            var document = LovePlusSaveCodec.Capture(new LovePlusProgressionState(), game, 1);
            var store = new LovePlusJsonSaveStore(Path.Combine(Application.dataPath, "../build/lover-implementation-20261024/date-parent-return-save"));
            store.Save("parent-return", document); Need(store.TryLoad("parent-return", out var loaded), "Parent return save missing");
            var restored = new LovePlusLoverDateParentReturn(LovePlusSaveCodec.Restore(loaded).ScenarioState);
            for (var bit = 0; bit < 64; bit++)
                Need(owner.TryReadFlag(bit, out var expected) && restored.TryReadFlag(bit, out var actual) && expected == actual, "Telephone flag save mismatch");
            Need(restored.TryReadRecentCall(out var priority, out var clock) && priority == 2 && clock == 387808496789,
                "Telephone call record save mismatch");
        }

        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
