using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Independent task6c lifecycle. Presentation and script waits are
    /// explicit host boundaries; DatePlay/Renewal owners are never substituted.</summary>
    public sealed partial class LovePlusLplusHomeSession : IDisposable
    {
        public const uint KnownStateKey = 0xe06c0000;
        public const uint GuideStateKey = KnownStateKey + 1;
        public const uint GreetingPeriodKey = KnownStateKey + 2;
        public const uint SharedLevelKey = KnownStateKey + 3;
        public const uint LastObjectLowKey = KnownStateKey + 4;
        public const uint LastObjectHighKey = KnownStateKey + 5;
        public const uint NotificationFlagsKey = KnownStateKey + 6;
        public const uint NotificationSeenKey = KnownStateKey + 7;
        public interface IWait { bool Complete { get; } }
        public interface IDialog : IWait { int Result { get; } }
        public interface IHost
        {
            IWait Initialize(Context context); //Scene environment4, girl+84=2; load FE9.
            IWait PrepareAppearance(Context context);
            IWait Fade(bool show);
            IDialog ShowGuide(int originalDialogId, int originalButtonKind);
            IWait ShowPendingNotifications(Context context);
            ulong SelectObjectScript(Context context); //Actual1f201c/type1;0 means proven no candidate.
            IWait Play(Context context, Playback content); //1f68d8; wait actual audio or VM END.
            void Release(Context context); //4a8418/84c4: scene environment0/girl+84=0 and child disposal.
        }
        public interface ISettingsHost
        { IWait ShowSettings(LovePlusLplusSettings settings); }
        public interface IObjectInterruptHost
        { void StopObjectScript(Context context); }
        public sealed class Context
        {
            public int Girl { get; }
            public DateTime Clock { get; internal set; }
            public byte Mode { get; internal set; } //L+context+44; independent of Scene environment.
            public sbyte Activity { get; internal set; } //L+context+45.
            public ushort ActivityLabel { get; internal set; }
            public bool AlternateOutfit { get; internal set; } //Original Context+78.
            public LovePlusLplusKeywordContext Keywords { get; } = new LovePlusLplusKeywordContext();
            public Context(int girl) { if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl)); Girl = girl; }
        }
        public sealed class Playback
        {
            public uint SoundId { get; }
            public uint SecondarySoundId { get; }
            public ulong ScriptToken { get; }
            //1f5f58/type2 and1f201c/type1 write ScriptProcess+50 before
            //selection. Later appearance/fade/VM waits must not resample RTC.
            public DateTime? ScriptClock { get; }
            public Playback(uint sound, uint secondary, ulong script, DateTime? scriptClock = null)
            { SoundId = sound; SecondarySoundId = secondary; ScriptToken = script; ScriptClock = scriptClock; }
            internal static Playback From(LovePlusLplusConditionalVoiceSession.Selection value, DateTime clock) =>
                new Playback(value.SoundId, value.SecondarySoundId, value.ScriptToken, clock);
        }

        private readonly ScenarioGameState state;
        private readonly IHost host;
        private readonly Func<DateTime> clock;
        private readonly Func<DateTime, LovePlusLplusTimetable> timetableFactory;
        private readonly Func<Context, IReadOnlyCollection<ushort>> queryVoices;
        private readonly Func<int, int> random;
        private readonly Action<uint> seed;
        private readonly Func<(uint characterType, short feeling)> relationship;
        private readonly LovePlusLplusConditionalVoiceSession voices;
        private LovePlusLplusTimetable timetable;
        private IWait wait;
        private Playback playback;
        private byte afterFade;
        private int step, guide;
        private double idleSeconds;
        private bool alternate, disposed;
        public Context Current { get; }
        public LovePlusLplusSettings Settings { get; }
        public LovePlusLplusScriptState ScriptState { get; }
        public byte NativeState { get; private set; }
        public bool Complete { get; private set; }
        public bool CanExit => !disposed && !HasPendingKeywordTouch && NativeState == 9;
        public bool CanInterruptObject => !disposed && NativeState == 11 && step == 1 &&
            wait != null && !wait.Complete && host is IObjectInterruptHost;
        public bool GuideRead => state.ReadNativeValue(GuideStateKey) != 0;
        public int LastGreetingPeriod => (int)state.ReadNativeValue(GreetingPeriodKey);

        public static void InitializeNewSave(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            state.RestoreLplusShared(LovePlusLplusSharedState.NativeConstructor().CaptureSnapshot());
            state.WriteNativeValue(KnownStateKey, 1); state.WriteNativeValue(GuideStateKey, 0); state.WriteNativeValue(GreetingPeriodKey, 0);
            //1fc050/1fa9d4 initialize the payload; the level nibble starts0.
            state.WriteNativeValue(SharedLevelKey, 0);
            state.WriteNativeValue(LastObjectLowKey, 0); state.WriteNativeValue(LastObjectHighKey, 0);
            state.WriteNativeValue(NotificationFlagsKey, 0); state.WriteNativeValue(NotificationSeenKey, 0);
        }

        //The earlier portable release had no task6c feature or persisted owner.
        //This creates its first owner; it is not an import of unknown native history.
        public static void InitializeFirstPortableEntry(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (state.ReadNativeValue(KnownStateKey) == 0)
            {
                var known = state.LplusShared ?? LovePlusLplusSharedState.MigrateKnownLegacy(state.SnapshotNativeValues());
                InitializeNewSave(state);
                state.RestoreLplusShared((known ?? LovePlusLplusSharedState.UpgradedNativeConstructor()).CaptureSnapshot());
            }
        }

        public static int ReadSharedLevel(ScenarioGameState state)
        {
            if (state.ReadNativeValue(KnownStateKey) != 1) throw new InvalidOperationException("L+ shared owner is unavailable.");
            return state.LplusShared != null ? state.LplusShared.Level : checked((int)state.ReadNativeValue(SharedLevelKey));
        }

        public static DateTime? LastObjectTime(ScenarioGameState state)
        {
            if (state.LplusShared != null)
            {
                var ms = state.LplusShared.ReadI64(0x40);
                return ms == 0 ? (DateTime?)null : new DateTime(2000, 1, 1).AddMilliseconds(ms);
            }
            var ticks = ((ulong)state.ReadNativeValue(LastObjectHighKey) << 32) | state.ReadNativeValue(LastObjectLowKey);
            return ticks == 0 ? (DateTime?)null : new DateTime(checked((long)ticks));
        }

        public static void RecordObjectStarted(ScenarioGameState state, DateTime clock)
        {
            state.LplusShared?.WriteI64(0x40, LovePlusLplusSharedState.NativeMilliseconds(clock));
            state.WriteNativeValue(LastObjectLowKey, unchecked((uint)clock.Ticks));
            state.WriteNativeValue(LastObjectHighKey, unchecked((uint)(clock.Ticks >> 32)));
        }

        public LovePlusLplusHomeSession(int girl, ScenarioGameState state, IHost host, Func<DateTime> clock,
            Func<DateTime, LovePlusLplusTimetable> timetableFactory,
            Func<Context, IReadOnlyCollection<ushort>> queryVoices, Func<int, int> random, Action<uint> seed,
            Func<(uint characterType, short feeling)> relationship, LovePlusPlayerProfile profile = null)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
            this.host = host ?? throw new ArgumentNullException(nameof(host));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.timetableFactory = timetableFactory ?? throw new ArgumentNullException(nameof(timetableFactory));
            this.queryVoices = queryVoices ?? throw new ArgumentNullException(nameof(queryVoices));
            this.random = random ?? throw new ArgumentNullException(nameof(random));
            this.seed = seed ?? throw new ArgumentNullException(nameof(seed));
            this.relationship = relationship ?? throw new ArgumentNullException(nameof(relationship));
            if (state.ReadNativeValue(KnownStateKey) != 1)
                throw new NotSupportedException("The original L+ first-entry and greeting owners are unavailable in this save.");
            Settings = new LovePlusLplusSettings(state);
            ScriptState = new LovePlusLplusScriptState(clock, () => LastObjectTime(state), profile);
            Current = new Context(girl); voices = new LovePlusLplusConditionalVoiceSession(girl);
        }

        public void Tick(double elapsedSeconds)
        {
            if (disposed || Complete) return;
            if (elapsedSeconds < 0 || double.IsInfinity(elapsedSeconds) || double.IsNaN(elapsedSeconds))
                throw new ArgumentOutOfRangeException(nameof(elapsedSeconds));
            Current.Clock = clock();
            TickConversationClock(elapsedSeconds);
            if (TickKeywordTouch()) return;
            if (wait != null && !wait.Complete) return;
            switch (NativeState)
            {
                case 0:
                    if (step++ == 0) { UpdateActivity(); wait = Required(host.Initialize(Current)); }
                    else FadeTo(false, 1);
                    break;
                case 1:
                    UpdateActivity();
                    if (GuideRead && GreetingPeriod(Current.Clock) != LastGreetingPeriod &&
                        voices.SelectGreeting(queryVoices(Current), random))
                    {
                        state.WriteNativeValue(GreetingPeriodKey, (uint)GreetingPeriod(Current.Clock));
                        playback = Playback.From(voices.Current, Current.Clock); Go(4);
                    }
                    else Go(6);
                    break;
                case 2: case 3:
                    if (step++ == 0) wait = Required(host.Fade(NativeState == 2));
                    else Go(afterFade);
                    break;
                case 4:
                    if (step++ == 0) { Current.Mode = 3; RestoreActivityStatus(); wait = Required(host.PrepareAppearance(Current)); }
                    else FadeTo(true, 5);
                    break;
                case 5:
                    if (step++ == 0) wait = Required(host.Play(Current, playback));
                    else FadeTo(false, 6);
                    break;
                case 6:
                    if (step++ == 0) { Current.Mode = 0; UpdateActivity(); RestoreActivityStatus(); wait = Required(host.PrepareAppearance(Current)); }
                    else FadeTo(true, GuideRead ? (byte)8 : (byte)7);
                    break;
                case 7:
                    if (step == 0) { guide = 1; step = 1; }
                    if (step == 1)
                    { wait = Required(host.ShowGuide(guide, guide == 1 ? 8 : guide == 6 ? 1 : 6)); step = 2; }
                    else
                    {
                        if (((IDialog)wait).Result == 2 || ++guide >= 7)
                        { state.WriteNativeValue(GuideStateKey, 1); Go(8); }
                        else step = 1;
                    }
                    break;
                case 8:
                    if (step++ == 0) wait = Required(host.ShowPendingNotifications(Current));
                    else Go(9);
                    break;
                case 9:
                    RestoreActivityStatus();
                    if (UpdateActivity()) { FadeTo(false, 6); break; }
                    if (step == 0)
                    {
                        step = 1;
                        if (TryPrepareIdleConversation()) break;
                    }
                    if (HasUnpreemptedDueTimeTool() && TryPrepareIdleConversation())
                    {
                        idleSeconds = 0;
                        break;
                    }
                    idleSeconds += elapsedSeconds;
                    if (idleSeconds <= 30) break; //4a5e90 uses strict elapsed>30.
                    idleSeconds = 0;
                    if (TryPrepareIdleConversation()) break;
                    var token = host.SelectObjectScript(Current);
                    if (token != 0)
                    { playback = new Playback(uint.MaxValue, uint.MaxValue, token, Current.Clock); FadeTo(false, 11); break; }
                    var selected = false;
                    if (Current.Activity == 1) selected = voices.SelectSerial(queryVoices(Current), Current.Clock.Day, random, seed);
                    else
                    {
                        alternate = !alternate;
                        if (!alternate) selected = voices.SelectActivity(queryVoices(Current), Current.Activity, Current.Clock.Day, random, seed);
                        if (!selected)
                        {
                            var relation = relationship();
                            var eligible = LovePlusLplusVoiceCatalog.EligibleIdleVoices(Current.Girl, (int)relation.characterType, relation.feeling);
                            var chosen = random(eligible.Count);
                            if (chosen < 0 || chosen >= eligible.Count) throw new InvalidOperationException("Invalid L+ random index.");
                            playback = new Playback(eligible[chosen], uint.MaxValue, 0);
                            Go(10); break;
                        }
                    }
                    if (selected) { playback = Playback.From(voices.Current, Current.Clock); Go(10); }
                    break;
                case 10:
                    if (step++ == 0) wait = Required(host.Play(Current, playback));
                    else Go(9);
                    break;
                case 11:
                    if (step == 0) { step = 1; Current.Mode = 1; wait = Required(host.Play(Current, playback)); }
                    else if (step == 2) { ((IObjectInterruptHost)host).StopObjectScript(Current); Go(6); }
                    else Go(6);
                    break;
                case 12: case 13: case 14: case 15: case 16:
                    TickConversationState(); break;
                case 17:
                    //The modal UI has returned to idle; it does not complete a voice or script.
                    CompleteToolMenu(); break;
                case 18:
                    //The962 face/voice unlock VM is excluded. No private
                    //recognition child was created, so no fake VM END is sent.
                    (host as IRecognitionExcludedHost)?.LogRecognitionSkipped(18);
                    FadeTo(false,6); break;
                case 19:
                    Conversation?.Dispose(); TimeTools?.Dispose();
                    ScriptState.Dispose(); host.Release(Current); Complete = true; disposed = true; break;
                default: throw new NotSupportedException("L+ task state requires its original owner: " + NativeState);
            }
        }
        public bool RequestSettings()
        {
            if (!CanExit || !(host is ISettingsHost settingsHost)) return false;
            Go(17); wait = Required(settingsHost.ShowSettings(Settings)); return true;
        }
        public bool IsReturningHome => NativeState == 19 || (NativeState == 3 && afterFade == 19);
        public bool RequestExit()
        {
            if (!CanExit) return false;
            FadeTo(false, 19); return true;
        }
        public bool RequestInterruptObject()
        {
            if (!CanInterruptObject) return false;
            // Native 0x4a797c..0x4a7b70 (UI state 1 Pos_LPM_Btn_MOD -> steps 4..6):
            // fade out to white first (0x6bc570), then stop the running object script VM (0x1f218c) and enter state 6.
            step = 2;
            wait = Required(host.Fade(false));
            return true;
        }
        private bool UpdateActivity()
        {
            if (timetable == null || timetable.Date != Current.Clock.Date) timetable = timetableFactory(Current.Clock);
            if (timetable == null || timetable.Girl != Current.Girl) throw new InvalidOperationException("L+ timetable owner mismatch.");
            var next = timetable.ActivityAt(Current.Clock); var changed = next != Current.Activity;
            Current.Activity = next; Current.ActivityLabel = timetable.LabelAt(Current.Clock); return changed;
        }
        private void RestoreActivityStatus() => ScriptState.Status.RestoreActivity(Current.ActivityLabel, Current.Mode);
        public static int GreetingPeriod(DateTime date)
        { var hour = date.Hour; return hour < 5 ? 0 : hour < 8 ? 1 : hour < 12 ? 2 : hour < 15 ? 3 : hour < 18 ? 4 : hour < 21 ? 5 : 6; }
        private void FadeTo(bool show, byte next) { afterFade = next; Go(show ? (byte)2 : (byte)3); }
        private void Go(byte next) { NativeState = next; step = 0; wait = null; idleSeconds = 0; }
        private static T Required<T>(T pending) where T : class, IWait => pending ?? throw new InvalidOperationException("L+ host did not return its actual completion owner.");
        public void Dispose() { if (disposed) return; disposed = true; Conversation?.Dispose(); TimeTools?.Dispose(); ScriptState.Dispose(); host.Release(Current); }
    }
}
