using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static partial class PhotographyFeedbackSmokeTest
    {
        private static void VerifyBodySettings(string root, ref int skippedFixtures)
        {
            var fixturePath = Path.Combine(root, "tools/data/photography_body_settings_native.json");
            if (File.Exists(fixturePath))
            {
                foreach (var row in JArray.Parse(File.ReadAllText(fixturePath)))
                {
                    var game = new ScenarioGameState();
                    LovePlusCameraWork.InitializeNewPlayer(game);
                    var work = new LovePlusCameraWork(game);
                    work.ApplyOriginalSelection(0,(int)row["body"]);
                    var settings = work.CaptureOriginalSettings();
                    var balance = settings[9] == 1 ? settings[10] : 0;
                    var positive = settings[9] == 2 ? settings[10] : 0;
                    var negative = settings[9] == 3 ? settings[10] : 0;
                    var values = new[]{negative,positive,settings[6],settings[7],settings[8],settings[5],balance,settings[4]};
                    if (!values.SequenceEqual(row["values"].Values<int>())) throw new Exception("Original173d68 settings differs: "+row);
                    foreach (var delta in new[]{-70,-10,0,10,70})
                    {
                        var feedback = new LovePlusPhotographyFeedback(0,0,2,8,180,settings[9],settings[10]);
                        var expected = new LovePlusPhotographyEmotion(0,0,2,balance,positive,negative);
                        feedback.Emotion.ApplyDelta(delta); expected.ApplyDelta(delta);
                        if (feedback.Emotion.Value != expected.Value || feedback.Emotion.LastDelta != expected.LastDelta)
                            throw new Exception("Selected camera body did not reach actual feedback emotion.");
                    }
                }
            }
            else
            {
                skippedFixtures++;
            }
            var fresh = new LovePlusLoverDateScriptState();
            if(fresh.ReadPhotographyLoadedRecordCount()!=0)throw new Exception("OriginalDate constructor count differs.");
            var snapshot=fresh.CaptureSnapshot(); snapshot.loaded_record_count_32a=8;
            var restored=LovePlusLoverDateScriptState.Restore(snapshot);
            if(restored.ReadPhotographyLoadedRecordCount()!=8)throw new Exception("Loaded record count was not preserved.");
            snapshot.loaded_record_count_32a=null;
            var unknown=LovePlusLoverDateScriptState.Restore(snapshot);
            try { unknown.ReadPhotographyLoadedRecordCount(); throw new Exception("Legacy count was fabricated."); }
            catch(InvalidOperationException) { }
            Debug.Log("PHOTOGRAPHY BODY SETTINGS 11 + legacy Date32a PASS");
        }
    }
}
