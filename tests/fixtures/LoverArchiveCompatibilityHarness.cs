using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public static class LoverArchiveCompatibilityHarness
{
    private const uint Owner = 0x4c510000, Clocks = Owner + 16, Bits = Owner + 256, Mail = Owner + 272;
    private static readonly int[] Categories = { 1, 2, 3, 8 };
    private static readonly DateTime Now = new DateTime(2012, 8, 15, 18, 37, 22, 345);
    private static int checks;

    public static void Run(string root, bool native)
    {
        if (native) VerifyNative(root);
        else
        {
            VerifyOutcome(); VerifyClockRows(); VerifyBitsAndMail(); VerifyInitializers(); VerifySendClock();
        }
        Console.WriteLine("ARCHIVE_" + (native ? "NATIVE" : "PARTIAL") + " checks=" + checks);
    }

    private static ScenarioGameState Fresh(bool fill = false)
    {
        var state = new ScenarioGameState(); var archive = new LovePlusLoverDateArchiveHistory(state);
        archive.InitializeNewSave(); new LovePlusLoverSpecialItemState(state).InitializeNewSave();
        if (fill)
        {
            foreach (var category in Categories) for (var i = 0; i < 15; i++)
                archive.Append(category, LovePlusLoverDateStageRules.Clock.FromDateTime(Now), false);
            for (var i = 0; i < 15; i++) archive.RecordMailSent();
        }
        return state;
    }

    private static void VerifyOutcome()
    {
        var state = new ScenarioGameState(); state.WriteNativeValue(LovePlusLoverKissOutcomeHistory.KnownCountKey, 16);
        var outcome = new LovePlusLoverKissOutcomeHistory(state); var before = Snapshot(state);
        Need(!outcome.TryRead(out _) && outcome.KnownCount == 0 && outcome.KnownSuffix == 0,
            "Outcome marker turned an absent word into sixteen known failures.");
        Need(Snapshot(state) == before, "Outcome query repaired missing history.");
        outcome.Record(true);
        Need(outcome.KnownCount == 1 && outcome.KnownSuffix == 1 && !outcome.TryRead(out _), "New result backfilled fifteen past results.");
        state = new ScenarioGameState(); state.WriteNativeValue(LovePlusLoverKissOutcomeHistory.ValueKey, 0xeeee);
        outcome = new LovePlusLoverKissOutcomeHistory(state); outcome.Record(true);
        Need(outcome.KnownCount == 1 && outcome.KnownSuffix == 1 && state.ReadNativeValue(LovePlusLoverKissOutcomeHistory.ValueKey) == 0xdddd,
            "Outcome shift discarded the unmarked raw prefix or promoted it to known.");
        for (var i = 1; i < 16; i++) outcome.Record(i % 2 == 0);
        state = RoundTrip(state); outcome = new LovePlusLoverKissOutcomeHistory(state);
        Need(outcome.TryRead(out var full) && full == 0xaaaa, "Sixteen real results did not replace the unknown prefix.");
    }

    private static void VerifyClockRows()
    {
        for (var bank = 0; bank < 4; bank++) for (var row = 0; row < 15; row++) for (var word = 0; word < 3; word++)
        {
            var key = Clocks + (uint)(bank * 45 + row * 3 + word);
            var state = Without(Fresh(true), key); var archive = new LovePlusLoverDateArchiveHistory(state);
            var before = Snapshot(state);
            var available = archive.TryQualifications(Now, out var qualification);
            Need(available == (word == 2 || row >= 10), "Qualification used an absent date or required an irrelevant time/tail word.");
            if (available) Need(qualification[bank == 0 ? 3 : bank == 1 ? 2 : bank == 2 ? 0 : 1] == 1, "Known ten-event threshold changed.");
            if (word == 2) Need(archive.CountRecent(Categories[bank], Now, 30) == 15, "Date count required unused minute/second data.");
            else Reject(() => archive.CountRecent(Categories[bank], Now, 30));
            Need(Snapshot(state) == before, "Partial archive read mutated state.");
            Need(archive.Append(Categories[bank], LovePlusLoverDateStageRules.Clock.FromDateTime(Now.AddDays(1)), false), "Actual archive event failed.");
            state = RoundTrip(state);
            if (row < 14) Need(!state.TryReadNativeValue(key + 3, out _), "FIFO filled an absent source word with zero.");
            for (var i = 1; i < 15; i++) new LovePlusLoverDateArchiveHistory(state).Append(Categories[bank], LovePlusLoverDateStageRules.Clock.FromDateTime(Now), false);
            Need(new LovePlusLoverDateArchiveHistory(state).CountRecent(Categories[bank], Now, 30) == 15, "Actual events did not replace an unknown FIFO tail.");
        }
        var unknown = Without(Fresh(true), Clocks); var owner = new LovePlusLoverDateArchiveHistory(unknown);
        var snapshot = Snapshot(unknown);
        Reject(() => owner.Append(1, LovePlusLoverDateStageRules.Clock.FromDateTime(Now.AddDays(2)), true));
        Need(Snapshot(unknown) == snapshot, "Unknown day dedup wrote a partial shift.");
        Need(!owner.Append(1, LovePlusLoverDateStageRules.Clock.FromDateTime(Now), true) && Snapshot(unknown) == snapshot,
            "A known later duplicate required the unrelated missing head.");
    }

    private static void VerifyBitsAndMail()
    {
        foreach (var key in new[] { Bits, Bits + 1 })
        {
            var state = Without(Fresh(), key); var archive = new LovePlusLoverDateArchiveHistory(state); var before = Snapshot(state);
            Need(!archive.TryQualifications(Now, out _), "Missing bit history became a known zero mask.");
            Need(!archive.RecordDateReturn(new LovePlusLoverDateScriptState(true)) && Snapshot(state) == before,
                "Replay validated or wrote unavailable live history.");
            Reject(() => archive.RecordDateReturn(new LovePlusLoverDateScriptState()));
            Need(Snapshot(state) == before, "Date return wrote the first mask before discovering the second was absent.");
        }
        for (uint index = 0; index < 15; index++)
        {
            var state = Without(Fresh(true), Mail + index); var archive = new LovePlusLoverDateArchiveHistory(state);
            Need(!archive.TryQualifications(Now, out _), "Missing outgoing mail became a recent sent letter.");
            archive.AdvanceMailDays(3); Need(!state.TryReadNativeValue(Mail + index, out _), "Age advancement filled absent mail.");
            archive.RecordMailSent(); state = RoundTrip(state);
            if (index < 14) Need(!state.TryReadNativeValue(Mail + index + 1, out _), "Send shift filled absent older mail.");
            for (var i = 1; i < 15; i++) new LovePlusLoverDateArchiveHistory(state).RecordMailSent();
            Need(new LovePlusLoverDateArchiveHistory(state).TryQualifications(Now, out var result) && result[7] == 1,
                "Fifteen real sends did not replace unknown mail history.");
        }
        foreach (var key in new[] { Owner + 1, Owner + 2 })
        {
            var state = Without(Fresh(true), key); var archive = new LovePlusLoverDateArchiveHistory(state);
            Need(!archive.TryQualifications(Now, out _), "Partial contact count became a known zero.");
            archive.ObserveNativeContact26(101);
            Need(archive.TryQualifications(Now, out var result) && result[9] == 1, "Actual contact observation did not establish its value.");
        }
        var empty = Without(Fresh(), Mail + 1);
        Need(new LovePlusLoverDateArchiveHistory(empty).TryQualifications(Now, out var falseResult) && falseResult[7] == 0,
            "Known first unsent sentinel required irrelevant older mail.");
    }

    private static void VerifyInitializers()
    {
        var keys = new[] { Owner, Owner + 1, Owner + 2 }.Concat(Enumerable.Range(0, 180).Select(i => Clocks + (uint)i))
            .Concat(new[] { Bits, Bits + 1 }).Concat(Enumerable.Range(0, 15).Select(i => Mail + (uint)i))
            .Concat(Enumerable.Range(0, 9).Select(i => 0x4c510140u + (uint)i))
            .Concat(new[] { LovePlusLoverKissOutcomeHistory.KnownCountKey, LovePlusLoverKissOutcomeHistory.ValueKey });
        foreach (var key in keys)
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(key, 0); var before = Snapshot(state);
            Reject(() => new LovePlusLoverDateArchiveHistory(state).InitializeNewSave());
            Need(Snapshot(state) == before, "Archive initialization overwrote residual data or wrote before child validation: " + key);
        }
        foreach (var key in new[] { LovePlusLoverKissOutcomeHistory.KnownCountKey, LovePlusLoverKissOutcomeHistory.ValueKey })
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(key, 0); var before = Snapshot(state);
            Reject(() => new LovePlusLoverKissOutcomeHistory(state).InitializeNewHistory());
            Need(Snapshot(state) == before, "Outcome initialization erased an existing zero-valued field.");
        }
    }

    private static void VerifySendClock()
    {
        const uint key = 0x4c4d0900;
        for (uint offset = 0; offset < 3; offset++)
        {
            var state = new ScenarioGameState(); var clock = new LovePlusLoverMailFeelingClock(state); clock.ObserveOriginalClock(Now);
            state = Without(state, key + offset); clock = new LovePlusLoverMailFeelingClock(state); var before = Snapshot(state);
            Need(!clock.TryRead(out _) && !clock.TryDaysSinceSend(Now.AddDays(3), out _), "Partial send clock became a known timestamp.");
            Need(before == Snapshot(state), "Send clock query changed evidence.");
            clock.RecordSuccessfulSend(Now);
            state = RoundTrip(state); Need(new LovePlusLoverMailFeelingClock(state).TryRead(out var actual) && actual == Now,
                "Actual successful send did not establish its clock.");
            state = new ScenarioGameState(); state.WriteNativeValue(key + offset, 0); before = Snapshot(state);
            Reject(() => new LovePlusLoverMailFeelingClock(state).InitializeNewSave());
            Need(Snapshot(state) == before, "Send clock initializer overwrote zero residual.");
            Reject(() => LovePlusLoverResultMailDelivery.InitializeNewSave(state));
            Need(Snapshot(state) == before, "Mail parent initialized other owners before detecting the partial send clock.");
        }
    }

    private static void VerifyNative(string root)
    {
        foreach (var row in JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_archive_native.json")))["qualifications"])
        {
            var game = Fresh(); var archive = new LovePlusLoverDateArchiveHistory(game);
            if ((int)row["enabled"] != 0) new LovePlusLoverSpecialItemState(game).Acquire(22);
            archive.ObserveNativeContact26((ushort)row["contact26"]);
            foreach (var category in Categories) for (var i = 0; i < (int)row["count"]; i++)
                archive.Append(category, LovePlusLoverDateStageRules.Clock.FromDateTime(Now.AddDays(-(int)row["age"])), false);
            for (uint i = 0; i < (int)row["flags"]; i++) game.WriteU8Flag(0x040007f9 + i, 2);
            var date = new LovePlusLoverDateScriptState(); var mask = (ushort)row["mask"];
            for (var i = 15; i >= 0; i--) { date.SetFlag(17, (mask & 1 << i) != 0); date.SetFlag(18, (mask & 1 << i) != 0); archive.RecordDateReturn(date); }
            for (var i = 0; i < (int)row["sent"]; i++) archive.RecordMailSent();
            archive.AdvanceMailDays((uint)row["sent_age"]);
            Need(archive.TryQualifications(Now, out var result) && result.SequenceEqual(row["result"].Values<byte>()), "Original3af418 qualification differs: " + row);
        }
        foreach (var row in JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/legacy_kiss_outcome_native.json")))["rows"])
        {
            var game = new ScenarioGameState(); var outcome = new LovePlusLoverKissOutcomeHistory(game); outcome.InitializeNewHistory();
            game.WriteNativeValue(LovePlusLoverKissOutcomeHistory.ValueKey, (uint)row["previous"]); outcome.Record((int)row["success"] != 0);
            Need(outcome.TryRead(out var result) && result == (ushort)row["history"], "Original487214 outcome shift differs.");
        }
    }

    private static ScenarioGameState Without(ScenarioGameState state, uint key)
    { var snapshot = state.CaptureSnapshot(); snapshot.native_values = snapshot.native_values.Where(v => v.id != key).ToArray(); return ScenarioGameState.FromSnapshot(snapshot); }
    private static ScenarioGameState RoundTrip(ScenarioGameState state) => LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
        LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 1, DateTimeOffset.UnixEpoch)))).ScenarioState;
    private static string Snapshot(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
    private static void Reject(Action action)
    { var rejected = false; try { action(); } catch (InvalidOperationException) { rejected = true; } catch (NotSupportedException) { rejected = true; } Need(rejected, "Missing history was accepted."); }
    private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
}
