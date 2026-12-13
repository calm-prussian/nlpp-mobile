using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class RenewalTouchSmokeTest
    {
        private sealed class Fixture { public Row[] rows; }
        private sealed class Row
        {
            public LovePlusRenewalTouchState before, expected;
            public int part;
            public bool tutorial;
        }
        public static void RunFromCommandLine()
        {
            var fixture = JsonConvert.DeserializeObject<Fixture>(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/renewal_touch_native.json")));
            var names = new[] { "State", "Score", "Attempts", "Level", "Timeouts", "SensitiveRun", "SamePartRun",
                "LastPart", "MildRun", "SensitiveMildRun", "HardFailure", "FailureReason", "Part", "Reaction", "FeelingDelta", "TutorialResult" };
            foreach (var row in fixture.rows)
            {
                var actual = row.before.Copy();
                actual.ApplyAcceptedPart(row.part, row.tutorial);
                foreach (var name in names)
                {
                    var field = typeof(LovePlusRenewalTouchState).GetField(name);
                    if (!Equals(field.GetValue(actual), field.GetValue(row.expected)))
                        throw new InvalidOperationException("Native touch difference " + name + ": " + JsonConvert.SerializeObject(row) +
                            "; actual=" + JsonConvert.SerializeObject(actual));
                }
            }
            var voices = new LovePlusRenewalVoiceCatalog(7);
            var owner = new LovePlusRenewalTouchOwner(0, 0, 0, true, voices);
            var accepted = 0; var completed = 0u; var voiceRequests = 0;
            owner.AcceptedInput += () => accepted++;
            owner.Completed += value => completed = value;
            owner.VoiceRequested += token => { if (token == 0) throw new InvalidOperationException("Empty voice request."); voiceRequests++; };
            owner.Step(0, false, 0, 0, true, true, false);
            owner.Step(0, false, 0, 0, true, true, false);
            // A miss or a different script owning the scene must not spend an attempt.
            owner.Step(0, true, 0, 0, true, true, false);
            owner.Step(0, true, 1, 0, false, true, true);
            if (owner.Snapshot.Attempts != 0) throw new InvalidOperationException("Touch consumed unavailable input.");
            foreach (var region in new byte[] { 1, 2, 3, 6, 9 })
            {
                owner.Step(0, true, region, 0, true, true, false);
                owner.Step(0, false, 0, 0, true, true, false);
                owner.Step(2, false, 0, 0, true, true, false);
            }
            owner.Step(0, false, 0, 0, true, true, false);
            owner.Step(0, false, 0, 0, true, true, false);
            if (!owner.IsComplete || completed != 2 || accepted != 5 || voiceRequests != 5)
                throw new InvalidOperationException("Original tutorial touch outcome did not complete through voice and budget gates.");
            owner.Step(50, true, 1, 0, true, true, false);
            if (accepted != 5) throw new InvalidOperationException("Completed touch accepted another input.");
            var failure = new LovePlusRenewalTouchOwner(0, 0, 0, true, new LovePlusRenewalVoiceCatalog(8));
            failure.Step(0, false, 0, 0, true, true, false);
            failure.Step(0, false, 0, 0, true, true, false);
            for (var index = 0; index < 3; index++)
            {
                failure.Step(20, false, 0, 0, true, true, false);
                failure.Step(0, false, 0, 0, true, true, false);
                failure.Step(2, false, 0, 0, true, true, false);
            }
            failure.Step(0, false, 0, 0, true, true, false);
            if (!failure.IsComplete || failure.Result != 1 || failure.Snapshot.TutorialResult != 3)
                throw new InvalidOperationException("Original three-timeout failure did not complete.");
            Debug.Log("LOVEPLUS_RENEWAL_TOUCH_OK nativeCases=" + fixture.rows.Length);
        }
    }
}
