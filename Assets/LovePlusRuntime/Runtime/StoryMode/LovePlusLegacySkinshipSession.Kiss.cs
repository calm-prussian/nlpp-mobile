using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLegacySkinshipSession
    {
        public interface IKissHost : IHost
        {
            float CameraDistanceCentimeters { get; set; }
            void ReleaseCameraDistance();
            void PresentKissFeedback(int classification, int attempt, int target);
            void SetInteractionDrawMode(byte mode);
            void PlayKissMotion(int selector);
            void ReleaseLegacyStatusPresentation();
        }
        public interface ICountWindowHost { void ShowLegacyCountWindow(bool firstScreen, Func<int> currentPoints); }
        public interface ICountWindowReveal { void RevealLegacyCountWindow(); }
        public interface IHoldKissHost
        {
            void PlayHeldKissMotion();
            void PlayHeldKissVoice(uint selector);
            void PlayHeldKissEffect(uint selector);
        }
        private short kissHoldCount;
        private long kissHoldStarted, kissHoldPulse;
        private short kissSpecialCount;
        private bool kissSpecialMissed;
        private IKissHost kissHost;
        private ScenarioGameState kissGame;
        private Func<byte> readEventKind;
        private Action<byte> writeEventKind;
        private Func<int> capturedBackground;
        private Action recordKissedClock, recordCompletedHistory, recordPlayerActive;
        private Func<bool> qualifiesForever;
        private int kissTask, kissAttempt, kissTarget, kissGood, kissBad;
        private short kissStartMode;
        private ushort kissPleasure;
        private byte kissReactionPhase;
        private byte kissEnding { get => unchecked((byte)State.KissEnding); set => State.KissEnding = unchecked((sbyte)value); }
        private long kissDeadline, kissAcceptedAt;
        private float kissCameraBase, kissCameraTarget;
        private bool kissHeld;
        private long kissPressStarted;
        private float kissPressX, kissPressY;
        private int kissPressRegion;
        private byte kissGoodRegion;
        private readonly LovePlusLegacyKissTiming kissTiming = new LovePlusLegacyKissTiming();
        public bool KissActive => kissTask != 0;
        public byte KissPhase => State.KissPhase;
        public int KissAttempts => kissAttempt;
        public int KissTarget => kissTarget;
        public ushort KissPleasure => kissPleasure;
        public ushort RefrainCount => State.RefrainCount;
        public bool PleasureBoost51 { get; set; }
        public int LastKissClassification { get; private set; }

        public void BindKissOwner(ScenarioGameState game, IKissHost presentation, Func<byte> eventKind,
            Action<byte> setEventKind, Func<int> background, Action recordClock, Action recordHistory,
            Func<bool> foreverEligibility, Action recordDailyEvent)
        {
            ThrowIfDisposed();
            if (Active || PendingTicket != null) throw new InvalidOperationException("Cannot replace active legacy kiss owners.");
            if (boundRuntime != null && !ReferenceEquals(boundRuntime.GameState, game))
                throw new InvalidOperationException("Legacy kiss owner belongs to another game state.");
            kissGame = game ?? throw new ArgumentNullException(nameof(game));
            kissHost = presentation ?? throw new ArgumentNullException(nameof(presentation));
            readEventKind = eventKind ?? throw new ArgumentNullException(nameof(eventKind));
            writeEventKind = setEventKind ?? throw new ArgumentNullException(nameof(setEventKind));
            capturedBackground = background ?? throw new ArgumentNullException(nameof(background));
            recordKissedClock = recordClock ?? throw new ArgumentNullException(nameof(recordClock));
            recordCompletedHistory = recordHistory ?? throw new ArgumentNullException(nameof(recordHistory));
            recordPlayerActive = recordDailyEvent ?? throw new ArgumentNullException(nameof(recordDailyEvent));
            qualifiesForever = foreverEligibility ?? throw new ArgumentNullException(nameof(foreverEligibility));
        }
        public void ConfigureKiss(NativeCommandRegistry commands)
        {
            PrepareCommandBinding(commands);
            RegisterCommand(commands, 1042, c =>
            {
                if (c.Arguments.Count == 0 || kissHost is not ICountWindowHost window)
                    return ScenarioCommandResult.Completed();
                window.ShowLegacyCountWindow(c.RequireLastArgument()!=0, ()=>Points.Read(1,dateSkill24())+Points.Read(2,dateSkill24())+Points.Reserve);
                return ScenarioCommandResult.Completed(1);
            });
            RegisterCommand(commands, 1043, c =>
            {
                kissHost?.ReleaseLegacyStatusPresentation();
                return ScenarioCommandResult.Completed(1);
            });
            RegisterCommand(commands, 239, StartLegacyCommand);
            RegisterCommand(commands, 1041, _ =>
            {
                if (!KissActive) return ScenarioCommandResult.Completed();
                FirstKiss();
                (kissHost as ICountWindowReveal)?.RevealLegacyCountWindow();
                return ScenarioCommandResult.Completed(1);
            });
            RegisterCommand(commands, 260, _ => ContinueKiss(registeredWaits));
            RegisterCommand(commands, 261, c => ScenarioCommandResult.Completed(State.KissRefrain));
            RegisterCommand(commands, 266, c => ScenarioCommandResult.Completed(State.SetApproach(c, unchecked((uint)lover.GirlId))));
            RegisterCommand(commands, 265, c => ScenarioCommandResult.Completed(KissFinishType));
            RegisterCommand(commands, 254, c =>
            {
                var result = KissActive ? 1u : 0u;
                FinishKissTask();
                LovePlusScriptProcessCommands.GetProcess(c.Runtime)?.RestoreLegacyInterrupt(c.Runtime);
                return ScenarioCommandResult.Completed(result);
            });
            RegisterCommand(commands, 255, c =>
            {
                var delta = unchecked((int)(c.Arguments.Count == 0 ? 0 : c.RequireLastArgument()));
                Points.ApplyReserve(delta, dateSkill24(), State.ReserveBoost50);
                return ScenarioCommandResult.Completed(1);
            });
            RegisterCommand(commands, 270, c => { recordKissedClock(); return ScenarioCommandResult.Completed(1); });
            foreach (var id in new uint[] { 267, 268 })
                RegisterCommand(commands, id, c =>
                {
                    State.RecordKissChain(kissGame, c.Operation.function_id == 268);
                    return ScenarioCommandResult.Completed(1);
                });
        }
        public ScenarioCommandResult StartKiss(short mode)
        {
            ThrowIfDisposed();
            if (kissHost == null) throw new InvalidOperationException("D6 requires its actual player, camera and relationship owners.");
            CancelKiss();
            State.KissRequestedMode = mode;
            return BeginKissStartup(mode);
        }

        private ScenarioCommandResult BeginKissStartup(short mode)
        {
            kissStartMode = mode; kissTask = 1; State.KissPhase = 0;
            State.ApproachType = 1; State.KissSpecial = State.KissRefrain = State.KissFinishType = 0;
            KissCount = kissPleasure = State.RefrainCount = State.ForeverCount = 0; kissEnding = 255;
            return Suspend(239, "Original D6 model and resource startup");
        }
        private void TickKiss(float deltaSeconds)
        {
            if (kissTask < 5)
            {
                if (!resources.Ready || !host.Ready || ssb?.Invoke()?.Ready != true) return;
                if (++kissTask < 5) return;
                State.KissPhase = 1;
                //578c44 delivers28/0 only after55ef70 publishes phase1.
                if (readEventKind() != 6) LovePlusKissSessionCounters.RecordStarted(kissGame);
                KissCount = 0; kissAttempt = 0;
                kissTarget = Points.KissCount(dateSkill24());
                if (kissTarget == 0) { kissTarget = 1; Points.Clear(1); Points.Clear(2); Points.SetReserve(100, dateSkill24()); }
                if (kissStartMode == 1 && kissTarget < 3)
                {
                    kissTarget = 3; Points.Clear(1); Points.Clear(2);
                    Points.Apply(1, 100, dateSkill24()); Points.Apply(2, 100, dateSkill24()); Points.SetReserve(100, dateSkill24());
                }
                var kind = readEventKind();
                if (kind == 3 || kind == 5 || kind >= 20 && kind <= 25) kissTarget = 1;
                kissCameraBase = kissHost.CameraDistanceCentimeters;
                kissCameraTarget = kissCameraBase;
                kissHost.PlayKissMotion(LovePlusLegacyKissTiming.Motion(lover.GirlId, (uint)lover.CharacterType.Value, kissGoodRegion));
                BeginFaceStrength();
                BindTaskPointer(true);
                CompleteWait(true); return;
            }
            if (kissTask == 5 || kissTask == 7 || kissTask == 6 || kissTask == 12 || kissTask == 8 || kissTask == 9)
            {
                var current = kissHost.CameraDistanceCentimeters;
                var difference = kissCameraTarget - current;
                var step = 1f - (float)Math.Pow(0.75, Math.Max(0f, deltaSeconds) * 30.0);
                if (Math.Abs(difference) > .01f) kissHost.CameraDistanceCentimeters = current + difference * step;
                if ((kissTask == 7 && Math.Abs(kissCameraTarget - kissHost.CameraDistanceCentimeters) < .5f || kissTask == 9 && !host.IsVoicePlaying) && host.Milliseconds - kissAcceptedAt >= 200)
                {
                    if (kissTask == 7) kissCameraTarget = kissCameraBase;
                    State.KissPhase = kissReactionPhase; kissTask = 6;
                    kissDeadline = host.Milliseconds + 60000;
                }
            }
            if (kissTask == 10 && State.KissPhase == 15 && host.Milliseconds >= kissDeadline + 1000)
            {
                if (!ApplySpecialKissTap(0))
                {
                    State.KissPhase = 18;
                    State.KissSpecial = 0;
                }
            }
            if (kissTask == 11 && State.KissPhase == 11 && host.Milliseconds >= kissDeadline) State.KissPhase = 13;
            if (kissTask == 5 && State.KissPhase == 2)
            {
                var kind = readEventKind();
                if (kind != 3 && kind != 5 && kind != 6 && !(kind >= 20 && kind <= 25))
                {
                    if (host.Milliseconds >= kissDeadline) { ComputeKissFinish(); State.KissPhase = 3; Reaction = 0; kissTask = 6; }
                    else if (kissTiming.Poll(kind, State.Mode, State.ApproachType, State.KissRefrain, host.Milliseconds, false, ref State.KissSpecial))
                    {
                        if (State.KissSpecial == 1) SelectTimedKissVoice(1, State.KissRefrain == 1 ? 2 : State.KissRefrain == 2 ? 3 : 1, 4, 6);
                        else if (State.KissSpecial == 3) SelectTimedKissVoice(4, 11, 10, 11);
                        else if (State.KissSpecial == 2)
                        {
                            //55de4c: extended timed-tap kiss gesture (phase 14, task 10).
                            SelectTimedKissVoice(3, 8, 14, 10);
                            if (kissTask == 10)
                            {
                                kissSpecialCount = 0;
                                kissSpecialMissed = false;
                                ShuffleKissTargets();
                            }
                        }
                    }
                }
            }
            if (!IsKissContinuationPending && kissTicket?.Payload == 260) CompleteWait(true);
        }
        //578a30 sends28/1, D6 virtual+70=55bba4. This resets the
        //round's score/input target and leaves the session counter intact.
        private void FirstKiss()
        {
            kissPleasure = 0; Reaction = 0; kissGood = kissBad = 0;
            kissSpecialCount = 0; kissSpecialMissed = false;
            kissTiming.Reset(host.Milliseconds);
            ShuffleKissTargets(); State.KissPhase = 2; kissTask = 5;
            kissDeadline = host.Milliseconds + 60000;
            kissHost.PresentKissFeedback(0, kissAttempt, kissTarget);
        }
        private bool IsKissContinuationPending => State.KissPhase is 2 or 11 or 15;

        public ScenarioCommandResult ContinueKiss() => ContinueKiss(false);

        private ScenarioCommandResult ContinueKiss(bool registered)
        {
            ThrowIfDisposed();
            if (!KissActive) return ScenarioCommandResult.Completed(0);
            if (kissTask == 5 || kissTask == 6 || kissTask == 7)
            {
                if (kissAttempt < kissTarget)
                {
                    State.KissPhase = 2; kissTask = 5;
                    kissTiming.Advance(State.Mode, State.ApproachType, State.KissRefrain, host.Milliseconds);
                    kissHost.PlayKissMotion(LovePlusLegacyKissTiming.Motion(lover.GirlId, (uint)lover.CharacterType.Value, kissGoodRegion));
                }
                else { ComputeKissFinish(); State.KissPhase = 19; kissTask = 12; }
            }
            else if (kissTask == 10)
            {
                //55d0c0 case 10: phases 14/16/17 advance into phase 15 wait (500ms target);
                //phase 18 returns to normal kiss wait.
                if (State.KissPhase == 14 || State.KissPhase == 16 || State.KissPhase == 17) State.KissPhase = 15;
                else if (State.KissPhase != 15)
                {
                    State.KissPhase = 2; kissTask = 5; State.KissSpecial = 0;
                    kissHost.PlayKissMotion(LovePlusLegacyKissTiming.Motion(lover.GirlId, (uint)lover.CharacterType.Value, kissGoodRegion));
                }
                kissDeadline = host.Milliseconds + 500; kissTiming.ObservedAt = host.Milliseconds;
            }
            else if (kissTask == 11)
            {
                if (State.KissPhase == 10) State.KissPhase = 11;
                else if (State.KissPhase != 11)
                {
                    State.KissPhase = 2; kissTask = 5;
                    kissHost.PlayKissMotion(LovePlusLegacyKissTiming.Motion(lover.GirlId, (uint)lover.CharacterType.Value, kissGoodRegion));
                }
                kissDeadline = host.Milliseconds + 6000; kissTiming.ObservedAt = host.Milliseconds;
            }
            else if (kissTask == 12) State.KissPhase = 19;
            else throw new NotSupportedException("D6 special gesture task state is not yet connected: " + kissTask);
            return !registered && IsKissContinuationPending ? Suspend(260, "Original D6 pointer reaction and camera completion") : ScenarioCommandResult.Completed(1);
        }
        private static bool IsKissRegion(int r) => r == 5 || r == 1 || r == 9 || r == 10 || r == 11 || r == 3 || r == 4 || r == 2 || r == 6 || r == 12 || r == 13 || r == 22 || r == 23;
        public void SampleKiss(bool pressed, bool held, int region, float x, float y)
        {
            var released = kissHeld && !held; kissHeld = held;
            if (!KissActive || !(kissTask == 5 && State.KissPhase == 2 || kissTask == 8 || kissTask == 10 && State.KissPhase == 15 || kissTask == 11 && State.KissPhase == 11)) return;
            if (pressed)
            {
                if (kissHoldCount >= 1 && kissHoldCount < 10) ApplyHeldKissAction(2, 0);
                kissHoldStarted = kissHoldPulse = host.Milliseconds; kissHoldCount = 0;
            }
            if (held && State.KissPhase == 2)
            {
                var action = LovePlusLegacyKissHoldRules.SelectAction(kissTask, region, kissHoldCount, host.Milliseconds - kissHoldStarted, host.Milliseconds - kissHoldPulse);
                if (action >= 0)
                {
                    if (host.Milliseconds - kissHoldStarted > 4000 && kissHoldCount >= 1) kissHoldCount = 10;
                    ApplyHeldKissAction(action, region); kissHoldPulse = host.Milliseconds;
                }
                else if (region < 1 || region > 23) kissHoldPulse = host.Milliseconds;
            }
            if (released && kissHoldCount != 0)
            {
                if (kissHoldCount < 10) ApplyHeldKissAction(2, 0);
                kissHoldStarted = kissHoldPulse = host.Milliseconds; kissHoldCount = 0;
                return;
            }
            if (pressed) { kissPressStarted = host.Milliseconds; kissPressX = x; kissPressY = y; kissPressRegion = region; }
            if ((held || pressed || released) && kissTask != 10) { kissDeadline = host.Milliseconds + 10000; kissTiming.ObservedAt = host.Milliseconds; }
            var dx = x - kissPressX; var dy = y - kissPressY;
            if (!released || host.Milliseconds - kissPressStarted >= 200 || dx * dx + dy * dy >= 36 || !IsKissRegion(kissPressRegion)) return;
            var wasRejection = kissTask == 11;
            if (kissTask == 10 && State.KissPhase == 15)
            {
                if (ApplySpecialKissTap(kissPressRegion)) AcceptedPresses++;
                return;
            }
            if (wasRejection && (kissPressRegion == 22 || kissPressRegion == 23))
            {
                //55e9b8/5646c8 region12: original response without a counted kiss.
                SelectTimedKissVoice(4, 11, 12, 11);
                if (State.KissPhase == 12) { State.KissSpecial = 0; AcceptedPresses++; }
                return;
            }
            ApplyKissReaction(kissPressRegion, false, wasRejection);
        }
        private bool ApplyKissReaction(int region, bool alternate, bool wasRejection = false)
        {
            var classification = LovePlusLegacyKissTouchRules.Classify(lover.GirlId, State.Mode,
                Points.Read(State.Mode == 1 ? 1u : 2u, dateSkill24()), (ushort)kissGood, (ushort)kissBad, (uint)region, alternate).Reaction;
            var kind = readEventKind();
            if (kind == 3 || kind == 5 || kind >= 20 && kind <= 25) classification = 4;
            else if (kind == 6) classification = region == 3 ? (byte)5 : region == 4 ? (byte)4 : (byte)6;
            if (kind != 6 && (classification == 4 || classification == 6)) ShuffleKissTargets();
            if (classification == 5) kissTiming.NeutralCount = unchecked((short)(kissTiming.NeutralCount + 1));
            else if (classification == 6) kissTiming.BadCount = unchecked((short)(kissTiming.BadCount + 1));
            var bank = ssb();
            var selected = LovePlusLegacyKissVoiceSelection.Select(LovePlusLegacyKissVoiceSelection.Weights(bank.Rows, 1, 2,
                classification, (uint)lover.CharacterType.Value, ReadRelationship() != 0, KissCount,
                LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value)), randomBelow);
            if (selected < 0) return false;
            Reaction = unchecked((short)bank.Rows[selected].Id); VoiceToken = bank.Rows[selected].Token;
            LastKissClassification = classification;
            kissReactionPhase = (byte)(classification == 4 ? 7 : classification == 5 ? 8 : 9);
            kissTask = 7; kissAcceptedAt = host.Milliseconds;
            kissCameraTarget = kissCameraBase - 5;
            if (kind == 6) { if (classification != 6) kissAttempt++; }
            else
            {
                KissCount = (ushort)Math.Min(65535, KissCount + 1); kissAttempt++;
                LovePlusRenewalKissStatistics.RecordAttempts(kissGame, 1);
                LovePlusLegacyKissPlayerState.RecordAttempt(kissGame); recordPlayerActive();
                LovePlusCallingNameKissCounters.Record(kissGame, capturedBackground(), kind);
                var bonus = KissCount == 50 ? 10 : KissCount == 100 ? 20 : KissCount == 200 ? 30 : KissCount == 300 ? 40 : KissCount == 400 ? 50 : KissCount == 500 ? 70 : KissCount == 1000 ? 250 : 0;
                if (bonus != 0) lover.ApplyDateFeelingDelta(bonus);
                AddKissPleasure(ScoreByReaction[(classification - 4) * 5 + Math.Min(4, KissCount - 1)]);
                AddKissPleasure(LovePlusLegacyKissTiming.Bonus(State.Mode, State.ApproachType, State.KissSpecial, KissCount));
            }
            if (wasRejection) State.KissSpecial = 0; //55e9b8 clears only after55c6f8 applies its bonus.
            AcceptedPresses++;
            kissHost.PresentKissFeedback(classification, kissAttempt, kissTarget);
            return true;
        }
        private void CancelHeldKiss()
        {
            kissHoldCount = 0; kissHoldStarted = kissHoldPulse = host.Milliseconds;
            if (kissTask == 8) { kissTask = 5; kissCameraTarget = kissCameraBase; }
        }
        private void ApplyHeldKissAction(int action, int region)
        {
            var presentation = kissHost as IHoldKissHost ?? throw new NotSupportedException("D6 held input requires the original motion and voice presentation.");
            if (action == 0)
            {
                kissHoldStarted = host.Milliseconds; kissHoldCount = 0;
                var classification = LovePlusLegacyKissTouchRules.Classify(lover.GirlId, State.Mode,
                    Points.Read(State.Mode == 1 ? 1u : 2u, dateSkill24()), (ushort)kissGood, (ushort)kissBad, (uint)region, true).Reaction;
                LastKissClassification = classification;
                kissCameraTarget = kissCameraBase - 5;
                presentation.PlayHeldKissMotion(); kissTask = 8;
                kissHost.PresentKissFeedback(classification, kissAttempt, kissTarget);
            }
            var voice = LovePlusLegacyKissHoldRules.Voice(lover.GirlId, action, kissHoldCount, randomBelow);
            if (voice != uint.MaxValue) presentation.PlayHeldKissVoice(voice);
            if (action == 2 && ApplyKissReaction(3, true))
            {
                kissTask = 9;
                presentation.PlayHeldKissEffect(LastKissClassification == 4 ? 0x1000351u : LastKissClassification == 5 ? 0x1000349u : 0x100034au);
            }
            kissHoldCount = unchecked((short)(kissHoldCount + 1));
        }
        private void SelectTimedKissVoice(byte category, int selector, byte phase, int task)
        {
            var bank = ssb();
            var selected = LovePlusLegacyKissVoiceSelection.Select(LovePlusLegacyKissVoiceSelection.Weights(bank.Rows, 1, category,
                (uint)selector, (uint)lover.CharacterType.Value, ReadRelationship() != 0, KissCount,
                LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value)), randomBelow);
            if (selected < 0) return;
            Reaction = unchecked((short)bank.Rows[selected].Id); VoiceToken = bank.Rows[selected].Token;
            State.KissPhase = phase; kissTask = task;
        }
        //55ec54: D6 special-2 timed-tap evaluator (within +/-100ms of kissDeadline on regions 1..23).
        private bool ApplySpecialKissTap(int region)
        {
            var onTime = Math.Abs(host.Milliseconds - kissDeadline) < 100 && region >= 1 && region <= 23;
            byte category, phase;
            int selector;
            if (kissSpecialCount < 5)
            {
                if (kissSpecialCount < 1)
                {
                    if (!onTime)
                    {
                        if (!kissSpecialMissed)
                        {
                            kissSpecialMissed = true;
                            phase = 17; category = 2; selector = 6;
                        }
                        else { phase = 18; category = 2; selector = 6; }
                    }
                    else if (!kissSpecialMissed)
                    {
                        kissSpecialCount++;
                        phase = 16; category = 3; selector = 9;
                    }
                    else { phase = 18; category = 2; selector = 4; }
                }
                else if (onTime)
                {
                    kissSpecialCount++;
                    phase = 16; category = 3; selector = 9;
                }
                else { phase = 18; category = 3; selector = 10; }
            }
            else { phase = 18; category = 3; selector = 10; }
            var bank = ssb();
            var selected = LovePlusLegacyKissVoiceSelection.Select(LovePlusLegacyKissVoiceSelection.Weights(bank.Rows, 1, category,
                (uint)selector, (uint)lover.CharacterType.Value, ReadRelationship() != 0, KissCount,
                LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value)), randomBelow);
            if (selected < 0) return false;
            Reaction = unchecked((short)bank.Rows[selected].Id);
            VoiceToken = bank.Rows[selected].Token;
            State.KissPhase = phase;
            if (phase == 18) State.KissSpecial = 0;
            return true;
        }
        private void AddKissPleasure(int delta)
        {
            if (PleasureBoost51) delta = delta * 150 / 100;
            kissPleasure = (ushort)Math.Max(0, Math.Min(65535, kissPleasure + delta));
        }
        private void ShuffleKissTargets()
        {
            var previous = kissGood;
            do { kissGood = (int)randomBelow(4); } while (kissGood == previous);
            var points = unchecked((byte)Points.Read(State.Mode == 1 ? 1u : 2u, dateSkill24()));
            var tier = points >= 213 ? 1 : points >= 117 ? 2 : 3;
            var good = LovePlusLegacyKissTouchRules.Target(lover.GirlId, State.Mode, tier, kissGood);
            kissGoodRegion = good;
            var previousBad = kissBad;
            do
            {
                kissBad = (kissBad + 1) % 3;
                var bad = LovePlusLegacyKissTouchRules.Target(lover.GirlId, State.Mode, tier, kissBad + 4);
                if (kissBad == previousBad || good != bad && !(good >= 6 && good <= 8 && bad >= 6 && bad <= 8)) break;
            } while (true);
        }
        private void ComputeKissFinish()
        {
            State.KissPhase = 19; State.KissRefrain = State.KissSpecial = 0;
            if (KissCount == 0) { State.KissFinishType = 1; LovePlusLegacyKissPlayerState.RecordFinish(kissGame, KissFinishType); kissEnding = 255; return; }
            if (kissPleasure < 12 && State.RefrainCount < 1 && State.ForeverCount < 1)
            { State.KissFinishType = (byte)(kissPleasure < 2 ? 1 : kissPleasure < 6 ? 2 : kissPleasure < 10 ? 3 : 4); kissEnding = (byte)(KissFinishType == 1 ? 0 : KissFinishType == 4 ? 2 : 1); }
            else { State.KissFinishType = 5; kissEnding = 3; }
            LovePlusLegacyKissPlayerState.RecordFinish(kissGame, KissFinishType);
            var kind = readEventKind();
            if (kind >= 20 && kind <= 25) { State.KissFinishType = 5; LovePlusLegacyKissPlayerState.RecordFinish(kissGame, 5); kissEnding = (byte)(kind - 14); return; }
            var forever = State.ForeverCount > 0 ? kissPleasure > 14 : ReadRelationship() != 0 && lover.Feeling.Value > 254 && kissPleasure > 19 && qualifiesForever();
            if (forever)
            {
                State.KissRefrain = 2; kissEnding = 5; kissAttempt = 0; kissTarget = 5;
                Points.Clear(1); Points.Clear(2); Points.Apply(1, 127, dateSkill24()); Points.Apply(2, 127, dateSkill24()); Points.SetReserve(255, dateSkill24()); return;
            }
            if (State.ForeverCount > 0) { kissEnding = 5; return; }
            if (State.RefrainCount > 1 || kissPleasure < 15) { if (State.RefrainCount > 0) kissEnding = 4; return; }
            State.KissRefrain = 1; kissEnding = 4; kissAttempt = 0; if (kissTarget != 1) kissTarget--;
            Points.Clear(1); Points.Clear(2); var total = kissTarget * 100 + 50;
            Points.Apply(1, (short)(total / 4), dateSkill24()); Points.Apply(2, (short)(total / 4), dateSkill24()); Points.SetReserve((short)(total / 2), dateSkill24());
        }
        private void FinishKissTask()
        {
            if (!KissActive) return;
            if (readEventKind() != 6 && State.KissPhase == 19)
            {
                new LovePlusLoverKissOutcomeHistory(kissGame).Record(KissFinishType >= 3 && KissFinishType <= 5);
                if (kissAttempt > 0) recordCompletedHistory();
            }
            if (KissCount > 0) Points.ResetAfterKiss();
            State.KissPhase = 1; writeEventKind(0); CancelKiss();
        }
        private void CancelKiss(bool restoreOther = true)
        {
            if (kissTask == 0) return;
            kissTask = 0;
            kissHeld = false;
            kissHoldCount = 0;
            kissSpecialCount = 0;
            kissSpecialMissed = false;
            kissPressRegion = 0;
            kissTicket = null;
            ReleaseTaskPointer(true, restoreOther);
            kissHost.ReleaseCameraDistance();
            if (taskPhase == 0) State.StopFaceStrength();
        }
        private static readonly sbyte[] ScoreByReaction = { 3, 3, 4, 4, 5, 2, 2, 2, 3, 3, 1, 1, -1, -1, -2 };
    }
}
