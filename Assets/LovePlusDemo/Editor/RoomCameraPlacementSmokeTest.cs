using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class RoomCameraPlacementSmokeTest
    {
        public static int Verify(string root)
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/room_camera_placement_native.json")));
            var initial = document["initial_matrix"].Select(value => (float)value).ToArray();
            foreach (var row in document["cases"])
            {
                var valid = LovePlusRoomCameraPlacementData.TryGet((int)row["scene"], (uint)row["mode"],
                    out var position, out var yaw);
                for (var model = 0; model < 4; model++)
                {
                    var written = valid && ((int)row["present"] & (1 << model)) != 0;
                    var expected = written ? position : new float[] { 10 + model, 20 + model, 30 + model };
                    Need(expected.SequenceEqual(row["main"][model]["position"].Select(value => (float)value)) &&
                        (written ? yaw : .25f + model) == (float)row["main"][model]["yaw"],
                        "Original1cfea8 main translation/yaw fields differ.");
                }
                var matrix = valid ? LovePlusRoomCameraPlacementData.NativeMatrices[(int)row["scene"] / 3 * 4 + (int)row["mode"]] : initial;
                foreach (var auxiliary in row["auxiliary"])
                    Need(matrix.SequenceEqual(auxiliary.Select(value => (float)value)),
                        "Original independent auxiliary matrix differs: " + row["scene"] + "/" + row["mode"] + "/" + row["present"] + ": " + string.Join(",", matrix) + " vs " + auxiliary);
            }
            return document["cases"].Count();
        }
        public static void RunFromCommandLine()
        {
            Debug.Log("LOVEPLUS_ROOM_CAMERA_PLACEMENT_PASS: " + Verify(Path.GetFullPath(Path.Combine(Application.dataPath, ".."))) +
                " actual ARM main-field/aux-matrix writes; constructor copy and later camera mode remain separate.");
        }
        private static void Need(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
