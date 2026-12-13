using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public static class LoverTelephoneCompatibilityHarness
{
    private const uint Key = 0x4c500020, Parent = 0x4c500000;
    private static readonly DateTime Now = new DateTime(2012, 4, 15, 10, 23, 45, 678);
    private static int checks;
    public static void Run(string root, bool native)
    {
        if (!native)
        {
            var resources = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_SCHEDULED_RESOURCES") ?? Path.Combine(root, "build/scheduled-dialogue");
            LovePlusTitleNativeDocument.PrepareResourceData(File.ReadAllText(Path.Combine(resources, "TitleNative.json")));
            var field = typeof(LovePlusLoverCalendar).GetField("supplement", BindingFlags.Static | BindingFlags.NonPublic);
            field.SetValue(null, JsonConvert.DeserializeObject(File.ReadAllText(Path.Combine(resources, "LoverCalendarNative.json")), field.FieldType));
        }
        if (native) { VerifyConstructorAndSelector(root); VerifyDaily(root); VerifyParent(root); VerifyNormalPolling(); }
        else { VerifyInitialization(); VerifyMissingFields(); VerifyParentFields(); VerifyPolling(); }
        Console.WriteLine("INCOMING_" + (native ? "NATIVE" : "PARTIAL") + " checks=" + checks);
    }
    private static ScenarioGameState Fresh()
    { var state = new ScenarioGameState(); new LovePlusLoverDateParentReturn(state).InitializeNewSave(); return state; }
    private static LovePlusProgressionState Progression(int girl = 0)
    {
        var p = new LovePlusProgressionState(); p.LoverMode.CompleteConfession(girl, p.Relationship((uint)girl),
            new LovePlusOriginalCalendarDate(2012, 4, 8, LovePlusOriginalCalendarDateSeed.Id)); return p;
    }
    private static void VerifyInitialization()
    {
        foreach (var key in Enumerable.Range(0, 14).Select(i => Key + (uint)i))
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(key, 0); var before = Snapshot(state);
            Reject(() => new LovePlusLoverIncomingTelephoneState(state).InitializeNewSave());
            Need(before == Snapshot(state), "Incoming constructor erased a zero residual.");
            Reject(() => new LovePlusLoverDateParentReturn(state).InitializeNewSave());
            Need(before == Snapshot(state), "Parent constructor wrote flags before checking its incoming child.");
        }
        for (uint offset = 0; offset < 10; offset++)
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(Parent + offset, 0); var before = Snapshot(state);
            Reject(() => new LovePlusLoverDateParentReturn(state).InitializeNewSave());
            Need(before == Snapshot(state), "Parent constructor erased a zero residual.");
        }
    }
    private static void VerifyMissingFields()
    {
        for (uint offset = 1; offset < 14; offset++)
        {
            var state = Without(Fresh(), Key + offset); var owner = new LovePlusLoverIncomingTelephoneState(state); var before = Snapshot(state);
            if (offset <= 3)
                Need(!owner.TryRead(out var clock, out var last) && clock == default(DateTime) && last == 0, "Missing incoming clock/followup became known zero or leaked out values.");
            else if (offset <= 10)
            {
                Need(!owner.TryReadDailyCounters(out var first, out var second, out var counts) && first == 0 && second == 0 && counts == null, "Missing counter became a complete bank.");
                Reject(() => owner.RecordInvitationAttempt(2, true));
                Reject(() => owner.AdvanceRealTimeDay(1, new LovePlusLoverAppointmentState(), Now));
                Reject(() => owner.AdvanceSkipDay(1, 0, 255));
            }
            else if (offset == 11)
                Need(!owner.TryReadPreviousMorningProcessed(out var value) && value == 0, "Missing previous morning became unprocessed.");
            else
            {
                Need(!owner.TryReadInvitationMisses(out var first, out var second) && first == 0 && second == 0, "Missing miss counter became zero.");
                Reject(() => owner.RecordInvitationAttempt(1, false)); Reject(() => owner.RecordInvitationAttempt(2, true));
            }
            Need(before == Snapshot(state) && !RoundTrip(state).TryReadNativeValue(Key + offset, out _), "Missing incoming history was written, reset, or reconstructed by save.");
        }
        for (uint offset = 3; offset < 14; offset++)
        {
            var state = Fresh(); state.WriteNativeValue(Key + offset, 256); var owner = new LovePlusLoverIncomingTelephoneState(state); var before = Snapshot(state);
            if (offset == 3) RejectFormat(() => owner.TryRead(out _, out _));
            else if (offset <= 10) RejectFormat(() => owner.TryReadDailyCounters(out _, out _, out _));
            else if (offset == 11) RejectFormat(() => owner.TryReadPreviousMorningProcessed(out _));
            else RejectFormat(() => owner.TryReadInvitationMisses(out _, out _));
            Need(before == Snapshot(state), "Invalid counter was normalized into history.");
        }
        var missing = new ScenarioGameState(); var observed = new LovePlusLoverIncomingTelephoneState(missing);
        observed.ObserveClock(Now); Need(!observed.TryRead(out _, out _), "Clock observation fabricated last followup.");
        observed.ObserveLastFollowup(19); Need(observed.TryRead(out var time, out var kind) && time == Now && kind == 19 &&
            !observed.TryReadDailyCounters(out _, out _, out _) && !observed.TryReadInvitationMisses(out _, out _), "Actual observation initialized unrelated fields.");
        foreach (var clock in new[] { new DateTime(2000, 1, 1), Now, new DateTime(9999, 12, 31, 23, 59, 59, 999) })
        { observed.ObserveClock(clock); Need(observed.TryRead(out time, out _) && time == clock, "Integer millisecond clock roundtrip differs."); }
        missing.WriteNativeValue(Key + 1, uint.MaxValue); missing.WriteNativeValue(Key + 2, uint.MaxValue);
        RejectFormat(() => observed.TryRead(out _, out _));
    }
    private static void VerifyParentFields()
    {
        foreach (var offset in new uint[] { 4, 5, 6 })
        {
            var state = Without(Fresh(), Parent + offset); var owner = new LovePlusLoverDateParentReturn(state); var before = Snapshot(state);
            Need(!owner.TryReadRecentCall(out var priority, out var clock) && priority == 0 && clock == 0, "Missing recent call became known zero.");
            if (offset == 4)
            {
                Reject(() => owner.CloseTelephone(new LovePlusLoverDateParentReturn.TelephoneManager { state_44 = 3, incoming_47 = 2, clock = 123 }));
                Need(before == Snapshot(state), "Close wrote date flags before detecting partial priority history.");
            }
            else
            {
                owner.CloseTelephone(new LovePlusLoverDateParentReturn.TelephoneManager { state_44 = 3, incoming_47 = 2, clock = 123 });
                Need(owner.TryReadRecentCall(out priority, out clock) && priority == 5 && clock == 123,
                    "Actual higher-priority close unnecessarily required its old clock or failed to establish the current call.");
                before = Snapshot(state);
            }
            owner.CloseIncoming(new LovePlusLoverDateParentReturn.TelephoneManager { state_44 = 3, incoming_47 = 6 });
            Need(before == Snapshot(state), "Zero-priority call unnecessarily required recent-call history.");
        }
        {
            var state = Fresh(); var owner = new LovePlusLoverDateParentReturn(state); owner.ObserveRecentCall(10, 1234);
            state = Without(state, Parent + 5); owner = new LovePlusLoverDateParentReturn(state); var before = Snapshot(state);
            owner.CloseIncoming(new LovePlusLoverDateParentReturn.TelephoneManager { state_44 = 3, incoming_47 = 2, clock = 5678 });
            Need(before == Snapshot(state) && !owner.TryReadRecentCall(out _, out _), "Lower-priority close filled a missing old clock or replaced the prior actual priority.");
        }
        var bandState = Without(Fresh(), Parent + 8); var record = new LovePlusLoverDateParentReturn(bandState);
        Need(!record.TryReadTimeBand(out var band) && band == 0, "Missing telephone band became zero.");
        for (var bit = 0; bit < 64; bit++)
        {
            var word = (uint)(bit / 32); var mask = 1u << (bit % 32); var state = Without(Fresh(), Parent + word);
            var flags = new LovePlusLoverDateParentReturn(state); var before = Snapshot(state);
            Need(!flags.TryReadFlag(bit, out var value) && !value && Snapshot(state) == before, "Missing flags became a known false word.");
            flags.SetFlag(bit, 1); state = RoundTrip(state); flags = new LovePlusLoverDateParentReturn(state);
            Need(flags.TryReadFlag(bit, out value) && value && state.ReadNativeValue(Parent + 2 + word) == mask, "Actual flag observation established siblings.");
            var sibling = bit ^ 1; Need(!flags.TryReadFlag(sibling, out _), "Missing sibling flag became known after one write.");
            state = new ScenarioGameState(); state.WriteNativeValue(Parent + word, uint.MaxValue); flags = new LovePlusLoverDateParentReturn(state);
            Need(!flags.TryReadFlag(bit, out value) && !value, "Unmarked raw flag leaked a positive result.");
            flags.SetFlag(bit, 0);
            Need(state.ReadNativeValue(Parent + word) == (uint.MaxValue & ~mask) && state.ReadNativeValue(Parent + 2 + word) == mask, "Observation erased raw siblings or invented their knownness.");
        }
    }
    private static void VerifyPolling()
    {
        foreach (var offset in new uint[] { 1, 2, 3 })
        {
            var state = Fresh(); new LovePlusLoverIncomingTelephoneState(state).ObserveClock(Now);
            state = Without(state, Key + offset); var manager = LovePlusLoverTelephoneManagerSession.For(state); var p = Progression();
            var before = Snapshot(state); var transient = ManagerSnapshot(manager);
            Reject(() => manager.PollDateFollowup(state, p.LoverMode, Now, 100, false));
            Need(before == Snapshot(state) && transient == ManagerSnapshot(manager), "Partial incoming clock advanced timer, RNG or flags.");
        }
        // Unused missing banks must not disable a supported earlier branch.
        var unused = Without(Fresh(), Key + 11); var unusedOwner = new LovePlusLoverIncomingTelephoneState(unused); unusedOwner.ObserveClock(Now);
        Need(LovePlusLoverTelephoneManagerSession.For(unused).PollDateFollowup(unused, Progression().LoverMode, Now, 100, false), "Date followup required unrelated previous-morning history.");
        {
            var state = Without(Fresh(), Parent + 8); new LovePlusLoverIncomingTelephoneState(state).ObserveClock(Now.AddMinutes(-1));
            var manager = LovePlusLoverTelephoneManagerSession.For(state); var p = Progression();
            Set(manager, "incomingTimerStarted", true); Set(manager, "incomingTimerSeeded", true); Set(manager, "incomingLastMonotonic", 100d); Set(manager, "incomingPollSeconds", 1d);
            var before = Snapshot(state); var transient = ManagerSnapshot(manager);
            var calendar = new LovePlusLoverCalendar(LovePlusPlayerProfile.CreateDefault(), p.ProfileConfessionDate, 0);
            Reject(() => manager.PollIncoming(state, p.LoverMode, LovePlusLoverDayState.CreateFresh(Now), calendar, Now, 102, false));
            Need(before == Snapshot(state) && transient == ManagerSnapshot(manager), "Missing last-call band escaped the public poll rollback boundary.");
        }
        {
            var state = Without(Fresh(), Key + 12); var owner = new LovePlusLoverIncomingTelephoneState(state);
            var now = Enumerable.Range(0, 24).Select(h => Now.Date.AddHours(h)).First(t => LovePlusLoverTelephoneRules.IsIncomingTimeAllowed(2, LovePlusLoverTelephoneRules.TimeBandForHour(t.Hour)));
            owner.ObserveClock(now); var manager = LovePlusLoverTelephoneManagerSession.For(state);
            // Explicit expired manager input: the first poll must seed RNG
            // before reaching its missing counter. That draw must roll back.
            manager.ApplyReturnedManager(new LovePlusLoverDateParentReturn.TelephoneManager { state_44 = 3, incoming_47 = 2 });
            var before = Snapshot(state); var transient = ManagerSnapshot(manager);
            Reject(() => manager.PollDateFollowup(state, Progression().LoverMode, now, 100, false));
            Need(before == Snapshot(state) && transient == ManagerSnapshot(manager), "First-poll timeout retained its RNG seed or transient timer after failure.");
        }
        foreach (var invalid in new[] { false, true })
        {
            var state = Fresh(); var owner = new LovePlusLoverIncomingTelephoneState(state); owner.ObserveClock(Now.AddMinutes(-1));
            state.WriteNativeValue(LovePlusLoverStatisticsState.ClockCounterB8AvailableKey, 1); state.WriteNativeValue(LovePlusLoverStatisticsState.ClockCounterB8Key, 3);
            if (invalid) state.WriteNativeValue(Key + 4, 256); else state = Without(state, Key + 4);
            var p = Progression(); var manager = LovePlusLoverTelephoneManagerSession.For(state);
            Set(manager, "incomingTimerStarted", true); Set(manager, "incomingTimerSeeded", true); Set(manager, "incomingLastMonotonic", 100d); Set(manager, "incomingPollSeconds", 1d);
            var before = Snapshot(state); var transient = ManagerSnapshot(manager);
            Func<byte> candidate = () => LovePlusLoverIncomingInvitationRules.CanInviteDate(state, p.LoverMode, Now, _ => false, (_, __) => false) ? (byte)2 : (byte)0;
            Reject(() => Poll(manager, state, p.LoverMode, Now, 102, candidate, null));
            Need(before == Snapshot(state) && transient == ManagerSnapshot(manager), "Lazy candidate failure retained its clock/timer/flag mutations.");
            state.WriteNativeValue(Key + 4, 1);
            Need(Poll(manager, state, p.LoverMode, Now, 102, candidate, null) && !manager.IsRinging, "A repaired legitimate candidate could not retry.");
        }
        {
            var state = Without(Fresh(), Parent + 1); var owner = new LovePlusLoverIncomingTelephoneState(state); owner.ObserveClock(Now.AddMinutes(-1));
            var manager = LovePlusLoverTelephoneManagerSession.For(state); var p = Progression();
            Set(manager, "incomingTimerStarted", true); Set(manager, "incomingTimerSeeded", true); Set(manager, "incomingLastMonotonic", 100d); Set(manager, "incomingPollSeconds", 125d);
            var before = Snapshot(state); var transient = ManagerSnapshot(manager);
            Reject(() => Poll(manager, state, p.LoverMode, Now, 106, null, () => owner.SelectDateFollowup(p.LoverMode.Appointments, 0)));
            Need(before == Snapshot(state) && transient == ManagerSnapshot(manager), "Minute-boundary partial flag failure advanced the timer.");
        }
        {
            var state = Fresh(); var p = Progression(); var owner = new LovePlusLoverIncomingTelephoneState(state);
            var now = Enumerable.Range(0, 24).Select(h => Now.Date.AddHours(h)).First(t => LovePlusLoverTelephoneRules.IsIncomingTimeAllowed(2, LovePlusLoverTelephoneRules.TimeBandForHour(t.Hour)));
            owner.ObserveClock(now); var manager = LovePlusLoverTelephoneManagerSession.For(state);
            Set(manager, "incomingTimerStarted", true); Set(manager, "incomingTimerSeeded", true); Set(manager, "incomingLastMonotonic", 100d); Set(manager, "incomingPollSeconds", 1d);
            Need(Poll(manager, state, p.LoverMode, now, 102, () => 2, null) && manager.IsRinging, "Explicit candidate did not enter the real ring lifecycle.");
            manager.PollDateFollowup(state, p.LoverMode, now, 103, false);
            state.RestoreSnapshot(Without(state, Key + 12).CaptureSnapshot()); var before = Snapshot(state); var transient = ManagerSnapshot(manager);
            Reject(() => manager.PollDateFollowup(state, p.LoverMode, now, 124, false));
            Need(before == Snapshot(state) && transient == ManagerSnapshot(manager), "Timeout consumed ring/counters before detecting missing invitation history.");
            owner.ObserveInvitationMisses(0, 0);
            Need(manager.PollDateFollowup(state, p.LoverMode, now, 124, false) && !manager.IsRinging, "Actual timeout could not retry after its missing history was supplied.");
        }
    }
    private static void VerifyConstructorAndSelector(string root)
    {
        var doc = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_incoming_native.json"))); var fresh = Fresh(); var owner = new LovePlusLoverIncomingTelephoneState(fresh);
        Need(owner.TryRead(out var clock, out var last) && LovePlusLoverTelephoneManagerSession.NativeClock(clock) == (ulong)doc["initial"]["clock"] && last == (byte)doc["initial"]["last"], "Original5d5ebc clock/last constructor differs.");
        Need(owner.TryReadDailyCounters(out var first, out var second, out var counts) && new[] { first, second }.SequenceEqual(doc["initial"]["cooldowns"].Values<byte>()) && counts.SequenceEqual(doc["initial"]["counts"].Values<byte>()), "Original5d5ebc counters differ.");
        Need(owner.TryReadInvitationMisses(out first, out second) && new[] { first, second }.SequenceEqual(doc["initial"]["misses"].Values<byte>()), "Original5d5ebc miss constructor differs.");
        foreach (var row in doc["selector"])
        {
            var state = Fresh(); var record = new LovePlusLoverDateParentReturn(state); ulong flags = 0;
            var bits = new[] { 25, 26, 28, 29, 30, 31 }; for (var i = 0; i < 6; i++) if (((uint)row[3] & 1u << i) != 0) flags |= 1UL << bits[i];
            record.ObserveFlags((uint)flags, (uint)(flags >> 32));
            var snapshot = new LovePlusLoverAppointmentState().CaptureSnapshot(); snapshot.records[0].status = (byte)row[0]; snapshot.records[1].status = (byte)row[1];
            for (var slot = 0; slot < 2; slot++) if (snapshot.records[slot].status != 0)
            { snapshot.records[slot].date = Now.ToString("O"); snapshot.records[slot].native_empty_date_known=false; snapshot.records[slot].spot = 201; }
            Need(new LovePlusLoverIncomingTelephoneState(state).SelectDateFollowup(LovePlusLoverAppointmentState.Restore(snapshot), (byte)row[2]) == (byte)row[4], "Original5d7444 selector differs.");
        }
    }
    private static void VerifyDaily(string root)
    {
        foreach (var row in JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_telephone_daily_native.json")))["rows"])
        {
            var state = Fresh(); var owner = new LovePlusLoverIncomingTelephoneState(state); var record = new LovePlusLoverDateParentReturn(state); record.ObserveFlags(uint.MaxValue, uint.MaxValue);
            owner.ObserveDailyCounters((byte)row[1], (byte)(255 - (int)row[1]), new byte[] { (byte)row[1], 0, 1, 7, 255 });
            var now = new DateTime(2024, 4, 15, 12, 0, 0); var snapshot = new LovePlusLoverAppointmentState().CaptureSnapshot();
            snapshot.records[3].status = (byte)row[2]; snapshot.records[3].spot = 201; snapshot.records[3].date = now.AddDays(-(int)row[3]).ToString("O"); snapshot.records[3].native_empty_date_known=false;
            owner.AdvanceRealTimeDay((uint)row[0], LovePlusLoverAppointmentState.Restore(snapshot), now);
            CheckFlags(record, (ulong)row[4]); Need(record.TryReadTimeBand(out var band) && band == (uint)row[5], "Original daily band differs.");
            CheckCounters(new LovePlusLoverIncomingTelephoneState(RoundTrip(state)), row[6], row[7]);
        }
        foreach (var row in JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/skip_telephone_daily_native.json")))["rows"])
        {
            var state = Fresh(); var owner = new LovePlusLoverIncomingTelephoneState(state); var record = new LovePlusLoverDateParentReturn(state); record.ObserveFlags(uint.MaxValue, uint.MaxValue);
            owner.ObserveDailyCounters((byte)row["count"], (byte)(255 - (int)row["count"]), new byte[] { (byte)row["count"], 0, 1, 7, 255 });
            Need(owner.AdvanceSkipDay((uint)row["days"], (byte)row["weekday"], (byte)row["byte79"]) == (byte)row["after79"], "Original Skip byte79 differs.");
            CheckFlags(record, (ulong)row["flags"]); CheckCounters(owner, row["counters"], row["counts"]);
        }
        foreach (var row in JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_incoming_invitation_cooldown_native.json")))["rows"])
        {
            var state = Fresh(); var snapshot = state.CaptureSnapshot(); snapshot.random_state_words = (uint[])typeof(ScenarioRandomStream).GetProperty("StateWords", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(new ScenarioRandomStream((uint)row[3])); state.RestoreSnapshot(snapshot);
            var owner = new LovePlusLoverIncomingTelephoneState(state); owner.ObserveDailyCounters(10, 20, new byte[5]); owner.ObserveInvitationMisses((byte)row[2], (byte)row[2]);
            owner.RecordInvitationAttempt((byte)row[0], (bool)row[1]);
            Need(owner.TryReadDailyCounters(out var first, out var second, out _) && owner.TryReadInvitationMisses(out var misses1, out var misses2) &&
                new[] { first, second, misses1, misses2 }.SequenceEqual(row[4].Values<byte>()), "Original acceptance/miss wrap/cooldown RNG differs.");
        }
        Console.WriteLine("INCOMING_NATIVE selector=2560 rtm_daily=448 skip_daily=420 invitation_attempts=120");
    }
    private static void VerifyParent(string root)
    {
        var doc = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_parent_return_native.json")));
        foreach (var row in doc["closures"])
        {
            var state = Fresh(); var record = new LovePlusLoverDateParentReturn(state); record.ObserveFlags((uint)row["bank"], (uint)row["bank"]); record.ObserveRecentCall((byte)row["before_priority"], 123456789);
            var result = record.CloseTelephone(new LovePlusLoverDateParentReturn.TelephoneManager { state_44 = (byte)row["status"], incoming_47 = (byte)row["incoming"], condition_45 = (byte)row["condition"], outgoing_46 = 7, clock = 387808496789 });
            CheckParent(record, result, row["after"]);
        }
        foreach (var row in doc["writes"].Where(row => (bool)row["present"]))
        {
            var state = Fresh(); var record = new LovePlusLoverDateParentReturn(state); record.ObserveFlags((uint)row["bank"], (uint)row["bank"]);
            record.SetFlag((int)row["index"], (uint)row["value"]);
            CheckFlags(record, (uint)row["flags"][0] | (ulong)(uint)row["flags"][1] << 32);
        }
        foreach (var row in doc["returns"])
        {
            var state = Fresh(); var record = new LovePlusLoverDateParentReturn(state); record.ObserveFlags((uint)row["bank"], (uint)row["bank"]); record.ObserveRecentCall(0, 123456789);
            var result = record.CompleteDate(new LovePlusLoverDateParentReturn.TelephoneManager { state_44 = (byte)row["status"], incoming_47 = 4, condition_45 = 2, outgoing_46 = 7, clock = 387808496789 },
                (int)row["date_flags"][0], (int)row["date_flags"][1], (int)row["date_flags"][2], (uint)row["grade"]);
            CheckParent(record, result, row["after"]);
        }
        Console.WriteLine("TELEPHONE_PARENT_NATIVE closures=3240 date_returns=240 flag_writes=96");
    }
    private static void VerifyNormalPolling()
    {
        var ticks = new[] { 0d, .25d, 60.5d, 601.75d, 602d, 622.5d, 1200d, 1800d };
        foreach (var girl in new[] { 0, 1, 2 })
        foreach (var candidate in new byte[] { 0, 1, 2, 17, 24 })
        {
            var guardedState = Fresh(); var baselineState = Fresh();
            var guarded = LovePlusLoverTelephoneManagerSession.For(guardedState); var baseline = LovePlusLoverTelephoneManagerSession.For(baselineState);
            var lover = Progression(girl).LoverMode;
            for (var tick = 0; tick < ticks.Length; tick++)
            {
                var now = Now.AddSeconds(ticks[tick]);
                var left = Poll(guarded, guardedState, lover, now, ticks[tick], () => candidate, () => candidate);
                var right = Poll(baseline, baselineState, lover, now, ticks[tick], () => candidate, () => candidate, true);
                Need(left == right && Snapshot(guardedState) == Snapshot(baselineState) && ManagerSnapshot(guarded) == ManagerSnapshot(baseline),
                    "Successful poll checkpoint changed actual flags, clock, RNG, ring or counters.");
            }
        }
        Console.WriteLine("INCOMING_NORMAL_POLL transcripts=15 ticks=120");
    }
    private static void CheckParent(LovePlusLoverDateParentReturn record, LovePlusLoverDateParentReturn.TelephoneManager manager, JToken expected)
    {
        CheckFlags(record, (uint)expected["flags"][0] | (ulong)(uint)expected["flags"][1] << 32);
        Need(record.TryReadRecentCall(out var priority, out var clock) && priority == (byte)expected["priority"] && clock == (ulong)expected["clock"] &&
            new[] { manager.state_44, manager.condition_45, manager.outgoing_46, manager.incoming_47 }.SequenceEqual(expected["manager"].Values<byte>()), "Original close/return manager, priority or clock differs.");
    }
    private static void CheckFlags(LovePlusLoverDateParentReturn record, ulong flags)
    { for (var bit = 0; bit < 64; bit++) Need(record.TryReadFlag(bit, out var value) && value == ((flags & 1UL << bit) != 0), "Original telephone flags differ."); }
    private static void CheckCounters(LovePlusLoverIncomingTelephoneState owner, JToken cooldowns, JToken counts)
    { Need(owner.TryReadDailyCounters(out var first, out var second, out var actual) && new[] { first, second }.SequenceEqual(cooldowns.Values<byte>()) && actual.SequenceEqual(counts.Values<byte>()), "Original daily counters differ."); }
    private static bool Poll(LovePlusLoverTelephoneManagerSession manager, ScenarioGameState state, LovePlusLoverModeState lover, DateTime now, double time, Func<byte> candidate, Func<byte> urgent, bool uncheckedTick = false)
    {
        try { return (bool)typeof(LovePlusLoverTelephoneManagerSession).GetMethod(uncheckedTick ? "PollIncomingUnchecked" : "PollIncomingCore", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(manager, new object[] { state, lover, now, time, false, candidate, urgent }); }
        catch (TargetInvocationException error) { throw error.InnerException; }
    }
    private static void Set(LovePlusLoverTelephoneManagerSession manager, string name, object value) => typeof(LovePlusLoverTelephoneManagerSession).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(manager, value);
    private static string ManagerSnapshot(LovePlusLoverTelephoneManagerSession manager) => JsonConvert.SerializeObject(typeof(LovePlusLoverTelephoneManagerSession).GetFields(BindingFlags.Instance | BindingFlags.NonPublic).OrderBy(f => f.Name).ToDictionary(f => f.Name, f => f.GetValue(manager)));
    private static ScenarioGameState Without(ScenarioGameState state, uint key)
    { var snapshot = state.CaptureSnapshot(); snapshot.native_values = snapshot.native_values.Where(v => v.id != key).ToArray(); return ScenarioGameState.FromSnapshot(snapshot); }
    private static ScenarioGameState RoundTrip(ScenarioGameState state) => LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 0, DateTimeOffset.UnixEpoch)))).ScenarioState;
    private static string Snapshot(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
    private static void Reject(Action action)
    { var rejected = false; try { action(); } catch (NotSupportedException) { rejected = true; } catch (InvalidOperationException) { rejected = true; } catch (FormatException) { rejected = true; } Need(rejected, "Partial incoming history was accepted."); }
    private static void RejectFormat(Action action)
    { var rejected = false; try { action(); } catch (FormatException) { rejected = true; } Need(rejected, "Invalid incoming field was accepted."); }
    private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
}
