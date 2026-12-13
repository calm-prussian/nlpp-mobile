#if UNITY_EDITOR
using System;
using System.Reflection;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusRenewalResourceAssetsSmokeTest
    {
        public static int Verify()
        {
            var checks=0;
            for(var girl=0;girl<3;girl++)
            {
                var progression=new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl,progression.Relationship((uint)girl),progression.Calendar.OriginalDate);
                var state=new ScenarioGameState();
                var before=JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(progression,state,1,DateTimeOffset.UnixEpoch));
                using var assets=new LovePlusRenewalResourceAssets();
                using var control=new LovePlusLoverSkinshipControlOwner(progression.LoverMode,new LovePlusLoverDateScriptState(),_=>{});
                control.BindResources(assets,()=>11104);
                var process=new LovePlusLoverScriptProcessState(2,control); //No replay gate on875/876.
                var commands=LovePlusNativeCommands.CreateDefault(null);process.Configure(commands);
                var vm=new ScenarioRuntime(state,commands);
                var result875=Execute(vm,Call(875));
                Require(result875==1 && control.Resources.ReferenceCount==1 && control.CapturedBackground44==488,
                    "Actual875 did not acquire resources and capture the original background: result="+result875+
                    " refCount="+control.Resources.ReferenceCount+" captured44="+control.CapturedBackground44);
                Require(control.Resources.Ssb.Ready && control.Resources.Ssb.Rows.Count==331 && control.Resources.Ssb.Girl==girl &&
                    control.Resources.Ssb.CharacterType==(uint)progression.LoverMode.CharacterType.Value,"Actual FF1 row owner mismatch.");
                foreach(var group in new[]{12,14,13})Require(assets.IsEffectGroupLoaded(group),"Actual particle texture group not loaded.");
                Require(Execute(vm,Call(875,7,8,9))==1 && control.Resources.ReferenceCount==2,"Nested875 lost its reference.");
                Require(Execute(vm,Call(876,9))==1 && control.Resources.ReferenceCount==1 && !control.Resources.Ssb.Ready &&
                    assets.IsEffectGroupLoaded(12),"876 must release FF1 before the final group reference.");
                Require(Execute(vm,Call(876))==1 && control.Resources.ReferenceCount==0 && !assets.IsEffectGroupLoaded(12) &&
                    !assets.IsEffectGroupLoaded(14) && !assets.IsEffectGroupLoaded(13),"Final876 retained resource leases.");
                Require(before==JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(progression,state,1,DateTimeOffset.UnixEpoch)),
                    "Transient resource commands changed the player save/native dictionary.");
                checks+=7;
            }
            foreach(var arity in new[]{0,1,3})
            {
                var args=new uint[arity];
                foreach(var native in new[]{875,876})
                {
                    var commands=LovePlusNativeCommands.CreateDefault(null);
                    Require(Execute(new ScenarioRuntime(new ScenarioGameState(),commands),Call(native,args))==(uint)arity,"Absent process did not preserve accumulator.");
                    new LovePlusLoverScriptProcessState().Configure(commands);
                    Require(Execute(new ScenarioRuntime(new ScenarioGameState(),commands),Call(native,args))==0,"Absent interaction owner did not return0.");
                    checks+=2;
                }
            }
            foreach (var configure in new[] { false, true })
            {
                var state = new ScenarioGameState();
                var process = new LovePlusLoverScriptProcessState();
                var commands = LovePlusNativeCommands.CreateDefault(null);
                if (configure) process.Configure(commands);
                var runtime = new ScenarioRuntime(state, commands) { LoverScriptProcess = process, RejectGenericPortableCommands = true };
                Require(Execute(runtime, Call(875, 7)) == 0 && Execute(runtime, Call(876, 7)) == 0 &&
                    Execute(runtime, Call(273, 7)) == 1, "Default and explicit missing manager returns disagree.");
                checks++;
            }
            checks += VerifyDelayedAcquisition();
            checks += VerifyLegacyDrawMode();
            return checks;
        }

        private sealed class MessageSink : IScenarioPresentationSink, IScenarioMessageVisibilitySink
        {
            public byte Visibility = 9;
            public void SetNativeMessageVisibility(ScenarioRuntime owner, byte visible) => Visibility = visible;
            public void PlayVoice(uint id) { }
            public void PlayMotion(uint id, bool queued) { }
            public void SetFace(uint id, bool queued) { }
            public void SetBackground(uint id) { }
            public void ShowDialogue(SceneDialogueLine line) { }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
        }

        private static int VerifyLegacyDrawMode()
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            using var assets = new LovePlusRenewalResourceAssets();
            using var control = new LovePlusLoverSkinshipControlOwner(progression.LoverMode, null, _ => { });
            control.BindResources(assets, () => 11104);
            var sink = new MessageSink();
            var commands = LovePlusNativeCommands.CreateDefault(sink);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
            Require(Execute(runtime, Call(259, 4)) == 1 && sink.Visibility == 9,
                "259 touched Message without an interaction manager.");
            runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(0, control);
            var shown = 0;
            var released = 0;
            var createWhiteout = typeof(LovePlusRenewalResourceAssets).GetMethod("CreateWhiteout",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Func<Texture2D, Action> present = texture =>
            {
                Require(texture != null && texture.name == "whiteout01", "259 did not use the original group13 texture.");
                shown++;
                return () => released++;
            };
            var changes = new List<(byte previous, byte mode)>();
            control.BindLegacyKissDrawPresentation((owner, previous, mode) =>
            {
                Require(ReferenceEquals(owner, runtime), "259 targeted the wrong HUD.");
                changes.Add((previous, mode));
            }, () => (short)createWhiteout.Invoke(assets, new object[] { present }));
            Require(Execute(runtime, Call(259, 4)) == 1 && sink.Visibility == 0 && shown == 0,
                "Mode 4 created a whiteout without a resource reference.");
            Require(Execute(runtime, Call(875)) == 1 && Execute(runtime, Call(259, 4)) == 1 && shown == 0,
                "Repeated mode 4 created a whiteout without a new entry.");
            Require(Execute(runtime, Call(259, 1)) == 1 && sink.Visibility == 0 &&
                Execute(runtime, Call(259, 0x104)) == 1 && shown == 1, "Mode 1 or truncated mode 4 differed.");
            Require(Execute(runtime, Call(259, 4)) == 1 && shown == 1 &&
                Execute(runtime, Call(259, 5)) == 1 && sink.Visibility == 1 && released == 1,
                "Mode 5 did not show Message and release the one active whiteout.");
            Require(Execute(runtime, Call(259, 4)) == 1 && Execute(runtime, Call(259, 6)) == 1 &&
                Execute(runtime, Call(259, 4)) == 1 && shown == 2 && released == 1,
                "Mode 6 released or duplicated the active handle.");
            Require(Execute(runtime, Call(876)) == 1 && released == 2 &&
                Execute(runtime, Call(259, 0)) == 1 && sink.Visibility == 1 &&
                changes.Contains(((byte)4, (byte)6)), "876 or mode 0 did not restore the expected presentation.");
            return 7;
        }

        private sealed class DelayedHost : LovePlusRenewalResourceSession.IHost, IDisposable
        {
            private readonly LovePlusRenewalResourceAssets assets = new LovePlusRenewalResourceAssets();
            public Action<byte[]> Callback;
            public uint Resource;
            public bool IsEffectGroupLoaded(int group) => assets.IsEffectGroupLoaded(group);
            public void LoadEffectGroup(int group) => assets.LoadEffectGroup(group);
            public void ReleaseEffectGroup(int group) => assets.ReleaseEffectGroup(group);
            public void ReleaseEffectHandle(short handle) => assets.ReleaseEffectHandle(handle);
            public void RequestSsb(uint resource, Action<byte[]> completed) { Resource=resource;Callback=completed; }
            public void ReleaseSsb(uint resource) => assets.ReleaseSsb(resource);
            public void Complete() => assets.RequestSsb(Resource,Callback);
            public byte[] GetBytes(int girl) => assets.LoadSsb(girl);
            public void Dispose() => assets.Dispose();
        }
        private static int VerifyDelayedAcquisition()
        {
            var progression=new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0,progression.Relationship(0),progression.Calendar.OriginalDate);
            using var assets=new DelayedHost();
            using var control=new LovePlusLoverSkinshipControlOwner(progression.LoverMode,new LovePlusLoverDateScriptState(),_=>{});
            control.BindResources(assets,()=>11104);
            var process=new LovePlusLoverScriptProcessState(0,control);
            var commands=LovePlusNativeCommands.CreateDefault(null);process.Configure(commands);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { LoverScriptProcess = process };
            Require(Execute(runtime, Call(875)) == 1 && control.Resources.Ssb.Pending &&
                process.IsInteractionResourceWaitPending(runtime), "875 did not return before delayed FF1.");
            assets.Complete();
            Require(!process.IsInteractionResourceWaitPending(runtime), "Parsed FF1 did not satisfy 57922c.");
            Require(Execute(runtime, Call(876)) == 1 && Execute(runtime, Call(875)) == 1 && control.Resources.Ssb.Pending,
                "Second acquisition bypassed FF1 reload.");
            var late = assets.Callback;
            var bytes = assets.GetBytes(0);
            control.Dispose();
            late(bytes);
            Require(process.IsInteractionResourceWaitPending(runtime) && control.Resources == null,
                "Disposed owner accepted a late FF1 callback.");
            return 4;
        }
        private static void VerifyMixedAcquisition()
        {
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var holder = new GameObject("Mixed interaction resource QA"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var background = holder.AddComponent<LovePlusBackgroundPresentationController>();
                var dynamicBackground = holder.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                var barrier = new ScenarioAllPresentationBarrier(
                    () => throw new InvalidOperationException("875 polled unrelated presentation."));
                void Set(object owner, string name, object value) =>
                    owner.GetType().GetField(name, fields).SetValue(owner, value);
                Set(host, "scenarioDriver", driver);
                Set(host, "scenarioPresentation", sink);
                Set(host, "allPresentationBarrier", barrier);
                Set(host, "backgroundPresentation", background);
                Set(background, "dynamicPresentation", dynamicBackground);
                var createWait = typeof(LovePlusDemoBootstrap).GetMethod("CreateScenarioAllWaitTicket", fields);
                foreach (var scenario in new[] { "resource-first", "background-first", "retired" })
                {
                    var progression = new LovePlusProgressionState();
                    progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
                    using var assets = new DelayedHost();
                    using var control = new LovePlusLoverSkinshipControlOwner(
                        progression.LoverMode, new LovePlusLoverDateScriptState(), _ => { });
                    control.BindResources(assets, () => 11104);
                    var process = new LovePlusLoverScriptProcessState(0, control);
                    var commands = LovePlusNativeCommands.CreateDefault(sink,
                        createAllWaitTicket: () => (ScenarioAsyncTicket)createWait.Invoke(host, null));
                    process.Configure(commands);
                    var nextRan = false;
                    commands.Register(65531, _ =>
                    {
                        Require(control.Resources.Ssb.Pending, "875 stalled before the next opcode.");
                        nextRan = true;
                        return ScenarioCommandResult.Completed();
                    });
                    driver.Initialize(new ScenarioGameState(), commands);
                    driver.Runtime.LoverScriptProcess = process;
                    Set(dynamicBackground, "loading", true);
                    uint nativeResult = 0;
                    ScenarioAsyncTicket loadTicket = null;
                    driver.Runtime.NativeCommandExecuted += (context, result) =>
                    {
                        if (context.Operation.function_id != 875) return;
                        nativeResult = result.ReturnValue;
                        loadTicket = result.Ticket;
                    };
                    Require(driver.StartScenario(LovePlus.Scenario.Editor.NativeAsyncRegistrationSmokeTest.Program(
                        Call(55, 0), Call(875), Call(65531), Call(1), Call(876))) == ScenarioRuntimeStatus.Suspended,
                        "cmdAllWait did not wait for the registered load.");
                    var runtime = driver.Runtime;
                    var ticket = runtime.PendingTicket;
                    Require(nextRan && loadTicket == null && nativeResult == 1 &&
                        runtime.RegisteredAsyncCommands.SequenceEqual(new[] { 55u, 875u }) &&
                        barrier.OwnsScopedWait(runtime, ticket) && !barrier.IsComplete(ticket),
                        "875 must return and keep the registered list until cmdAllWait.");
                    if (scenario == "retired")
                    {
                        runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                        Set(dynamicBackground, "loading", false);
                        assets.Complete();
                        Require(!barrier.IsComplete(ticket), "Old FF1 completion continued a VM with a replaced Process.");
                        continue;
                    }
                    if (scenario == "resource-first") assets.Complete();
                    else Set(dynamicBackground, "loading", false);
                    Require(!barrier.IsComplete(ticket), "cmdAllWait skipped a remaining task.");
                    if (scenario == "resource-first") Set(dynamicBackground, "loading", false);
                    else assets.Complete();
                    Require(barrier.IsComplete(ticket) && driver.ResumePending() == ScenarioRuntimeStatus.Completed &&
                        !assets.IsEffectGroupLoaded(12) && control.Resources.ReferenceCount == 0,
                        "cmdAllWait did not continue into the real resource release.");
                }
                Debug.Log("LOVEPLUS_RENEWAL_RESOURCE_MIXED_WAIT_OK");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void VerifyReactionDispatch()
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            using var assets = new DelayedHost();
            using var control = new LovePlusLoverSkinshipControlOwner(progression.LoverMode, null, _ => { });
            var state = new ScenarioGameState();
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var process = new LovePlusLoverScriptProcessState(2, control);
            var runtime = new ScenarioRuntime(state, commands) { LoverScriptProcess = process, RejectGenericPortableCommands = true };
            SetReactionState(control.OrdinaryReaction, "CachedReaction", (short)4);
            Require(Execute(runtime, Call(273, 17)) == 0 && control.OrdinaryReaction.CachedReaction == 4,
                "273 changed the shared cache with no FF1 owner.");
            control.BindResources(assets, () => 11104);
            Require(Execute(runtime, Call(273, 17)) == uint.MaxValue && control.OrdinaryReaction.CachedReaction == -1,
                "273 did not distinguish an unrequested bank from an absent owner.");
            Require(Execute(runtime, Call(875)) == 1 && Execute(runtime, Call(273, 7)) == uint.MaxValue,
                "273 failed the pending-bank return contract.");
            assets.Complete();
            SetReactionState(control.OrdinaryReaction, "KissFinishType", (byte)4);
            var selected = Execute(runtime, Call(273, 0x111));
            Require(selected == (uint)control.OrdinaryReaction.CachedReaction && selected != uint.MaxValue,
                "273 did not publish a real row to the shared cache or ignored the low-byte selector.");
            Require(Execute(runtime, Call(876)) == 1 && Execute(runtime, Call(273, 17)) == uint.MaxValue &&
                state.SnapshotNativeValues().Count == 0, "273 retained released FF1 or changed the save.");
        }

        private static void VerifyUnknownFriendship()
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            var snapshot = progression.LoverMode.CaptureSnapshot();
            snapshot.friendship = null;
            var lover = LovePlusLoverModeState.FromSnapshot(snapshot);
            using var assets = new LovePlusRenewalResourceAssets();
            using var control = new LovePlusLoverSkinshipControlOwner(lover, null, _ => { });
            control.BindResources(assets, () => 11104);
            var process = new LovePlusLoverScriptProcessState(0, control);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null))
                { LoverScriptProcess = process, RejectGenericPortableCommands = true };
            Require(Execute(runtime, Call(875)) == 1, "An unknown rank prevented FF1 acquisition.");
            SetReactionState(control.OrdinaryReaction, "KissFinishType", (byte)4);
            Require(Execute(runtime, Call(273, 17)) != uint.MaxValue && Execute(runtime, Call(273, 7)) == uint.MaxValue &&
                !lover.Friendship.HasValue, "273 erased an old unknown rank or blocked a fixed category.");
        }

        private static void SetReactionState(LovePlusLegacyReactionState state, string field, object value) =>
            typeof(LovePlusLegacyReactionState).GetProperty(field,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).SetValue(state, value);

        private static void VerifyOriginalReactionCases(string path)
        {
            var select = typeof(LovePlusLegacyKissVoiceSelection)
                .GetMethod("SelectScriptResponse", BindingFlags.Static | BindingFlags.NonPublic);
            var cases = JObject.Parse(File.ReadAllText(path))["cases"];
            var checks = 0;
            using var assets = new DelayedHost();
            var state = new LovePlusLegacyReactionState();
            var banks = new Dictionary<(int girl, string status), LovePlusRenewalSsbResource>();
            foreach (var row in cases)
            {
                var status = (string)row["bank"];
                if (status is "no-process" or "no-manager" or "no-shared") continue;
                var girl = (int)row["girl"];
                if (!banks.TryGetValue((girl, status), out var bank))
                {
                    bank = status is "no-ff1-child" or "no-ff1-global" ? null : new LovePlusRenewalSsbResource(assets);
                    if (status is "ready" or "pending")
                    {
                        bank.Request(girl, 1);
                        if (status == "ready") assets.Complete();
                    }
                    banks.Add((girl, status), bank);
                }
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                var snapshot = progression.LoverMode.CaptureSnapshot();
                snapshot.shared.character_type = 1;
                snapshot.shared.byte_40 = (byte)row["relation40"];
                snapshot.feeling = (int)row["feeling"];
                snapshot.friendship = (int)row["friendship"];
                var lover = (int)row["gate"] != 0 ? LovePlusLoverModeState.FromSnapshot(snapshot) : null;
                SetReactionState(state, "KissCount", (ushort)row["count"]);
                SetReactionState(state, "KissFinishType", (byte)row["finish"]);
                SetReactionState(state, "CachedReaction", (short)0x5a5a);
                SetReactionState(state, "VoiceToken", 36u);
                var arguments = row["args"].Values<uint>().ToArray();
                var selector = arguments.Length == 0 ? (byte)0 : unchecked((byte)arguments[arguments.Length - 1]);
                var draws = new List<ushort>();
                Func<ushort, uint> draw = bound => { draws.Add(bound); return (uint)Math.Max(0, bound - 1); };
                var actual = (short)select.Invoke(null, new object[] { bank, state, lover, selector, draw });
                var voice = (uint)typeof(LovePlusLegacyReactionState).GetProperty("VoiceToken", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(state);
                if (actual != (short)row["result"] || state.CachedReaction != (short)row["cache"] ||
                    voice != (uint)row["voice_words"][2] || !draws.SequenceEqual(row["draws"].Select(d => (ushort)d[1])))
                    throw new InvalidOperationException("Original 273 differs. Managed " + actual + "/" + voice +
                        "/" + string.Join(",", draws) + ". Original " + row.ToString(Formatting.None));
                checks++;
            }
            Debug.Log("LOVEPLUS_KISS_FF1_ORACLE_OK cases=" + checks);
        }

        private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
        public static void RunFromCommandLine()
        {
            Debug.Log("RENEWAL_RESOURCE_ASSETS_PASS checks=" + Verify());
            VerifyMixedAcquisition();
            VerifyReactionDispatch();
            VerifyUnknownFriendship();
            var original = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_KISS_REACTION_ORACLE");
            if (!string.IsNullOrEmpty(original)) VerifyOriginalReactionCases(original);
        }

        public static void RunFf1ParityFromCommandLine()
        {
            RunFromCommandLine();
            LovePlus.Scenario.Editor.RenewalResourceSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.ResolvedBackgroundSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.KissStateCommandSmokeTest.RunFromCommandLine();
        }
    }
}
#endif
