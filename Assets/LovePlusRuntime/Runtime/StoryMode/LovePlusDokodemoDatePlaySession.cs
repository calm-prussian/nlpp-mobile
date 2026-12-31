using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Authentic code.bin 0x8e DateEditPlay (0x001de540 / 0x001de904 subclassed ScriptProcess dispatcher):
    /// executes [tka]963 Object 0 (opening/transport) and Object 1 (1~5 custom photo spot loop + Object 2 ending/kiss)
    /// against a strictly non-mutating Lover save sandbox.
    /// </summary>
    public sealed class LovePlusDokodemoDatePlaySession : IDisposable
    {
        public readonly struct GuideDefinition
        {
            public readonly byte GuideId;
            public readonly string Label;
            public readonly byte PoseCount;
            public readonly byte StandingPoseMask; // bit i = pose i is standing (code.bin 0x79e424 + gid*0x1c)

            public GuideDefinition(byte guideId, string label, byte poseCount, byte standingPoseMask)
            {
                GuideId = guideId;
                Label = label;
                PoseCount = poseCount;
                StandingPoseMask = standingPoseMask;
            }

            public bool IsDining => GuideId == 45;
            public bool IsFeeding => GuideId == 46;
            public bool IsUmbrella => GuideId == 3;
            public bool IsStanding(int poseIndex)
            {
                var clamped = Math.Clamp(poseIndex, 0, Math.Max(0, PoseCount - 1));
                return ((StandingPoseMask >> clamped) & 1) != 0;
            }
        }

        // Exact 46-entry table extracted from code.bin 0x79e424 (guides 1..46).
        private static readonly GuideDefinition[] GuideTable =
        {
            new GuideDefinition(1,  "立ち・正面アップ", 3, 0b0111),
            new GuideDefinition(2,  "立ち・斜めアップ", 3, 0b0111),
            new GuideDefinition(3,  "立ち・相合い傘",   1, 0b0001),
            new GuideDefinition(4,  "座り・ベンチ正面", 2, 0b0000),
            new GuideDefinition(5,  "座り・ベンチ斜め", 2, 0b0000),
            new GuideDefinition(6,  "座り・カフェ席A",  2, 0b0000),
            new GuideDefinition(7,  "座り・カフェ席B",  2, 0b0000),
            new GuideDefinition(8,  "座り・ローテーブルA", 2, 0b0000),
            new GuideDefinition(9,  "座り・ローテーブルB", 2, 0b0000),
            new GuideDefinition(10, "座り・腰掛け左",   2, 0b0000),
            new GuideDefinition(11, "座り・腰掛け右",   2, 0b0000),
            new GuideDefinition(12, "座り・しゃがみ左", 1, 0b0000),
            new GuideDefinition(13, "座り・しゃがみ右", 1, 0b0000),
            new GuideDefinition(14, "立ち・全身正面A",  4, 0b1111),
            new GuideDefinition(15, "立ち・全身正面B",  4, 0b1111),
            new GuideDefinition(16, "立ち・全身寄り左", 2, 0b0011),
            new GuideDefinition(17, "立ち・全身寄り右", 2, 0b0011),
            new GuideDefinition(18, "座り・椅子正面A",  4, 0b0000),
            new GuideDefinition(19, "座り・椅子正面B",  4, 0b0000),
            new GuideDefinition(20, "座り・ソファ左",   3, 0b0000),
            new GuideDefinition(21, "座り・ソファ右",   4, 0b0000),
            new GuideDefinition(22, "立ち・手すり寄りA", 2, 0b0011),
            new GuideDefinition(23, "立ち・手すり寄りB", 2, 0b0011),
            new GuideDefinition(24, "立ち・手すり寄りC", 2, 0b0011),
            new GuideDefinition(25, "座り・縁側左",     1, 0b0000),
            new GuideDefinition(26, "座り・縁側右",     1, 0b0000),
            new GuideDefinition(27, "座り・床座りA",    3, 0b0000),
            new GuideDefinition(28, "座り・床座りB",    3, 0b0000),
            new GuideDefinition(29, "立ち・遠景中央",   1, 0b0001),
            new GuideDefinition(30, "立ち・遠景左",     1, 0b0001),
            new GuideDefinition(31, "立ち・遠景右",     1, 0b0001),
            new GuideDefinition(32, "立ち・中景左",     1, 0b0001),
            new GuideDefinition(33, "立ち・中景右",     1, 0b0001),
            new GuideDefinition(34, "立ち・振り向き左", 1, 0b0001),
            new GuideDefinition(35, "立ち・振り向き右", 1, 0b0001),
            new GuideDefinition(36, "立ち・覗き込み",   1, 0b0001),
            new GuideDefinition(37, "座り・リラックスA", 4, 0b0000),
            new GuideDefinition(38, "座り・リラックスB", 4, 0b0000),
            new GuideDefinition(39, "立ち・ポーズ正面", 1, 0b0001),
            new GuideDefinition(40, "立ち・ポーズ左",   2, 0b0011),
            new GuideDefinition(41, "立ち・ポーズ右",   2, 0b0011),
            new GuideDefinition(42, "立ち・寄りかかりA", 1, 0b0001),
            new GuideDefinition(43, "立ち・寄りかかりB", 1, 0b0001),
            new GuideDefinition(44, "立ち・記念撮影",   1, 0b0001),
            new GuideDefinition(45, "お食事・テーブル席", 1, 0b0000),
            new GuideDefinition(46, "あーん・食べさせ合い", 1, 0b0000),
        };

        // Exact NPOS hashes in condition_database (Package_05379) for DateEditPlay:
        // 0x7c97d0 (675 motion), 0x7c97e8 (673 situation), 0x7c9800 (674 spot), 0x7c9488 (672 talk x4).
        private static readonly uint[] MotionQueryHashes = { 0x32E91451u, 0xEFC42488u, 0x048BB810u };
        private static readonly uint[] SituationQueryHashes = { 0x36C2048Eu, 0x69BF4D85u, 0xEBC4DD2Du };
        private static readonly uint[] SpotQueryHashes = { 0x24872377u, 0x52564C7Eu, 0x2EEF722Eu };
        private static readonly uint[][] TalkQueryHashes =
        {
            new[] { 0xBDF9D95Bu, 0xBDF9D95Au, 0xBDF9D959u, 0xBDF9D958u },
            new[] { 0xAA9DA1D8u, 0xAA9DA1D9u, 0xAA9DA1DAu, 0xAA9DA1DBu },
            new[] { 0xFCA63CC8u, 0xFCA63CC9u, 0xFCA63CCAu, 0xFCA63CCBu },
        };

        // code.bin 0x1df150: transport byte 0..6 -> SE selector (0 lets [tka]963 play default walk 0x010005d1).
        private static readonly uint[] TransportSeSelectors =
        {
            0u, 0x010005D2u, 0x01000553u, 0x010004E8u, 0x01000584u, 0x010004C9u, 0x010005CDu
        };

        // code.bin 0x1decfc: spotCategory 0..15 -> foodset menu ID (default 11).
        private static readonly uint[] CategoryFoodMenuIds =
        {
            2u, 19u, 11u, 15u, 1u, 22u, 4u, 10u, 21u, 23u, 5u, 6u, 7u, 14u, 13u, 12u
        };

        // code.bin 0x1e05c4: timeSlot 1..7 -> synthetic hour.
        private static readonly int[] TimeSlotHours = { 12, 6, 9, 12, 15, 18, 21, 0 };
        private static readonly int[] SeasonMonths = { 4, 4, 7, 10, 1 };

        public static IReadOnlyList<GuideDefinition> Guides => GuideTable;

        public static GuideDefinition GetGuide(int guideId)
        {
            var idx = Math.Clamp(guideId, 1, GuideTable.Length) - 1;
            return GuideTable[idx];
        }

        public static ulong ResolveOpeningToken(int girlId) =>
            ((ulong)GirlBankPrefix(girlId) << 56) | 0x0003C300_00000000UL;

        public static ulong ResolveSpotLoopToken(int girlId) =>
            ((ulong)GirlBankPrefix(girlId) << 56) | 0x0003C300_01000000UL;

        /// <summary>
        /// Resolves the exact [tka]963 Guide/Pose wrapper token for (girlId, guideId 1..46, poseIndex 0..PoseCount-1)
        /// via the original 3DS condition_database MotionQueryHashes (0x7c97d0 / 675 dateEditMotionStart).
        /// Falls back deterministically to the sequential 0x03C307D0..0x03C3082C offset only when
        /// conditionDatabase is unavailable.
        /// </summary>
        public static ulong ResolvePoseMotionToken(
            int girlId,
            byte guideId,
            byte poseIndex,
            LovePlusFriendConditionDatabase conditionDatabase = null)
        {
            var girl = Math.Clamp(girlId, 0, 2);
            var clampedGuide = (byte)Math.Clamp((int)guideId, 1, GuideTable.Length);
            var guide = GetGuide(clampedGuide);
            var clampedPose = (byte)Math.Clamp((int)poseIndex, 0, Math.Max(0, guide.PoseCount - 1));

            var db = conditionDatabase;
            if (db == null)
            {
                try { db = LovePlusFriendConditionDatabase.LoadFromResources(); }
                catch { db = null; }
            }

            if (db != null)
            {
                var bestToken = 0UL;
                var bestPriority = int.MinValue;
                foreach (var row in db.Evaluate(
                    MotionQueryHashes[girl],
                    predicate => EvaluatePoseOnlyPredicate(predicate, clampedGuide, clampedPose),
                    readResultFlag: null))
                {
                    var bank = row.Token >> 56;
                    if (bank == 0 || bank > 32) continue;
                    if (row.Priority > bestPriority || (row.Priority == bestPriority && (bestToken == 0UL || row.Token < bestToken)))
                    {
                        bestPriority = row.Priority;
                        bestToken = row.Token;
                    }
                }
                if (bestToken != 0UL)
                    return bestToken;
            }

            // Fallback when condition_database is absent or has no MotionQueryHashes row (Guides 45-46
            // are triggered outside MotionQueryHashes in Dokodemo Date). Original [tka]963 places an
            // unused 4th slot for Guide 20 at 0x03C30800, shifting Guides 21..46 by +1 (45 -> 0x082B, 46 -> 0x082C).
            var flatIndex = 0u;
            for (var g = 1; g < clampedGuide; g++)
                flatIndex += GuideTable[g - 1].PoseCount;
            if (clampedGuide >= 21)
                flatIndex += 1u;
            flatIndex += clampedPose;
            return ((ulong)GirlBankPrefix(girl) << 56) | (0x0003C307_D0000000UL + ((ulong)flatIndex << 24));
        }

        private static bool EvaluatePoseOnlyPredicate(
            LovePlusFriendConditionPredicate predicate,
            byte guideId,
            byte poseIndex)
        {
            if (predicate.Selector == 0) return true;
            uint actual;
            switch (predicate.Selector)
            {
                case 284: actual = guideId; break;
                case 285: actual = (uint)(poseIndex + 1); break;
                default: return false;
            }
            return predicate.Operand switch
            {
                0 => actual == predicate.Argument,
                1 => actual != predicate.Argument,
                2 => actual >= predicate.Argument,
                3 => actual <= predicate.Argument,
                4 => actual > predicate.Argument,
                5 => actual < predicate.Argument,
                _ => false,
            };
        }

        private static byte GirlBankPrefix(int girlId) => girlId switch
        {
            1 => 0x0B, // Rinko (k963)
            2 => 0x01, // Nene  (a963)
            _ => 0x14, // Manaka (t963)
        };

        private ScenarioRuntime boundRuntime;
        private readonly List<int> spotScores = new List<int>();
        private bool pushNextRequested;
        private bool pushAbortRequested;
        private bool dateEnded;
        private bool disposed;

        public LovePlusDokodemoCourse Course { get; }
        public string LoverSaveSlotId { get; }
        public ScenarioGameState State { get; }
        public LovePlusProgressionState Progression { get; }
        public LovePlusPlayerProfile Profile { get; }
        public LovePlusLoverScriptProcessState ScriptProcess { get; }
        public LovePlusPhotographySession Photography { get; private set; }
        public LovePlusFriendConditionDatabase ConditionDatabase { get; }

        public int CurrentSpotIndex { get; private set; }
        public bool IsPushWaitActive { get; private set; }
        public bool YieldPushPollEachFrame { get; set; }
        public bool BackdropVisible { get; private set; }
        public bool MaskVisible { get; private set; }
        public bool UmbrellaVisible { get; private set; }
        public int AverageCompatibilityScore { get; private set; }
        public DateTime ExecutionClock { get; private set; }

        public LovePlusDokodemoSpot CurrentSpot =>
            Course.Spots[Math.Clamp(CurrentSpotIndex, 0, Course.Spots.Count - 1)];

        public event Action<LovePlusDokodemoSpot, bool> BackdropStateChanged;
        public event Action<LovePlusDokodemoSpot, bool> MaskStateChanged;
        public event Action<bool> PushWaitStateChanged;
        public event Action<bool> UmbrellaStateChanged;
        public event Action DateEditFoodModeRequested;

        public LovePlusDokodemoDatePlaySession(
            LovePlusDokodemoCourse course,
            string loverSaveSlotId,
            ScenarioGameState sandboxState,
            LovePlusProgressionState sandboxProgression,
            LovePlusPlayerProfile profile,
            LovePlusFriendConditionDatabase conditionDatabase = null)
        {
            Course = course?.Clone() ?? throw new ArgumentNullException(nameof(course));
            if (Course.Spots == null || Course.Spots.Count == 0)
                throw new ArgumentException("Dokodemo course must contain at least 1 spot.", nameof(course));
            LoverSaveSlotId = string.IsNullOrWhiteSpace(loverSaveSlotId) ? "save01" : loverSaveSlotId;
            State = sandboxState ?? throw new ArgumentNullException(nameof(sandboxState));
            Progression = sandboxProgression ?? throw new ArgumentNullException(nameof(sandboxProgression));
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
            if (Progression.LoverMode?.IsActive != true)
                throw new InvalidOperationException("随时随地约会需要选择一个处于恋人模式的存档槽位。");
            ConditionDatabase = conditionDatabase;
            ScriptProcess = new LovePlusLoverScriptProcessState();
            ApplySpotEnvironment(0);
        }

        public void TriggerAdvanceNextSpot()
        {
            if (!IsPushWaitActive) return;
            pushNextRequested = true;
        }

        public void TriggerAbortDate()
        {
            if (!IsPushWaitActive) return;
            pushAbortRequested = true;
        }

        public void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusDokodemoDatePlaySession));
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            if (runtime == null || !ReferenceEquals(runtime.GameState, State))
                throw new InvalidOperationException("DateEditPlay VM must run on the sandbox ScenarioGameState.");

            boundRuntime = runtime;
            runtime.LoverScriptProcess = ScriptProcess;
            SyncRuntimeEnvironment();

            var lover = Progression.LoverMode;
            Photography = new LovePlusPhotographySession(State, new LovePlusLoverSharedStock(State, lover.Inventory));
            Photography.BindPoseOwners(
                girl => girl == (uint)lover.GirlId
                    ? (uint)LovePlusGirlFeelingRules.Level(lover.CharacterType ?? 0, lover.Feeling ?? 50)
                    : (uint)LovePlusGirlFeelingRules.Level(Progression.Relationship(girl).CharacterType, Progression.Relationship(girl).Feeling),
                () => runtime.ScriptBackground,
                null,
                false);
            Photography.BindFeedbackPersonality(girl => LovePlusFriendModeNativeRules.ScriptNumberForCharacterType(
                (uint)girl,
                girl == lover.GirlId ? (lover.CharacterType ?? 0) : Progression.Relationship((uint)girl).CharacterType) - 1);
            if (Photography.HasCameraWork)
                Photography.InitializeSceneFilm();
            Photography.ConfigureStoryCameraCommands(commands, context =>
            {
                if (disposed || !ReferenceEquals(context.Runtime, boundRuntime))
                    throw new InvalidOperationException("Photography command belongs to a retired DateEditPlay session.");
            }, runtime: runtime);

            var visit = new LovePlusFriendSpotVisitContext(
                new LovePlusOriginalCalendarDate(ExecutionClock.Year, ExecutionClock.Month, ExecutionClock.Day, LovePlusOriginalCalendarDateSeed.Id),
                mode: 0,
                lover: lover,
                nativeDateContextPresent: false);
            LovePlusLoverQuizContext.Configure(commands, runtime, lover, visit, Progression.ProfileConfessionDate,
                friendRelationships: Progression.Relationship);
            LovePlusFriendSpotVisitCommands.BindMapHost(runtime, State, ScriptProcess.Replay,
                ExecutionClock, visit.Grade, visit.Extra, visit.NativeDateContextPresent);
            ScriptProcess.Configure(commands);

            void ValidateSandbox()
            {
                if (disposed || !ReferenceEquals(boundRuntime, runtime))
                    throw new InvalidOperationException("DateEditPlay sandbox has retired.");
            }

            var writerInputs = LovePlusRelationshipStateWriteCommands.ForProcess(
                runtime, Progression, ScriptProcess.Replay, ValidateSandbox, true, false);
            writerInputs.Clock = () => LovePlusLoverDateStageRules.Clock.FromDateTime(ExecutionClock);
            LovePlusRelationshipStateWriteCommands.Configure(commands, runtime, writerInputs);
            LovePlusRewardItemCommands.Configure(commands, runtime, new LovePlusRewardItemCommands.Inputs
            {
                Replay = ScriptProcess.Replay,
                Inventory = LovePlusLoverItemSession.BoundInventory(runtime) ?? lover.Inventory,
                Clock = () => runtime.ScriptInputClock ?? ExecutionClock,
                Validate = ValidateSandbox,
            });
            LovePlusLoverRtcEventCommands.BindHistory(runtime, ValidateSandbox);
            LovePlusSharedFlagProcessOwners.BindProgression(runtime, Progression, 0, ScriptProcess.Replay, ValidateSandbox);
            LovePlusFoodProgressionCommands.BindProcess(runtime, ValidateSandbox);
            LovePlusRelationshipParameterCommands.Configure(commands, runtime, new LovePlusRelationshipParameterCommands.Inputs
            {
                Replay = ScriptProcess.Replay,
                ContextMode = 0,
                Lover = lover,
                Friends = Progression.Relationship,
                PlayerState = State,
                PlayerAxes = Progression.FriendMode.MailCallbacks,
                Validate = ValidateSandbox,
            });
            LovePlusGiftInventoryCommands.Configure(commands, runtime,
                LovePlusGiftInventoryCommands.ForProcess(runtime, Progression, ScriptProcess.Replay, 0, 1, ValidateSandbox));

            commands.Register(129, _ => ScenarioCommandResult.Completed((uint)LovePlusLoverTelephoneRules.TimeBandForHour(ExecutionClock.Hour)), replace: true);
            commands.Register(130, _ => ScenarioCommandResult.Completed(ExecutionClock.Hour < 5 || ExecutionClock.Hour >= 18 ? 1u : 0u), replace: true);
            commands.Register(137, _ => ScenarioCommandResult.Completed(), replace: true);
            commands.Register(138, _ => ScenarioCommandResult.Completed(), replace: true);

            // Overridden standard opcodes in code.bin 0x001de904:
            // 169 dateGetCafeSpotId -> FUN_00676a58; 523 setInterruptSkinship -> suppressed no-op.
            commands.Register(169, _ => ScenarioCommandResult.Completed(ResolveCafeSpotId(CurrentSpot.SpotCategory)), replace: true);
            commands.Register(523, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);

            RegisterDateEditOpcodes(commands);
        }

        private void RegisterDateEditOpcodes(NativeCommandRegistry commands)
        {
            var girl = Math.Clamp(Progression.LoverMode.GirlId, 0, 2);

            // 672 dateEditTalkStart (0x0040d8ac -> 0x7c9488 x4): calls [tka]137 talk script or no-op if unmatched.
            commands.Register(672, c => CallStatToken(c, TalkQueryHashes[girl], allowMotionDbNullFallback: false), replace: true);

            // 673 dateEditSituationStart (0x0040d9a4 -> 0x7c97e8): calls [tka]137 situation/spot-category script or no-op.
            commands.Register(673, c => CallStatToken(c, new[] { SituationQueryHashes[girl] }, allowMotionDbNullFallback: false), replace: true);

            // 674 dateEditSpotStart (0x0040d6bc -> 0x7c9800): calls [tka]137 spot script or no-op.
            // Never fall back to [tka]963 (0x03c307d0..) which holds Guide 1..46 pose/camera scripts!
            commands.Register(674, c => CallStatToken(c, new[] { SpotQueryHashes[girl] }, allowMotionDbNullFallback: false), replace: true);

            // 675 dateEditMotionStart (0x0040d7b4 -> 0x7c97d0): calls [tka]963 Guide/Pose camera+motion script.
            commands.Register(675, c => CallStatToken(c, new[] { MotionQueryHashes[girl] }, allowMotionDbNullFallback: true), replace: true);

            // 676 isDateEditStandMotion (0x1df68c -> 0x79e424)
            commands.Register(676, _ =>
            {
                var guide = GetGuide(CurrentSpot.GuideId);
                return ScenarioCommandResult.Completed(guide.IsStanding(CurrentSpot.PoseIndex) ? 1u : 0u);
            }, replace: true);

            // 677 isDateEditNeedUmbrella (0x1deb74 -> 0x1ddd58)
            commands.Register(677, c =>
            {
                var force = c.Arguments.Count > 0 ? c.RequireLastArgument() != 0 : false;
                var need = force || CurrentSpot.GuideId == 3 || CurrentSpot.Weather == 3;
                UmbrellaVisible = need;
                UmbrellaStateChanged?.Invoke(need);
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);

            // 678 setDateEditGuideNum / 679 getDateEditGuideNum / 680 countUpDateEditGuideNum
            commands.Register(678, c =>
            {
                var idx = c.Arguments.Count > 0 ? (int)c.RequireLastArgument() : 0;
                ApplySpotEnvironment(Math.Clamp(idx, 0, Course.Spots.Count - 1));
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            commands.Register(679, _ => ScenarioCommandResult.Completed((uint)CurrentSpotIndex), replace: true);
            commands.Register(680, _ =>
            {
                RecordCurrentSpotScore();
                CurrentSpotIndex++;
                if (CurrentSpotIndex < Course.Spots.Count)
                    ApplySpotEnvironment(CurrentSpotIndex);
                return ScenarioCommandResult.Completed(0);
            }, replace: true);

            // 681 isDateEditEnd (0x1def6c..0x1df14c)
            commands.Register(681, _ =>
            {
                var ended = pushAbortRequested || dateEnded || CurrentSpotIndex >= Course.Spots.Count ||
                    Course.Spots[CurrentSpotIndex].Season == 0;
                if (ended)
                {
                    dateEnded = true;
                    if (spotScores.Count == 0) RecordCurrentSpotScore();
                    AverageCompatibilityScore = spotScores.Count > 0
                        ? (int)Math.Round(spotScores.Average())
                        : 8;
                    pushNextRequested = false;
                    pushAbortRequested = false;
                    return ScenarioCommandResult.Completed(1u);
                }
                pushNextRequested = false;
                return ScenarioCommandResult.Completed(0u);
            }, replace: true);

            // 682 dateEditDownloadStart / 692 isDateEditOfficial (user/received courses always return 0)
            commands.Register(682, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
            commands.Register(692, _ => ScenarioCommandResult.Completed(0u), replace: true);

            // 688 getDateEditSeIndex (0x1df150)
            commands.Register(688, _ =>
            {
                var tr = Math.Clamp((int)Course.Transportation, 0, TransportSeSelectors.Length - 1);
                return ScenarioCommandResult.Completed(TransportSeSelectors[tr]);
            }, replace: true);

            // 689 dateEditPushWaitStart / 690 isDateEditPush / 691 dateEditPushWaitEnd
            commands.Register(689, _ =>
            {
                pushNextRequested = false;
                pushAbortRequested = false;
                IsPushWaitActive = true;
                Photography?.PrepareForFreeTime();
                PushWaitStateChanged?.Invoke(true);
                return ScenarioCommandResult.Completed(0u);
            }, replace: true);
            commands.Register(690, _ =>
            {
                if (pushNextRequested || pushAbortRequested)
                    return ScenarioCommandResult.Completed(1u);
                if (YieldPushPollEachFrame)
                {
                    return ScenarioCommandResult.Suspended(
                        new ScenarioAsyncTicket(ScenarioTicketKind.Timer, 16, "dateEditPushPoll"),
                        0u,
                        preserveNativeReturnValue: true);
                }
                return ScenarioCommandResult.Completed(0u);
            }, replace: true);
            commands.Register(691, _ =>
            {
                IsPushWaitActive = false;
                PushWaitStateChanged?.Invoke(false);
                return ScenarioCommandResult.Completed(0u);
            }, replace: true);

            // 758 setDateEditBG / 759 setDateEditMask / 760 setDateEditBGVisible / 761 setDateEditMaskVisible
            commands.Register(758, _ =>
            {
                BackdropVisible = true;
                BackdropStateChanged?.Invoke(CurrentSpot, true);
                return ScenarioCommandResult.Completed(0u);
            }, replace: true);
            commands.Register(759, _ =>
            {
                MaskVisible = true;
                MaskStateChanged?.Invoke(CurrentSpot, true);
                return ScenarioCommandResult.Completed(0u);
            }, replace: true);
            commands.Register(760, c =>
            {
                var vis = c.Arguments.Count > 0 && c.RequireLastArgument() != 0;
                BackdropVisible = vis;
                BackdropStateChanged?.Invoke(CurrentSpot, vis);
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            commands.Register(761, c =>
            {
                var vis = c.Arguments.Count > 0 && c.RequireLastArgument() != 0;
                MaskVisible = vis;
                MaskStateChanged?.Invoke(CurrentSpot, vis);
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);

            // 877 getDateEditGuideId / 878 setDateEditFoodMenu / 1020 setDateEditFoodMode
            commands.Register(877, _ => ScenarioCommandResult.Completed(CurrentSpot.GuideId), replace: true);
            commands.Register(878, _ =>
            {
                var cat = CurrentSpot.SpotCategory;
                var menuId = cat < CategoryFoodMenuIds.Length ? CategoryFoodMenuIds[cat] : 11u;
                return ScenarioCommandResult.Completed(menuId);
            }, replace: true);
            commands.Register(1020, c =>
            {
                DateEditFoodModeRequested?.Invoke();
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);

            // 1047 CheckDateEditKiss: returns 1 when average spot score >= 8 (and not aborted)
            commands.Register(1047, _ =>
                ScenarioCommandResult.Completed(!pushAbortRequested && AverageCompatibilityScore >= 8 ? 1u : 0u), replace: true);

            // 1072 dateEditIsSkipStartScene / 1073 dateEditIsSkipEndScene / 1074 dateEditCanPutOnSkirt
            commands.Register(1072, _ => ScenarioCommandResult.Completed(Course.SkipStartScene ? 1u : 0u), replace: true);
            commands.Register(1073, _ => ScenarioCommandResult.Completed(Course.SkipEndScene ? 1u : 0u), replace: true);
            commands.Register(1074, _ => ScenarioCommandResult.Completed(Course.CanPutOnSkirt ? 1u : 0u), replace: true);
        }

        public static uint ResolveCafeSpotId(byte spotCategory) => spotCategory switch
        {
            0x0E => 0x1C2u,
            0x0F => 0x062u,
            0x10 => 0x079u,
            0x11 => 0x11Du,
            0x12 => 0x144u,
            0x13 => 0x1C0u,
            0x14 => 0x1C1u,
            0x15 => 0x152u,
            0x16 => 0x1C3u,
            0x17 => 0x1C4u,
            0x18 => 0x1BFu,
            0x19 => 0x1BEu,
            0x1A => 0x1B5u,
            0x1B => 0x189u,
            0x1C => 0x075u,
            _ => 0x1B3u,
        };

        private ScenarioCommandResult CallStatToken(
            NativeCommandContext context,
            IReadOnlyList<uint> queryHashes,
            bool allowMotionDbNullFallback)
        {
            var arity = (uint)context.Arguments.Count;
            ulong selectedToken = 0;
            var db = TryGetConditionDatabase();
            if (db != null)
            {
                var candidates = new List<LovePlusFriendConditionResult>();
                foreach (var hash in queryHashes)
                {
                    foreach (var row in db.Evaluate(hash, EvaluateDateEditPredicate, readResultFlag: State.ReadBitFlag))
                    {
                        var bank = row.Token >> 56;
                        if (bank != 0 && bank <= 32)
                            candidates.Add(row);
                    }
                }
                if (candidates.Count > 0)
                {
                    var maxPriority = candidates.Max(r => r.Priority);
                    var top = candidates.Where(r => r.Priority == maxPriority).ToArray();
                    var pick = LovePlusFriendConditionSelection.PickIndex(top, State, randomize: true);
                    if (pick >= 0)
                        selectedToken = top[pick].Token;
                }
            }
            else if (allowMotionDbNullFallback)
            {
                // Headless fallback only when condition_database.bytes is absent (never on 0-match queries):
                // deterministically route to Guide 1 Pose 1 standing script (0x03C307D0).
                var girl = Progression.LoverMode.GirlId;
                selectedToken = ((ulong)GirlBankPrefix(girl) << 56) | 0x0003C307_D0000000UL;
            }

            return selectedToken != 0 && context.Runtime.HasScriptCallback
                ? ScenarioCommandResult.CallingScript(selectedToken, arity)
                : ScenarioCommandResult.Completed(arity);
        }

        private bool EvaluateDateEditPredicate(LovePlusFriendConditionPredicate predicate) =>
            EvaluateDateEditPredicate(predicate.Selector, predicate.Operand, predicate.Argument);

        public bool EvaluateDateEditPredicate(short selector, short operand, uint argument)
        {
            var spot = CurrentSpot;
            var tier = (uint)ComputeSpotCompatibilityTier(spot);
            var actual = selector switch
            {
                0 => 1u,
                276 => tier,                                         // 0x114: pcVar5[2] topic / tier 1..4
                277 => Math.Clamp((uint)spot.Season, 1u, 4u),        // 0x115: pcVar5[3] season 1..4
                278 => Math.Clamp((uint)spot.TimeSlot, 1u, 7u),      // 0x116: pcVar5[4] timeSlot 1..7
                279 => Math.Clamp((uint)spot.Weather, 1u, 6u),       // 0x117: pcVar5[5] weather 1..6
                280 => (uint)spot.SituationId,                       // 0x118: pcVar5[6] situationId 0..18
                281 => Math.Clamp((uint)spot.Environment, 1u, 6u),   // 0x119: pcVar5[7] environment 1..6
                282 => (uint)spot.SpotCategory,                      // 0x11a: pcVar5[8] spotCategory 0..29
                283 => (uint)(CurrentSpotIndex + 1),                 // 0x11b: pcVar5[9] 1-based spotNum 1..5
                284 => Math.Clamp((uint)spot.GuideId, 1u, 46u),      // 0x11c: pcVar5[0] guideId 1..46
                285 => Math.Clamp((uint)spot.PoseIndex + 1u, 1u, 4u),// 0x11d: pcVar5[1] 1-based pose 1..4
                286 => 0u,                                           // 0x11e: pcVar5[10] seasonal keyword bonus 0..4
                _ => uint.MaxValue,
            };
            if (selector == 0) return true;
            if (actual == uint.MaxValue) return false;
            // Exact comparison semantics from code.bin FUN_0078b4b0 / FUN_0078b5a8:
            // 0: ==, 1: !=, 2: >=, 3: <=, 4: >, 5: <.
            return operand switch
            {
                0 => actual == argument,
                1 => actual != argument,
                2 => actual >= argument,
                3 => actual <= argument,
                4 => actual > argument,
                5 => actual < argument,
                _ => false,
            };
        }

        private LovePlusFriendConditionDatabase TryGetConditionDatabase()
        {
            if (ConditionDatabase != null) return ConditionDatabase;
            try { return LovePlusFriendConditionDatabase.LoadFromResources(); }
            catch { return null; }
        }

        private int ComputeSpotCompatibilityTier(LovePlusDokodemoSpot spot)
        {
            // Compatibility tier 1..4 (4 = best, mapped to 4..10 spot score for CheckDateEditKiss >= 8)
            var score = 3;
            if (spot.Weather == 1 || spot.Weather == 5) score++;
            if (spot.GuideId == 3 && spot.Weather == 3) score = 4; // umbrella guide on rainy day!
            return Math.Clamp(score, 1, 4);
        }

        private void RecordCurrentSpotScore()
        {
            if (CurrentSpotIndex < 0 || CurrentSpotIndex >= Course.Spots.Count) return;
            var tier = ComputeSpotCompatibilityTier(Course.Spots[CurrentSpotIndex]);
            // Tier 1..4 -> score 4, 6, 8, 10 (tier >= 3 qualifies for CheckDateEditKiss >= 8)
            spotScores.Add(2 + tier * 2);
        }

        private void ApplySpotEnvironment(int spotIndex)
        {
            CurrentSpotIndex = Math.Clamp(spotIndex, 0, Course.Spots.Count - 1);
            var spot = CurrentSpot;
            var month = SeasonMonths[Math.Clamp((int)spot.Season, 1, 4)];
            var hour = TimeSlotHours[Math.Clamp((int)spot.TimeSlot, 1, 7)];
            ExecutionClock = new DateTime(2014, month, 15, hour, 0, 0, DateTimeKind.Unspecified);
            var mappedWeather = spot.Weather switch
            {
                2 => (byte)1, // cloudy
                3 => (byte)2, // rain
                4 => (byte)3, // snow
                _ => (byte)0, // sunny
            };
            State.NativeWeather.weather = mappedWeather;
            State.NativeWeather.wind = (uint)(spot.Weather == 6 ? 2 : 0);
            SyncRuntimeEnvironment();
        }

        private void SyncRuntimeEnvironment()
        {
            if (boundRuntime == null) return;
            boundRuntime.BindScriptClock(ExecutionClock);
            boundRuntime.ScriptClockHour = (byte)ExecutionClock.Hour;
            boundRuntime.ScriptWeather = State.NativeWeather.weather;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            IsPushWaitActive = false;
            Photography?.RetireNativeGyroOwner();
            LovePlusProcessKvsCommands.RetireProcess(ScriptProcess);
            if (boundRuntime != null && ReferenceEquals(boundRuntime.LoverScriptProcess, ScriptProcess))
                boundRuntime.LoverScriptProcess = null;
            boundRuntime = null;
        }
    }
}
