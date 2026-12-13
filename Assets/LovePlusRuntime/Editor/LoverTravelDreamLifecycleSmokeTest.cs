#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelDreamLifecycleSmokeTest
    {
        public static int Verify(string root)
        {
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root,"unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            var document=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_travel_dream_lifecycle_native.json")));
            var count=0;
            foreach(var row in document["rows"])
            {
                var renderer=new Recorder();
                using var session=new LovePlusTravelDreamSession(()=>renderer,()=>0,LovePlusLoverAppearanceState.CreateNew);
                session.Apply(1121,0,0);session.Apply(1123,(uint)row["scene"],1);
                var frame=session.Frame;frame.State=(byte)row["state"];frame.Step=(int)row["step"];
                var flags=(int)row["flags"];frame.Ending=(flags&1)!=0;frame.GameRequested=(flags&2)!=0;
                var nativeCalls=row["calls"].Select(value=>(string)value).ToArray();
                // The original lifecycle fixture hooks the input handler at
                // its boundary, so account for the real input state transition.
                var entersGame = nativeCalls.Contains("0x5a2b34") || nativeCalls.Contains("0x5a2f70");
                session.Advance(.016f);
                var expectedStep = entersGame ? Math.Min((int)row["step"] + 1, 2) : (int)row["next_step"];
                if(frame.State!=(byte)row["next_state"] || frame.Step!=expectedStep)
                    throw new InvalidOperationException("TripDream lifecycle differs: "+row);
                var expected=nativeCalls.Where(value=>value=="0xb03000"||value=="0x5a434c").ToArray();
                if(!renderer.Calls.SequenceEqual(expected))throw new InvalidOperationException("TripDream cleanup order differs.");
                count++;
            }
            return count + VerifyRegisteredWaits() + VerifyTaskAndSceneOwnership() + VerifyBlowInputDispatch();
        }

        private static int VerifyBlowInputDispatch()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            var renderer = new Recorder();
            using var session = new LovePlusTravelDreamSession(
                () => renderer, () => 0, LovePlusLoverAppearanceState.CreateNew);
            session.Configure(commands, runtime);
            ScenarioRuntimeStatus Poll(params uint[] args)
            {
                var program = NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(1126, args));
                program.blocks[0].terminator.value = new ScenarioExpression
                    { kind = "operation_result", operation = "call_native", source_offset = 0 };
                if (runtime.Start(program) != ScenarioRuntimeStatus.Suspended || runtime.PendingTicket?.Kind != ScenarioTicketKind.Timer)
                    throw new InvalidOperationException("1126 did not wait one VM update.");
                return runtime.Resume(runtime.PendingTicket, 88);
            }
            void ReadFlag(uint value, params uint[] args)
            {
                if (Poll(args) != ScenarioRuntimeStatus.Completed || runtime.ReturnValue != value)
                    throw new InvalidOperationException("1126 did not retain its pre-yield result.");
            }
            ReadFlag(2, 7, 8);
            session.Apply(1121, 0, 0);
            ReadFlag(0, 7, 8);
            session.Apply(1123, 2, 1);
            session.Frame.State = 2;
            session.Apply(1125, 0, 0);
            ReadFlag(0);
            session.Frame.Warmed = true;
            session.Apply(1125, 0, 0);
            ReadFlag(1);
            session.Advance(.016f);
            if (renderer.BlowInputActive) throw new InvalidOperationException("Blow input was visible before its ready update.");
            session.Advance(.016f);
            if (!renderer.BlowInputActive) throw new InvalidOperationException("Ready TripDream did not open blow input.");
            var risingEdges = 0;
            foreach (var level in new[] { 19, 20, 21, 0, 20, 0, 20 })
            {
                renderer.BlowLevel = level;
                session.Advance(.016f);
                if (session.Frame.Flag7) risingEdges++;
            }
            if (risingEdges != 3 || renderer.BlowInputActive || session.Frame.Step != 3)
                throw new InvalidOperationException("TripDream did not count only three distinct blows.");
            ReadFlag(1);
            session.Advance(.016f);
            ReadFlag(0);

            session.Apply(1123, 7, 1);
            session.Frame.State = 2;
            session.Apply(1125, 0, 0);
            session.Advance(.016f);
            session.Advance(.016f);
            renderer.BlowLevel = 20;
            session.Advance(.016f);
            if (session.Frame.Step != 3 || renderer.BlowInputActive || session.Frame.Flag7)
                throw new InvalidOperationException("Scene 7 did not accept one input without the bubble signal.");
            session.Advance(.016f);
            ReadFlag(0);

            session.Apply(1125, 0, 0);
            session.Advance(.016f);
            session.Advance(.016f);
            renderer.BlowLevel = 0;
            session.Advance(179f);
            if (!renderer.BlowInputActive || session.Frame.Step != 2)
                throw new InvalidOperationException("TripDream ended before the native deadline.");
            session.Advance(1f);
            ReadFlag(1);
            session.Advance(.016f);
            ReadFlag(0);

            session.Apply(1125, 0, 0);
            session.Advance(.016f);
            session.Advance(.016f);
            session.Apply(1124, 0, 0);
            session.Advance(.016f);
            if (renderer.BlowInputActive || session.Frame.State != 3)
                throw new InvalidOperationException("TripDream ending did not take priority over input.");
            return 15;
        }

        private static int VerifyRegisteredWaits()
        {
            using var session = new LovePlusTravelDreamSession(
                () => new Recorder(), () => 0, LovePlusLoverAppearanceState.CreateNew);
            var commands = new uint[] { 1123, 1124, 1129 };
            if (commands.Any(session.IsRegisteredWaitPending))
                throw new InvalidOperationException("Absent TripDream task blocked a wait.");
            session.Apply(1121, 0, 0);
            if (commands.Any(session.IsRegisteredWaitPending))
                throw new InvalidOperationException("A TripDream task without a scene blocked a wait.");
            session.Apply(1123, 1, 1);
            for (byte state = 0; state <= 3; state++)
            foreach (var sliding in new[] { false, true })
            {
                session.Frame.State = state;
                session.Frame.Sliding = sliding;
                var expected = new[] { state == 1 || state == 3, state != 0, sliding };
                if (!commands.Select(session.IsRegisteredWaitPending).SequenceEqual(expected))
                    throw new InvalidOperationException($"TripDream wait differs at state {state}, sliding {sliding}.");
            }
            session.Apply(1122, 0, 0);
            if (commands.Any(session.IsRegisteredWaitPending))
                throw new InvalidOperationException("Retired TripDream task blocked a wait.");
            return 11;
        }

        private static int VerifyTaskAndSceneOwnership()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands)
                { LoverScriptProcess = new LovePlusLoverScriptProcessState(), RejectGenericPortableCommands = true };
            ScenarioRuntimeStatus Run(params ScenarioOperation[] calls)
            {
                var program = NativeAsyncRegistrationSmokeTest.Program(calls);
                program.blocks[0].terminator.value = new ScenarioExpression
                    { kind = "operation_result", operation = "call_native", source_offset = calls.Length - 1 };
                var result = runtime.Start(program);
                if (result == ScenarioRuntimeStatus.Suspended && runtime.PendingTicket.Label == LovePlusTravelDreamSession.GamePollFrameLabel)
                    result = runtime.Resume(runtime.PendingTicket);
                return result;
            }
            ScenarioOperation Call(int id, params uint[] args) => LoverDateScriptSmokeTest.Call(id, args);
            var appearance = (LovePlusLoverAppearanceState)null;
            var renderers = new List<Recorder>();
            using var session = new LovePlusTravelDreamSession(() =>
            {
                var renderer = new Recorder();
                renderers.Add(renderer);
                return renderer;
            }, () => 0, () => appearance);
            session.Configure(commands, runtime);
            if (Run(Call(1121), Call(1121), Call(1123, 1), Call(1124, 4), Call(1127, 1), Call(1128, 1),
                    Call(1129, 500), Call(1133, 1), Call(1126, 9)) != ScenarioRuntimeStatus.Completed ||
                runtime.ReturnValue != 0 || !session.Created || session.Frame != null || renderers.Count != 0)
                throw new InvalidOperationException("Task-only TripDream allocated a scene, returned a game flag, or blocked.");
            appearance = LovePlusLoverAppearanceState.CreateNew();
            if (Run(Call(1123, 1), Call(1122), Call(1122), Call(1126, 9)) != ScenarioRuntimeStatus.Completed ||
                runtime.ReturnValue != 1 || session.Created || renderers.Single().Disposals != 1)
                throw new InvalidOperationException("1122 did not clean the current scene exactly once or return to the absent-task branch.");
            if (Run(Call(1121), Call(1123, 1)) != ScenarioRuntimeStatus.Completed || renderers.Count != 2)
                throw new InvalidOperationException("The same TripDream VM could not recreate its task and scene.");
            var foreign = new ScenarioRuntime(runtime.GameState, commands);
            if (foreign.Start(NativeAsyncRegistrationSmokeTest.Program(Call(1122))) != ScenarioRuntimeStatus.Faulted ||
                renderers[1].Disposals != 0)
                throw new InvalidOperationException("A foreign VM released the current TripDream scene.");
            runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            if (Run(Call(1122)) != ScenarioRuntimeStatus.Faulted || renderers[1].Disposals != 0)
                throw new InvalidOperationException("A replaced Process released the current TripDream scene.");
            session.Dispose();
            session.Advance(.016f);
            if (runtime.TravelDream != null || renderers[1].Disposals != 1 || Run(Call(1121)) != ScenarioRuntimeStatus.Faulted)
                throw new InvalidOperationException("A retired TripDream VM could still create a task or scene.");
            return 6;
        }

        private sealed class Recorder:LovePlusTravelDreamSession.IPresentation, LovePlusTravelDreamSession.IBlowInput
        {
            public List<string> Calls=new List<string>();public bool MainPending=>false;public bool FaceTransitioning=>false;
            public void PrepareScene(byte scene,int hair){} public void CloseMain(){} public void RequestMain(byte scene,int hair,uint resource){}
            public void ReleaseAuxiliary(uint resource){}public void RequestAuxiliary(uint resource){}public bool AuxiliaryReady(uint resource)=>false;
            public void InitializeFace(LovePlusLoverTravelDreamControl.Frame frame){}public void InitializeFloatingEffects(){}public void InitializeBubbles(){}
            public void Render(uint method,int value,int slot){}public void WarmupBubbles(){}public void Advance(float delta,LovePlusLoverTravelDreamControl.Frame frame){}
            public int Disposals { get; private set; }
            public bool BlowInputActive { get; private set; }
            public int BlowLevel { get; set; }
            public void SetBlowInputActive(bool active) => BlowInputActive = active;
            public int ReadBlowLevel() => BlowLevel;
            public void DisposeFace(){Calls.Add("0xb03000");}public void CleanupScene(){Calls.Add("0x5a434c");}public void Dispose(){Disposals++;}
        }
        public static void RunFromCommandLine()=>UnityEngine.Debug.Log("TRAVEL_DREAM_LIFECYCLE_PASS checks="+Verify(Directory.GetCurrentDirectory()));
    }
}
#endif
