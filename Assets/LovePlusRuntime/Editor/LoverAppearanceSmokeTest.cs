using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverAppearanceSmokeTest
    {
        [Serializable] private sealed class Fixture
        {
            public LovePlusLoverAppearanceState initial;
            public Case[] aging;
            public Case[] exposure;
        }
        [Serializable] private sealed class Case
        {
            public LovePlusLoverAppearanceState before;
            public LovePlusLoverAppearanceState expected;
            public int days;
            public bool lover;
            public bool boundary;
            public uint kind;
        }

        public static void RunFromCommandLine()
        {
            var path = Path.Combine(Application.dataPath, "../tools/data/lover_appearance_native.json");
            // JsonUtility constructs absent nested objects, which turns old
            // fixture fields into invented appearance descriptors. The save
            // codec and nullable owner contract use Json.NET instead.
            var fixture = JsonConvert.DeserializeObject<Fixture>(File.ReadAllText(path));
            AssertSame(new LovePlusLoverAppearanceState(), fixture.initial, "constructor");
            foreach (var row in fixture.aging)
            {
                var state = row.before.Copy();
                state.AdvanceDays(row.days, row.lover, row.boundary);
                AssertSame(state, row.expected, "aging " + row.days);
            }
            foreach (var row in fixture.exposure)
            {
                var state = row.before.Copy();
                state.CommitExposure(row.kind, row.lover);
                AssertSame(state, row.expected, "exposure " + row.kind);
            }
            Debug.Log("LOVEPLUS_LOVER_APPEARANCE_OK aging=" + fixture.aging.Length + " exposure=" + fixture.exposure.Length);
        }

        private static void AssertSame(LovePlusLoverAppearanceState actual, LovePlusLoverAppearanceState expected, string label)
        {
            foreach (var field in typeof(LovePlusLoverAppearanceState).GetFields())
                if (!Equals(field.GetValue(actual), field.GetValue(expected)))
                    throw new InvalidOperationException(label + ": " + field.Name + " expected=" +
                        field.GetValue(expected) + " actual=" + field.GetValue(actual));
        }
    }
}
