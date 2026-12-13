using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class TelephoneQueryCommandSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log(RunChecks());

        public static string RunChecks()
        {
            var checks = 0;
            void Need(bool value, string message)
            {
                if (!value) throw new InvalidOperationException(message);
                checks++;
            }
            var state = new ScenarioGameState();
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(state, commands);
            foreach (var native in new[] { 106, 107, 108, 110, 111 })
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 0 }, new uint[] { 17, uint.MaxValue, 19 } })
            {
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                Need(Execute(runtime, Call(native, args)) == args.Length &&
                    before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Absent telephone lost argc or wrote state.");
            }

            var outgoing = (byte)0;
            var incoming = (byte)239;
            var priority = (byte)255;
            var lover = new LovePlusProgressionState().LoverMode;
            LovePlusTelephoneQueryCommands.Bind(runtime, new LovePlusTelephoneQueryCommands.Inputs
            {
                TelephonePresent = true, OutgoingType = () => outgoing, IncomingType = () => incoming,
                AnswerphoneType = () => priority, DateTelephoneType = () => 3,
                CancelTiming = () => uint.MaxValue, Relationship = () => lover
            });
            Need(Execute(runtime, Call(106, 999)) == 239 && Execute(runtime, Call(108)) == 255 &&
                Execute(runtime, Call(107, 0)) == 3 && Execute(runtime, Call(110)) == 2 &&
                Execute(runtime, Call(111)) == uint.MaxValue, "Actual telephone bytes, missing relationship, or signed return differ.");
            outgoing = 128;
            Need(Execute(runtime, Call(106)) == 128 && incoming == 239 && priority == 255,
                "Outgoing106 did not take priority or a query consumed record data.");
            LovePlusTelephoneQueryCommands.Retire(runtime);
            Need(Fails(() => Execute(runtime, Call(106))), "A retired telephone handler still read its record.");

            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            {
                commands = LovePlusNativeCommands.CreateDefault(null);
                runtime = new ScenarioRuntime(state, commands) { LoverScriptProcess = new LovePlusLoverScriptProcessState(replay) };
                LovePlusTelephoneQueryCommands.Bind(runtime, new LovePlusTelephoneQueryCommands.Inputs
                    { TelephonePresent = true, OutgoingType = () => 255, AnswerphoneType = () => 128 });
                Need(Execute(runtime, Call(106, 17)) == 255 && Execute(runtime, Call(108, 19)) == 128,
                    "Telephone scalar query incorrectly applied replay or argc gates.");
                runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(replay);
                Need(Fails(() => Execute(runtime, Call(106))), "A replacement Process borrowed an earlier Telephone.");
            }

            var clock = new DateTime(2026, 11, 18, 12, 10, 0);
            foreach (var days in new[] { -1, 0, 1, 127, 128, 255, 256 })
            {
                var snapshot = new LovePlusLoverAppointmentState().CaptureSnapshot();
                snapshot.records[0].status = 1;
                snapshot.records[0].date = clock.AddDays(days).ToString("O");
                snapshot.records[0].native_empty_date_known = false;
                snapshot.records[1].status = 1;
                snapshot.records[1].date = clock.AddDays(3).ToString("O");
                snapshot.records[1].native_empty_date_known = false;
                var appointments = LovePlusLoverAppointmentState.Restore(snapshot);
                Need(LovePlusTelephoneQueryCommands.ReadCancelTiming(appointments, clock) ==
                    (days < 0 ? uint.MaxValue : unchecked((uint)(sbyte)days)), "Cancel query lost slot0 priority or signed8 future narrowing.");
                appointments.Clear(0);
                Need(LovePlusTelephoneQueryCommands.ReadCancelTiming(appointments, clock) == 3,
                    "Cancel query did not fall through to the second active record.");
                appointments.Clear(1);
                Need(LovePlusTelephoneQueryCommands.ReadCancelTiming(appointments, clock) == uint.MaxValue,
                    "Cancel query fabricated a date after both active records were cleared.");
            }
            foreach (var weekday in new byte[] { 0, 1, 6 })
            foreach (var slot in new byte[] { 0, 1, 3, 4 })
                Need(LovePlusTelephoneQueryCommands.ReadCancelTiming(null, clock, weekday, slot) ==
                    (weekday == 0 && slot == 0 ? 0u : 1u), "Skip cancel query read wall-clock date instead of slot and weekday.");

            VerifyTransaction(ref checks);
            VerifyCurrentRelationship(ref checks);
            VerifyDateQuery(ref checks);
            return "LOVEPLUS_TELEPHONE_QUERY_COMMANDS_OK checks=" + checks + " original query owners/arity/full bytes/current Relationship/retired/RNG";
        }

        private static void VerifyTransaction(ref int checks)
        {
            var state = new ScenarioGameState();
            new LovePlusLoverDateParentReturn(state).InitializeNewSave();
            var transaction = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            var clock = new DateTime(2026, 11, 18, 12, 0, 0);
            var owner = LovePlusLoverTelephoneManagerSession.For(state).BeginOutgoing(transaction, 9, clock, 0x1403bb000a030000);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(transaction, commands);
            var active = true;
            LovePlusTelephoneQueryCommands.ConfigureTransaction(commands, runtime, owner, null,
                () => 2, () => uint.MaxValue, () => active);
            var initial = JsonConvert.SerializeObject(transaction.CaptureSnapshot());
            if (Execute(runtime, Call(106)) != 9 || Execute(runtime, Call(107)) != 2 ||
                Execute(runtime, Call(108)) != 0 || Execute(runtime, Call(110)) != 2 ||
                initial != JsonConvert.SerializeObject(transaction.CaptureSnapshot()))
                throw new InvalidOperationException("Typed-null concrete Telephone did not retain its own original manager.");
            checks++;
            var foreign = new ScenarioRuntime(transaction, commands);
            if (!Fails(() => Execute(foreign, Call(106)))) throw new InvalidOperationException("A foreign VM read the bound Telephone.");
            checks++;
            active = false;
            if (!Fails(() => Execute(runtime, Call(108)))) throw new InvalidOperationException("A completed transaction kept its phone record query.");
            checks++;
        }

        private static void VerifyDateQuery(ref int checks)
        {
            var state = new ScenarioGameState();
            var date = new DateTime(2026, 11, 18, 12, 10, 0);
            var appointments = new LovePlusLoverAppointmentState();
            appointments.BeginDraft(0, false);
            appointments.SelectDate(date.Date);
            if (LovePlusTelephoneQueryCommands.ReadDateType(state, 2, appointments, date) != 3 ||
                LovePlusTelephoneQueryCommands.ReadDateType(state, 2, appointments, date.Date.AddHours(18)) != 0)
                throw new InvalidOperationException("Same-day telephone time bands differ from5d761c.");
            appointments.SelectDate(date.AddDays(1));
            if (LovePlusTelephoneQueryCommands.ReadDateType(state, 2, appointments, date) != 2 ||
                LovePlusTelephoneQueryCommands.ReadDateType(state, 3, appointments, date) != 3)
                throw new InvalidOperationException("Future ordinary and special-date telephone branches were collapsed.");
            var before = state.CaptureSnapshot();
            var observed = LovePlusTelephoneQueryCommands.ReadDateType(state, 0, appointments, date);
            var comparison = ScenarioGameState.FromSnapshot(before);
            var expected = comparison.NextRandom(100) > 50 ? 1u : 2u;
            if (observed != expected || JsonConvert.SerializeObject(state.CaptureSnapshot()) !=
                JsonConvert.SerializeObject(comparison.CaptureSnapshot()))
                throw new InvalidOperationException("Incoming107 did not consume the actual shared RNG once.");
            checks += 3;
            //Original full VM107: Telephone+70 remains on Sunday noon while
            //Appointments+60 independently observes70c9cc. No UI is involved.
            var frozen = new DateTime(2026, 11, 22, 12, 10, 0);
            foreach (var delta in new[] { -1, 0, 1 })
            foreach (var hour in new[] { 0, 7, 8, 12, 17, 18, 21, 23 })
            {
                appointments.SelectDate(frozen);
                var current = frozen.Date.AddDays(delta).AddHours(hour);
                var randomBefore = state.CaptureSnapshot();
                var calls = 0;
                observed = LovePlusTelephoneQueryCommands.ReadDateType(state, 0, appointments, frozen,
                    appointmentClock: () => { calls++; return current; }, calendarQuery: (_, _) => false);
                comparison = ScenarioGameState.FromSnapshot(randomBefore);
                expected = delta < 0 || hour < 18 ? 0u : comparison.NextRandom(100) > 50 ? 1u : 2u;
                if (calls != 1 || observed != expected || JsonConvert.SerializeObject(state.CaptureSnapshot()) !=
                    JsonConvert.SerializeObject(comparison.CaptureSnapshot()))
                    throw new InvalidOperationException("Telephone107 froze the independent appointment RTC or consumed extra RNG.");
                checks++;
            }
            var outsideClockReads = 0;
            if (LovePlusTelephoneQueryCommands.ReadDateType(state, 2, appointments, frozen,
                    appointmentClock: () => { outsideClockReads++; return frozen.AddDays(1); }) != 0 || outsideClockReads != 0)
                throw new InvalidOperationException("The outgoing107 branch incorrectly consulted appointment RTC.");
            checks++;
        }

        private static void VerifyCurrentRelationship(ref int checks)
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_telephone_native.json"));
            foreach (var character in new[] { 0, 1, 2, 3 })
            {
                var girl = character == 1 ? 1 : 0;
                var progression = new LovePlusProgressionState();
                progression.Relationship((uint)girl).SetCharacterType(character);
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                foreach (var row in proof["feeling"])
                {
                    if ((int)row["character"] != character) continue;
                    progression.LoverMode.ApplyClockFeeling((int)row["feeling"]);
                    if (LovePlusTelephoneQueryCommands.ReadFeeling(progression.LoverMode) != (uint)row["tier"])
                        throw new InvalidOperationException("Telephone Feeling tier differs from the actual original thresholds.");
                    checks++;
                }
            }
            var source = new LovePlusProgressionState();
            source.Relationship(0).SetCharacterType(0);
            source.LoverMode.CompleteConfession(0, source.Relationship(0), source.Calendar.OriginalDate);
            source.LoverMode.ApplyClockFeeling(95);
            var state = new ScenarioGameState();
            new LovePlusLoverDateParentReturn(state).InitializeNewSave();
            var phone = LovePlusLoverTelephoneManagerSession.For(state).BeginOutgoing(state, 9,
                new DateTime(2026, 11, 18), 0x1403bb000a030000);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(state, commands);
            LovePlusTelephoneQueryCommands.ConfigureTransaction(commands, runtime, phone, source.LoverMode,
                () => 3, () => uint.MaxValue, () => true);
            var work = new LovePlusRelationshipParameterTransaction(source);
            LovePlusRelationshipParameterCommands.Configure(commands, runtime, work.CreateInputs(state, 0, 0));
            var firstTier = Execute(runtime, Call(110));
            var writer = Execute(runtime, Call(89, 1, 0));
            var secondTier = Execute(runtime, Call(110));
            if (firstTier != 1 || writer != 2 || secondTier != 2 || source.LoverMode.Feeling != 95 || work.Lover.Feeling != 96)
                throw new InvalidOperationException("Telephone110 lost its private relationship: " +
                    firstTier + "/" + writer + "/" + secondTier + "/" + source.LoverMode.Feeling + "/" + work.Lover.Feeling);
            checks++;
        }

        private static bool Fails(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return true; }
            return false;
        }
    }
}
