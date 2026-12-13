using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class RenewalVoiceConditionsSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/renewal_voice_conditions_native.json")));
            foreach (var row in proof["rows"])
            {
                if (LovePlusRenewalVoiceConditions.Warmth((int)row[0], (int)row[1], (int)row[2]) != (int)row[3] ||
                    LovePlusRenewalVoiceConditions.NightCondition((int)row[0], (int)row[1], (int)row[2]) != ((int)row[4] != 0))
                    throw new InvalidOperationException("Original scene voice condition differs: " + row);
            }
            for (var cloth = 0; cloth <= ushort.MaxValue; cloth++)
            {
                var appearance = new LovePlusCoordinateAppearance { Hair = 0 };
                appearance.Cloth[0] = cloth;
                var expected = 0u;
                if (cloth < 32768)
                {
                    foreach (var id in proof["cloth_types"][1]) if ((int)id == cloth) expected = 16;
                    if (expected == 0) foreach (var id in proof["cloth_types"][0]) if ((int)id == cloth) expected = 8;
                }
                var actual = LovePlusRenewalVoiceConditions.Capture(483, new DateTime(2026, 4, 15, 12, 0, 0), appearance);
                if ((actual & 24) != expected) throw new InvalidOperationException("Original clothing condition differs: " + cloth);
                appearance.Cloth[3] = 1;
                if ((LovePlusRenewalVoiceConditions.Capture(483, new DateTime(2026, 4, 15, 12, 0, 0), appearance) & 24) != 0)
                    throw new InvalidOperationException("Outer clothing must suppress the two appearance conditions.");
            }
            foreach (var row in proof["model_rows"])
            {
                var appearance = new LovePlusCoordinateAppearance { Hair = (int)row[2] };
                appearance.Cloth[0] = (int)row[0]; appearance.Cloth[3] = (int)row[1];
                var before = Newtonsoft.Json.JsonConvert.SerializeObject(appearance);
                if ((LovePlusRenewalVoiceConditions.Capture(483, new DateTime(2026, 4, 15, 12, 0, 0), appearance) & 24) != (uint)row[3])
                    throw new InvalidOperationException("Original manual clothing/base-hair classification differs: " + row);
                if (before != Newtonsoft.Json.JsonConvert.SerializeObject(appearance))
                    throw new InvalidOperationException("Read-only voice classification changed the original descriptor.");
            }
            foreach (var missing in new[] { (LovePlusCoordinateAppearance)null,
                new LovePlusCoordinateAppearance { Cloth = null }, new LovePlusCoordinateAppearance { Cloth = new int[3] } })
            {
                var rejected = false;
                try { LovePlusRenewalVoiceConditions.Capture(483, new DateTime(2026, 4, 15), missing); }
                catch (InvalidOperationException) { rejected = true; }
                if (!rejected) throw new InvalidOperationException("Unknown clothing was accepted as an empty original descriptor.");
            }
            Debug.Log("LOVEPLUS_RENEWAL_VOICE_CONDITIONS_OK: 4224 original environment cases and all ushort clothing selectors + 340 actual model/base-hair blocks and unknown clothing rejection");
        }
    }
}
