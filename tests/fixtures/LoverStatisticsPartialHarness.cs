using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public static class LoverStatisticsPartialHarness
{
    private static int checks;
    private const uint Invitation = LovePlusLoverStatisticsState.AvailabilityKey + 1152;
    private static readonly DateTime Now = new DateTime(2026, 10, 30, 9, 0, 0);
    public static void Main(string[] args)
    {
        if (args[0] == "native") VerifyNative(args[1]);
        else { VerifyInitialization(); VerifyReads(); VerifyMutations(); VerifyReturnClocks(); VerifyQuizRecords(); }
        Console.WriteLine("LOVEPLUS_STATISTICS_PARTIAL_OK mode=" + args[0] + " checks=" + checks);
    }
    private static ScenarioGameState Fresh()
    { var state = new ScenarioGameState(); new LovePlusLoverStatisticsState(state).InitializeNewSave(); return state; }
    private static ScenarioGameState Drop(ScenarioGameState state, uint key)
    {
        var snapshot = state.CaptureSnapshot(); snapshot.native_values = snapshot.native_values.Where(row => row.id != key).ToArray();
        var partial = ScenarioGameState.FromSnapshot(snapshot);
        var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
            LovePlusSaveCodec.Capture(new LovePlusProgressionState(), partial, 1, DateTimeOffset.UnixEpoch)))).ScenarioState;
        Need(Snapshot(partial) == Snapshot(restored), "Formal save round trip repaired a missing statistics field.");
        return restored;
    }
    private static string Snapshot(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
    private static void Need(bool condition, string message) { checks++; if (!condition) throw new Exception(message); }
    private static void Reject<T>(ScenarioGameState state, Action action) where T : Exception
    {
        var before = Snapshot(state); var rejected = false;
        try { action(); } catch (T) { rejected = true; }
        Need(rejected && Snapshot(state) == before, "Invalid/unknown record was accepted or partially published: " + typeof(T).Name);
    }
    private static void VerifyInitialization()
    {
        var records = Fresh().SnapshotNativeValues();
        foreach (var pair in records) foreach (var value in new[] { 0u, pair.Value }.Distinct())
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(pair.Key, value);
            Reject<InvalidOperationException>(state, () => new LovePlusLoverStatisticsState(state).InitializeNewSave());
        }
        var unrelated = new ScenarioGameState(); unrelated.WriteNativeValue(0x12345678, 99);
        new LovePlusLoverStatisticsState(unrelated).InitializeNewSave();
        Need(unrelated.ReadNativeValue(0x12345678) == 99 && records.All(pair => unrelated.ReadNativeValue(pair.Key) == pair.Value),
            "Fresh statistics changed its original constructor or unrelated owner.");
        Console.WriteLine("STATISTICS_INITIAL_KEYS " + records.Count);
    }
    private static void VerifyReads()
    {
        foreach (var row in new[] {
            new uint[] {53, LovePlusLoverStatisticsState.ClockCounterA4Key},
            new uint[] {150, LovePlusLoverStatisticsState.DateCountKey},
            new uint[] {151, LovePlusLoverStatisticsState.CallingDateCountKey},
            new uint[] {160, LovePlusLoverStatisticsState.ClockCounterB8Key},
            new uint[] {171, LovePlusLoverStatisticsState.DateStateKey},
            new uint[] {183, LovePlusLoverStatisticsState.ContactDaysKey},
            new uint[] {203, LovePlusLoverStatisticsState.QuizCountKey},
            new uint[] {204, LovePlusLoverStatisticsState.QuizCorrectCountKey},
            new uint[] {186, LovePlusLoverStatisticsState.ContactKey},
            new uint[] {220, LovePlusLoverStatisticsState.MiniGameKey+1} })
        {
            var state = Drop(Fresh(), row[1]); var before = Snapshot(state);
            Need(!new LovePlusLoverStatisticsState(state).TryRead(row[0], 0, out _), "Missing statistics selector became known zero: " + row[0]);
            Need(before == Snapshot(state), "Statistics read repaired missing history.");
        }
        foreach (var key in new[] { LovePlusLoverStatisticsState.ClockCounterA4Key, LovePlusLoverStatisticsState.ClockCounterE0Key,
            LovePlusLoverStatisticsState.ClockCounterF4Key, LovePlusLoverStatisticsState.ContactDaysKey, LovePlusLoverStatisticsState.ContactKindKey, LovePlusLoverStatisticsState.ContactOccurredKey })
        {
            var state = Drop(Fresh(), key);
            Need(!new LovePlusLoverStatisticsState(state).TryReadClockFeelingOwners(out _, out _, out _, out _, out _), "Partial feeling inputs became complete.");
        }
        foreach (var key in new[] { Invitation + 1, Invitation + 2 })
        {
            var state = Drop(Fresh(), key); var owner = new LovePlusLoverStatisticsState(state);
            Need(key == Invitation + 1 ? !owner.TryReadCallingDateClock(out _) : !owner.TryReadCallingDatePreviousClock(out _), "Missing invitation scalar became zero.");
        }
        for (var i = 0; i < 3; i++)
        {
            var state = Drop(Fresh(), LovePlusLoverStatisticsState.ClockTotalsKnownKey + 1 + (uint)i * 2);
            Need(!new LovePlusLoverStatisticsState(state).TryReadClockTotal(new[] {0x10,0x7c,0xcc}[i], out _), "Missing total clock became zero.");
        }
        foreach (var key in new[] { LovePlusLoverStatisticsState.LoginCountKey, LovePlusLoverStatisticsState.LoginClockLowKey, LovePlusLoverStatisticsState.LoginClockHighKey })
        {
            var state = Drop(Fresh(), key); var before = Snapshot(state); var owner = new LovePlusLoverStatisticsState(state);
            Need(!owner.TryReadLogin(out _, out _) && !owner.TryObserveLogin(Now, out _) && before == Snapshot(state), "Partial login date/count was invented.");
        }
        for (uint i = 1; i <= 2; i++)
        {
            var state = Drop(Fresh(), LovePlusLoverStatisticsState.AttendanceKnownKey + i);
            Need(!new LovePlusLoverStatisticsState(state).TryReadAttendance(i == 1 ? 8u : 7u, out _), "Missing attendance became zero.");
        }
        foreach (var key in new[] { LovePlusLoverStatisticsState.AvailabilityKey + 1185, LovePlusLoverStatisticsState.AvailabilityKey + 1193 })
        {
            var state = Drop(Fresh(), key); var owner = new LovePlusLoverStatisticsState(state);
            Need(key == LovePlusLoverStatisticsState.AvailabilityKey + 1185 ? !owner.TryReadCallingNameCount(out _) : !owner.TryReadMeetingMailAccepted(out _), "Missing conversation/mail scalar became zero.");
        }
        foreach (var previous in new[] { LovePlusLoverStatisticsState.DeclinedInvitationPreviousE0Key, LovePlusLoverStatisticsState.CancelledCallPreviousF4Key })
        {
            var state = Fresh(); state.WriteNativeValue(previous + 1, 1);
            var owner = new LovePlusLoverStatisticsState(state);
            Need(previous == LovePlusLoverStatisticsState.DeclinedInvitationPreviousE0Key ? !owner.TryReadDeclinedInvitationPreviousClock(out _) :
                !owner.TryReadCancelledCallPreviousClock(out _), "Missing previous phone clock became zero.");
        }
    }
    private static void VerifyMutations()
    {
        foreach (var key in new[] { Invitation + 1, LovePlusLoverStatisticsState.ClockTotalsKnownKey + 1,
            LovePlusLoverStatisticsState.ClockCounterA4Key, LovePlusLoverStatisticsState.ClockCounterB8Key })
        {
            var state = Drop(Fresh(), key); new LovePlusLoverStatisticsState(state).TryAdvanceClockCounters(2);
            Need(!state.TryReadNativeValue(key, out _), "Clock addition invented an unknown current.");
        }
        {
            var state = Fresh(); state.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey + 5, uint.MaxValue);
            Reject<FormatException>(state, () => new LovePlusLoverStatisticsState(state).TryAdvanceClockCounters(2));
        }
        foreach (var key in new[] { LovePlusLoverStatisticsState.CallingDateCountKey, LovePlusLoverStatisticsState.QuizCountKey,
            LovePlusLoverStatisticsState.QuizCorrectCountKey, LovePlusLoverStatisticsState.MiniGameKey, LovePlusLoverStatisticsState.ContactKey })
        {
            var state = Drop(Fresh(), key); var owner = new LovePlusLoverStatisticsState(state);
            if (key == LovePlusLoverStatisticsState.CallingDateCountKey) owner.TryRecordCallingDate();
            else if (key == LovePlusLoverStatisticsState.QuizCountKey) owner.TryBeginQuiz();
            else if (key == LovePlusLoverStatisticsState.QuizCorrectCountKey) owner.CompleteQuizScene(true, true);
            else if (key == LovePlusLoverStatisticsState.MiniGameKey) owner.TryCompleteMiniGame(0, false);
            else owner.TryRecordContactAtSpot(1);
            Need(!state.TryReadNativeValue(key, out _), "Additive statistic fabricated a missing total.");
        }
        foreach (var key in new[] { LovePlusLoverStatisticsState.ContactDaysKey, LovePlusLoverStatisticsState.ContactOccurredKey })
        {
            var state = Drop(Fresh(), key);
            Reject<NotSupportedException>(state, () => new LovePlusLoverStatisticsState(state).TryAdvanceContactDay(1));
        }
        for (uint field = 1; field <= 6; field++)
        {
            var state = Fresh(); state.WriteNativeValue(LovePlusLoverStatisticsState.AttendanceKnownKey, 63);
            state = Drop(state, LovePlusLoverStatisticsState.AttendanceKnownKey + field);
            Reject<NotSupportedException>(state, () => new LovePlusLoverStatisticsState(state).AdvanceRtcAttendance(1));
        }
        {
            var state = Drop(Fresh(), LovePlusLoverStatisticsState.MaximumAbsentDaysKey); var owner = new LovePlusLoverStatisticsState(state);
            Reject<NotSupportedException>(state, () => owner.ApplyApplicationAbsence(2, true));
            owner.ApplyApplicationAbsence(70000, true);
            Need(state.ReadNativeValue(LovePlusLoverStatisticsState.MaximumAbsentDaysKey) == unchecked((ushort)70000), "An exact overwrite failed to establish the maximum's narrowed value.");
        }
        for (uint row = 0; row < 20; row++)
        {
            var state = Drop(Fresh(), LovePlusLoverStatisticsState.QuizHistoryKey + row); var owner = new LovePlusLoverStatisticsState(state);
            Reject<NotSupportedException>(state, () => owner.ContainsQuizQuestion(7));
            var quiz = new LovePlusLoverQuizSession(); quiz.Initialize(0); quiz.SetCategory(9);
            Reject<NotSupportedException>(state, () => quiz.Show(state, null, new LovePlusLoverQuizCatalog()));
            Need(!quiz.HasQuestion, "Incomplete question history published a live quiz.");
            if (row < 19) Reject<NotSupportedException>(state, () => owner.RecordQuizQuestion(7));
            else { owner.RecordQuizQuestion(7); Need(owner.ContainsQuizQuestion(7), "Actual quiz shift failed to overwrite missing tail."); }
        }
        {
            var state = Drop(Fresh(), Invitation + 1); var owner = new LovePlusLoverStatisticsState(state);
            state.WriteNativeValue(Invitation + 2, 71); owner.TryRecordCallingDate();
            Need(owner.TryReadCallingDateClock(out var current) && current == 0 && !owner.TryReadCallingDatePreviousClock(out _) &&
                state.ReadNativeValue(Invitation + 2) == 71, "Actual reset invented an unknown prior current.");
        }
        foreach (var declined in new[] { false, true })
        {
            var key = declined ? LovePlusLoverStatisticsState.ClockCounterE0Key : LovePlusLoverStatisticsState.ClockCounterF4Key;
            var state = Drop(Fresh(), key); var owner = new LovePlusLoverStatisticsState(state);
            if (declined) owner.RecordDeclinedIncomingInvitation(); else owner.RecordCancelledDateCall();
            Need(state.ReadNativeValue(key) == 0 && (declined ? !owner.TryReadDeclinedInvitationPreviousClock(out _) :
                !owner.TryReadCancelledCallPreviousClock(out _)), "Actual phone reset fabricated its previous value.");
        }
    }
    private static void VerifyQuizRecords()
    {
        const uint known = LovePlusLoverStatisticsState.AvailabilityKey + 1280;
        {
            var state = Drop(Fresh(), LovePlusLoverStatisticsState.CostumeViewCountKey);
            var before = Snapshot(state); new LovePlusLoverStatisticsState(state).RecordCostumeView();
            Need(before == Snapshot(state), "Costume display invented the missing historical total.");
        }
        foreach (var key in new[] {known, known + 1, known + 2, known + 3, known + 4})
        {
            var state = Drop(Fresh(), key); var owner = new LovePlusLoverStatisticsState(state);
            var before = Snapshot(state);
            Need(key == known + 1 ? !owner.TryReadQuizPreviousCount(out _) : !owner.TryReadLastQuizClock(out _),
                "Partial Quiz clock/previous count became a known zero.");
            Need(before == Snapshot(state), "Quiz read repaired unknown history.");
            owner.RecordQuizClock(Now);
            Need(owner.TryReadLastQuizClock(out var clock) && clock.year == 2026 && clock.month == 10 && clock.day == 30,
                "An actual complete Quiz clock write did not establish its own record.");
            if (key == known || key == known + 1) Need(!owner.TryReadQuizPreviousCount(out _),
                "A Quiz clock write invented the unrelated previous count.");
        }
        {
            var state = Drop(Fresh(), LovePlusLoverStatisticsState.QuizCountKey);
            var owner = new LovePlusLoverStatisticsState(state);
            Need(!owner.TryBeginQuiz() && !owner.TryReadQuizPreviousCount(out _) &&
                !state.TryReadNativeValue(LovePlusLoverStatisticsState.QuizCountKey, out _),
                "Missing Quiz current count was copied as a known previous zero.");
        }
    }
    private static void VerifyReturnClocks()
    {
        foreach (var family in new[] {0,1,2}) foreach (var missing in new[] {0,1})
        {
            var state = new ScenarioGameState();
            var known = family == 2 ? LovePlusLoverTravelReturn.PlayerClockKnownKey : LovePlusLoverTravelReturn.MailClockKnownKey;
            var value = family == 2 ? LovePlusLoverTravelReturn.PlayerClockValueKey : family == 1 ?
                LovePlusLoverTravelReturn.MailAlternateClockKey : LovePlusLoverTravelReturn.MailNormalClockKey;
            state.WriteNativeValue(known, family == 1 ? 2u : 1u); state.WriteNativeValue(value + (uint)missing, 0);
            var before = Snapshot(state);
            Need(family == 2 ? !LovePlusLoverTravelReturn.TryReadPlayerClock(state, out _) :
                !LovePlusLoverTravelReturn.TryReadMailClock(state, family == 1, out _), "Missing half of return clock became Epoch.");
            Need(before == Snapshot(state), "Return clock read filled a missing half.");
        }
    }
    private static void VerifyNative(string root)
    {
        LovePlus.Scenario.Editor.LoverAttendanceSmokeTest.RunAll(root);
        LovePlus.Scenario.Editor.LoverLoginClockSmokeTest.RunAll(root);
        checks += LovePlus.Scenario.Editor.LoverTravelReturnSmokeTest.Verify(root);
        var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_invitation_clock_native.json")));
        foreach (var row in proof["advance"])
        {
            var state = Fresh(); state.WriteNativeValue(Invitation + 1, (uint)row[0]);
            var owner = new LovePlusLoverStatisticsState(state); owner.TryAdvanceClockCounters((uint)row[1]);
            Need(owner.TryReadCallingDateClock(out var current) && current == (uint)row[2] &&
                owner.TryReadCallingDatePreviousClock(out var previous) && previous == (uint)row[3], "Original invitation clock addition changed.");
        }
        foreach (var row in proof["reset"].Where(row => (int)row[2] == 0))
        {
            var state = Fresh(); state.WriteNativeValue(Invitation + 1, (uint)row[0]);
            state.WriteNativeValue(LovePlusLoverStatisticsState.CallingDateCountKey, (uint)row[1]);
            var owner = new LovePlusLoverStatisticsState(state); owner.TryRecordCallingDate();
            Need(owner.TryReadCallingDateClock(out var current) && current == (uint)row[3] &&
                owner.TryReadCallingDatePreviousClock(out var previous) && previous == (uint)row[4] &&
                state.ReadNativeValue(LovePlusLoverStatisticsState.CallingDateCountKey) == (uint)row[5], "Original1081 count/reset changed.");
        }
    }
}
