using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverModeState
    {
        public bool HasNativePersonality => shared?.native_personality != null;
        public void ResetCurrentTypeAxes()
        {
            var owner = shared?.native_personality ?? throw new NotSupportedException("Original Lover personality axes are unavailable.");
            owner.ResetCurrentTypeAxes();
            SyncPersonality(owner);
        }

        //26a2d8 after26a184/26bc58. Unknown pre-owner saves retain their
        //existing type; an absent axis is never replaced by a guessed default.
        public bool TryAdvancePersonality(ScenarioGameState state, LovePlusFriendMailCallbackState player,
            int abilityGrade, int days, bool realTime, Action<int, int> notifyMail)
        {
            var owner = shared?.native_personality;
            if (owner == null) return false;
            if (state == null || player == null) throw new ArgumentNullException();
            owner.AdvanceAxes(days, realTime, LovePlusGirlFeelingRules.Level(owner.kind, Feeling.Value),
                abilityGrade, player.Value10, player.Value1C);
            if (state.ReadBitFlag(0x04000019u) != 0)
            {
                state.WriteBitFlag(0x04000019u, 0);
                var before = owner.kind;
                if (owner.ConfirmPending())
                {
                    SyncPersonality(owner);
                    //425498 resets style preference scores independently of
                    //whether the existing hair/coordinate was initialized.
                    if (Appearance == null) throw new NotSupportedException("Original appearance owner is unavailable.");
                    Appearance.style_score_265 = Appearance.style_score_266 = Appearance.style_score_267 = 0;
                    Appearance.style_263 = LovePlusLoverClothingSelection.InitialStyle((uint)GirlId, (uint)owner.kind);
                    notifyMail?.Invoke(before, owner.kind);
                }
            }
            if (FashionRelationship?.flags_84?.Length != 20)
                throw new NotSupportedException("Original personality-change Fashion flag is unavailable.");
            FashionRelationship.flags_84[0] = owner.UpdatePending() ? (sbyte)1 : (sbyte)0;
            SyncPersonality(owner);
            return true;
        }

        private void SyncPersonality(LovePlusNativePersonalityState owner)
        {
            shared.character_type = owner.kind; shared.pending_type = owner.pending;
            shared.axis_1c = owner.first; shared.axis_28 = owner.second; shared.change_byte = owner.change;
        }
    }
}
