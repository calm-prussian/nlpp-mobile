using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class CapsulePlaybackInputsSmokeTest
    {
        private static int checks;
        private static int[] offsets;
        public static void RunFromCommandLine()
        {
            checks = 0;
            var catalog = LovePlusCapsuleGalleryCatalog.FromJson(File.ReadAllText(Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_CATALOG")));
            var native = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/capsule_playback_inputs_native.json")));
            var historyNative = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/capsule_history_native.json")));
            offsets = historyNative["semantic_offsets"].ToObject<int[]>();
            var rtc = new DateTime(2030, 2, 3, 23, 41, 59, 987, DateTimeKind.Local);
            foreach (var expected in native["rows"])
            {
                var girl = (int)expected["girl"]; var index = (int)expected["index"];
                var entry = catalog.RequireEntry($"capsule:{girl}:{index}");
                var presence = LovePlusCapsulePlaybackInputs.OwnerPresence.Present;
                var history = LovePlusCapsuleHistory.CreateNativeConstructed(); history.Reset();
                var source = (string)expected["source"];
                uint? associatedGirl = (uint)((girl + 1) % 3);
                if (source == "history") { history.TryWriteAppearance(girl, index, InputAppearance(girl * 42 + index)); associatedGirl = null; }
                if (source == "absent_owner") { history = null; presence = LovePlusCapsulePlaybackInputs.OwnerPresence.Absent; associatedGirl = null; }
                var before = history == null ? null : JsonConvert.SerializeObject(history.Capture());
                var result = LovePlusCapsulePlaybackInputs.Prepare(entry, rtc, presence, history, associatedGirl,
                    (g, background, filter) => throw new InvalidOperationException("Unexpected associated Fashion fallback."));
                var actual = result.CaptureAppearance();
                Need(Semantic(actual).SequenceEqual(expected["appearance"].ToObject<byte[]>()), "369 actual43d6c0 semantic projections");
                Need(actual.Items.All(value => value == -1), "only manual slots cleared");
                Need(history == null || JsonConvert.SerializeObject(history.Capture()) == before, "history reads do not mutate public bank");
                Need(result.UsesHistoryClock == (source == "history") && result.Source == (source == "history" ? LovePlusCapsulePlaybackInputs.AppearanceSource.History : LovePlusCapsulePlaybackInputs.AppearanceSource.ConstructedDefault), "clock and appearance source chosen independently");
                Need(result.Clock.Hour == 12 && result.Clock.Kind == DateTimeKind.Unspecified &&
                    (source == "history" ? result.Clock == new DateTime(2000, 1, 1, 12, 0, 0) : result.Clock.Minute == 41 && result.Clock.Second == 59 && result.Clock.Millisecond == 987), "hour12 retains actual selected minutes/seconds/milliseconds");
                actual.GeneratedItems[0] = 9876;
                Need(result.CaptureAppearance().GeneratedItems[0] != 9876, "frozen descriptor is privately owned");
            }
            var selected = catalog.RequireEntry("capsule:0:0");
            foreach (var test in historyNative["clock_cases"])
            {
                var history = LovePlusCapsuleHistory.CreateNativeConstructed(); history.Reset(); history.TryWriteAppearance(0, 0, InputAppearance(0));
                var snapshot = history.Capture(); snapshot.records[0].clock = (long)test["input"];
                history = LovePlusCapsuleHistory.Restore(snapshot);
                var result = LovePlusCapsulePlaybackInputs.Prepare(selected, rtc, LovePlusCapsulePlaybackInputs.OwnerPresence.Present, history, null);
                var valid = (bool)test["written"];
                Need(result.UsesHistoryClock == valid, "129 original clock reader decisions");
                if (valid)
                {
                    var fields = test["expanded"].ToObject<int[]>();
                    Need(result.Clock == new DateTime(fields[0], fields[1], fields[2], 12, fields[4], fields[5], fields[6]) && result.RawSelectedClock == (long)test["input"], "native alias raw retained with expanded civil date");
                }
                else Need(result.Clock == new DateTime(2030, 2, 3, 12, 41, 59, 987), "invalid known history clock falls back to actual RTC");
            }
            AssociatedAndUnknowns(catalog, rtc);
            Debug.Log("LOVEPLUS_CAPSULE_PLAYBACK_INPUTS_OK: " + checks + " original projection / clock / unknown / ownership checks");
        }

        private static void AssociatedAndUnknowns(LovePlusCapsuleGalleryCatalog catalog, DateTime rtc)
        {
            var entry = catalog.RequireEntry("capsule:0:0");
            var history = LovePlusCapsuleHistory.CreateNativeConstructed(); history.Reset();
            var current = InputAppearance(9); var before = current.ToNativeDescriptor(); var calls = 0;
            Func<uint, int, bool, LovePlusCoordinateAppearance> capture = (girl, background, filter) =>
            { Need(girl == 0 && background == 0x8b && !filter, "actual associated41d7ac arguments"); calls++; return current; };
            var result = LovePlusCapsulePlaybackInputs.Prepare(entry, rtc, LovePlusCapsulePlaybackInputs.OwnerPresence.Present, history, 0, capture);
            Need(calls == 1 && result.Source == LovePlusCapsulePlaybackInputs.AppearanceSource.AssociatedFashion && !result.UsesHistoryClock, "known unused associated fallback");
            Need(current.ToNativeDescriptor().SequenceEqual(before) && result.CaptureAppearance().GeneratedItems.SequenceEqual(current.GeneratedItems) && result.CaptureAppearance().Variants.SequenceEqual(current.Variants), "associated manual cleanup does not alter source/generated/variants");
            Expect<InvalidOperationException>(() => LovePlusCapsulePlaybackInputs.Prepare(entry, rtc, LovePlusCapsulePlaybackInputs.OwnerPresence.Unknown, null, null, capture));
            Expect<ArgumentException>(() => LovePlusCapsulePlaybackInputs.Prepare(entry, rtc, LovePlusCapsulePlaybackInputs.OwnerPresence.Present, null, 0, capture));
            Expect<ArgumentException>(() => LovePlusCapsulePlaybackInputs.Prepare(entry, rtc, LovePlusCapsulePlaybackInputs.OwnerPresence.Absent, history, 0, capture));
            Expect<InvalidOperationException>(() => LovePlusCapsulePlaybackInputs.Prepare(entry, rtc, LovePlusCapsulePlaybackInputs.OwnerPresence.Present, history, null, capture));
            Expect<InvalidOperationException>(() => LovePlusCapsulePlaybackInputs.Prepare(entry, rtc, LovePlusCapsulePlaybackInputs.OwnerPresence.Present, history, 0));
            Expect<InvalidOperationException>(() => LovePlusCapsulePlaybackInputs.Prepare(entry, rtc, LovePlusCapsulePlaybackInputs.OwnerPresence.Present, LovePlusCapsuleHistory.CreateUnknown(), 0, capture));
            Need(calls == 1, "unknown inputs fail before associated Fashion side effects");
            history.TryWriteAppearance(0, 0, InputAppearance(0));
            var laterRtc = new DateTime(2190, 1, 1, 23, 17, 35, 456);
            var overriddenRtc = LovePlusCapsulePlaybackInputs.Prepare(entry, laterRtc, LovePlusCapsulePlaybackInputs.OwnerPresence.Present, history, null);
            Need(overriddenRtc.UsesHistoryClock && overriddenRtc.Clock.Year == 2000, "RTC is not rejected before historical override");
            var actualLaterRtc = LovePlusCapsulePlaybackInputs.Prepare(entry, laterRtc, LovePlusCapsulePlaybackInputs.OwnerPresence.Absent, null, null);
            Need(actualLaterRtc.Clock == new DateTime(2190, 1, 1, 12, 17, 35, 456), "RTC fallback is not subjected to history-only SDK guard");
            var complete = history.Capture();
            for (var field = 0; field < 42; field++)
            {
                var partial = LovePlusCapsuleHistory.Restore(complete).Capture(); partial.records[0].appearance[field] = null;
                Expect<InvalidOperationException>(() => LovePlusCapsulePlaybackInputs.Prepare(entry, rtc, LovePlusCapsulePlaybackInputs.OwnerPresence.Present, LovePlusCapsuleHistory.Restore(partial), 0, capture));
            }
            var missingClock = LovePlusCapsuleHistory.Restore(complete).Capture(); missingClock.records[0].clock = null;
            Expect<InvalidOperationException>(() => LovePlusCapsulePlaybackInputs.Prepare(entry, rtc, LovePlusCapsulePlaybackInputs.OwnerPresence.Present, LovePlusCapsuleHistory.Restore(missingClock), 0, capture));
            Need(calls == 1, "unknown historical fields are not treated as known-unavailable fallback");
            var invalidLook = LovePlusCapsuleHistory.Restore(complete).Capture(); invalidLook.records[0].appearance[0] = invalidLook.records[0].appearance[1] = 255;
            result = LovePlusCapsulePlaybackInputs.Prepare(entry, rtc, LovePlusCapsulePlaybackInputs.OwnerPresence.Present, LovePlusCapsuleHistory.Restore(invalidLook), 0, capture);
            Need(calls == 2 && result.UsesHistoryClock && result.Clock.Year == 2000 && result.Source == LovePlusCapsulePlaybackInputs.AppearanceSource.AssociatedFashion, "invalid known appearance and valid clock use independent fallbacks");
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
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException("Capsule inputs: " + message); }
        private static void Expect<T>(Action action) where T : Exception { checks++; try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
    }
}
