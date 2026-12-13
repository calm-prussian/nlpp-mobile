using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverHairPreferenceSmokeTest
    {
        private sealed class Fixture { public sbyte[] initial, before; public Row[] rows; }
        private sealed class Row { public int length, style; public bool accepted; public sbyte[] expected; }

        public static void RunFromCommandLine()
        {
            var fixture = JsonConvert.DeserializeObject<Fixture>(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_hair_preferences_native.json")));
            var fresh = LovePlusLoverAppearanceState.CreateNew();
            if (!fresh.hair_preferences_215.SequenceEqual(fixture.initial))
                throw new InvalidOperationException("Original hair preference constructor differs.");
            foreach (var row in fixture.rows)
            {
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
                var appearance = progression.LoverMode.Appearance;
                appearance.hair_preferences_215 = (sbyte[])fixture.before.Clone();
                var independentCopy = appearance.Copy();
                appearance.CommitHairPreference(row.length, row.style, row.accepted);
                if (!appearance.hair_preferences_215.SequenceEqual(row.expected) ||
                    !independentCopy.hair_preferences_215.SequenceEqual(fixture.before))
                    throw new InvalidOperationException("Original hair preference commit or clone differs.");
                var save = LovePlusSaveCodec.Capture(progression, new ScenarioGameState(), 0);
                var restored = LovePlusSaveCodec.Restore(JsonConvert.DeserializeObject<LovePlusSaveDocument>(
                    JsonConvert.SerializeObject(save))).Progression.LoverMode.Appearance;
                if (!restored.hair_preferences_215.SequenceEqual(row.expected))
                    throw new InvalidOperationException("Hair preference save roundtrip differs.");
            }
            var legacy = JsonConvert.DeserializeObject<LovePlusLoverAppearanceState>("{}");
            if (legacy.Copy().hair_preferences_215 != null)
                throw new InvalidOperationException("Legacy hair preference history was invented.");
            try { legacy.CommitHairPreference(0, 0, true); }
            catch (NotSupportedException) { Debug.Log("LOVEPLUS_LOVER_HAIR_PREFERENCE_OK nativeCases=" + fixture.rows.Length); return; }
            throw new InvalidOperationException("Missing hair preference owner was silently accepted.");
        }
    }
}
