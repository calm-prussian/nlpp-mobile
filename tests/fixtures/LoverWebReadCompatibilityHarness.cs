using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public static class LoverWebReadCompatibilityHarness
{
    private const uint Known = 0x4c570100, Flags = Known + 1, Dates = Known + 2;
    private static readonly DateTime Today = new DateTime(2026, 10, 29);
    private static int checks;

    public static void Run(string root, bool native)
    {
        if (native) VerifyNative(root);
        else { VerifyInitialization(); VerifyPartialRecords(); VerifyIndependentObservations(); }
        Console.WriteLine("WEB_READ_" + (native ? "NATIVE" : "PARTIAL") + " checks=" + checks);
    }
    private static ScenarioGameState Fresh()
    { var state = new ScenarioGameState(); LovePlusLocalWebReadState.InitializeNewPlayer(state); return state; }

    private static void VerifyInitialization()
    {
        for (uint offset = 0; offset < 6; offset++)
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(Known + offset, 0);
            var before = Snapshot(state); var rejected = false;
            try { LovePlusLocalWebReadState.InitializeNewPlayer(state); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected && Snapshot(state) == before, "Web initialization overwrote a residual field.");
            Need(!LovePlusRetrospectState.IsOwnerKey(Known + offset), "Web history entered Retrospect Player ownership.");
        }
        var empty = new ScenarioGameState(); var original = Snapshot(empty); var web = new LovePlusLocalWebReadState(empty);
        Need(!web.Refresh(Today) && Snapshot(empty) == original && Enumerable.Range(0, 4).All(p => !web.IsNew(p).HasValue && !web.LastRead(p).HasValue), "Absent Web history was fabricated.");
        var fresh = Fresh(); web = new LovePlusLocalWebReadState(fresh);
        for (var page = 0; page < 4; page++) Need(web.IsNew(page) == false && web.LastRead(page) == new DateTime(2000, 1, 1), "Original Web constructor differs.");
        Need(web.Refresh(Today) && !web.Refresh(Today), "Original sentinel update was not idempotent.");
        for (var page = 0; page < 4; page++) Need(web.IsNew(page) == true, "Original sentinel date did not update.");
    }

    private static void VerifyPartialRecords()
    {
        foreach (var legacy in new[] { false, true })
        for (var page = 0; page < 4; page++)
        {
            var state = Fresh(); if (legacy) state.WriteNativeValue(Known, 15);
            for (uint p = 0; p < 4; p++) state.WriteNativeValue(Dates + p, Pack(Today));
            state = Without(state, Flags); var web = new LovePlusLocalWebReadState(state); var before = Snapshot(state);
            Need(Enumerable.Range(0, 4).All(p => web.IsNew(p) == null), "Missing Web flags became a known zero.");
            Need(!web.Refresh(Today) && Snapshot(state) == before, "Not-due dates filled missing NEW flags.");
            Need(web.MarkRead(page, Today) && !web.MarkRead(page, Today), "Real read did not establish missing NEW state once.");
            state = RoundTrip(state); web = new LovePlusLocalWebReadState(state);
            for (var p = 0; p < 4; p++)
                Need(web.IsNew(p) == (p == page ? (bool?)false : null) && web.LastRead(p) == Today, "One read promoted another page's unknown NEW state or erased its date.");
            Need((state.ReadNativeValue(Known) >> 4 & 15) == 1u << page, "Read NEW mask includes unobserved siblings.");

            state = Fresh(); if (legacy) state.WriteNativeValue(Known, 15);
            for (uint p = 0; p < 4; p++) state.WriteNativeValue(Dates + p, Pack(Today));
            state = Without(state, Dates + (uint)page); web = new LovePlusLocalWebReadState(state); before = Snapshot(state);
            Need(web.LastRead(page) == null && web.IsNew(page) == false, "Date and actual NEW fields were incorrectly coupled.");
            Need(!web.Refresh(Today) && before == Snapshot(state), "Missing read date was treated as an original zero date.");
            Need(web.MarkRead(page, Today) && web.LastRead(page) == Today, "Actual read did not repair its own missing date.");

            state = Fresh(); if (legacy) state.WriteNativeValue(Known, 15);
            state.WriteNativeValue(Flags, 0xf0); state = Without(state, Known);
            web = new LovePlusLocalWebReadState(state); before = Snapshot(state);
            Need(!web.Refresh(Today) && Snapshot(state) == before && web.IsNew(page) == null && web.LastRead(page) == null, "Residual Web fields without known metadata became historical proof.");
            var rng = state.CaptureRandomState(); web.MarkRead(page, Today); state = RoundTrip(state); web = new LovePlusLocalWebReadState(state);
            Need(state.ReadNativeValue(Flags) == 0xf0 && state.CaptureRandomState().SequenceEqual(rng), "Actual read discarded other raw flags or consumed RNG.");
            for (var p = 0; p < 4; p++) Need(web.LastRead(p) == (p == page ? (DateTime?)Today : null) &&
                web.IsNew(p) == (p == page ? (bool?)false : null), "Actual read invented another page's date/flag.");
        }
    }

    private static void VerifyIndependentObservations()
    {
        for (var due = 0; due < 4; due++)
        {
            var state = Fresh();
            // Unknown NEW word: only one real date is due. Other dates are
            // explicitly in the future, so refresh must not establish false.
            for (uint page = 0; page < 4; page++) state.WriteNativeValue(Dates + page, Pack(Today.AddDays(30)));
            state.WriteNativeValue(Dates + (uint)due, Pack(new DateTime(2000, 1, 1))); state = Without(state, Flags);
            var web = new LovePlusLocalWebReadState(state);
            Need(web.Refresh(Today) && !web.Refresh(Today), "Real date expiry did not establish one NEW observation.");
            state = RoundTrip(state); web = new LovePlusLocalWebReadState(state);
            for (var page = 0; page < 4; page++) Need(web.IsNew(page) == (page == due ? (bool?)true : null), "Refresh promoted missing sibling flags.");
            var read = (due + 1) % 4; web.MarkRead(read, Today);
            for (var page = 0; page < 4; page++) Need(web.IsNew(page) == (page == due ? (bool?)true : page == read ? (bool?)false : null), "Read and expiry observations were not independent.");
            web = new LovePlusLocalWebReadState(RoundTrip(state));
            for (var page = 0; page < 4; page++) Need(web.IsNew(page) == (page == due ? (bool?)true : page == read ? (bool?)false : null), "Independent observations changed on restore.");
        }
        // Explicit version2 metadata: date knownness cannot stand in for NEW
        // knownness, even if an unmarked raw bit is already physically set.
        var partial = Fresh(); partial.WriteNativeValue(Known, 0x8000000f); partial.WriteNativeValue(Flags, 0x100 | 1);
        for (uint page = 0; page < 4; page++) partial.WriteNativeValue(Dates + page, Pack(Today));
        var owner = new LovePlusLocalWebReadState(partial); var before = Snapshot(partial);
        Need(owner.IsNew(0) == null && !owner.Refresh(Today) && Snapshot(partial) == before, "Unknown raw set bit became a known NEW flag without observation.");
        owner.MarkRead(1, Today);
        Need(partial.ReadNativeValue(Flags) == 0x101 && owner.IsNew(0) == null && owner.IsNew(1) == false, "Read erased a raw unmarked sibling flag.");
        // A physically present zero date is the original invalid-date case,
        // distinct from a missing serialized word tested above.
        partial.WriteNativeValue(Dates + 2, 0);
        Need(owner.Refresh(Today) && owner.IsNew(2) == true, "Original zero date expiry semantics were lost.");
    }

    private static void VerifyNative(string root)
    {
        var data = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/local_web_native.json")));
        foreach (var row in data["freshness"])
        {
            var state = Fresh(); state.WriteNativeValue(Known, 15); state.WriteNativeValue(Flags, (uint)row["before"]);
            for (var page = 0; page < 4; page++) state.WriteNativeValue(Dates + (uint)page,
                row["dates"][page].Type == JTokenType.Null ? 0 : Pack(DateTime.Parse((string)row["dates"][page])));
            var today = DateTime.Parse((string)row["today"]); var web = new LovePlusLocalWebReadState(state);
            var rng = state.CaptureRandomState(); var changed = web.Refresh(today);
            Need(state.ReadNativeValue(Flags) == (uint)row["after"] && changed == ((uint)row["before"] != (uint)row["after"]) &&
                state.CaptureRandomState().SequenceEqual(rng), "Original freshness flags/write predicate/RNG differ.");
            web = new LovePlusLocalWebReadState(RoundTrip(state));
            for (var page = 0; page < 4; page++) Need(web.IsNew(page) == (((uint)row["after"] & (1u << page)) != 0), "Original flags changed across the save codec.");
            Need(!web.Refresh(today), "Same original freshness observation was repeated.");
        }
        foreach (var row in data["reads"])
        {
            var state = Fresh(); state.WriteNativeValue(Known, 15); state.WriteNativeValue(Flags, (uint)row["before"]);
            for (uint page = 0; page < 4; page++) state.WriteNativeValue(Dates + page, Pack(new DateTime(2012, 4, 8)));
            var web = new LovePlusLocalWebReadState(state); var date = DateTime.Parse((string)row["date"]);
            web.MarkRead((int)row["page"], date); state = RoundTrip(state); web = new LovePlusLocalWebReadState(state);
            Need(state.ReadNativeValue(Flags) == (uint)row["after"]["flags"], "Original488870 read flag clear differs.");
            for (var page = 0; page < 4; page++)
                Need(web.LastRead(page) == new DateTime((int)row["after"]["years"][page], (int)row["after"]["months"][page], (int)row["after"]["days"][page]), "Original48895c date or sibling preservation differs.");
        }
        Console.WriteLine("WEB_READ_NATIVE freshness=" + ((JArray)data["freshness"]).Count + " reads=" + ((JArray)data["reads"]).Count);
    }

    private static uint Pack(DateTime date) => (uint)date.Year | (uint)date.Month << 16 | (uint)date.Day << 24;
    private static ScenarioGameState Without(ScenarioGameState state, uint key)
    { var snapshot = state.CaptureSnapshot(); snapshot.native_values = snapshot.native_values.Where(v => v.id != key).ToArray(); return ScenarioGameState.FromSnapshot(snapshot); }
    private static ScenarioGameState RoundTrip(ScenarioGameState state) => LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
        LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 0, DateTimeOffset.UnixEpoch)))).ScenarioState;
    private static string Snapshot(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
    private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
}
