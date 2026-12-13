using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class TutorialPopupMotionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var path = Path.Combine(Application.dataPath, "../tools/data/tutorial_popup_motion_native.json");
            var data = JObject.Parse(File.ReadAllText(path));
            var checks = 0;
            void Need(bool valid, string message)
            {
                if (!valid) throw new InvalidOperationException(message);
                checks++;
            }
            foreach (var trajectory in data["trajectories"])
            {
                var closing = trajectory.Value<bool>("closing");
                var fade = new LovePlusTutorialPopupFade(closing);
                Need(fade.Alpha == trajectory["began"]["alpha"][0].Value<byte>(), "Initial alpha differs.");
                foreach (var update in trajectory["updates"])
                {
                    var previous = fade.Alpha;
                    fade.Advance(update.Value<uint>("delta"));
                    var alpha = (JArray)update["alpha"];
                    Need(fade.Alpha == (alpha.Count == 0 ? previous : alpha[0].Value<byte>()), "Native alpha differs.");
                    Need(fade.Counter == update["after"].Value<uint>("counter"), "Native counter/sample ordering differs.");
                    Need(fade.IsComplete == (update["after"].Value<int>("state") == (closing ? 5 : 3)),
                        "Native close/open completed on a different update.");
                }
            }
            Need(LovePlusTutorialPopupMotionData.PressSound == 0x01000319 &&
                LovePlusTutorialPopupMotionData.ReleaseSound == 0x0100031a &&
                LovePlusTutorialPopupMotionData.PressX == 2 && LovePlusTutorialPopupMotionData.PressY == -2,
                "Original button feedback differs.");
            Debug.Log("LOVEPLUS_TUTORIAL_POPUP_MOTION_OK checks=" + checks + " original body/image ARM trajectories");
        }

        public static void RunRegressionsFromCommandLine()
        {
            RunFromCommandLine();
            TutorialPopupSmokeTest.RunRegressionsFromCommandLine();
        }
    }
}
