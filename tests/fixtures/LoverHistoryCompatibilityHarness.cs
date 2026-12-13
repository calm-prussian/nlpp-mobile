using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public static class LoverHistoryCompatibilityHarness
{
    private sealed class DateInput : ILovePlusLoverDreamConditionInput
    {
        public bool Match;
        public bool TryRead(LovePlusLoverDreamField field, int index, out long value)
        { value = Match ? 1 : 0; return field == LovePlusLoverDreamField.OtherGirlHistoryOnConditionDay; }
        public bool TryWrite(LovePlusLoverDreamField field, int index, long value) => false;
    }
    private static readonly DateTime Now = new DateTime(2026, 10, 29, 18, 37, 22, 345);
    private static int checks;

    public static void Main(string[] args)
    {
        if (args[1] == "native") VerifyNative(args[0]);
        else if (args[1].StartsWith("incoming-")) LoverTelephoneCompatibilityHarness.Run(args[0], args[1] == "incoming-native");
        else if (args[1].StartsWith("stock-")) LoverStockCompatibilityHarness.Run(args[0], args[1] == "stock-native");
        else if (args[1].StartsWith("web-")) LoverWebReadCompatibilityHarness.Run(args[0], args[1] == "web-native");
        else if (args[1].StartsWith("ringtone-")) LoverRingtoneCompatibilityHarness.Run(args[0], args[1] == "ringtone-native");
        else if (args[1].StartsWith("mail-")) LoverMailCompatibilityHarness.Run(args[0], args[1] == "mail-native");
        else if (args[1].StartsWith("archive-")) LoverArchiveCompatibilityHarness.Run(args[0], args[1] == "archive-native");
        else if (args[1].StartsWith("received-")) LoverReceivedGiftCompatibilityHarness.Run(args[0], args[1] == "received-native");
        else if (args[1].StartsWith("special-")) LoverSpecialItemCompatibilityHarness.Run(args[0], args[1] == "special-native");
        else if (args[1] == "counters") LoverCounterCompatibilityHarness.Run(args[0]);
        else if (args[1] == "retrospect") LovePlus.Scenario.Editor.RetrospectSessionSmokeTest.RunAll(args[0]);
        else
        {
            VerifyClockRows();
            VerifyEventDates();
            VerifyFirstAndLatest();
            VerifyInitialization();
        }
        Console.WriteLine("LOVEPLUS_HISTORY_" + args[1].ToUpperInvariant() + "_OK" + (checks > 0 ? " checks=" + checks : string.Empty));
    }

    private static void VerifyClockRows()
    {
        foreach (var family in new[] { 0, 1, 2, 3, 4 })
        {
            var first = family == 0 ? LovePlusLoverScriptDateHistory.KnownKey + 1 :
                family == 1 ? LovePlusLoverGiftHistory.KnownMaskKey + 1 : family == 2 ? LovePlusLoverStatisticsState.DateLocationKnownMaskKey + 1 :
                family == 3 ? LovePlusLoverFashionHistory.KnownMaskKey + 1 : LovePlusLoverBeachHistory.KnownMaskKey + 1;
            var known = first - 1;
            var width = family == 2 ? 4 : 3;
            var capacity = family == 0 ? 5 : family == 2 ? 30 : 15;
            for (var missing = 0; missing < width; missing++)
            {
                var state = new ScenarioGameState();
                state.WriteNativeValue(known, 3);
                //One partial row followed by a complete zero/invalid sentinel.
                for (var word = 0; word < width; word++)
                {
                    if (word != missing) state.WriteNativeValue(first + (uint)word, 0xdec00000u + (uint)word);
                    state.WriteNativeValue(first + (uint)(width + word), word == 0 && family == 2 ? 65535u : 0u);
                    state.WriteNativeValue(first + (uint)(2 * width + word), 0x12345678);
                }
                var before = Snapshot(state);
                Need(!ReadRow(state, family, 0), "Partial date row became a known zero: " + family + "/" + missing);
                Need(ReadRow(state, family, 1), "Saved zero sentinel became unknown.");
                Need(!ReadRow(state, family, 2), "Unmarked raw row became known.");
                if (family == 1) Need(new LovePlusLoverGiftHistory(state).KnownMask == 2,
                    "Gift history exposed incomplete rows as known.");
                if (family == 3) Need(new LovePlusLoverFashionHistory(state).KnownMask == 2,
                    "Fashion history exposed incomplete rows as known.");
                if (family == 4) Need(new LovePlusLoverBeachHistory(state).KnownMask == 2,
                    "Beach history exposed incomplete rows as known.");
                Need(Snapshot(state) == before, "Reading partial history mutated the save.");
                var random = state.CaptureRandomState();
                Append(state, family);
                state = RoundTrip(state);
                Need(state.CaptureRandomState().SequenceEqual(random), "Date receipt consumed a random word.");
                Need(ReadRow(state, family, 0) && !ReadRow(state, family, 1) && ReadRow(state, family, 2) &&
                    !ReadRow(state, family, 3), "FIFO propagated a false known bit.");
                for (var word = 0; word < width; word++)
                {
                    var exists = state.TryReadNativeValue(first + (uint)(width + word), out var value);
                    Need(exists == (word != missing) && (!exists || value == 0xdec00000u + (uint)word),
                        "FIFO erased partial evidence or filled an absent word.");
                    Need(state.ReadNativeValue(first + (uint)(3 * width + word)) == 0x12345678,
                        "FIFO discarded an unmarked residual value.");
                }
                for (var n = 1; n < capacity; n++) Append(state, family);
                Need(Enumerable.Range(0, capacity).All(i => ReadRow(state, family, i)),
                    "Real new events did not replace the unknown FIFO tail.");
            }
        }
    }

    private static bool ReadRow(ScenarioGameState state, int family, int index) => family == 0 ?
        new LovePlusLoverScriptDateHistory(state).TryReadClock(index, out _) : family == 1 ?
        new LovePlusLoverGiftHistory(state).TryRead(index, out _) : family == 2 ?
        new LovePlusLoverStatisticsState(state).TryReadDateLocation(index, out _, out _) : family == 3 ?
        new LovePlusLoverFashionHistory(state).TryRead(index, out _) : new LovePlusLoverBeachHistory(state).TryRead(index, out _);

    private static void Append(ScenarioGameState state, int family)
    {
        if (family == 0) new LovePlusLoverScriptDateHistory(state).Record(Now);
        else if (family == 1) new LovePlusLoverGiftHistory(state).Append(LovePlusLoverDateStageRules.Clock.FromDateTime(Now));
        else if (family == 2) new LovePlusLoverStatisticsState(state).RecordDateLocation(201, LovePlusLoverDateStageRules.Clock.FromDateTime(Now));
        else if (family == 3) new LovePlusLoverFashionHistory(state).Append(LovePlusLoverDateStageRules.Clock.FromDateTime(Now));
        else new LovePlusLoverBeachHistory(state).Append(LovePlusLoverDateStageRules.Clock.FromDateTime(Now));
    }

    private static void VerifyEventDates()
    {
        var state = new ScenarioGameState();
        var girls = new LovePlusLoverEventDateHistory(state);
        state.WriteNativeValue(LovePlusLoverEventDateHistory.KnownMaskKey, 0xffffff);
        var globals = new LovePlusLoverGlobalEventHistory(state);
        state.WriteNativeValue(LovePlusLoverGlobalEventHistory.KnownMaskKey, 255);
        var before = Snapshot(state);
        for (uint girl = 0; girl < 3; girl++) for (uint kind = 0; kind < 8; kind++)
            Need(!girls.TryRead(girl, kind, out _), "Girl date marker invented a saved empty date.");
        for (uint kind = 0; kind < 8; kind++)
            Need(!globals.TryAge(kind, Now, out _), "Global date marker invented age -1.");
        Need(!girls.TryHasOtherGirlOn(Now, 0, out _) && Snapshot(state) == before,
            "Missing other-girl dates became a known negative condition.");
        girls.Record(1, 3, Now); globals.Record(2, Now.AddDays(-3));
        Need(girls.TryRead(1, 3, out var date) && date == Now.Date && !girls.TryRead(1, 2, out _) &&
            girls.TryHasOtherGirlOn(Now, 0, out var match) && match && globals.TryAge(2, Now, out var age) && age == 3 &&
            !globals.TryAge(3, Now, out _), "New receipt failed to establish only its own date.");
        state.WriteNativeValue(LovePlusLoverEventDateHistory.KnownMaskKey + 1, 0);
        state.WriteNativeValue(LovePlusLoverGlobalEventHistory.KnownMaskKey + 1, 0);
        Need(girls.TryRead(0, 0, out date) && date == null && globals.TryAge(0, Now, out age) && age == -1,
            "Explicit original empty dates lost their known meaning.");
    }

    private static void VerifyFirstAndLatest()
    {
        var state = new ScenarioGameState();
        var gifts = new LovePlusLoverGiftHistory(state);
        state.WriteNativeValue(LovePlusLoverGiftHistory.FirstGiftKnownKey, 1);
        Need(!gifts.TryReadFirstGift(out _), "Missing first gift became item zero.");
        var before = Snapshot(state); gifts.RecordFirstGift(4);
        Need(before == Snapshot(state), "New gift fabricated the unknown first receipt.");
        var stats = new LovePlusLoverStatisticsState(state);
        state.WriteNativeValue(LovePlusLoverStatisticsState.DateLocationKnownMaskKey, 0x80000000);
        Need(!stats.TryReadFirstDateLocation(out _), "Missing first map became map zero.");
        stats.RecordDateLocation(201, LovePlusLoverDateStageRules.Clock.FromDateTime(Now));
        Need(!stats.TryReadFirstDateLocation(out _), "New visit fabricated the unknown first map.");
        var keys = new[] { LovePlusLoverStatisticsState.DateYearKey, LovePlusLoverStatisticsState.DateMonthKey,
            LovePlusLoverStatisticsState.DateDayKey, LovePlusLoverStatisticsState.AvailabilityKey + 26,
            LovePlusLoverStatisticsState.AvailabilityKey + 27 };
        foreach (var missing in keys)
        {
            state = new ScenarioGameState();
            state.WriteNativeValue(LovePlusLoverStatisticsState.DateHistoryAvailableKey, 1);
            state.WriteNativeValue(LovePlusLoverStatisticsState.AvailabilityKey + 28, 1);
            foreach (var key in keys) if (key != missing) state.WriteNativeValue(key, 0);
            stats = new LovePlusLoverStatisticsState(state);
            Need(!stats.TryReadLatestDateClock(out _), "Partial latest date clock became known.");
            if (missing <= LovePlusLoverStatisticsState.DateDayKey)
                Need(!stats.TryWasDateStartedOn(Now, out _), "Partial calendar became known negative.");
            stats.RecordDateStarted(Now);
            Need(stats.TryReadLatestDateClock(out var clock) && clock.millisecond == 345 &&
                stats.TryWasDateStartedOn(Now, out var same) && same, "Actual date entry did not establish its clock.");
        }
    }

    private static void VerifyInitialization()
    {
        foreach (var key in new[] { LovePlusLoverGiftHistory.KnownMaskKey, LovePlusLoverGiftHistory.KnownMaskKey + 7,
            LovePlusLoverGiftHistory.FirstGiftKnownKey, LovePlusLoverGiftHistory.FirstGiftKey,
            LovePlusLoverFashionHistory.KnownMaskKey, LovePlusLoverFashionHistory.KnownMaskKey + 7,
            LovePlusLoverBeachHistory.KnownMaskKey, LovePlusLoverBeachHistory.KnownMaskKey + 7,
            LovePlusLoverEventDateHistory.KnownMaskKey, LovePlusLoverEventDateHistory.KnownMaskKey + 17,
            LovePlusLoverGlobalEventHistory.KnownMaskKey, LovePlusLoverGlobalEventHistory.KnownMaskKey + 3 })
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(key, 0);
            var before = Snapshot(state); var rejected = false;
            try
            {
                if (key >= LovePlusLoverGiftHistory.KnownMaskKey && key <= LovePlusLoverGiftHistory.FirstGiftKey)
                    new LovePlusLoverGiftHistory(state).InitializeNewSave();
                else if (key >= LovePlusLoverFashionHistory.KnownMaskKey && key <= LovePlusLoverFashionHistory.KnownMaskKey + 45)
                    new LovePlusLoverFashionHistory(state).InitializeNewSave();
                else if (key >= LovePlusLoverBeachHistory.KnownMaskKey && key <= LovePlusLoverBeachHistory.KnownMaskKey + 45)
                    new LovePlusLoverBeachHistory(state).InitializeNewSave();
                else new LovePlusLoverEventDateHistory(state).InitializeNewSave();
            }
            catch (InvalidOperationException) { rejected = true; }
            Need(rejected && Snapshot(state) == before, "Initializer erased a partial history or wrote before child validation.");
        }
    }

    private static void VerifyNative(string root)
    {
        Need(LovePlus.Scenario.Editor.LoverFashionLifecycleSmokeTest.Verify(root) > 0,
            "Original Fashion lifecycle proof was not exercised.");
        var state = new ScenarioGameState(); var scripts = new LovePlusLoverScriptDateHistory(state);
        scripts.InitializeNewSave();
        foreach (var row in Load(root, "lover_script_date_native.json")["rows"])
        {
            scripts.Record(ReadClock(row["clock"]));
            for (var i = 0; i < 5; i++)
            { Need(scripts.TryReadClock(i, out var clock), "Native script FIFO lost row."); CompareClock(clock, row["clocks"][i]); }
            for (var i = 0; i < row["days"].Count(); i++)
                Need(scripts.TryMatchesAge(new DateTime(2026, 10, 25, 17, 0, 0), (uint)row["days"][i], out var result) &&
                    result == ((int)row["predicates"][i] != 0), "Original143/7 age condition differs.");
            state = RoundTrip(state); scripts = new LovePlusLoverScriptDateHistory(state);
        }
        state = new ScenarioGameState(); var stats = new LovePlusLoverStatisticsState(state); stats.InitializeNewSave();
        var proof = Load(root, "lover_date_location_visits_native.json");
        CompareStatistics(stats, proof["initial_statistics"]);
        foreach (var row in proof["statistics"])
        {
            CompareStatistics(stats, row["before"]); stats.RecordDateLocation((short)row["map"], ReadClock(row["clock"]));
            state = RoundTrip(state); stats = new LovePlusLoverStatisticsState(state); CompareStatistics(stats, row["after"]);
        }
        foreach (var row in proof["started"])
        { CompareStatistics(stats, row["before"]); stats.RecordDateStarted(ReadClock(row["clock"])); CompareStatistics(stats, row["after"]); }
        foreach (var row in Load(root, "lover_gift_session_native.json")["rows"])
        {
            state = new ScenarioGameState(); var gifts = new LovePlusLoverGiftHistory(state); gifts.InitializeNewSave();
            var progression = new LovePlusProgressionState(); var girl = (int)row["girl"]; var lover = progression.LoverMode;
            lover.CompleteConfession(girl, progression.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var item = (uint)row["item"];
            lover.Inventory.RecordPurchase((int)item, 2012, 4, 15); lover.Inventory.SetStatus(item, 5); lover.Appearance.flags_20c = 8;
            var clock = new LovePlusLoverDateStageRules.Clock
                { year = 2012, month = 4, day = 15, hour = 12, minute = 34, second = 56, millisecond = 789 };
            new LovePlusLoverGiftSession(state, lover, new LovePlusLoverDateScriptState(), () => clock)
                .Give(item, (int)row["consume"] != 0, (byte)row["replay"]);
            state = RoundTrip(state); gifts = new LovePlusLoverGiftHistory(state);
            Need(gifts.TryReadFirstGift(out var first) && first == (ushort)row["first"] &&
                gifts.TryRead(0, out var written) && ClockHex(written) == (string)row["history"] && gifts.IsFullyKnown,
                "Original351 gift transaction history differs.");
        }
        foreach (var row in Load(root, "lover_main_condition_native.json")["dates"])
        {
            state = new ScenarioGameState(); var history = new LovePlusLoverEventDateHistory(state); history.InitializeNewSave();
            if ((int)row["recorded_day"] != 0)
                history.Record((uint)row["girl"], (uint)row["kind"], new DateTime(2026, 10, (int)row["recorded_day"]));
            history = new LovePlusLoverEventDateHistory(RoundTrip(state));
            Need(history.TryHasOtherGirlOn(new DateTime(2026, 10, (int)row["day"], (int)row["hour"], 0, 0),
                (int)row["selected"], out var result), "Original initialized date history became unknown.");
            var context = new LovePlusLoverDreamConditionContext(state, new DateInput { Match = result });
            Need(context.Evaluate(224, (uint)row["argument"], 0, (short)row["operand"]) == (bool)row["result"],
                "Original other-girl date condition differs.");
        }
        LovePlusLoverBeachHistory beach = null;
        foreach (var row in Load(root, "lover_beach_history_native.json")["rows"])
        {
            if ((int)row["index"] == 0)
            { state = new ScenarioGameState(); beach = new LovePlusLoverBeachHistory(state); beach.InitializeNewSave(); }
            if ((int)row["replay"] == 0 && (int)row["context"] != 0 && (int)row["history"] != 0)
                beach.Append(ReadClock(row["clock"]));
            state = RoundTrip(state); beach = new LovePlusLoverBeachHistory(state);
            for (var i = 0; i < 15; i++)
            { Need(beach.TryRead(i, out var clock), "Native beach row lost."); CompareClock(clock, row["records"][i]); }
        }
    }

    private static JObject Load(string root, string name) => JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data", name)));
    private static void CompareStatistics(LovePlusLoverStatisticsState stats, JToken row)
    {
        Need(stats.TryReadFirstDateLocation(out var first) && first == (short)row["first_map"], "Native first map differs.");
        for (var i = 0; i < 30; i++)
        { Need(stats.TryReadDateLocation(i, out var map, out var clock) && map == (short)row["maps"][i], "Native map differs."); CompareClock(clock, row["clocks"][i]); }
        Need(stats.TryReadLatestDateClock(out var latest), "Native latest date clock lost."); CompareClock(latest, row["latest"]);
    }
    private static LovePlusLoverDateStageRules.Clock ReadClock(JToken row) => new LovePlusLoverDateStageRules.Clock
    { year = (uint)row[0], month = (byte)row[1], day = (byte)row[2], weekday = (byte)row[3], hour = (byte)row[4],
        minute = (byte)row[5], second = (byte)row[6], millisecond = (ushort)row[7] };
    private static void CompareClock(LovePlusLoverDateStageRules.Clock clock, JToken expected) => Need(new uint[]
        { clock.year, clock.month, clock.day, clock.weekday, clock.hour, clock.minute, clock.second, clock.millisecond }
        .SequenceEqual(expected.Values<uint>()), "Raw original clock differs.");
    private static string ClockHex(LovePlusLoverDateStageRules.Clock clock)
    {
        using (var bytes = new MemoryStream()) using (var writer = new BinaryWriter(bytes))
        {
            writer.Write(clock.year); writer.Write(clock.month); writer.Write(clock.day); writer.Write(clock.weekday);
            writer.Write(clock.hour); writer.Write(clock.minute); writer.Write(clock.second); writer.Write(clock.millisecond);
            return BitConverter.ToString(bytes.ToArray()).Replace("-", "").ToLowerInvariant();
        }
    }
    private static ScenarioGameState RoundTrip(ScenarioGameState state) => LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
        LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 1,
            DateTimeOffset.UnixEpoch)))).ScenarioState;
    private static string Snapshot(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
    private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
}
