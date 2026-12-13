using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
namespace LovePlus.Scenario.Editor
{
    public static class LegacySkinshipComposedSmokeTest
    {
        private sealed class ResourceHost : LovePlusLegacySkinshipResources.IHost
        {
            public void Release(uint id) { }
            public void Request(uint id, Action<byte[]> done)
            {
                var name = id>>16 == 0xfee ? "Package_04069/atsj_judge.ssb" : id>>16 == 0xff0 ? "Package_04071/atsm_motion_0.ssb" : "Package_04070/atsr_tkn.ssb";
                done(File.ReadAllBytes("extracted/partition0/romfs/Image/"+name));
            }
        }
        public static void RunFromCommandLine() => UnityEngine.Debug.Log("LegacySkinshipComposedSmokeTest PASS " + Verify());
        public static int Verify()
        {
            var data=JObject.Parse(File.ReadAllText("tools/data/legacy_skinship_composed_native.json"));
            using var resources = new LovePlusLegacySkinshipResources(new ResourceHost());
            resources.CommitCharacter(0, 0);
            var checks=0;uint previous=0;
            foreach(var r in data["rows"])
            {
                var scalar=(short)r[4];var stage=(byte)r[3];var ctx=new LovePlusLegacyJudgeContext {HasPlayerOwner=true,Points=new LovePlusLegacySkinshipPoints(scalar,scalar,0,0,1,1,1),CharacterType=0,Feeling=255,Stage108=stage,CurrentMilliseconds=()=>100001,RandomBelow=n=>0,DateEvaluation=0,IsFirstMotionPlaying=()=>false,IsSecondMotionPlaying=()=>false,IsModelMotionPlaying=()=>false,IsVoicePlaying=()=>false};
                var region=(byte)r[2]; if(region==11)region=10;
                var selected = LovePlusLegacyReactionSelection.Select(resources, 5, (byte)r[0], (byte)r[1], region, 0, 0,
                    ctx, new LovePlusLegacySkinshipVoiceSelection.Input(0, 3, 4, 255, (sbyte)region), 0, previous, 0, false, false, n => 0);
                var expected = r[6].Select(x => (byte)x).ToArray();
                if (selected.JudgeId != BitConverter.ToUInt32(expected, 0) ||
                    unchecked((uint)selected.MotionRow) != BitConverter.ToUInt32(expected, 12) ||
                    selected.Reaction != BitConverter.ToUInt32(expected, 4) ||
                    selected.VoiceToken != BitConverter.ToUInt32(expected, 8) ||
                    selected.HasResponse != ((uint)r[5] != 0) ||
                    !selected.Commands.SequenceEqual(expected.Skip(19).Take(6)) ||
                    !selected.Values.SequenceEqual(Enumerable.Range(0, 6).Select(i => BitConverter.ToInt16(expected, 26 + i * 2))))
                    throw new Exception("Composed original55552c differs at " + checks + " row=" + r);
                if (selected.HasResponse) previous = selected.Reaction;
                checks++;
            }
            return checks;
        }
    }
}
