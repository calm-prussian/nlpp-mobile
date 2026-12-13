using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class BloodFortuneSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("tools/data/blood_fortune_native.json"));
            var template = LovePlusPlayerProfile.CreateDefault();
            foreach (var row in fixture["rows"])
            {
                var date = new DateTime(2026, (int)row[0], (int)row[1]);
                var index = (int)row[3];
                var profile = new LovePlusPlayerProfile(template.FamilyName, template.GivenName,
                    template.FamilyNameReading, template.GivenNameReading, template.HandleName,
                    template.BirthMonth, template.BirthDay, (LovePlusBloodType)(index + 1), template.Birthplace);
                var state = new ScenarioGameState();
                var owner = new LovePlusLoverCallingConditionContext(state, new Unavailable(), () => 0, date, profile);
                var before = Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot());
                var actual = owner.Evaluate((short)row[2], (uint)row[4], (uint)index, (short)row[5]);
                if (actual != (bool)row[6]) throw new InvalidOperationException("Original blood condition differs: " + row);
                if (before != Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot()))
                    throw new InvalidOperationException("Private blood RNG mutated gameplay state.");
            }
            if (LovePlusLocalWebPages.NativeBloodType(LovePlusBloodType.Unknown).HasValue)
                throw new InvalidOperationException("Unknown profile blood became native A.");
            Debug.Log("BloodFortuneSmokeTest PASS2520 original133/134/profile enum mapping/private RNG conditions.");
        }
        private sealed class Unavailable : ILovePlusLoverDreamConditionInput
        {
            public bool TryRead(LovePlusLoverDreamField field, int index, out long value) { value = 0; return false; }
            public bool TryWrite(LovePlusLoverDreamField field, int index, long value) => false;
        }
    }
}
