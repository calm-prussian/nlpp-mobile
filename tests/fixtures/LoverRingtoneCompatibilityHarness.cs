using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public static class LoverRingtoneCompatibilityHarness
{
    private const uint Key = 0x4c4d0b00, UnlockKnown = Key + 11, SeenKnown = Key + 13;
    private static int checks;

    public static void Run(string root, bool native)
    {
        typeof(LovePlusMailRingtoneState).GetField("contract", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null,
            JsonConvert.DeserializeObject<LovePlusMailRingtoneState.Contract>(File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ringtones.json"))));
        if (native) VerifyNative(root);
        else { VerifyInitialization(); VerifyPartialWords(); VerifyPreferences(); VerifyActualObservations(); }
        Console.WriteLine("RINGTONE_" + (native ? "NATIVE" : "PARTIAL") + " checks=" + checks);
    }

    private static ScenarioGameState Fresh()
    { var state = new ScenarioGameState(); new LovePlusMailRingtoneState(state).EnsureInitialized(); return state; }

    private static void VerifyInitialization()
    {
        for (uint offset = 0; offset < 15; offset++)
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(Key + offset, 0);
            var before = Snapshot(state); var tones = new LovePlusMailRingtoneState(state);
            Need(!tones.EnsureInitialized() && !tones.RefreshUnlocks(0) && !tones.IsAvailable && before == Snapshot(state),
                "Ringtone initialization overwrote residual preferences: " + offset);
            Need(!tones.TryReadSelectedNativeCategory(0, out var selected) && selected == -1 && !tones.TryIsUnlocked(0, out _), "Residual feature became available.");
            Reject(() => tones.Select(0, 0)); Reject(() => tones.MarkSeen(0));
            Need(before == Snapshot(state), "Rejected partial feature mutated saved data.");
        }
        foreach (var marker in new uint[] { 0, 3, uint.MaxValue })
        {
            var state = Fresh(); state.WriteNativeValue(Key, marker); var before = Snapshot(state);
            var tones = new LovePlusMailRingtoneState(state);
            Need(!tones.EnsureInitialized() && !tones.RefreshUnlocks(2) && !tones.IsAvailable && Snapshot(state) == before, "Unknown schema was reset.");
        }
        var absent = new ScenarioGameState(); absent.WriteNativeValue(17, 42); var rng = absent.CaptureRandomState();
        var fresh = new LovePlusMailRingtoneState(absent);
        Need(fresh.EnsureInitialized() && !fresh.EnsureInitialized() && absent.ReadNativeValue(Key) == 2 && absent.ReadNativeValue(17) == 42 &&
            absent.CaptureRandomState().SequenceEqual(rng), "Absent feature migration was not isolated/idempotent.");
        Need(fresh.Available().SequenceEqual(new[] { 0 }) && !fresh.IsNew(0) && !fresh.HasUnknownUnlocks, "Original constructor defaults differ.");
        for (var i = 0; i < 6; i++) Need(fresh.SelectedNativeCategory(i) == 0, "Original constructor category differs.");
        for (uint offset = 0; offset < 15; offset++) Need(!LovePlusRetrospectState.IsOwnerKey(Key + offset), "Shared Mail fields entered the Player swap owner.");
        for (uint missing = 0; missing < 5; missing++)
        {
            var state = Fresh(); state.WriteNativeValue(Key, 1);
            // A pre-mask save has real words, but no version2 metadata.
            for (uint offset = 11; offset < 15; offset++) state = Without(state, Key + offset);
            for (uint category = 0; category < 6; category++) state.WriteNativeValue(Key + 5 + category, category == 0 ? 32u : 0u);
            if (missing > 0) state = Without(state, Key + missing);
            var before = state.CaptureSnapshot().native_values;
            var tones = new LovePlusMailRingtoneState(state);
            Need(tones.EnsureInitialized() && !tones.EnsureInitialized() && state.ReadNativeValue(Key) == 2, "Legacy schema failed to migrate.");
            Need(before.Where(v => v.id != Key).All(v => state.TryReadNativeValue(v.id, out var value) && value == v.value), "Legacy migration changed an existing raw value.");
            for (uint word = 0; word < 2; word++)
            {
                Need(state.ReadNativeValue(UnlockKnown + word) == (missing == 1 + word ? 0u : uint.MaxValue), "Legacy unlock knownness differs.");
                Need(state.ReadNativeValue(SeenKnown + word) == (missing == 3 + word ? 0u : uint.MaxValue), "Legacy NEW knownness differs.");
            }
            if (missing > 0) Need(!state.TryReadNativeValue(Key + missing, out _), "Legacy migration filled a missing raw word.");
            var loaded = new LovePlusMailRingtoneState(RoundTrip(state));
            Need(loaded.SelectedNativeCategory(0) == 32 && loaded.SelectedNativeCategory(5) == 0, "Legacy category preferences did not survive the save codec.");
        }
    }

    private static void VerifyPartialWords()
    {
        for (var tone = 0; tone < 33; tone++)
        {
            var word = (uint)(tone >> 5); var mask = 1u << (tone & 31);
            foreach (var missing in new[] { Key + 1 + word, UnlockKnown + word })
            {
                var state = Fresh(); state.WriteNativeValue(Key + 1 + word, mask); state = Without(state, missing);
                var tones = new LovePlusMailRingtoneState(state); var before = Snapshot(state);
                Need(!tones.TryIsUnlocked(tone, out var unlocked) && !unlocked && !tones.TryIsNew(tone, out _) && tones.HasUnknownUnlocks, "Missing unlock word/mask became known.");
                Reject(() => tones.Select(0, tone)); Reject(() => tones.MarkSeen(tone));
                Need(before == Snapshot(state), "Unknown ringtone choice mutated the owner.");
            }
            foreach (var missing in new[] { Key + 3 + word, SeenKnown + word })
            {
                var state = Fresh(); state.WriteNativeValue(Key + 1 + word, mask); state = Without(state, missing);
                var tones = new LovePlusMailRingtoneState(state); var before = Snapshot(state);
                Need(!tones.TryIsNew(tone, out var isNew) && !isNew && !tones.IsNew(tone) && Snapshot(state) == before, "Missing seen history showed a fabricated NEW label.");
                tones.MarkSeen(tone); state = RoundTrip(state); tones = new LovePlusMailRingtoneState(state);
                Need(tones.TryIsNew(tone, out isNew) && !isNew && state.ReadNativeValue(SeenKnown + word) == mask, "Actual seen observation promoted sibling history.");
            }
            var locked = Fresh(); locked.WriteNativeValue(Key + 1 + word, 0); locked = Without(locked, Key + 3 + word);
            Need(new LovePlusMailRingtoneState(locked).TryIsNew(tone, out var lockedNew) && !lockedNew, "Known locked tone unnecessarily required seen history.");
        }
    }

    private static void VerifyPreferences()
    {
        for (var category = 0; category < 6; category++)
        foreach (var invalid in new long[] { -1, 33, 255, uint.MaxValue })
        {
            var state = Fresh(); var selectedKey = Key + 5 + (uint)category;
            state = Without(state, selectedKey); if (invalid >= 0) state.WriteNativeValue(selectedKey, (uint)invalid);
            var tones = new LovePlusMailRingtoneState(state); var before = Snapshot(state);
            Need(!tones.TryReadSelectedNativeCategory(category, out var selected) && selected == -1, "Missing/invalid preference became default tone0.");
            Reject(() => tones.SelectedNativeCategory(category));
            Need(before == Snapshot(state), "Preference query filled a missing choice.");
            var uiCategory = Array.IndexOf(LovePlusMailRingtoneState.Catalog.categories, category);
            if (uiCategory < 0) continue;
            Need(!tones.TryReadSelected(uiCategory, out selected) && selected == -1, "UI query accepted an invalid native preference.");
            tones.Select(uiCategory, 0); state = RoundTrip(state); tones = new LovePlusMailRingtoneState(state);
            Need(tones.TryReadSelected(uiCategory, out selected) && selected == 0, "Explicit player reselection was not saved.");
            for (var sibling = 0; sibling < 6; sibling++)
                if (sibling != category) Need(state.ReadNativeValue(Key + 5 + (uint)sibling) == 0, "Reselection changed another category.");
        }
        var allMissing = Fresh(); for (uint i = 0; i < 6; i++) allMissing = Without(allMissing, Key + 5 + i);
        var owner = new LovePlusMailRingtoneState(allMissing); owner.Select(4, 0);
        for (var category = 0; category < 6; category++)
            Need(owner.TryReadSelectedNativeCategory(category, out _) == (category == LovePlusMailRingtoneState.Catalog.categories[4]), "One choice filled other missing categories.");
    }

    private static void VerifyActualObservations()
    {
        foreach (var missing in new[] { Key + 1, UnlockKnown })
        {
            var state = Fresh(); state.WriteNativeValue(Key + 1, 0x80000001); state = Without(state, missing);
            var special = new LovePlusLoverSpecialItemState(state); special.InitializeNewSave(); special.Acquire(148);
            var tones = new LovePlusMailRingtoneState(state); var before = Snapshot(state);
            Need(!tones.RefreshUnlocks(0) && Snapshot(state) == before, "Acquired-only item unlocked a ringtone.");
            special.Enable(148); var rng = state.CaptureRandomState();
            Need(tones.RefreshUnlocks(0) && tones.TryIsUnlocked(1, out var one) && one && tones.TryIsUnlocked(2, out var two) && two &&
                !tones.TryIsUnlocked(0, out _) && state.ReadNativeValue(UnlockKnown) == 6, "Real reward established unobserved siblings.");
            Need(state.ReadNativeValue(Key + 1) == (missing == Key + 1 ? 6u : 0x80000007u), "Reward erased residual raw bits.");
            state = Without(state, Key + 3); tones = new LovePlusMailRingtoneState(state);
            tones.MarkSeen(1); Need(tones.TryIsNew(1, out var isNew) && !isNew && !tones.TryIsNew(2, out _), "One seen observation established the other reward tone.");
            tones.Select(2, 2); state = RoundTrip(state); tones = new LovePlusMailRingtoneState(state);
            Need(tones.Selected(2) == 2 && !tones.TryIsUnlocked(0, out _) && !tones.IsNew(2) && state.CaptureRandomState().SequenceEqual(rng), "Reward/choice partial knownness or RNG changed across save.");
            Need(!tones.RefreshUnlocks(0), "Repeated reward refresh was not idempotent.");
        }
    }

    private static void VerifyNative(string root)
    {
        var data = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/ringtone_native.json")));
        var initial = Fresh();
        Need(Words(initial, Key + 1).SequenceEqual(data["initial"]["unlocked"].Values<uint>()) &&
            Words(initial, Key + 3).SequenceEqual(data["initial"]["seen"].Values<uint>()) &&
            Enumerable.Range(0, 6).Select(i => initial.ReadNativeValue(Key + 5 + (uint)i)).SequenceEqual(data["initial"]["selected"].Values<uint>()), "Original ringtone constructor differs.");
        foreach (var row in data["queries"])
        {
            var state = Fresh(); SetWords(state, Key + 1, row["unlocked"]); SetWords(state, Key + 3, row["seen"]);
            var tones = new LovePlusMailRingtoneState(state); var tone = (int)row["tone"];
            Need(tones.TryIsNew(tone, out var isNew) && isNew == ((uint)row["is_new"] != 0), "Original ringtone NEW query differs.");
            tones.MarkSeen(tone);
            Need(Words(state, Key + 3).SequenceEqual(row["after"].Values<uint>()), "Original mark-seen words differ.");
        }
        foreach (var row in data["selections"])
        {
            var state = Fresh(); SetWords(state, Key + 1, row["unlocked"]);
            for (uint i = 0; i < 6; i++) state.WriteNativeValue(Key + 5 + i, 7);
            var tones = new LovePlusMailRingtoneState(state); var available = tones.Available(); var ordinal = (int)row["ordinal"]; var category = (int)row["category"];
            if (ordinal >= 0 && ordinal < available.Count) tones.Select(category, available[ordinal]);
            Need(Enumerable.Range(0, 6).Select(i => state.ReadNativeValue(Key + 5 + (uint)i)).SequenceEqual(row["selected"].Values<uint>()) &&
                tones.Selected(category) == (int)row["getter"], "Original ordinal/category selection differs.");
        }
        foreach (var row in data["rewards"])
        {
            var state = Fresh(); SetWords(state, Key + 1, row["previous"]);
            var special = new LovePlusLoverSpecialItemState(state); special.InitializeNewSave(); special.Acquire((uint)row["item"]);
            if ((bool)row["enabled"]) special.Enable((uint)row["item"]);
            new LovePlusMailRingtoneState(state).RefreshUnlocks((int)row["girl"]);
            Need(Words(state, Key + 1).SequenceEqual(row["after"].Values<uint>()), "Original per-girl enabled reward differs.");
        }
        foreach (var row in data["voices"])
        {
            var voice = LovePlusMailRingtoneState.Voice((int)row["girl"], (int)row["tone"]); var calls = (JArray)row["calls"];
            Need(calls.Count == 1 && (uint)calls[0]["resource"] == (voice == 0 ? LovePlusMailRingtoneState.DefaultSound : voice) &&
                (string)calls[0]["kind"] == (voice == 0 ? "sound" : "voice"), "Original voice/default sound dispatch differs.");
        }
        Console.WriteLine("RINGTONE_NATIVE cases=" + new[] { "queries", "selections", "rewards", "voices" }.Sum(k => ((JArray)data[k]).Count));
    }

    private static uint[] Words(ScenarioGameState state, uint first) => new[] { state.ReadNativeValue(first), state.ReadNativeValue(first + 1) };
    private static void SetWords(ScenarioGameState state, uint first, JToken words)
    { state.WriteNativeValue(first, (uint)words[0]); state.WriteNativeValue(first + 1, (uint)words[1]); }
    private static ScenarioGameState Without(ScenarioGameState state, uint key)
    { var snapshot = state.CaptureSnapshot(); snapshot.native_values = snapshot.native_values.Where(v => v.id != key).ToArray(); return ScenarioGameState.FromSnapshot(snapshot); }
    private static ScenarioGameState RoundTrip(ScenarioGameState state) => LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
        LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 0, DateTimeOffset.UnixEpoch)))).ScenarioState;
    private static string Snapshot(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
    private static void Reject(Action action)
    { var rejected = false; try { action(); } catch (InvalidOperationException) { rejected = true; } catch (NotSupportedException) { rejected = true; } Need(rejected, "Incomplete ringtone state was accepted."); }
    private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
}
