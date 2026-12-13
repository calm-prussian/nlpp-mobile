using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Original native75 Lover branch. Called by actual scripted visits, not by
    /// selecting a UI destination or loading a gallery background. The scene's
    /// mode is native ScriptProcess+298, independent of relationship mode.
    /// </summary>
    public static class LovePlusLoverActivityStatistics
    {
        private const uint SkinshipInitializedKey = 0xa5f67000u;
        private const uint SkinshipTotalKey = 0xa5f67001u;
        private const uint SkinshipAdditionalKey = 0xa5f67002u;

        public static void RecordNative75(ScenarioGameState state, LovePlusFriendSpotVisitContext scene,
            int girl, int characterType, int feeling, bool nativeDateContextPresent,
            IReadOnlyList<uint> arguments)
        {
            LovePlusSharedMapState.Apply(state, staged => RecordNative75Core(staged, scene, girl,
                characterType, feeling, nativeDateContextPresent, arguments));
        }

        private static void RecordNative75Core(ScenarioGameState state, LovePlusFriendSpotVisitContext scene,
            int girl, int characterType, int feeling, bool nativeDateContextPresent,
            IReadOnlyList<uint> arguments)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (arguments == null) throw new ArgumentNullException(nameof(arguments));
            if (scene == null || scene.Mode != 0) return;
            if (girl < 0 || girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            var background = arguments.Count == 0 ? scene.CurrentBackground : unchecked((short)arguments[arguments.Count - 1]);
            var row = FindBackground(background);
            if (background == -1 || row < 0 || arguments.Count == 0 &&
                LovePlusFriendSpotVisitTable.Backgrounds[row + 3] == 0) return;
            var date = arguments.Count == 2 ? arguments[0] == 1 : nativeDateContextPresent;
            var table = LovePlusFriendSpotVisitTable.Backgrounds;
            var rawSpot = table[row + 1];
            if (table[row + 4] != 0)
            {
                LovePlusFriendSpotCounts.RecordSpecialBackgroundVisit(state, rawSpot, table[row + 5], date, scene.Extra);
                return; // Native special-background branch does not change experience.
            }
            var counterSpot = LovePlusFriendSpotVisitCommands.CounterSpot(scene, background);
            var grade = date
                ? DateExperienceGrade(SpotPreference(counterSpot, girl, characterType),
                    LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(characterType, feeling))
                : scene.Grade > 4 ? 4 : scene.Grade < 2 ? 0 : scene.Grade == 2 ? 1 : 2;
            RecordRegularVisit(state, rawSpot, counterSpot, date, grade, scene.Extra);
        }

        internal static void RecordRegularVisit(ScenarioGameState state, int rawSpot, int counterSpot,
            bool date, int grade, bool extra)
        {
            LovePlusFriendSpotCounts.RecordSpotVisit(state, rawSpot, date, extra);
            if (counterSpot != rawSpot)
                LovePlusFriendSpotCounts.RecordSpotVisit(state, counterSpot, date, extra);
            LovePlusFriendSpotHistory.ApplyVisitExperience(state, rawSpot, grade, extra);
        }

        // 362d90 returns 1 when the original MapParam record is absent.
        public static int SpotPreference(int spot, int girl, int characterType)
        {
            if (girl < 0 || girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            if (characterType < 0 || characterType >= 4)
                throw new ArgumentOutOfRangeException(nameof(characterType));
            var rows = LovePlusLoverActivityTable.Preferences;
            for (var index = 0; index < rows.Length; index += 13)
                if (rows[index] == spot) return rows[index + 1 + girl * 4 + characterType];
            return 1;
        }

        // 3f8a20..3f8a88, after original map preference and relationship tier.
        public static int DateExperienceGrade(int preference, int feelingLevel)
        {
            if (preference < 0 || preference > 2) throw new ArgumentOutOfRangeException(nameof(preference));
            if (feelingLevel < 0 || feelingLevel > 4) throw new ArgumentOutOfRangeException(nameof(feelingLevel));
            if (preference == 0) return feelingLevel <= 2 ? 3 : 4;
            if (preference == 1) return feelingLevel == 0 ? 3 : feelingLevel == 4 ? 5 : 4;
            return feelingLevel < 2 ? 4 : 5;
        }

        /// <summary>Call at fresh native269d94 initialization only; never infer an old save's missing total.</summary>
        public static void InitializeNewRelationship(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var values = state.SnapshotNativeValues();
            if (values.ContainsKey(SkinshipInitializedKey) || values.ContainsKey(SkinshipTotalKey) ||
                values.ContainsKey(SkinshipAdditionalKey))
                throw new InvalidOperationException("Lover interaction history is already initialized.");
            state.WriteNativeValue(SkinshipTotalKey, 0);
            state.WriteNativeValue(SkinshipInitializedKey, 1);
        }

        internal static void RestoreImportedSkinshipTotal(ScenarioGameState state, ushort total)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            state.WriteNativeValue(SkinshipTotalKey, Math.Min((uint)65530, total));
            state.WriteNativeValue(SkinshipInitializedKey, 1);
        }

        public static bool TryReadSkinshipStarts(ScenarioGameState state, out ushort total)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            total = 0;
            if (state.ReadNativeValue(SkinshipInitializedKey) != 1 ||
                !state.SnapshotNativeValues().ContainsKey(SkinshipTotalKey)) return false;
            var stored = state.ReadNativeValue(SkinshipTotalKey);
            if (stored > 65530) throw new FormatException("Invalid Lover skinship total.");
            total = (ushort)stored;
            return true;
        }

        /// <summary>Observed entries only; never a replacement for an unknown lifetime total.</summary>
        public static uint ReadKnownAdditionalSkinshipStarts(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            return state.ReadNativeValue(SkinshipAdditionalKey);
        }

        /// <summary>
        /// 56034c/57c32c statistics at skinship entry, before success/failure is
        /// known. The host must invoke once at that real transition and persist
        /// the same playback transaction. Selecting a place does not invoke it.
        /// </summary>
        public static void RecordSkinshipStart(ScenarioGameState state, LovePlusLoverModeState lover, int background)
        {
            if (lover == null || !lover.IsActive)
                throw new InvalidOperationException("Skinship statistics require the active native Lover owner.");
            var known = TryReadSkinshipStarts(state, out var total);
            // Old portable saves can lack this total while retaining the active
            // Lover record. Keep history unknown and count only observed entries.
            // Validate overflow before changing any of the entry's three owners.
            var next = known ? (uint)Math.Min(65530, total + 1)
                : checked(ReadKnownAdditionalSkinshipStarts(state) + 1);
            var index = InteractionIndexForBackground(background);
            lover.ResetElapsedCounter();
            state.WriteNativeValue(known ? SkinshipTotalKey : SkinshipAdditionalKey, next);
            if (index >= 0) lover.AddInteractionCounter((uint)index, 1);
        }

        public static int InteractionIndexForBackground(int background)
        {
            if (background == -1) return -1;
            var row = FindBackground(background);
            if (row < 0) return -1;
            var spot = LovePlusFriendSpotVisitTable.Backgrounds[row + 1];
            return spot == -1 ? -1 : Array.IndexOf(LovePlusLoverActivityTable.InteractionSpots, spot);
        }

        private static int FindBackground(int background)
        {
            var rows = LovePlusFriendSpotVisitTable.Backgrounds;
            for (var index = 0; index < rows.Length; index += 6)
                if (rows[index] == background) return index;
            return -1;
        }
    }
}
