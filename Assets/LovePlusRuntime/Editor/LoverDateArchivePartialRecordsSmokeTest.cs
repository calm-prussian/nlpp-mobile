using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateArchivePartialRecordsSmokeTest
    {
        private const uint Version = 0x4c410000, Length = Version + 1, Data = Version + 16;
        private const int Words = (12818 + 3) / 4;

        public static void RunFromCommandLine() => Debug.Log(RunChecks());

        public static string RunChecks()
        {
            var full = new ScenarioGameState();
            LovePlusLoverDateArchiveStore.InitializeNewSave(full);
            Need(LovePlusLoverDateArchiveStore.TryRead(full, out var archive), "New archive unavailable.");
            var first = archive.BeginRecord();
            archive.WriteDate(new byte[0x50a], new byte[0x70]);
            LovePlusLoverDateArchiveStore.Store(full, archive);
            var known = full.CaptureSnapshot();
            var all = new[] { Version, Length }.Concat(Enumerable.Range(0, Words).Select(i => Data + (uint)i)).ToArray();
            foreach (var key in all)
            {
                var image = full.CaptureSnapshot();
                image.native_values = known.native_values.Where(v => v.id != key).ToArray();
                var partial = ScenarioGameState.FromSnapshot(image);
                Need(!LovePlusLoverDateArchiveStore.TryRead(partial, out var missing) && missing == null,
                    "Partial archive became known: " + key.ToString("x8"));
                Unchanged(partial, image.native_values);
            }

            var orphanCases = 0;
            foreach (var key in all)
                foreach (var value in new[] { 0u, 0xdeadbeefu })
                {
                    var partial = new ScenarioGameState();
                    partial.WriteNativeValue(key, value);
                    var before = partial.CaptureSnapshot();
                    var rejected = false;
                    try { LovePlusLoverDateArchiveStore.InitializeNewSave(partial); }
                    catch (InvalidOperationException) { rejected = true; }
                    Need(rejected, "New-save constructor overwrote an orphan: " + key.ToString("x8"));
                    Unchanged(partial, before.native_values);
                    orphanCases++;
                }

            var saveCases = 0;
            foreach (var format in new[] { 1, 2, 3 })
                foreach (var missing in new[] { Version, Length, Data, Data + 19, Data + Words - 1 })
                {
                    var image = full.CaptureSnapshot();
                    image.native_values = known.native_values.Where(v => v.id != missing).ToArray();
                    var document = LovePlusSaveCodec.Capture(new LovePlusProgressionState(),
                        ScenarioGameState.FromSnapshot(image), 42, DateTimeOffset.UnixEpoch);
                    document.schema = format == 1 ? LovePlusSaveDocument.LegacySchema :
                        format == 2 ? LovePlusSaveDocument.PreviousSchema : LovePlusSaveDocument.Schema;
                    document.format_version = format;
                    var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(document)));
                    var before = JsonConvert.SerializeObject(restored.ScenarioState.CaptureSnapshot());
                    Need(!LovePlusLoverDateArchiveStore.TryRead(restored.ScenarioState, out var unavailable) && unavailable == null,
                        "Formal save restore invented missing archive data.");
                    Need(before == JsonConvert.SerializeObject(restored.ScenarioState.CaptureSnapshot()), "Partial read changed restored state.");
                    Unchanged(restored.ScenarioState, image.native_values);
                    saveCases++;
                }

            foreach (var malformed in new[] { 0u, 12817u, 12819u, uint.MaxValue })
            {
                var invalid = ScenarioGameState.FromSnapshot(known);
                invalid.WriteNativeValue(Length, malformed);
                var before = invalid.CaptureSnapshot();
                var rejected = false;
                try { LovePlusLoverDateArchiveStore.TryRead(invalid, out _); }
                catch (InvalidDataException) { rejected = true; }
                Need(rejected, "Known invalid archive length was accepted.");
                Unchanged(invalid, before.native_values);
            }
            foreach (var version in new[] { 0u, 2u, uint.MaxValue })
            {
                var unsupported = ScenarioGameState.FromSnapshot(known);
                unsupported.WriteNativeValue(Version, version);
                var before = unsupported.CaptureSnapshot();
                Need(!LovePlusLoverDateArchiveStore.TryRead(unsupported, out var missing) && missing == null,
                    "Unknown archive version was guessed.");
                Unchanged(unsupported, before.native_values);
            }
            var complete = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(new LovePlusProgressionState(), full, 42, DateTimeOffset.UnixEpoch))));
            Need(LovePlusLoverDateArchiveStore.TryRead(complete.ScenarioState, out var reloaded) &&
                reloaded.ReadWords(first).SequenceEqual(archive.ReadWords(first)) &&
                JsonConvert.SerializeObject(reloaded.CaptureSnapshot()) == JsonConvert.SerializeObject(archive.CaptureSnapshot()),
                "Complete typed archive did not survive formal save restore.");
            return "LOVEPLUS_DATE_ARCHIVE_PARTIAL_OK missing=" + all.Length + " orphan=" + orphanCases +
                " formal=" + saveCases + " invalidLength=4 unknownVersion=3 complete=1";
        }

        private static void Unchanged(ScenarioGameState state, ScenarioStateValue[] expected)
        {
            var actual = state.SnapshotNativeValues();
            Need(actual.Count == expected.Length && expected.All(v => actual.TryGetValue(v.id, out var value) && value == v.value),
                "Archive operation modified known data or created missing keys.");
        }

        private static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
