using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusFashionPresentationController
    {
        private LovePlusLoverAppearanceState titleVisibleOwner;
        private bool titleVisibleFriendActive;
        private uint titleVisibleGirl;

        //3c7518 prepares a separate41d7ac descriptor with background=-1 and
        //filtering=1. The coordinate owner keeps its candidate accessories.
        //Scope both appearance and model publications to this exact caller;
        //later ScriptProcess commits retain their own background/weather owner.
        public void ApplyTitleOutfit(uint girl, LovePlusTitleLoverCoordinate.Prepared prepared)
        {
            if (prepared?.Owner == null || prepared.Outfit?.Visible == null)
                throw new ArgumentNullException(nameof(prepared));
            if (titleVisibleOwner != null || titleVisibleFriendActive)
                throw new InvalidOperationException("A Title Fashion publication is already active.");
            titleVisibleGirl = girl;
            titleVisibleOwner = prepared.Owner;
            try
            {
                ApplyMeetingOutfit(girl, prepared.Outfit);
                Commit(girl);
            }
            finally { titleVisibleOwner = null; }
        }

        // 3c763c/3c7744: Friend-mode Title still executes 419320(context=8) +
        // 41d7ac(-1, 1) using the current calendar month and Friend story stage.
        public void ApplyFriendTitleOutfit(uint girl, LovePlusFashionCoordinateEnvironment environment)
        {
            if (environment == null)
                throw new ArgumentNullException(nameof(environment));
            if (titleVisibleOwner != null || titleVisibleFriendActive)
                throw new InvalidOperationException("A Title Fashion publication is already active.");
            titleVisibleGirl = girl;
            titleVisibleFriendActive = true;
            try
            {
                InitializeCharacter(girl);
                Coordinate(8, girl, environment);
                Commit(girl);
            }
            finally { titleVisibleFriendActive = false; }
        }

        private bool HasTitleVisibleOwner(uint girl) =>
            (titleVisibleOwner != null || titleVisibleFriendActive) && titleVisibleGirl == girl;

        private LovePlusCoordinateAppearance PrepareTitleVisibleAppearance(uint girl,
            CharacterState state, LovePlusCoordinateAppearance appearance) =>
            titleVisibleOwner != null
                ? LovePlusVisibleFashion.PrepareLover(girl, appearance, -1, state.ActivityMode.Value,
                    state.CoatEquip, state.OuterEquip, database, titleVisibleOwner, scriptItemMask?.Read(girl) ?? 0)
                : LovePlusVisibleFashion.PrepareFriend(girl, appearance, -1, state.ActivityMode.Value,
                    state.CoatEquip, state.OuterEquip, database, scriptItemMask?.Read(girl) ?? 0);
    }
}
