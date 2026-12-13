using System;
using System.Collections;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusSettingsSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var count = Verify(Directory.GetCurrentDirectory());
            VerifyAudioSources();
            Debug.Log("LOVEPLUS_LPLUS_SETTINGS_OK: " + count + "; actual AudioSource current/new mute and gain isolation");
        }
        public static int Verify(string root)
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lplus_settings_native.json")));
            var count = 0;
            foreach (var row in document["cases"])
            {
                var state = new ScenarioGameState(); var settings = new LovePlusLplusSettings(state);
                if (!settings.EffectsEnabled) throw new InvalidOperationException("New L+ settings must enable effects.");
                state.WriteNativeValue(LovePlusLplusSettings.FlagsKey,(uint)row["initial"]);
                if ((bool)row["confirm"]) settings.SetEffectsEnabled((bool)row["enabled"]);
                if (state.ReadNativeValue(LovePlusLplusSettings.FlagsKey)!=(uint)row["flags"])
                    throw new InvalidOperationException("L+ option confirm/cancel differs from ARM: "+row);
                var restored=ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                if(new LovePlusLplusSettings(restored).EffectsEnabled!=settings.EffectsEnabled)
                    throw new InvalidOperationException("L+ option did not survive scenario-state serialization.");
                count++;
            }
            foreach (var row in document["volume_cases"])
            {
                var input=row["input"].ToObject<byte[]>();var expected=row["output"].ToObject<byte[]>();
                var state=new ScenarioGameState();var settings=new LovePlusLplusSettings(state);
                state.WriteNativeValue(LovePlusLplusSettings.FlagsKey,(uint)row["flags"]);
                for(var i=0;i<input.Length;i++)
                    if(expected[i]!=(i==1&&!settings.EffectsEnabled?0:input[i]))
                        throw new InvalidOperationException("Original option modified a non-SE volume category.");
                count++;
            }
            return count;
        }
        private static void VerifyAudioSources()
        {
            var root=new GameObject("Lplus option audio owner");var clip=AudioClip.Create("Lplus option fixture",64,1,8000,false);
            try
            {
                var sink=root.AddComponent<UnityScenarioAudioSink>();sink.Initialize(new LovePlusAudioDocument(),null);
                var flags=BindingFlags.NonPublic|BindingFlags.Instance;
                var groupType=typeof(UnityScenarioAudioSink).GetNestedType("PlaybackGroup",BindingFlags.NonPublic);
                var groups=(IDictionary)typeof(UnityScenarioAudioSink).GetField("groups",flags).GetValue(sink);
                var create=typeof(UnityScenarioAudioSink).GetMethod("CreatePortableSource",flags);
                foreach(ScenarioAudioBus bus in Enum.GetValues(typeof(ScenarioAudioBus)))
                {
                    var group=Activator.CreateInstance(groupType,true);groupType.GetField("Bus").SetValue(group,bus);
                    groupType.GetField("ArchiveGain").SetValue(group,.8f);((IList)groups[bus]).Add(group);
                    sink.SetUserVolume(bus,.4f);
                    var first=(AudioSource)create.Invoke(sink,new object[]{group,clip,.5f,0f,1f,true});
                    var gain=first.volume;
                    sink.SetModeMuted(ScenarioAudioBus.SoundEffect,true);sink.SetModeMuted(ScenarioAudioBus.Environment,true);
                    if(first.mute!=(bus!=ScenarioAudioBus.BackgroundMusic)||Math.Abs(first.volume-gain)>.00001f)
                        throw new InvalidOperationException("L+ option changed user/script gain or wrong active source.");
                    var next=(AudioSource)create.Invoke(sink,new object[]{group,clip,.5f,0f,1f,true});
                    if(next.mute!=(bus!=ScenarioAudioBus.BackgroundMusic)||Math.Abs(next.volume-gain)>.00001f)
                        throw new InvalidOperationException("New source ignored L+ option.");
                    sink.SetModeMuted(bus,false);
                    if(first.mute||next.mute||Math.Abs(sink.UserVolume(bus)-.4f)>.00001f)
                        throw new InvalidOperationException("L+ exit failed to release only its mute.");
                }
            }
            finally{UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(clip);}
        }
    }
}
