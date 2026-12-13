using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeMp3StateSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("build/native-draw-order/mp3-state.json"));
            if ((string)fixture["code_sha256"] != "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c")
                throw new InvalidDataException("Unverified MP3 fixture.");
            var database = LovePlusFashionDocument.FromJson(File.ReadAllText(
                "build/LovePlusContentFull/v1/performance/unity_fashion_v1.json"));
            var root = new GameObject("Original MP3 owner regression");
            try
            {
                var controller = root.AddComponent<LovePlusFashionPresentationController>();
                controller.Initialize(database);
                var states = (Array)typeof(LovePlusFashionPresentationController).GetField("states",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(controller);
                var count = 0;
                foreach (var row in fixture["cases"])
                {
                    var girl = (uint)row["girl"];
                    var state = states.GetValue((int)girl);
                    var type = state.GetType();
                    var slots = (uint?[])type.GetField("ItemSlots").GetValue(state);
                    var selectors = (uint?[])type.GetField("ClothSlotSelectors").GetValue(state);
                    var variants = (uint[])type.GetField("ClothSlotVariants").GetValue(state);
                    var resolutions = (LovePlusFashionResolution[])type.GetField("ClothSlots").GetValue(state);
                    var input = row["slots"].ToObject<int[]>();
                    for (var i = 0; i < 7; i++) slots[i] = input[i] < 0 ? (uint?)null : (uint)input[i];
                    for (var i = 0; i < 4; i++) { selectors[i] = null; variants[i] = 255; resolutions[i] = null; }
                    selectors[0] = (uint)row["body"];
                    variants[0] = (uint)row["variant"];
                    database.TryResolveCloth(LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl),
                        selectors[0].Value, 0, out resolutions[0]);
                    type.GetField("ClothSelector").SetValue(state, selectors[0].Value);
                    type.GetField("ClothVariant").SetValue(state, variants[0]);
                    type.GetField("HasCloth").SetValue(state, true);
                    type.GetField("HasCommittedFashion").SetValue(state, false);
                    type.GetField("HasPendingFashion").SetValue(state, true);
                    var beforeCapture = slots.ToArray();
                    controller.SetMp3Equip((uint)row["equip"], girl);
                    // Read-only inspection must not perform a native preparation.
                    if (!controller.CaptureItemVisualState(girl).ItemSlots.SequenceEqual(beforeCapture))
                        throw new InvalidOperationException("Inspection changed owner slots.");
                    foreach (var phase in new[] { "first", "second" })
                    {
                        controller.Commit(girl);
                        var expected = row[phase];
                        var actual = controller.CaptureItemVisualState(girl).ItemSlots.Select(v => v.HasValue ? (int)v.Value : -1);
                        if (!actual.SequenceEqual(expected["items"].ToObject<int[]>()))
                            throw new InvalidOperationException($"MP3 owner items differ: girl={girl}, body={row["body"]}, equip={row["equip"]}, phase={phase}, actual=[{string.Join(",", actual)}], expected={expected["items"]}");
                        for (var i = 0; i < 4; i++)
                            if ((selectors[i].HasValue ? (int)selectors[i].Value : -1) != (int)expected["cloth"][i][0] || variants[i] != (uint)expected["cloth"][i][1])
                                throw new InvalidOperationException($"MP3 cloth slot {i} differs: input={row}, actual={selectors[i]}/{variants[i]}");
                        if ((uint)type.GetField("Mp3Equip").GetValue(state) != (uint)expected["equip"])
                            throw new InvalidOperationException("Preparation modified equip byte.");
                        count++;
                    }
                }
                controller.ResetCharacter(1);
                controller.SetMp3Equip(0, 1); // Match this sequence's explicit ARM input, not constructor defaults.
                var commandState = states.GetValue(1);
                var commandVariants = (uint[])commandState.GetType().GetField("ClothSlotVariants").GetValue(commandState);
                for (var i = 0; i < 4; i++) commandVariants[i] = 255;
                var publications = 0;
                LovePlusCommittedFashionState published = null;
                controller.FashionCommitted += value => { published = value; publications++; };
                foreach (var row in fixture["commands"])
                {
                    var operation = (string)row["operation"];
                    var value = (uint)row["value"];
                    switch (operation)
                    {
                        case "cloth": controller.SetCloth(value, 0, 1); break;
                        case "equip": controller.SetMp3Equip(value, 1); break;
                        case "add": controller.AddItem(value, 1); break;
                        case "commit": controller.Commit(1); break;
                        default: throw new InvalidDataException("Unknown fixture operation.");
                    }
                    var actual = controller.CaptureItemVisualState(1).ItemSlots.Select(v => v.HasValue ? (int)v.Value : -1);
                    var expected = row["expected"];
                    if (!actual.SequenceEqual(expected["items"].ToObject<int[]>()))
                        throw new InvalidOperationException($"Public sequence item mismatch: {row}; actual={string.Join(",", actual)}");
                    var snapshot = controller.CaptureState(1);
                    var selectors = (uint?[])commandState.GetType().GetField("ClothSlotSelectors").GetValue(commandState);
                    for (var i = 0; i < 4; i++)
                        if ((selectors[i].HasValue ? (int)selectors[i].Value : -1) != (int)expected["cloth"][i][0] || commandVariants[i] != (uint)expected["cloth"][i][1])
                            throw new InvalidOperationException($"Public sequence cloth mismatch: {row}; slot={i}");
                    if (operation == "commit" && (published == null || !published.NativeActiveItemOrder.SequenceEqual(
                            expected["items"].ToObject<int[]>().Where(item => item >= 0).Select(item => (uint)item).Distinct())))
                        throw new InvalidOperationException("Committed model request does not match prepared owner order.");
                }
                foreach (var row in fixture["cloth_cases"])
                {
                    var girl = (uint)row["girl"];
                    controller.ResetCharacter(girl);
                    var state = states.GetValue((int)girl);
                    var type = state.GetType();
                    var slots = (uint?[])type.GetField("ItemSlots").GetValue(state);
                    var variants = (uint[])type.GetField("ClothSlotVariants").GetValue(state);
                    var input = row["slots"].ToObject<int[]>();
                    for (var i = 0; i < 7; i++) slots[i] = input[i] < 0 ? (uint?)null : (uint)input[i];
                    for (var i = 0; i < 4; i++) variants[i] = 255;
                    controller.SetCloth((uint)row["selector"], 0, girl);
                    var actual = slots.Select(value => value.HasValue ? (int)value.Value : -1);
                    var expected = row["expected"];
                    if (!actual.SequenceEqual(expected["items"].ToObject<int[]>()))
                        throw new InvalidOperationException($"Cloth-derived item slots differ: {row}; actual={string.Join(",", actual)}");
                    var selectors = (uint?[])type.GetField("ClothSlotSelectors").GetValue(state);
                    for (var i = 0; i < 4; i++)
                        if ((selectors[i].HasValue ? (int)selectors[i].Value : -1) != (int)expected["cloth"][i][0] || variants[i] != (uint)expected["cloth"][i][1])
                            throw new InvalidOperationException($"Cloth-derived slot {i} differs: {row}; actual={selectors[i]}/{variants[i]}");
                }
                Debug.Log($"LOVEPLUS_NATIVE_MP3_STATE_OK: owner_transitions={count}, public_commands={fixture["commands"].Count()}, publications={publications}, cloth_cases={fixture["cloth_cases"].Count()}");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
