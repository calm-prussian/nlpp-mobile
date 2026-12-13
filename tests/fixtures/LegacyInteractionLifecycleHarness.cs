using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// Real runtime and original SSB inputs. Host readiness, time and pointer samples
// are explicit headless boundaries; no renderer or physical touch is claimed.
public static partial class LegacyInteractionLifecycleHarness
{
    private static readonly uint[] Commands = { 242, 243, 244, 245, 247, 248, 249, 252, 273, 275, 225,
        1042, 1043, 239, 1041, 260, 250, 261, 266, 265, 254, 259, 270, 267, 268 };

    public static void Main(string[] args)
    {
        LovePlusTitleNativeDocument.PrepareResourceData(File.ReadAllText(Path.Combine(args[0], "TitleNative.json")));
        // Preload the existing motion contract at the resource boundary; the
        // headless runner cannot call Unity AssetDatabase or construct TextAsset.
        var timing = JObject.Parse(File.ReadAllText(Path.Combine(args[0], "NativeMotionTiming.json")));
        Need((string)timing["schema"] == "loveplus-native-motion-timing-v1", "Invalid timing contract.");
        var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        typeof(LovePlusNativeMotionTiming).GetField("zeroBlendSelectors", flags).SetValue(null,
            new System.Collections.Generic.HashSet<int>(timing["zero_blend_selectors"].ToObject<int[]>()));
        typeof(LovePlusNativeMotionTiming).GetField("maximumFrameMilliseconds", flags).SetValue(null,
            (float)timing["maximum_frame_milliseconds"]);
        var calendarField = typeof(LovePlusLoverCalendar).GetField("supplement", flags);
        calendarField.SetValue(null, JsonConvert.DeserializeObject(File.ReadAllText(Path.Combine(args[0], "LoverCalendarNative.json")), calendarField.FieldType));
        for (var girl = 0; girl < 3; girl++)
        {
            VerifyDisposed(girl, false);
            VerifyDisposed(girl, true);
            VerifyStaleInput(girl, false);
            VerifyStaleInput(girl, true);
        }
        VerifyRebinding();
        VerifyRefrainState();
        VerifyScheduledLegacy(args[1]);
        var checks = LovePlus.Scenario.Editor.LegacySkinshipSessionSmokeTest.Verify(
            LovePlus.Content.LovePlusExternalContentScanner.ScanFast(args[1]));
        Console.WriteLine("LOVEPLUS_LEGACY_LIFECYCLE_OK: 3 girls x D5/D6; 25 stale commands; rebind; original checks=" + checks);
    }

    private sealed class Fixture : IDisposable
    {
        public readonly LovePlusProgressionState Progression;
        public readonly ScenarioGameState Game = new ScenarioGameState();
        public readonly Host Host = new Host();
        public readonly Tables Tables = new Tables();
        public readonly LovePlusLegacySkinshipResources Data;
        public readonly LovePlusRenewalSsbResource Bank;
        public readonly LovePlusLegacySkinshipSession Session;
        public readonly NativeCommandRegistry Commands = LovePlusNativeCommands.CreateDefault(null);
        public readonly ScenarioRuntime Vm;
        public int Completions, Clocks, Histories, Daily, Waits;
        public Fixture(int girl, bool scheduled = false)
        {
            var progression = Progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var lover = progression.LoverMode; lover.SetLegacyRelationship40(0);
            LovePlusRenewalKissStatistics.InitializeNewPlayer(Game);
            Data = new LovePlusLegacySkinshipResources(Tables);
            Data.CommitCharacter(girl, (uint)lover.CharacterType.Value);
            Bank = new LovePlusRenewalSsbResource(Tables); Bank.Request(girl, (uint)lover.CharacterType.Value);
            Session = new LovePlusLegacySkinshipSession(lover, Data, new LovePlusLegacySkinshipPoints(), Host,
                n => Game.NextRandom(n), () => false, () => 0, (f,b) => Game.WriteBitFlag(f,b ? 1u : 0u), () => Bank);
            Session.BindKissOwner(Game, Host, () => 0, _ => { }, () => -1,
                () => { Clocks++; new LovePlusLoverScriptDateHistory(Game).Record(new DateTime(2012, 4, 9, 18, 30, 0)); },
                () => Histories++, () => scheduled && LovePlusLegacyKissPlayerState.QualifiesScheduledForever(Game), () => Daily++);
            Vm = new ScenarioRuntime(Game, Commands) { RejectGenericPortableCommands = true };
            Session.Configure(Commands, Vm); Session.ConfigureKiss(Commands);
            Session.ResultReady += (_, __) => Completions++;
            Session.WaitStarted += _ => Waits++;
        }
        public void Ready(bool kiss)
        {
            Host.Ready = true;
            if (kiss) Session.StartKiss(0); else Session.Start();
            for (var i = 0; i < 4; i++) Session.Tick();
            Need(Session.PendingTicket == null && Host.Sample != null, "Original startup did not become ready.");
            if (kiss)
            {
                Need(Call(Vm, 1041) == ScenarioRuntimeStatus.Completed, "First kiss command failed.");
                Session.ContinueKiss();
            }
            else Session.Continue();
            Need(Session.PendingTicket != null, "Actual input did not suspend.");
        }
        public void Dispose() { Session.Dispose(); Data.Dispose(); Bank.Release(); }
    }

    private static void VerifyDisposed(int girl, bool kiss)
    {
        using (var f = new Fixture(girl))
        {
            // Dispose while startup is waiting. Late host readiness must not
            // produce input, completion, statistics or a fabricated success.
            var status = Call(f.Vm, kiss ? 239u : 242u, 0);
            Need(status == ScenarioRuntimeStatus.Suspended, "Startup must wait.");
            var ticket = f.Vm.PendingTicket;
            f.Session.Dispose();
            var before = JsonConvert.SerializeObject(f.Game.CaptureSnapshot());
            f.Host.Ready = true; f.Session.Tick(); f.Session.Dispose();
            Need(f.Session.PendingTicket == null && ReferenceEquals(f.Vm.PendingTicket, ticket) &&
                !f.Session.Active && f.Completions == 0 && f.Host.Begins == 0, "Disposal resumed or reopened startup.");
            var stale = new ScenarioRuntime(f.Game, f.Commands);
            foreach (var command in Commands)
                Need(Call(stale, command, 1, (uint)girl) == ScenarioRuntimeStatus.Faulted &&
                    stale.Error is ObjectDisposedException, "Disposed command still executes: " + command);
            Throws<ObjectDisposedException>(() => f.Session.Start());
            Throws<ObjectDisposedException>(() => f.Session.StartKiss(0));
            Throws<ObjectDisposedException>(() => f.Session.Continue());
            Throws<ObjectDisposedException>(() => f.Session.ContinueKiss());
            Throws<ObjectDisposedException>(() => f.Session.Configure(f.Commands, f.Vm));
            Throws<ObjectDisposedException>(() => f.Session.ConfigureKiss(f.Commands));
            Need(before == JsonConvert.SerializeObject(f.Game.CaptureSnapshot()) && f.Clocks == 0 &&
                f.Histories == 0 && f.Daily == 0 && f.Waits == 1, "Late command wrote history or started another wait.");
        }
    }

    private static void VerifyStaleInput(int girl, bool kiss)
    {
        using (var f = new Fixture(girl))
        {
            f.Ready(kiss);
            var oldSample = f.Host.Sample; var oldEnabled = f.Host.Enabled;
            f.Session.End(); f.Ready(kiss);
            var attempts = kiss ? f.Session.KissAttempts : f.Session.AcceptedPresses;
            var snapshot = JsonConvert.SerializeObject(f.Game.CaptureSnapshot());
            var complete = f.Completions;
            Tap(f, oldSample);
            Need(!oldEnabled(5) && (kiss ? f.Session.KissAttempts : f.Session.AcceptedPresses) == attempts &&
                snapshot == JsonConvert.SerializeObject(f.Game.CaptureSnapshot()) && f.Completions == complete,
                "Prior scene input affected a restarted interaction.");
            Tap(f, f.Host.Sample);
            Need((kiss ? f.Session.KissAttempts : f.Session.AcceptedPresses) == attempts + 1,
                "Current original release tap was lost.");
            oldSample = f.Host.Sample; oldEnabled = f.Host.Enabled;
            f.Session.Dispose();
            snapshot = JsonConvert.SerializeObject(f.Game.CaptureSnapshot()); complete = f.Completions;
            Tap(f, oldSample); f.Session.Tick();
            Need(!oldEnabled(5) && f.Host.Sample == null && f.Completions == complete &&
                snapshot == JsonConvert.SerializeObject(f.Game.CaptureSnapshot()), "Disposed input mutated state.");
        }
    }

    private static void VerifyRebinding()
    {
        using (var f = new Fixture(0))
        {
            var shared = new ScenarioRuntime(f.Game, f.Commands);
            Need(Call(shared, 270) == ScenarioRuntimeStatus.Faulted && f.Clocks == 0, "Shared registry accepted another VM.");
            var foreign = new ScenarioRuntime(new ScenarioGameState(), f.Commands);
            Throws<InvalidOperationException>(() => f.Session.Configure(f.Commands, foreign));
            Need(Call(f.Vm, 270) == ScenarioRuntimeStatus.Completed && f.Clocks == 1, "Rejected binding damaged the live owner.");
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var next = new ScenarioRuntime(f.Game, commands);
            f.Session.Configure(commands, next); f.Session.ConfigureKiss(commands);
            Need(Call(f.Vm, 270) == ScenarioRuntimeStatus.Faulted && Call(next, 270) == ScenarioRuntimeStatus.Completed &&
                f.Clocks == 2, "Rebinding retained old command handlers or lost the new owner.");
            Need(Call(next, 242) == ScenarioRuntimeStatus.Suspended, "Startup wait missing.");
            var ticket = f.Session.PendingTicket;
            Throws<InvalidOperationException>(() => f.Session.Configure(f.Commands, f.Vm));
            Need(ReferenceEquals(ticket, f.Session.PendingTicket), "Rejected rebind canceled the live wait.");
            f.Host.Ready = true; for (var i = 0; i < 3; i++) f.Session.Tick();
            Need(f.Session.PendingTicket == null && f.Completions == 1, "Live wait cannot complete after rejected rebind.");
            Need(next.Resume(ticket, 1) == ScenarioRuntimeStatus.Completed, "Completed startup did not resume.");
            shared = new ScenarioRuntime(f.Game, commands);
            f.Session.End(); f.Session.Configure(commands, shared); f.Session.ConfigureKiss(commands);
            Need(Call(next, 270) == ScenarioRuntimeStatus.Faulted, "Prior VM survived same-registry rebind.");
            Need(Call(shared, 270) == ScenarioRuntimeStatus.Completed && f.Clocks == 3, "Same-registry replacement lost its commands.");
        }
    }

    private static void Tap(Fixture f, Action<bool,bool,int,float,float> sample)
    {
        sample(true, true, 5, 100, 100); f.Host.Milliseconds += 40;
        sample(false, false, 5, 100, 100);
    }
    private sealed class Tables : LovePlusLegacySkinshipResources.IHost, LovePlusRenewalResourceSession.IHost
    {
        private static readonly string[] Girls = { "tkn", "kby", "ang" };
        public void Request(uint resource, Action<byte[]> ready)
        {
            var group = resource >> 16; var index = (resource & 65535) - 1;
            var path = group == 0xfee ? "Package_04069/atsj_judge.ssb" : group == 0xff0 ?
                "Package_04071/atsm_motion_" + index + ".ssb" : "Package_04070/atsr_" + Girls[index] + ".ssb";
            ready(File.ReadAllBytes("extracted/partition0/romfs/Image/" + path));
        }
        public void RequestSsb(uint resource, Action<byte[]> ready) => ready(File.ReadAllBytes(
            "extracted/partition0/romfs/Image/Package_04072/kmr_" + Girls[(resource & 65535) - 1] + ".ssb"));
        public void Release(uint resource) { }
        public void ReleaseSsb(uint resource) { }
        public bool IsEffectGroupLoaded(int group) => true;
        public void LoadEffectGroup(int group) { }
        public void ReleaseEffectGroup(int group) { }
        public void ReleaseEffectHandle(short handle) { }
    }
    private sealed class Host : LovePlusLegacySkinshipSession.IKissHost, LovePlusLegacySkinshipSession.ICountWindowHost
    {
        public bool Ready { get; set; }
        public long Milliseconds { get; set; }
        public bool PollMotionCompletion() => false;
        public bool IsFirstMotionPlaying => false;
        public bool IsSecondMotionPlaying => false;
        public bool IsVoicePlaying => false;
        public int EnvironmentClass => 0;
        public bool HasFirstItem => false;
        public bool HasSecondItem => false;
        public int Begins;
        public Func<int,bool> Enabled;
        public Action<bool,bool,int,float,float> Sample;
        public void BeginInput(Func<int,bool> enabled, Action<bool,bool,int,float,float> sample)
        { Begins++; Enabled = enabled; Sample = sample; }
        public void EndInput() { Sample = null; Enabled = null; }
        public void PlayMotion(int selector, int delay, bool queued) { }
        public float CameraDistanceCentimeters { get; set; } = 40;
        public void ReleaseCameraDistance() { CameraDistanceCentimeters = 40; }
        public void PresentKissFeedback(int kind, int attempt, int target) { }
        public void SetInteractionDrawMode(byte mode) { }
        public void PlayKissMotion(int selector) { }
        public void ReleaseLegacyStatusPresentation() { }
        public void ShowLegacyCountWindow(bool firstScreen, Func<int> points) { }
    }
    private static ScenarioRuntimeStatus Call(ScenarioRuntime vm, uint command, params uint[] args)
    {
        var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 4 };
        return vm.Start(new ScenarioObjectIr
        {
            entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "entry" } },
            blocks = new[] { new ScenarioBasicBlock
            {
                label = "entry", operations = new[] { new ScenarioOperation
                {
                    op = "call_native", function_id = command, argument_count = args.Length, source_offsets = new[] { 4 },
                    arguments = args.Select((arg, i) => new ScenarioArgument { push_index = i,
                        value = new ScenarioExpression { kind = "constant", value = new JValue((long)arg) } }).ToArray()
                } }, state_out = new ScenarioBlockState { accumulator = result,
                    condition_flag = new ScenarioExpression { kind = "constant", value = new JValue(0L) } },
                terminator = new ScenarioTerminator { op = "return", value = result }
            } }
        });
    }
    private static void Throws<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new Exception("Expected " + typeof(T).Name); }
    private static void Need(bool condition, string message) { if (!condition) throw new Exception(message); }
}
