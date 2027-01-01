using System;
using System.IO;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class SceneReservedVoiceSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var scene = JsonConvert.DeserializeObject<SceneDataObject>(@"{
                'id':'reserved-voice', 'texts':[{'index':0,'value':'name'},{'index':1,'value':'line'}],
                'records':[{'index':0,'id':'line0','kind':'dialogue','speaker_text_index':0,'dialogue_text_index':1,
                    'values':[{'raw_value0':4294901760,'raw_value1':17,'voice':null},
                              {'raw_value0':123456789,'raw_value1':99,'voice':null},
                              {'voice':{'voice_id':2932,'timing_value':9,'wav':'original'}},
                              {'raw_value0':4294901762,'raw_value1':31,'voice':null}]}]}");
            var cues = new SceneDataPresentationBinding(scene).RequireDialogueRecord(0).VoiceCues;
            Need(cues.Select(c => c.VoiceId).SequenceEqual(new uint[] { 0xffff0000, 2932, 0xffff0002 }),
                "Serialized original reserved name voices were silently lost before the scene resolver.");
            Need(cues.Select(c => c.TimingValue).SequenceEqual(new long[] { 17, 9, 31 }), "Reserved voice timing/order changed.");
            Need(!new SceneDataPresentationBinding(scene).PresentDialogueForVoice(0xffff0000, new NameSink()),
                "A shared reserved selector was used as a unique dialogue-page lookup.");
            using var reader = new SceneDataPackReader(File.ReadAllText("resource/scripts/scene_data_script_original/scene_data_index_v1.json"),
                "resource/scripts/scene_data_script_original/loveplus_scene_data_v1.pack");
            var counts = new[] { 17, 4, 17 };
            var banks = new[] { "t116", "k116", "a116" };
            for (var girl = 0; girl < 3; girl++)
            {
                var original = reader.ReadScene("lp2:script:" + banks[girl]);
                var count = original.objects.SelectMany(obj => obj.records.Where(r => r.kind == "dialogue")
                    .SelectMany(r => new SceneDataPresentationBinding(obj).RequireDialogueRecord(r.index).VoiceCues))
                    .Count(cue => LovePlusNativeNameVoice.IsReserved(cue.VoiceId));
                Need(count == counts[girl], "Original Capsule name tuple count differs: " + banks[girl] + "=" + count);
            }
            CheckProfileReaders();
            CheckNative104();
            CheckEffectiveKind();
            LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusFriendNameVoiceSmokeTest", "RunFromCommandLine");
            NativeNameVoiceSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_SCENE_RESERVED_VOICE_OK original=38 native104=156");
        }

        private static void CheckProfileReaders()
        {
            var fixture = JObject.Parse(File.ReadAllText("tools/data/name_voice_native.json"));
            var profile = new LovePlusPlayerProfile("相川", "亘", "あいかわ", "わたる", 4, 14);
            var count = 0;
            foreach (var row in fixture["dispatch"].Where(r => (int)r["offset"] < 3))
            {
                var state = new ScenarioGameState();
                LovePlusLoverPlayerNameSession.InitializeNativeConstructor(state);
                var codes = row["codes"].ToObject<uint[]>();
                for (uint i = 0; i < codes.Length; i++) state.WriteNativeValue(0x4c510181 + i, codes[i]);
                state.WriteNativeValue(0x4c510186, (uint)row["kind"]);
                state.WriteNativeValue(LovePlusLoverPlayerNameSession.DailyValuesKey + 4, (bool)row["forced"] ? 1u : 0u);
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var expected = (uint?)row["slots"].FirstOrDefault()?["selector"];
                var actual = LovePlusScriptCallingNameVoice.ResolveCurrent(0xffff0000 + (uint)row["offset"],
                    state, profile, (uint)row["girl"]);
                Need(actual == expected, "Associated Profile reader differs from original native8: " + row);
                Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Name query changed saved state.");
                count++;
            }
            var missing = new ScenarioGameState(); LovePlusLoverPlayerNameSession.InitializeNativeConstructor(missing);
            Reject<NotSupportedException>(() => LovePlusScriptCallingNameVoice.ResolveCurrent(0xffff0000, missing, profile, null));
            Need(LovePlusScriptCallingNameVoice.ResolveCurrent(2932, missing, profile, null) == 2932,
                "An ordinary clip read unneeded Profile metadata.");
            Need(LovePlusScriptCallingNameVoice.ResolveCurrent(0xffff0000, missing, profile, uint.MaxValue) ==
                LovePlusNativeNameVoice.Lookup(0, 0), "Known-empty Profile is not an unknown association.");
            missing.WriteNativeValue(0x4c510185, 50000);
            var privateDream = LovePlusDreamGalleryReplayContext.CreateNameState(missing);
            Need(!ReferenceEquals(privateDream, missing) && LovePlusLoverPlayerNameSession.TryReadPronunciation(privateDream, 4, out var fourth) && fourth == 0,
                "Dream NameCode owns a private reset code4.");
            Need(LovePlusLoverPlayerNameSession.TryReadPronunciation(missing, 4, out fourth) && fourth == 50000,
                "Dream preparation changed its source NameCode.");
            Debug.Log("LOVEPLUS_PROFILE_NAME_READER_OK cases=" + count);
        }

        private static void CheckNative104()
        {
            var fixture = JObject.Parse(File.ReadAllText("tools/data/gallery_name_voice_native.json"));
            var profile = new LovePlusPlayerProfile("相川", "亘", "あいかわ", "わたる", 4, 14);
            var count = 0;
            foreach (var row in fixture["native104_cases"])
            {
                var state = new ScenarioGameState();
                LovePlusLoverPlayerNameSession.InitializeNativeConstructor(state);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state, commands);
                var active = true;
                using var reader = new LovePlusScriptCallingNameVoice(runtime, profile, uint.MaxValue, true,
                    (byte)row["replay"], null, null, () => active, (bool)row["player_present"]);
                commands.Register(65000, _ =>
                {
                    //Exactly the original component probe's initial inputs,
                    //installed after the real root initialization resets +278.
                    typeof(LovePlusScriptCallingNameVoice).GetProperty("ProcessKind").SetValue(reader, (uint)row["process278_before"]);
                    state.WriteNativeValue(0x4c510186, (uint)row["name20_before"]);
                    return ScenarioCommandResult.Completed();
                });
                var rng = state.CaptureRandomState();
                var program = NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(65000),
                    LoverDateScriptSmokeTest.Call(104, row["arguments_push_order"].ToObject<uint[]>()));
                var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 1 };
                program.blocks[0].state_out.accumulator = result;
                program.blocks[0].terminator.value = result;
                Need(runtime.Start(program) == ScenarioRuntimeStatus.Completed, "Native104 actual VM failed: " + runtime.Error);
                Need(runtime.ReturnValue == (uint)row["result"] && reader.ProcessKind == (uint)row["process278_after"] &&
                    state.ReadNativeValue(0x4c510186) == (uint)row["name20_after"], "Native104 differs from actual opcode87: " + row);
                Need(state.CaptureRandomState().SequenceEqual(rng), "Native104 consumed random numbers.");
                active = false;
                Reject<InvalidOperationException>(() => reader.Resolve(0xffff0000));
                active = true; reader.Dispose();
                Reject<InvalidOperationException>(() => reader.Resolve(0xffff0000));
                count++;
            }
            Need(count == 156, "Original native104 finite matrix is incomplete.");
            Debug.Log("LOVEPLUS_NAME104_OK cases=" + count);
        }

        private static void CheckEffectiveKind()
        {
            var state = new ScenarioGameState();
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var read = LoverDateScriptSmokeTest.Call(105, 7, 11);
            var write = LoverDateScriptSmokeTest.Call(104, 2);
            state.WriteNativeValue(0x4c510186, 4);
            Need(LoverDateScriptSmokeTest.Execute(runtime, write) == 1 &&
                LoverDateScriptSmokeTest.Execute(runtime, read) == 0 && state.ReadNativeValue(0x4c510186) == 4,
                "Absent Process/Player must not use or write a same-named key.");
            var nameState = new ScenarioGameState();
            LovePlusLoverPlayerNameSession.InitializeNativeConstructor(nameState);
            nameState.WriteNativeValue(0x4c510186, uint.MaxValue);
            using (new LovePlusScriptCallingNameVoice(runtime, null, null, false, 1, null, null, nameState: nameState))
            {
                Need(LoverDateScriptSmokeTest.Execute(runtime, write) == 1 &&
                    LoverDateScriptSmokeTest.Execute(runtime, read) == uint.MaxValue,
                    "NameCode read ignores replay and preserves its full word.");
                nameState.WriteNativeValue(LovePlusLoverPlayerNameSession.DailyValuesKey + 4, 128);
                Need(LoverDateScriptSmokeTest.Execute(runtime, read) == 0, "The actual override byte forces kind zero.");
            }
            using (new LovePlusScriptCallingNameVoice(runtime, null, null, false, 0, null, null, playerPresent: false))
                Need(LoverDateScriptSmokeTest.Execute(runtime, read) == 0, "A name owner without its Player reads zero.");
            Debug.Log("LOVEPLUS_NAME105_OK actual/private/absent/raw32/override");
        }

        private static void Reject<T>(Action action) where T : Exception
        {
            try { action(); } catch (T) { return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }

        private sealed class NameSink : IScenarioPresentationSink
        {
            public void ShowDialogue(SceneDialogueLine line) { throw new InvalidOperationException("Wrong reserved-name page."); }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
            public void PlayVoice(uint id) { }
            public void PlayMotion(uint id, bool queued) { }
            public void SetFace(uint id, bool queued) { }
            public void SetBackground(uint id) { }
        }

        private static void Need(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
