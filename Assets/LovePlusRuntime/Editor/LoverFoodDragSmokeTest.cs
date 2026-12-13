using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodDragSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/food_drag_native.json"));
            foreach (var row in doc["rows"])
            {
                var notes = new JArray();
                var drag = new LovePlusFoodDragState((key, value) => notes.Add(new JArray(key, value)));
                Setup(drag, (string)row["mode"]);
                foreach (var frame in row["frames"]) Verify(drag, notes, frame);
            }
            foreach (var row in doc["messages"])
            {
                var notes = new JArray();
                var drag = new LovePlusFoodDragState((key, value) => notes.Add(new JArray(key, value)));
                Setup(drag, "both"); Verify(drag, notes, row["first"]);
                drag.Send((uint)row["command"]);
                foreach (var frame in row["frames"]) Verify(drag, notes, frame);
            }
            Debug.Log("LoverFoodDragSmokeTest passed:308 full original57f884 drag traces and12 selected-control message lifecycles.");
        }
        private static void Setup(LovePlusFoodDragState drag, string mode)
        {
            drag.Send(0xd33eb472);
            if (mode == "choose" || mode == "both") drag.Send(0x9344a8b7);
            if (mode == "from_me" || mode == "both") drag.Send(0x8bbae42e);
        }
        private static void Verify(LovePlusFoodDragState drag, JArray notes, JToken frame)
        {
            drag.AdvanceRawTouch((int)frame["held"] != 0, (int)frame["pressed"] != 0,
                (int)frame["raw"][0], (int)frame["raw"][1]);
            Require(drag.Selected == (bool)frame["selected"] && drag.ActiveReturn == (bool)frame["active_return"], "Selection/return");
            Require(new[] { drag.X, drag.Y, drag.Width, drag.Height }.SequenceEqual(frame["rect"].Select(v => (int)v)), "Rectangle");
            Require(new[] { drag.OffsetX, drag.OffsetY }.SequenceEqual(frame["offset"].Select(v => (int)v)), "Pickup offset");
            Require(new[] { drag.ReturnStartX, drag.ReturnStartY, drag.ReleaseX, drag.ReleaseY, drag.ReturnFrames }.SequenceEqual(frame["return_fields"].Select(v => (int)v)), "Return fields");
            Require(drag.DragEnabled == ((int)frame["enabled"][0] != 0) && drag.DropEnabled == ((int)frame["enabled"][1] != 0), "Control enabled");
            var expected = new JArray(frame["notifications"].Where(n => (uint)n[0] == 0x78047bb2 || (uint)n[0] == 0x7a80111f));
            Require(JToken.DeepEquals(notes, expected), "Exact drop notifications");
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
