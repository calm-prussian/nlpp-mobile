using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class OrdinarySceneBackupSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var data = JObject.Parse(File.ReadAllText("tools/data/ordinary_scene_backup_native.json"));
            Check(new LovePlusOrdinaryScenePresentationState(), data["initial"]);
            foreach (var sequence in data["sequences"])
            {
                var state = State(1, (byte)sequence["status"]);
                foreach (var row in sequence["rows"])
                {
                    var args = row["arguments"].ToObject<long[]>();
                    bool? result = null;
                    switch ((string)row["op"])
                    {
                        case "selectors": state.CameraSelector = (short)args[0]; state.MotionSelector = unchecked((int)args[1]); break;
                        case "backup": result = state.Backup(); break;
                        case "restore": result = state.Restore(); break;
                        case "all": state.SetAll((uint)args[0], (uint)args[1]); break;
                        case "slot": state.SetSlot((uint)args[0], (uint)args[1], (uint)args[2]); break;
                        case "select": state.Select((byte)args[0]); break;
                    }
                    if (result.HasValue && result != ((int)row["result"] != 0)) Fail("Backup consumption", row);
                    Check(state, row["state"]);
                }
            }
            foreach (var row in data["setters"])
            {
                var state = State((byte)row[0], (byte)row[1]);
                state.SetSlot((uint)row[2], (uint)row[3], (uint)row[4]);
                Check(state, row[5]);
            }
            foreach (var row in data["broadcasts"])
            {
                var state = State((byte)row[0], (byte)row[1]);
                state.SetAll((uint)row[2], (uint)row[3]);
                Check(state, row[4]);
            }
            foreach (var row in data["frames"])
            {
                //The production host owns command bindings. The pure state test
                //compares the original duration sink at the actual statement ABI.
                if ((int)row["native"] != 517 || (int)row["presence"] < 2) continue;
                var camera = row["sinks"].First(s => (string)s[0] == "0x22dc90");
                if (LovePlusOrdinaryScenePresentationState.RestoreDuration(row["arguments"].ToObject<uint[]>()) != (uint)camera[3])
                    Fail("Restore duration", row);
            }
            var rendered = new LovePlusOrdinaryScenePresentationState();
            rendered.CompleteRender();
            if (rendered.RenderStatus != 1) throw new InvalidOperationException("Successful render must enter status1.");
            rendered.Select(rendered.ActiveIndex);
            if (rendered.RenderStatus != 2) throw new InvalidOperationException("Reselecting current slot must invalidate presentation.");
            Debug.Log("LOVEPLUS_ORDINARY_SCENE_BACKUP_OK setters=" + data["setters"].Count() + " broadcasts=" + data["broadcasts"].Count() + " frames=" + data["frames"].Count());
        }

        private static LovePlusOrdinaryScenePresentationState State(byte active, byte status)
        {
            var state = new LovePlusOrdinaryScenePresentationState();
            state.Select(active);
            //Explicit native fixture precondition, including disabled/invalid
            //statuses. Production only advances this through its renderer.
            typeof(LovePlusOrdinaryScenePresentationState).GetProperty("RenderStatus").SetValue(state, status);
            return state;
        }

        private static void Check(LovePlusOrdinaryScenePresentationState state, JToken expected)
        {
            if (state.CameraSelector != (short)expected["camera"] || state.MotionSelector != (int)expected["motion"] ||
                state.ActiveIndex != (byte)expected["active"] || state.RenderStatus != (byte)expected["status"] ||
                state.HasBackup != (bool)expected["backed"] || state.SavedCameraSelector != (short)expected["saved_camera"] ||
                state.SavedMotionSelector != (int)expected["saved_motion"])
                Fail("Studio selectors/lifetime", expected);
            for (var index = 0; index < 4; index++)
                if (state.GetMode(index) != (byte)expected["modes"][index] || state.GetFlag(index) != (byte)expected["flags"][index] ||
                    state.GetSavedMode(index) != (byte)expected["saved_modes"][index] || state.GetSavedFlag(index) != (byte)expected["saved_flags"][index])
                    Fail("Studio mode slots", expected);
        }

        private static void Fail(string label, JToken row) => throw new InvalidOperationException(label + " differs from original ARM: " + row);
    }
}
