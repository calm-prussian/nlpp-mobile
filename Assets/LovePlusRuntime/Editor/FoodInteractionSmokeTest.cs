using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FoodInteractionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/food_interaction_native.json"));
            var notifications = new List<uint[]>();
            var owner = new LovePlusFoodInteractionState((key, value) => notifications.Add(new[] { key, value }));
            var count = 0;
            foreach (var row in proof["messages"])
            {
                notifications.Clear();
                owner.Restore((bool)row["dirty"] ? new LovePlusFoodInteractionState.Snapshot
                {
                    count = -1, last_touch_ns = 42, deadline_ns = 84,
                    from_her = true, face = true, choosing = true, from_me = true, timed = true
                } : new LovePlusFoodInteractionState.Snapshot());
                owner.Send((uint)row["command"], (uint)row["duration"], 123456789);
                Verify(owner, notifications, row["after"]); count++;
            }
            foreach (var row in proof["touches"])
            {
                notifications.Clear(); owner.Restore(new LovePlusFoodInteractionState.Snapshot());
                owner.Send(0x3bc76e1a, 0, 0); owner.Send(0xdfcf08ab, 1000, 0);
                var presses = (int)row["presses"]; var available = (int)row["available"] != 0;
                for (var index = 0; index < presses; index++) owner.AdvanceFromHer((ulong)index * 1000000, available, true);
                owner.AdvanceFromHer((ulong)(Math.Max(0, presses - 1) + (int)row["wait"]) * 1000000, available, false);
                Verify(owner, notifications, row["after"]); count++;
            }
            Debug.Log("LOVEPLUS_FOOD_INTERACTION_OK: " + count + " actual message and touch-boundary cases. Input owner only; complete food presentation remains separate.");
        }

        private static void Verify(LovePlusFoodInteractionState owner, List<uint[]> notifications, JToken expected)
        {
            var state = owner.Capture();
            var actual = JObject.FromObject(new
            {
                state.count, state.last_touch_ns, state.deadline_ns,
                flags = new[] { state.from_her ? 1 : 0, state.face ? 1 : 0, state.choosing ? 1 : 0, state.from_me ? 1 : 0, state.timed ? 1 : 0 },
                notifications
            });
            if (!JToken.DeepEquals(actual, expected)) throw new InvalidOperationException("Food input differs from original ARM: " + actual + " expected=" + expected);
        }
    }
}
