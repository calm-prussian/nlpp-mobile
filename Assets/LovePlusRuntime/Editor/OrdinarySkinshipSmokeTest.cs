using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class OrdinarySkinshipSmokeTest
    {
        private sealed class ResourceHost : LovePlusLegacySkinshipResources.IHost
        {
            public void Release(uint id) { }
            public void Request(uint id, Action<byte[]> done)
            {
                var file = id >> 16 == 0xfee ? "Package_04069/atsj_judge.ssb" : id >> 16 == 0xff0 ?
                    "Package_04071/atsm_motion_0.ssb" : "Package_04070/atsr_" + new[] { "tkn", "kby", "ang" }[(id & 65535) - 1] + ".ssb";
                done(File.ReadAllBytes("extracted/partition0/romfs/Image/" + file));
            }
        }
        public static void RunFromCommandLine()
        {
            var data = JObject.Parse(File.ReadAllText("tools/data/ordinary_skinship_native.json"));
            var checks = 0;
            foreach (var row in data["inputs"])
            {
                var input = new LovePlusLegacyOrdinaryInput(action: 99, axis: 98);
                LovePlusLegacyOrdinaryInput.Request request;
                var accepted = (bool)row["held"] ? input.Held((int)row["region"], (byte)row["gesture"],
                    (bool)row["enabled"], (bool)row["active"], (byte)row["mode19"], out request) :
                    input.Tap((int)row["region"], (short)row["y"], (byte)row["mode19"], out request);
                Require(accepted == row["calls"].Any() && input.GestureReset == (bool)row["reset"] &&
                    input.Action == (byte)row["action"] && input.Axis == (byte)row["axis"], "D2 callback " + row);
                checks++;
            }
            foreach (var row in data["transitions"])
            {
                var input = new LovePlusLegacyOrdinaryInput((byte)row["mode"], (byte)row["previous_mode"], 7, 99,
                    (byte)row["action"], (byte)row["axis"]);
                var accepted = input.TryEnter((bool)row["live"], (byte)row["input_mode"], (byte)row["mode19"]);
                Require(accepted == ((int)row["result"] != 0) && new[] { input.Mode, input.EntryResult, input.PreviousMode, input.EntryCountdown }
                    .SequenceEqual(row["after"].Select(x => (byte)x)), "D2 entry " + row);
                checks++;
            }
            using var resources = new LovePlusLegacySkinshipResources(new ResourceHost());
            var girl = -1; uint previous = 0;
            foreach (var row in data["selection"])
            {
                if (girl != (int)row["girl"]) { girl = (int)row["girl"]; previous = 0; resources.CommitCharacter(girl, 0); }
                var scalar = (short)row["scalar"];
                var points = new LovePlusLegacySkinshipPoints(scalar, scalar, 0, 0, 1, 1, 1);
                var context = new LovePlusLegacyJudgeContext { HasPlayerOwner = true, Points = points, CharacterType = 0,
                    Feeling = 255, CurrentMilliseconds = () => 100001, RandomBelow = _ => 0, DateEvaluation = 0,
                    IsFirstMotionPlaying = () => false, IsSecondMotionPlaying = () => false,
                    IsModelMotionPlaying = () => false, IsVoicePlaying = () => false };
                var input = new LovePlusLegacyOrdinaryInput((byte)row["mode"], action: (byte)row["input_action"], axis: (byte)row["axis"]);
                var request = input.Capture((int)row["raw_region"], 0);
                var selected = LovePlusLegacyReactionSelection.Select(resources, request.Mode, request.Action, request.Axis,
                    request.Region, request.Variant, 0, context, new LovePlusLegacySkinshipVoiceSelection.Input(0, 3, 4, 1, 0),
                    0, previous, 0, false, false, _ => 0);
                if (selected.HasResponse) previous = selected.Reaction;
                var expected = row["output"].Select(x => (byte)x).ToArray();
                Require(selected.JudgeId == BitConverter.ToUInt32(expected, 0) && selected.Reaction == BitConverter.ToUInt32(expected, 4) &&
                    selected.VoiceToken == BitConverter.ToUInt32(expected, 8) && unchecked((uint)selected.MotionRow) == BitConverter.ToUInt32(expected, 12) &&
                    selected.Kind == expected[16] && selected.Commands.SequenceEqual(expected.Skip(19).Take(6)) &&
                    selected.Values.SequenceEqual(Enumerable.Range(0, 6).Select(i => BitConverter.ToInt16(expected, 26 + i * 2))) &&
                    selected.HasResponse == ((int)row["result"] != 0), "D2 selection actual=" + selected.JudgeId + "/" + selected.Reaction + "/" + selected.VoiceToken + "/" + selected.MotionRow + " expected=" + row);
                var changes = new System.Collections.Generic.List<int[]>();
                LovePlusLegacyReactionEffects.Apply(selected.Commands, selected.Values, new LovePlusLegacyReactionState(),
                    points, false, 100001, delta => changes.Add(new[] { 0x26aaf8, delta }),
                    delta => changes.Add(new[] { 0xcca000, delta }), delta => changes.Add(new[] { 0xcca004, delta }));
                Require(new int[] { points.First, points.Second, points.Signed, points.Reserve }.SequenceEqual(row["points"].Select(x => (int)x)) &&
                    selected.Commands.SequenceEqual(row["commands_after"].Select(x => (byte)x)) &&
                    selected.Values.SequenceEqual(row["values_after"].Select(x => (short)x)) &&
                    JToken.DeepEquals(JArray.FromObject(changes), row["changes"]), "D2 effects " + row);
                checks++;
            }
            Debug.Log("LOVEPLUS_ORDINARY_SKINSHIP_OK cases=" + checks);
            // Existing D5 callers now use the same selection implementation.
            LegacySkinshipComposedSmokeTest.RunFromCommandLine();
            LegacySkinshipSessionSmokeTest.RunFromCommandLine();
            LegacyJudgeSelectionSmokeTest.RunFromCommandLine();
            LegacyReactionStateSmokeTest.RunFromCommandLine();
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
