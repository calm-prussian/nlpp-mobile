using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class CapsuleHistorySmokeTest
    {
        private static int checks;
        private static int[] offsets;

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_CAPSULE_HISTORY_OK: " + checks + " native / partial / independent public save checks");
        }

        public static void RunAll()
        {
            checks = 0;
            var native = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/capsule_history_native.json")));
            Need((string)native["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "verified original code");
            offsets = native["semantic_offsets"].ToObject<int[]>();
            var history = LovePlusCapsuleHistory.CreateNativeConstructed();
            var ctor = history.Capture();
            Need(ctor.loaded_mark == 0 && ctor.records.All(row => row.used == null && row.clock == 0), "constructor does not write used");
            Need(ctor.records[0].appearance.SequenceEqual(native["constructor"]["appearance"].ToObject<byte?[]>()), "all constructor semantic fields");
            Expect<InvalidOperationException>(() => history.TryReadAppearance(0, 0, out _));
            history.Reset();
            for (var girl = 0; girl < 3; girl++)
            {
                var expected = native["reset"][girl]["appearance"].ToObject<byte?[]>();
                for (var index = 0; index < 42; index++)
                {
                    var row = history.Capture().records[girl * 42 + index];
                    Need(row.used == 0 && row.clock == 0 && row.appearance.SequenceEqual(expected), "126 real Reset records");
                    Need(!history.TryReadAppearance(girl, index, out _) && !history.TryReadClock(girl, index, out _), "known-unused short circuits");
                }
            }
            foreach (var row in native["rows"])
            {
                var girl = (int)row["girl"]; var index = (int)row["index"];
                Need(history.TryWriteAppearance(girl, index, InputAppearance(girl * 42 + index)), "actual source semantic write");
                Need(history.TryWriteClock(girl, index, (long)row["clock"]), "actual source clock write");
                Need(history.TryReadAppearance(girl, index, out var look), "record copy readable");
                Need(Semantic(look).SequenceEqual(row["appearance"].ToObject<byte[]>()), "all42 native semantic bytes");
                Need(history.TryReadClock(girl, index, out var clock) && clock == (long)row["clock"], "native clock read");
            }
            foreach (var row in native["clock_cases"])
            {
                var raw = (long)row["input"]; var expected = (bool)row["written"];
                Need(LovePlusCapsuleHistory.IsValidClock(raw) == expected, "native SDK clock validation including signed32 aliases");
                var previous = history.Capture().records[0].clock;
                Need(history.TryWriteClock(0, 0, raw) == expected, "native clock writer");
                Need(history.Capture().records[0].clock == (expected ? raw : previous), "invalid writer preserves previous clock");
                if (expected)
                {
                    var value = row["expanded"].ToObject<int[]>();
                    var wanted = new DateTime(value[0], value[1], value[2], value[3], value[4], value[5], value[6]);
                    Need(LovePlusCapsuleHistory.DecodeClock(raw) == wanted, "actual original expanded date and milliseconds");
                }
            }
            PartialRecords(history);
            IndependentWriters(history, native);
            Persistence(history);
        }

        private static void PartialRecords(LovePlusCapsuleHistory history)
        {
            var full = history.Capture();
            full.loaded_mark = 173;
            for (var girl = 0; girl < 3; girl++)
                for (var index = 0; index < 42; index++)
                {
                    var position = girl * 42 + index;
                    var saved = full.records[position];
                    full.records[position] = new LovePlusCapsuleHistory.Record { used = 0 };
                    var unused = LovePlusCapsuleHistory.Restore(full);
                    Need(!unused.TryReadAppearance(girl, index, out _) && !unused.TryReadClock(girl, index, out _), "unused does not require missing descriptor/clock");
                    full.records[position] = new LovePlusCapsuleHistory.Record { used = 7, appearance = saved.appearance };
                    var missingClock = LovePlusCapsuleHistory.Restore(full);
                    Need(missingClock.TryReadAppearance(girl, index, out _), "appearance independent from missing clock");
                    Expect<InvalidOperationException>(() => missingClock.TryReadClock(girl, index, out _));
                    full.records[position] = new LovePlusCapsuleHistory.Record { used = 0, clock = saved.clock };
                    for (var field = 0; field < 42; field++)
                    {
                        var partial = (byte?[])saved.appearance.Clone(); partial[field] = null;
                        full.records[position] = new LovePlusCapsuleHistory.Record { used = 1, clock = saved.clock, appearance = partial };
                        var restored = LovePlusCapsuleHistory.Restore(full);
                        Expect<InvalidOperationException>(() => restored.TryReadAppearance(girl, index, out _));
                        Need(restored.TryReadClock(girl, index, out _), "clock independent from every unknown semantic field");
                    }
                    full.records[position] = saved;
                }
            var unknown = LovePlusCapsuleHistory.CreateUnknown();
            unknown.Reset();
            var partialReset = unknown.Capture();
            Need(partialReset.loaded_mark == null && partialReset.records.All(row => row.appearance.Count(value => value.HasValue) == 9), "real Reset writes only9 known semantic bytes");
            unknown.TryWriteAppearance(0, 0, InputAppearance(0));
            Need(unknown.TryReadClock(0, 0, out var zero) && zero == 0 && LovePlusCapsuleHistory.DecodeClock(zero).Year == 2000, "actual Reset zero date remains valid");
            var noFields = LovePlusCapsuleHistory.Restore(JsonConvert.DeserializeObject<LovePlusCapsuleHistory.Snapshot>("{\"schema\":\"loveplus-capsule-history-v1\"}"));
            Expect<InvalidOperationException>(() => noFields.TryReadClock(0, 0, out _));
            Need(noFields.Capture().records.All(row => row == null) && noFields.Capture().loaded_mark == null, "old partial JSON stays unknown");
            Expect<FormatException>(() => LovePlusCapsuleHistory.Restore(new LovePlusCapsuleHistory.Snapshot { records = new LovePlusCapsuleHistory.Record[126] }));
            var bad = history.Capture(); bad.records = new LovePlusCapsuleHistory.Record[125];
            Expect<FormatException>(() => LovePlusCapsuleHistory.Restore(bad));
            bad = history.Capture(); bad.records[0].appearance = new byte?[41];
            Expect<FormatException>(() => LovePlusCapsuleHistory.Restore(bad));
        }

        private static void IndependentWriters(LovePlusCapsuleHistory history, JObject native)
        {
            var copy = LovePlusCapsuleHistory.Restore(history.Capture());
            copy.TryWriteAppearance(0, 0, InputAppearance(0));
            copy.Reset();
            Need(copy.Capture().records[0].appearance.SequenceEqual(native["partial_reset"]["after"]["appearance"].ToObject<byte?[]>()), "native partial Reset preserves variants/accessories/tan");
            var snapshot = history.Capture(); snapshot.loaded_mark = 173;
            copy = LovePlusCapsuleHistory.Restore(snapshot);
            copy.ReadEmptyExtraGalleryBlock(); Need(copy.Capture().loaded_mark == 173, "outer empty header preserves mark");
            copy.ReadEmptyHistoryBlock(); Need(copy.Capture().loaded_mark == 0, "inner empty header clears mark");
            var destination = LovePlusCapsuleHistory.CreateNativeConstructed(); destination.Reset();
            destination.TryWriteAppearance(0, 0, InputAppearance(23)); destination.TryWriteClock(0, 0, 9876);
            snapshot.records[0].appearance[0] = 255; snapshot.records[0].appearance[1] = 255;
            snapshot.records[0].clock = 1234;
            snapshot.records[1] = new LovePlusCapsuleHistory.Record { used = 0 };
            var source = LovePlusCapsuleHistory.Restore(snapshot);
            Need(destination.MergeLoadedSource(source), "loaded source enables independent merge");
            Need(destination.TryReadAppearance(0, 0, out var preserved) && preserved.Cloth[0] == 123, "failed appearance read preserves destination appearance");
            Need(destination.TryReadClock(0, 0, out var overwritten) && overwritten == 1234, "clock overwrites independently without date-newness comparison");
            Need(destination.Capture().loaded_mark == 0 && destination.Capture().records[1].used == 0, "destination mark and unused entries preserved");
            var before = JsonConvert.SerializeObject(destination.Capture());
            snapshot.records[125].clock = null;
            Expect<InvalidOperationException>(() => destination.MergeLoadedSource(LovePlusCapsuleHistory.Restore(snapshot)));
            Need(JsonConvert.SerializeObject(destination.Capture()) == before, "late unknown fails before destination publication");
            snapshot.loaded_mark = 0;
            Need(!destination.MergeLoadedSource(LovePlusCapsuleHistory.Restore(snapshot)), "zero mark short circuits all unknown fields");
            snapshot.loaded_mark = null;
            Expect<InvalidOperationException>(() => destination.MergeLoadedSource(LovePlusCapsuleHistory.Restore(snapshot)));
            var independent = LovePlusCapsuleHistory.CreateUnknown();
            independent.TryWriteClock(0, 0, 0);
            Expect<InvalidOperationException>(() => independent.TryReadClock(0, 0, out _));
            var invalid = InputAppearance(0); invalid.Hair = 65535;
            Need(!destination.TryWriteAppearance(0, 0, invalid), "native signed16 FFFF guard");
            Need(JsonConvert.SerializeObject(destination.Capture()) == before, "invalid write preserves existing row");
            foreach (var pair in new[] { new[] { -1, 0 }, new[] { 3, 0 }, new[] { 0, -1 }, new[] { 0, 42 } })
                Need(!destination.TryWriteClock(pair[0], pair[1], 0) && !destination.TryReadClock(pair[0], pair[1], out _) &&
                    !destination.TryWriteAppearance(pair[0], pair[1], null), "native bounds short circuit");
            var captured = destination.Capture(); captured.records[0].appearance[0] = null;
            Need(destination.TryReadAppearance(0, 0, out _), "snapshot deep ownership");
        }

        private static void Persistence(LovePlusCapsuleHistory history)
        {
            var path = Path.Combine(Path.GetTempPath(), "loveplus-capsule-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            try
            {
                var sentinel = Path.Combine(path, "save02.json"); File.WriteAllText(sentinel, "existing unrelated player data");
                var store = new LovePlusJsonSaveStore(path);
                Need(store.LoadCapsuleHistory() == null && Directory.GetFiles(path).Length == 1, "missing old history is not initialized");
                var snapshot = history.Capture(); snapshot.loaded_mark = 173;
                snapshot.records[0].appearance[41] = null; snapshot.records[1].clock = null; snapshot.records[2].used = null;
                var source = LovePlusCapsuleHistory.Restore(snapshot);
                store.SaveCapsuleHistory(source);
                var expected = JsonConvert.SerializeObject(source.Capture());
                Need(JsonConvert.SerializeObject(store.LoadCapsuleHistory().Capture()) == expected, "126 partial records and raw load mark survive public JSON");
                store.SaveCapsuleHistory(source);
                var primary = Path.Combine(path, "common-capsule-history.json");
                File.WriteAllText(primary, "corrupt");
                Need(JsonConvert.SerializeObject(store.LoadCapsuleHistory().Capture()) == expected, "valid backup fallback");
                store.SaveCapsuleHistory(source);
                Need(File.ReadAllText(primary + ".bak") != "corrupt", "bad primary does not rotate over valid backup");
                File.WriteAllText(primary, "broken primary"); File.WriteAllText(primary + ".bak", "broken backup");
                Expect<FormatException>(() => store.LoadCapsuleHistory());
                Need(File.ReadAllText(primary) == "broken primary" && File.ReadAllText(primary + ".bak") == "broken backup", "failed read preserves originals");
                File.Delete(primary); Directory.CreateDirectory(primary);
                Expect<IOException>(() => store.SaveCapsuleHistory(source));
                Need(!File.Exists(primary + ".tmp") && File.ReadAllText(sentinel) == "existing unrelated player data", "save failure / unrelated slot isolation");
            }
            finally { Directory.Delete(path, true); }
        }

        private static LovePlusCoordinateAppearance InputAppearance(int seed)
        {
            var value = new LovePlusCoordinateAppearance();
            for (var index = 0; index < 4; index++) { value.Cloth[index] = 100 + seed + index; value.Variants[index] = (uint)((seed + index) % 256); }
            for (var index = 0; index < 3; index++) value.GeneratedItems[index] = 300 + seed + index;
            for (var index = 0; index < 7; index++) value.Items[index] = 303 + seed + index;
            value.Hair = 500 + seed; value.HairVariant = (uint)(seed * 257 % 65536);
            value.Color = new uint[] { (uint)(seed % 256), (uint)((seed + 22) % 256), (uint)((seed + 33) % 256) };
            value.SuntanMode = 1; value.SuntanStrength = 2; value.ColorKind = 3;
            return value;
        }
        private static byte[] Semantic(LovePlusCoordinateAppearance look) { var bytes = look.ToNativeDescriptor(); return offsets.Select(offset => bytes[offset]).ToArray(); }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException("Capsule history: " + message); }
        private static void Expect<T>(Action action) where T : Exception { checks++; try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
    }
}
