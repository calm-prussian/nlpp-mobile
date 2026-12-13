using System;

namespace LovePlus.Scenario
{
    /// <summary>Shared flag portion of4a3d34. The separate Player/Clock/Mail
    /// owners are installed by the Retrospect session before this boundary.</summary>
    public static class LovePlusRetrospectReset
    {
        private static readonly uint[] BitRanges =
        {
            0x94000000u, 0x94000038u, 0x94000949u, 0x9400095bu, 0x940009cau, 0x940009f0u,
            0x94002fa4u, 0x940030f5u, 0x940030f7u, 0x9400315bu, 0x9400315du, 0x94003177u,
            0x8b000000u, 0x8b000038u, 0x8b00093bu, 0x8b00094du, 0x8b0009bcu, 0x8b0009e2u,
            0x8b002fd1u, 0x8b003128u, 0x8b00312au, 0x8b0031a6u, 0x8b0031a7u, 0x8b0031c1u,
            0x81000000u, 0x81000038u, 0x8100093bu, 0x8100094du, 0x810009bcu, 0x810009e2u,
            0x81002fa2u, 0x810030d5u, 0x810030d7u, 0x81003122u, 0x81003123u, 0x8100313du,
        };
        private static readonly uint[] BitIds =
        {
            0x940008adu, 0x940007f0u, 0x940007fdu, 0x94000801u, 0x94000808u, 0x94000813u,
            0x94000832u, 0x94000836u, 0x9400083du, 0x8b00089fu, 0x8b0007f0u, 0x8b0007fdu,
            0x8b000801u, 0x8b000805u, 0x8b00080fu, 0x8b00082bu, 0x8b00082fu, 0x8b000833u,
            0x8100089fu, 0x810007f0u, 0x810007fdu, 0x81000801u, 0x81000805u, 0x8100080fu,
            0x8100082bu, 0x8100082fu, 0x81000833u, 0x1000010u, 0x1000020u, 0x1000021u,
            0x1000011u, 0x100001fu, 0x1000020u, 0x100001du, 0x100002eu, 0x100002fu,
            0x1000030u, 0x1000031u, 0x1000033u, 0x1000034u, 0x200000fu, 0x2000020u,
            0x2000021u, 0x2000010u, 0x200001fu, 0x2000020u, 0x200002eu, 0x200002fu,
            0x2000030u, 0x2000031u, 0x2000032u, 0x2000033u, 0x300000fu, 0x3000020u,
            0x3000021u, 0x3000010u, 0x300001fu, 0x3000020u, 0x300002eu, 0x300002fu,
            0x3000030u, 0x3000031u, 0x3000032u, 0x3000033u, 0x940039b6u, 0x940039b7u,
            0x940039b8u, 0x8b003a15u, 0x8b003a16u, 0x8b003a17u, 0x810039a2u, 0x810039a3u,
            0x810039a4u,
        };
        private static readonly uint[] TimeIds =
        {
            0x1000002u, 0x1000003u, 0x1000004u, 0x1000005u, 0x1000006u, 0x2000002u,
            0x2000003u, 0x2000004u, 0x2000005u, 0x2000006u, 0x3000002u, 0x3000003u,
            0x3000004u, 0x3000005u, 0x3000006u,
        };
        //253254 table at 0x7ac054: Retrospect declaration acceptance flags.
        private static readonly uint[] RetrospectDeclarationFlags =
        {
            0x94003169u, 0x8b0031b3u, 0x8100312fu,
            0x9400316au, 0x8b0031b4u, 0x81003130u,
            0x9400316bu, 0x8b0031b5u, 0x81003131u,
            0x9400316cu, 0x8b0031b6u, 0x81003132u,
            0x9400316du, 0x8b0031b7u, 0x81003133u,
        };
        //3c4b48 completion cleanup bit/byte flags.
        private static readonly uint[] CompletionClearedBitIds =
        {
            0x3000032u, 0x3000033u, 0x2000032u, 0x2000033u, 0x1000033u, 0x1000034u,
        };
        private static readonly uint[] CompletionClearedU8Ids =
        {
            0x300000au, 0x300000bu, 0x300000cu, 0x300000du, 0x300000eu, 0x300000fu,
            0x3000010u, 0x3000011u, 0x3000012u, 0x3000013u, 0x3000014u,
            0x200000au, 0x200000bu, 0x200000cu, 0x200000du, 0x200000eu, 0x200000fu,
            0x2000010u, 0x2000011u, 0x2000012u, 0x2000013u, 0x2000014u, 0x2000015u,
            0x2000016u, 0x2000018u,
            0x100000au, 0x100000bu, 0x100000cu, 0x100000du, 0x100000eu, 0x100000fu,
            0x1000010u, 0x1000011u, 0x1000012u, 0x1000013u, 0x1000014u, 0x1000015u,
            0x1000016u,
        };

        public static void ApplySharedFlags(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            for (var index = 0; index < BitRanges.Length; index += 2)
                for (var flag = BitRanges[index]; flag <= BitRanges[index + 1]; flag++)
                    state.WriteBitFlag(flag, 0);
            foreach (var flag in BitIds) state.WriteBitFlag(flag, 0);
            foreach (var flag in TimeIds) LovePlusFriendTimeFlags.Clear(state, flag);
            state.WriteBitFlag(0x040003a5u, 0);
        }

        public static bool HasRetrospectDeclarationFlag(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            foreach (var flag in RetrospectDeclarationFlags)
                if (state.ReadBitFlag(flag) != 0) return true;
            return false;
        }

        public static void AwardFriendClearSpecialItem(ScenarioGameState state, uint progressDay)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            //4b1614..4b1648 / 4bb1bc..4bb208: <=70 days grants item142 (0x8e); day100 grants item143 (0x8f).
            var specialItems = new LovePlusLoverSpecialItemState(state);
            if (!specialItems.IsAvailable) return;
            if (progressDay <= 70u) specialItems.Acquire(142u);
            else if (progressDay == 100u) specialItems.Acquire(143u);
        }

        public static void ApplyNativeCompletionFlagCleanup(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            //3c4b48 clears active Friend outing/quest bit and U8 flags.
            foreach (var bit in CompletionClearedBitIds) state.WriteBitFlag(bit, 0);
            foreach (var u8 in CompletionClearedU8Ids) state.WriteU8Flag(u8, 0);
            var overrides = LovePlusFriendQuestNativeTable.ResultCounterOverrides;
            for (var i = 0; i < overrides.GetLength(0); i++)
                state.WriteU8Flag(overrides[i, 1], 0);
        }

        public static void ApplyCompletionEffects(ScenarioGameState state, uint progressDay,
            bool acceptedCoda, bool declarationMarker, bool personalityChanged)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (acceptedCoda || declarationMarker)
                AwardFriendClearSpecialItem(state, progressDay);
            ApplyNativeCompletionFlagCleanup(state);
            //4bb110..4bb150 sets 0x040003a5 when coda accepted or personality changed.
            if (acceptedCoda || personalityChanged)
                state.WriteBitFlag(0x040003a5u, 1);
        }
    }
}
