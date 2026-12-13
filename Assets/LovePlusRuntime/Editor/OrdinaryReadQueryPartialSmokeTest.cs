using System;
using System.Linq;

namespace LovePlus.Scenario.Editor
{
    //Pure CPU transport checks. No owner construction, scene, resource or UI
    //is synthesized; original native105 ABI is independently in the ARM data.
    public static class OrdinaryReadQueryPartialSmokeTest
    {
        public static string RunChecks()
        {
            const uint known = 0x4c510180, kindKey = known + 6;
            var forcedKey = LovePlusLoverPlayerNameSession.DailyValuesKey + 4;
            var count = 0;
            var empty = new ScenarioGameState();
            Need(!LovePlusLoverPlayerNameSession.TryReadEffectiveKind(empty, out _) &&
                empty.SnapshotNativeValues().Count == 0, "Unknown override became zero."); count++;
            foreach (var kind in new uint[] { 0, 1, 4, 65535, 65536, uint.MaxValue })
            {
                var state = new ScenarioGameState(); state.WriteNativeValue(kindKey, kind);
                var before = Fingerprint(state);
                Need(!LovePlusLoverPlayerNameSession.TryReadEffectiveKind(state, out _) && before == Fingerprint(state),
                    "Known kind fabricated missing override."); count++;
                state.WriteNativeValue(forcedKey, 0); before = Fingerprint(state);
                Need(LovePlusLoverPlayerNameSession.TryReadEffectiveKind(state, out var actual) && actual == kind &&
                    before == Fingerprint(state), "Native105 narrowed kind or required pronunciation/full-owner markers."); count++;
            }
            foreach (var forced in new uint[] { 1, 128, 255 })
            {
                var state = new ScenarioGameState(); state.WriteNativeValue(forcedKey, forced);
                var before = Fingerprint(state);
                Need(LovePlusLoverPlayerNameSession.TryReadEffectiveKind(state, out var kind) && kind == 0 &&
                    before == Fingerprint(state), "Nonzero override read an unrelated missing kind/code."); count++;
            }
            var markerOnly = new ScenarioGameState();
            markerOnly.WriteNativeValue(known, 1);
            markerOnly.WriteNativeValue(LovePlusLoverPlayerNameSession.DailyKnownKey, 1);
            markerOnly.WriteNativeValue(kindKey, 3);
            Need(!LovePlusLoverPlayerNameSession.TryReadEffectiveKind(markerOnly, out _),
                "Aggregate known marker replaced missing actual override."); count++;
            markerOnly.WriteNativeValue(forcedKey, 256);
            var invalidBefore = Fingerprint(markerOnly);
            Expect<FormatException>(() => LovePlusLoverPlayerNameSession.TryReadEffectiveKind(markerOnly, out _));
            Need(invalidBefore == Fingerprint(markerOnly), "Invalid override changed name metadata."); count++;
            return "LOVEPLUS_ORDINARY_READ_PARTIAL_OK cases=" + count + " override-first/raw32/no-pronunciation/no-fabrication/unchanged";
        }
        private static string Fingerprint(ScenarioGameState state) => string.Join(",", state.CaptureSnapshot().native_values
            .OrderBy(value => value.id).Select(value => value.id + ":" + value.value));
        private static void Need(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        private static void Expect<T>(Action action) where T : Exception
        {
            try { action(); } catch (T) { return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }
    }
}
