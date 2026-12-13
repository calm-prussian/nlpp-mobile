using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusActivityPropsSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Debug.Log("LOVEPLUS_LPLUS_ACTIVITY_PROPS_OK: " + Verify(Directory.GetCurrentDirectory()) + " original1f3664 cases.");
        }
        public static int Verify(string root)
        {
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lplus_activity_props_native.json")));
            var count = 0;
            foreach (var row in document["cases"].Concat(document["alternateCases"] ?? new JArray()))
            {
                var alternate = row.Parent == document["alternateCases"];
                var plan = LovePlusLplusActivityProps.Resolve((int)row[0], (sbyte)row[1], (byte)row[2], (int)row[3], (int)row[4], alternate);
                var manual = Enumerable.Repeat(-1, 7).ToArray();
                if (plan.ManualItem >= 0) manual[4] = plan.ManualItem;
                var visible = (int[])manual.Clone();
                if (plan.VisibleSlot >= 0) visible[plan.VisibleSlot] = plan.VisibleItem;
                if (plan.CoordinateContext != (int)row[5] || plan.CoordinateBackground != (int)row[6] ||
                    !manual.SequenceEqual(row[7].ToObject<int[]>()) || !visible.SequenceEqual(row[8].ToObject<int[]>()) ||
                    plan.RemoveCategoryOne != (bool)row[9])
                    throw new InvalidOperationException("Original L+ activity props differ: " + row);
                var source = new LovePlusCoordinateAppearance { Items = manual };
                var composed = plan.ApplyVisible(source);
                if (!composed.Items.SequenceEqual(visible) || !source.Items.SequenceEqual(manual))
                    throw new InvalidOperationException("L+ visible activity overlay mutated its Fashion owner.");
                count++;
            }
            var categoryOne = Enumerable.Range(0, 728).First(item => LovePlusLoverDateAccessories.GetItem(item)?.category == 1);
            var original = new LovePlusCoordinateAppearance();
            original.Items[4] = original.GeneratedItems[0] = categoryOne;
            var removed = LovePlusLplusActivityProps.Resolve(0, 1, 3, 0, 1).ApplyVisible(original);
            if (removed.Items[4] != -1 || removed.GeneratedItems[0] != -1 || original.Items[4] != categoryOne)
                throw new InvalidOperationException("Original activity1/2/26 category1 visibility filter differs.");
            return count;
        }
    }
}
