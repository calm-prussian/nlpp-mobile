using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Friend Mode relationship rules recovered from code.bin. The constants in this
    /// file are intentionally kept beside their native addresses so they can be audited.
    /// </summary>
    public static class LovePlusFriendModeNativeRules
    {
        public static uint CommandTalkGirl(ulong token)
        {
            var bank = (byte)(token >> 56);
            var banks = LovePlusFriendModeNativeContract.CommandTalkGirlBanks;
            for (var girl = 0; girl < banks.Length; girl++)
            {
                if (bank == banks[girl]) return checked((uint)girl);
            }
            return LovePlusFriendModeNativeContract.CommandTalkNoGirl;
        }

        public const int MinimumAffection = 0;
        public const int MaximumStoredAffection = 255;
        public const int MaximumCharacterTypePoint = 16;
        public const int MaximumEncounterCount = 255;
        public const int InitialGirlFeeling =
            LovePlusFriendModeNativeContract.InitialGirlFeeling;

        private static readonly uint[] CharacterTypeGuardFlags =
            { 0x01000020u, 0x02000020u, 0x03000020u };
        private static readonly uint[] CharacterTypeDoubleFlagsA =
            { 0x94000012u, 0x8B000012u, 0x81000012u };
        private static readonly uint[] CharacterTypeDoubleFlagsB =
            { 0x94000008u, 0x8B000007u, 0x81000008u };
        private static readonly int[] NaturalCharacterTypes =
            LovePlusFriendModeNativeContract.InitialCharacterTypeByGirl;
        private static readonly int[] ExcludedCharacterTypes = { 1, 2, 3 };

        public static int GirlFeelingParameterDelta(uint parameterIndex)
        {
            // Native 87 replaces invalid indices with zero before indexing
            // the signed-short table at code.bin 0x007c7f58.
            return LovePlusFriendModeNativeContract.GirlFeelingParameterDelta[
                parameterIndex < LovePlusFriendModeNativeContract
                    .GirlFeelingParameterDelta.Length
                    ? checked((int)parameterIndex)
                    : 0];
        }

        public static int GirlFeelingFiveLevel(int characterType, int rawFeeling) =>
            LovePlusGirlFeelingRules.Level(characterType, rawFeeling);

        public static int ApplyGirlFeelingDelta(int current, int delta)
        {
            // FUN_0026aaf8 adds in signed-16 arithmetic, then the heroine
            // record's bounded scalar clamps to constructor limits 81..255.
            var next = unchecked((short)(current + delta));
            return Math.Max(LovePlusFriendModeNativeContract.MinimumGirlFeeling,
                Math.Min(LovePlusFriendModeNativeContract.MaximumGirlFeeling, (int)next));
        }

        public static int ChoiceDelta(uint girl, int firstPersonStyle, uint oneBasedChoice)
        {
            ValidateGirl(girl);
            if (firstPersonStyle < 0 || firstPersonStyle > 1)
            {
                throw new ArgumentOutOfRangeException(nameof(firstPersonStyle));
            }
            if (oneBasedChoice < 1 || oneBasedChoice > 3)
            {
                throw new ArgumentOutOfRangeException(nameof(oneBasedChoice));
            }
            return LovePlusFriendModeNativeContract.ChoiceAffectionDelta[
                checked((int)girl),
                firstPersonStyle,
                checked((int)oneBasedChoice - 1)];
        }

        public static int ResolveAffectionStage(uint girl, ScenarioGameState state)
        {
            ValidateGirl(girl);
            if (state == null) throw new ArgumentNullException(nameof(state));
            var rows = LovePlusFriendModeNativeContract.AffectionStageFlags[
                checked((int)girl)];
            for (var row = rows.Length - 1; row >= 0; row--)
            {
                foreach (var flag in rows[row])
                {
                    if (state.ReadBitFlag(flag) != 0)
                    {
                        return row + 1;
                    }
                }
            }
            return 0;
        }

        public static int ResolveQuestResultRoute(uint girl, ScenarioGameState state)
        {
            ValidateGirl(girl);
            if (state == null) throw new ArgumentNullException(nameof(state));
            // Heroine vtable +0x1c -> 0x002530fc -> 0x00253118.
            var flags = LovePlusFriendQuestNativeTable.ResultRouteFlags;
            if (state.ReadBitFlag(flags[girl, 0]) != 0) return 0;
            if (state.ReadBitFlag(flags[girl, 2]) != 0) return 2;
            return state.ReadBitFlag(flags[girl, 1]) != 0 ? 1 : 0;
        }

        /// <summary>
        /// Mirrors FUN_00253388: an encounter candidate is available only after
        /// one of that heroine's four introductory story flags has been set.
        /// Later story-stage flags are deliberately not used as a substitute;
        /// the native function reads this first row directly.
        /// </summary>
        public static bool IsEncounterHeroineAvailable(
            uint girl,
            ScenarioGameState state)
        {
            ValidateGirl(girl);
            if (state == null) throw new ArgumentNullException(nameof(state));
            foreach (var flag in LovePlusFriendModeNativeContract
                         .AffectionStageFlags[checked((int)girl)][0])
            {
                if (state.ReadBitFlag(flag) != 0)
                {
                    return true;
                }
            }
            return false;
        }

        public static int AffectionCap(uint girl, ScenarioGameState state) =>
            LovePlusFriendModeNativeContract.FriendModeAffectionCaps[
                checked((int)girl)][ResolveAffectionStage(girl, state)];

        /// <summary>
        /// Raw score projection used by native 726810 after availability gates.
        /// For condition selectors 104..106 use the state-aware overload.
        /// </summary>
        public static int ConditionRelationshipStage(uint girl, int nativeScore)
        {
            ValidateGirl(girl);
            var thresholds = LovePlusFriendModeNativeContract.FriendModeAffectionCaps[
                checked((int)girl)];
            var score = unchecked((short)nativeScore);
            for (var stage = thresholds.Length - 1; stage >= 0; stage--)
            {
                if (thresholds[stage] <= score)
                {
                    return stage;
                }
            }
            return 0;
        }

        public static int ConditionRelationshipStage(uint girl, int nativeScore, ScenarioGameState state)
        {
            ValidateGirl(girl);
            if (state == null) throw new ArgumentNullException(nameof(state));
            // 726810 first calls 25d7c4 (refused), then 253388 (introduced).
            // Even a retained high score is stage zero when either gate fails.
            if (state.ReadBitFlag(LovePlusFriendModeNativeContract.ContactRefusalFlags[girl]) != 0 ||
                !IsEncounterHeroineAvailable(girl, state)) return 0;
            return ConditionRelationshipStage(girl, nativeScore);
        }

        /// <summary>
        /// 4b1448..4b14c8 -> 494d10: selects the active Friend heroine stored at
        /// Section 00 +0x08 (RAM +0x14). Requires stage >= 1 via 726810, picks
        /// highest signed +0x5c score, breaking ties via EncounterLog[0] or first match.
        /// </summary>
        public static int ResolveSavedFriendGirl(LovePlusProgressionState progression, ScenarioGameState state)
        {
            if (progression == null || state == null) return -1;
            var maxScore = 0;
            var bestGirl = -1;
            var lastEncounter = state.ReadEncounterLog(0);
            for (var girl = 0; girl < LovePlusProgressionState.GirlCount; girl++)
            {
                var relation = progression.Relationship((uint)girl);
                if (ConditionRelationshipStage((uint)girl, relation.NativeCandidateScore, state) == 0)
                    continue;
                var score = unchecked((short)relation.NativeCandidateScore);
                if (score > maxScore)
                {
                    bestGirl = girl;
                    maxScore = score;
                }
                else if (score == maxScore && (lastEncounter == girl || bestGirl == -1))
                {
                    bestGirl = girl;
                }
            }
            return bestGirl;
        }

        public static int ApplyFriendModeAffectionDelta(
            int current,
            int delta,
            uint girl,
            ScenarioGameState state)
        {
            ValidateGirl(girl);
            // FUN_002683c4 receives a signed 16-bit delta and its bounded scalar
            // receives a signed 16-bit sum before the story-stage cap is applied.
            var nativeDelta = unchecked((short)delta);
            var nativeSum = unchecked((short)(current + nativeDelta));
            var stored = Math.Max(MinimumAffection,
                Math.Min(MaximumStoredAffection, (int)nativeSum));
            return Math.Min(stored, AffectionCap(girl, state));
        }

        public static int ApplyUncappedRelationshipDelta(int current, int delta)
        {
            var sum = unchecked(current + delta);
            return Math.Max(MinimumAffection, Math.Min(MaximumStoredAffection, sum));
        }

        public static int FriendProgressDayCounter(int zeroBasedGameDay)
        {
            if (zeroBasedGameDay < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(zeroBasedGameDay));
            }
            // 4a31a4 -> 499d44 initializes statistics owner +24 to 1.
            // 4cdf24 advances the same counter once per completed Friend day.
            // Calendar.Day and persisted schedule IDs remain zero-based.
            return checked(zeroBasedGameDay + 1);
        }

        public static bool IsNoConfessionEndingDay(int zeroBasedGameDayAfterAdvance)
        {
            // FUN_004cdf24 advances the original day owner before reading its
            // one-based counter and branches on unsigned counter > 100.
            var originalCounter = FriendProgressDayCounter(zeroBasedGameDayAfterAdvance);
            return unchecked((uint)originalCounter) >
                   LovePlusFriendModeNativeContract.NoConfessionDayLimit;
        }

        public static bool IsNoConfessionEndingForProgression(
            LovePlusProgressionState progression, ScenarioGameState state)
        {
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            var counter = state != null
                ? new LovePlusProgressDayCounterState(state).ReadForFriend(progression)
                : null;
            var oneBasedDay = counter ?? checked((uint)(progression.IsRetrospectActive
                ? progression.Calendar.Day
                : FriendProgressDayCounter(progression.Calendar.Day)));
            return oneBasedDay > LovePlusFriendModeNativeContract.NoConfessionDayLimit;
        }

        public static LovePlusEventState NoConfessionEndingEvent() =>
            new LovePlusEventState(
                2,
                LovePlusFriendModeNativeContract.NoConfessionEventSubtype,
                LovePlusFriendModeNativeContract.NoConfessionEventToken,
                stableEventId: "friend-mode:no-confession-ending:p010:0");

        public static int RelationshipRank(int points)
        {
            var rank = 1;
            foreach (var threshold in LovePlusFriendModeNativeContract.RelationshipRankThresholds)
            {
                if (unchecked((uint)points) < unchecked((uint)threshold))
                {
                    break;
                }
                rank++;
            }
            return rank;
        }

        public static int EncounterAffectionDelta(int encounterCount)
        {
            if (encounterCount < 0) throw new ArgumentOutOfRangeException(nameof(encounterCount));
            switch (encounterCount)
            {
                case 0:
                case 1: return 2;
                case 2: return 3;
                case 3: return 4;
                case 4: return 6;
                default: return 8;
            }
        }

        public static int CharacterTypePointDelta(uint girl, ScenarioGameState state)
        {
            ValidateGirl(girl);
            if (state == null) throw new ArgumentNullException(nameof(state));
            var index = checked((int)girl);
            if (state.ReadBitFlag(CharacterTypeGuardFlags[index]) != 0)
            {
                return 1;
            }
            return state.ReadBitFlag(CharacterTypeDoubleFlagsA[index]) != 0 ||
                   state.ReadBitFlag(CharacterTypeDoubleFlagsB[index]) != 0
                ? 2
                : 1;
        }

        public static int NaturalCharacterType(uint girl)
        {
            ValidateGirl(girl);
            return NaturalCharacterTypes[checked((int)girl)];
        }

        public static int ScriptNumberForCharacterType(uint girl, int characterType)
        {
            ValidateGirl(girl);
            if (characterType < 0 || characterType >= 4)
            {
                throw new ArgumentOutOfRangeException(nameof(characterType));
            }
            return LovePlusFriendModeNativeContract.ScriptNumberByCharacterType[
                checked((int)girl), characterType];
        }

        public static bool IsCharacterTypeAllowed(uint girl, int characterType)
        {
            ValidateGirl(girl);
            return characterType >= 0 && characterType < 4 &&
                   characterType != ExcludedCharacterTypes[checked((int)girl)];
        }

        public static int ResolveWantedCharacterType(
            uint girl,
            int[] characterTypePoints)
        {
            ValidateGirl(girl);
            if (characterTypePoints == null || characterTypePoints.Length != 4)
            {
                throw new ArgumentException("Four character-type point values are required.",
                    nameof(characterTypePoints));
            }
            var index = checked((int)girl);
            var natural = NaturalCharacterTypes[index];
            var result = natural;
            var candidates = 0;
            for (var type = 0; type < 4; type++)
            {
                if (type == natural || type == ExcludedCharacterTypes[index] ||
                    !IsCharacterTypeAllowed(girl, type) || characterTypePoints[type] <= 4)
                {
                    continue;
                }
                candidates++;
                result = type;
            }
            return candidates > 1 ? 4 : result;
        }

        public static int ConditionRelationshipMode(uint girl, int characterType)
        {
            ValidateGirl(girl);
            // friendConditionContextPrepare (code.bin 0x0040628c), selectors
            // 59..61, reads the relationship record's CharacterType at +0x30.
            // Raw type zero maps to condition value two.  The secondary type is
            // Manaka=2 and Rinko/Nene=1 and maps to one; every other type maps
            // to zero.  This is a Friend Mode personality branch, not a
            // Lover/Friend record discriminator.
            if (characterType == 0)
            {
                return 2;
            }
            var secondaryType = girl == 0 ? 2 : 1;
            return characterType == secondaryType ? 1 : 0;
        }

        public static int StartCharacterTypeChange(
            uint girl,
            int currentState,
            int wantedCharacterType)
        {
            ValidateGirl(girl);
            // FUN_0040efdc only starts a transition from state zero.  A request
            // for the natural type enters state 6; another type (including the
            // native ambiguous sentinel 4) enters state 1.
            if (currentState != 0)
            {
                return currentState;
            }
            return wantedCharacterType == NaturalCharacterType(girl) ? 6 : 1;
        }

        public static int StepCharacterTypeChange(int currentState)
        {
            // FUN_0040f014 advances only the three even transition states.
            switch (currentState)
            {
                case 2: return 3;
                case 4: return 5;
                case 6: return 7;
                default: return currentState;
            }
        }

        private static void ValidateGirl(uint girl)
        {
            if (girl >= LovePlusProgressionState.GirlCount)
            {
                throw new ArgumentOutOfRangeException(nameof(girl));
            }
        }
    }
}
