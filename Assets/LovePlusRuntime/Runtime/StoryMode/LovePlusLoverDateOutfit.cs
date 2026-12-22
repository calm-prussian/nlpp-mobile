using System;

namespace LovePlus.Scenario
{
    /// <summary>Fresh ordinary DatePlay Fashion owner: capture raw charm before
    /// p900 changes the abilities, then run the original context3 coordinate.
    /// The caller supplies transaction copies and keeps this outfit for later
    /// stages. No persistent live save or displayed mesh is read here.</summary>
    public sealed class LovePlusLoverDateOutfit
    {
        public uint Girl { get; }
        public int CapturedCharm { get; }
        public LovePlusLoverDateCoordinate.PreparedOutfit Prepared { get; }

        private readonly LovePlusLoverModeState lover;
        private readonly Func<int, bool> ownsItem, ownsSpecialItem;
        public int ReuseCount { get; private set; }
        public bool Completed { get; private set; }
        //4223c8 starts both gates at0; beach arrival and context4 independently
        //write+6e and+6d. Returning to ordinary clothes retains these gates.
        private byte? exposureGate6d = 0, exposureGate6e = 0;
        private short? exposureSelector50;
        private readonly LovePlusLoverSwimsuit.Cache swimsuit = new LovePlusLoverSwimsuit.Cache();
        private readonly LovePlusCoordinateHistory alternateHistory = new LovePlusCoordinateHistory();
        private int lookKind = -1;

        private LovePlusLoverDateOutfit(uint girl, int charm, LovePlusLoverDateCoordinate.PreparedOutfit prepared,
            LovePlusLoverModeState lover, Func<int, bool> ownsItem, Func<int, bool> ownsSpecialItem)
        {
            Girl = girl; CapturedCharm = charm; Prepared = prepared;
            this.lover = lover; this.ownsItem = ownsItem; this.ownsSpecialItem = ownsSpecialItem;
        }

        //421f7c is the actual mode2 matching Appearance, independently of the
        //descriptor cached in Prepared.609 must write this transaction owner.
        public LovePlusLoverAppearanceState AcquireFashionAppearance(uint girl)
        {
            if (Completed) throw new InvalidOperationException("The date outfit has already ended.");
            if (!lover.HasNativeRecord || lover.NativeMode != 2 || lover.GirlId != girl) return null;
            if (lover.Appearance == null || !lover.CharacterType.HasValue)
                throw new NotSupportedException("The date's actual Fashion Appearance is unknown.");
            lover.Appearance.EnsureInitializedForFashion(girl, (uint)lover.CharacterType.Value);
            return lover.Appearance;
        }

        public void SynchronizeAppearanceChanges()
        {
            if (Completed) throw new InvalidOperationException("The date outfit has already ended.");
            Prepared.Owner = lover.Appearance.Copy();
        }

        public void CoordinateScript(int context, DateTime clock, ScenarioGameState state, int background = 0)
        {
            if (Completed) throw new InvalidOperationException("The date outfit has already ended.");
            // 0x419ebc: context 9 and >32 recurse into context 1.
            if (context == 9 || context > 32) context = 1;
            if (context == 3 && Prepared.Coordinate.Temporary != null)
            { ReuseOrdinary(clock.Month, state.NextRandom); return; }

            var personality = lover.CharacterType.Value;
            var feeling = lover.Feeling.Value;
            var previousTemporary = Prepared.Coordinate.Temporary?.Copy();
            var previousChangeFlags = Prepared.Coordinate.ChangeFlags;
            var previousAccessory = Prepared.Coordinate.AccessoryToCheck;
            var previousPreferredStyle = Prepared.Clothing?.PreferredStyleSatisfied ?? false;
            var specialEvent = state.ReadU8Flag(0x0400083b) != 0;
            var liveCharm = unchecked((short)new LovePlusPlayerAbilityState(state).Get(3));

            LovePlusLoverDateCoordinate.PreparedOutfit next;
            if (context == 4)
            {
                next = LovePlusLoverSwimsuit.Prepare(Girl,clock,background,personality,
                    feeling,liveCharm,
                    lover.Appearance,lover.FashionRelationship,ownsItem,ownsSpecialItem,state.NextRandom,
                    swimsuit,state,previousTemporary,Prepared.Casual,
                    previousChangeFlags,previousAccessory);
                if (next.Clothing != null) next.Clothing.PreferredStyleSatisfied = previousPreferredStyle;
                if (LovePlusMapBackgroundRules.MainMap(unchecked((uint)background)) == 305) exposureGate6d = 1;
                exposureSelector50 = swimsuit.Selector;
            }
            else if (context == 3 || context == 22)
            {
                next = LovePlusLoverDateCoordinate.Prepare(Girl, context, clock.Month, personality,
                    feeling, LovePlusGirlFeelingRules.Level(personality, feeling),
                    CapturedCharm, 0, context == 22 ? background : 0, lover.Appearance, lover.FashionRelationship,
                    ownsItem, ownsSpecialItem, state.NextRandom, specialEvent: specialEvent);
            }
            else if (context == 0 || context == 1)
            {
                var owner = lover.Appearance.Copy(); var relation = lover.FashionRelationship.Copy();
                var meeting = LovePlusLoverMeetingCoordinate.Prepare(Girl, context, clock,
                    context == 0 ? background : 0, personality, feeling, owner, relation,
                    ownsItem, ownsSpecialItem, state.NextRandom, 1, CapturedCharm, state,
                    LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(clock), Prepared.Casual,
                    specialEvent, temporary: previousTemporary);
                next = BuildNonDatePrepared(context, meeting.BodyStyle, meeting.Visible, meeting.Casual,
                    owner, relation, meeting.Coordinate, previousTemporary, previousChangeFlags,
                    previousAccessory, previousPreferredStyle);
            }
            else if (context == 2 || context == 23)
            {
                var owner = lover.Appearance.Copy(); var relation = lover.FashionRelationship.Copy();
                if (Prepared.Casual == null && owner.casual_descriptor_0c == null)
                    owner.casual_descriptor_0c = new LovePlusCoordinateAppearance();
                var casual = LovePlusLoverCasualCoordinate.Prepare(Girl, context, clock,
                    personality, feeling, owner, relation, ownsItem, ownsSpecialItem, state.NextRandom,
                    1, liveCharm, Prepared.Casual, specialEvent,
                    temporary: context == 2 ? previousTemporary : null);
                next = BuildNonDatePrepared(context, casual.BodyStyle, casual.Visible, casual.Casual,
                    owner, relation, casual.Coordinate, previousTemporary, previousChangeFlags,
                    previousAccessory, previousPreferredStyle);
            }
            else if (context >= 12 && context <= 14)
            {
                var owner = lover.Appearance.Copy();
                if (Prepared.Casual == null && owner.casual_descriptor_0c == null)
                    owner.casual_descriptor_0c = new LovePlusCoordinateAppearance();
                alternateHistory.Temporary = previousTemporary?.Copy();
                alternateHistory.Casual = Prepared.Casual?.Copy();
                var specialItems = new LovePlusLoverSpecialItemState(state);
                var alternate = LovePlusLplusAlternateCoordinate.Prepare(new LovePlusLplusAlternateCoordinate.Inputs
                {
                    Girl = Girl,
                    Context = context,
                    Clock = clock,
                    Personality = personality,
                    Feeling = feeling,
                    Charm = liveCharm,
                    Equipment = 1,
                    Owner = owner,
                    Relationship = lover.FashionRelationship,
                    History = alternateHistory,
                    State = state,
                    OwnsItem = ownsItem,
                    OwnsSpecialItem = ownsSpecialItem,
                    NextRandom = state.NextRandom,
                    ReadEventMask = () => state.ReadNativeValue(LovePlusLoverSpecialItemState.EnabledAvailabilityKey) == 1
                        ? LovePlusLplusEventClothingMask.ReadFromPresentOwner(Girl, specialItems)
                        : 0u,
                    SpecialContentAvailable = false,
                    SpecialEvent = specialEvent
                });
                Array.Copy(alternate.History.RecentSelectors, alternateHistory.RecentSelectors, 3);
                Array.Copy(alternate.History.RecentVariants, alternateHistory.RecentVariants, 3);
                next = BuildNonDatePrepared(alternate.Context, alternate.BodyStyle, alternate.Fashion, alternate.Casual,
                    alternate.Owner, alternate.Relationship, alternate.Coordinate, previousTemporary,
                    previousChangeFlags, previousAccessory, previousPreferredStyle);
            }
            else if (context >= 16 && context <= 18)
            {
                var owner = lover.Appearance.Copy(); var relation = lover.FashionRelationship.Copy();
                var look = LovePlusLoverMeetingCoordinate.PrepareLook(Girl, context, clock, background,
                    personality, feeling, owner, relation, ownsItem, ownsSpecialItem, state.NextRandom,
                    1, liveCharm, ref lookKind, Prepared.Casual, specialEvent, temporary: previousTemporary);
                next = BuildNonDatePrepared(context, look.BodyStyle, look.Visible, look.Casual,
                    owner, relation, look.Coordinate, previousTemporary, previousChangeFlags,
                    previousAccessory, previousPreferredStyle);
            }
            else if (context == 10 || context == 15)
            {
                var owner = lover.Appearance.Copy(); var relation = lover.FashionRelationship.Copy();
                var savedCasual = owner.casual_descriptor_0c?.Copy();
                var nightwear = LovePlusLplusNightwear.Prepare(Girl, context, clock,
                    personality, feeling, owner, relation, ownsItem, ownsSpecialItem, state.NextRandom,
                    1, liveCharm, Prepared.Casual);
                if (previousTemporary != null) owner.casual_descriptor_0c = savedCasual;
                next = BuildNonDatePrepared(context, nightwear.BodyStyle, nightwear.Visible, nightwear.Casual,
                    owner, relation, nightwear.Coordinate, previousTemporary, previousChangeFlags,
                    previousAccessory, previousPreferredStyle);
            }
            else
                throw new NotSupportedException("Date clothing requires its original context owner.");
            Prepared.Context = next.Context; Prepared.Casual = next.Casual;
            Prepared.Owner = next.Owner; Prepared.Relationship = next.Relationship;
            Prepared.Clothing = next.Clothing; Prepared.Coordinate = next.Coordinate;
            lover.ApplyPreparedDateAppearance(Prepared); ReuseCount++;
        }

        private static LovePlusLoverDateCoordinate.PreparedOutfit BuildNonDatePrepared(int context, int bodyStyle,
            LovePlusCoordinateAppearance visible, LovePlusCoordinateAppearance casual,
            LovePlusLoverAppearanceState owner, LovePlusLoverFashionRelationship relation,
            LovePlusLoverDateCoordinate.Result coordinate, LovePlusCoordinateAppearance previousTemporary,
            uint previousChangeFlags, int previousAccessory, bool previousPreferredStyle)
        {
            var clothes = new LovePlusLoverDateClothing.Result
            {
                BodyStyle = bodyStyle,
                PreferredStyleSatisfied = previousPreferredStyle
            };
            Array.Copy(visible.Cloth, clothes.Selectors, 4);
            for (var i = 0; i < 4; i++) clothes.Variants[i] = (byte)visible.Variants[i];
            coordinate.Temporary = previousTemporary?.Copy();
            coordinate.ChangeFlags = previousChangeFlags;
            coordinate.AccessoryToCheck = previousAccessory;
            return new LovePlusLoverDateCoordinate.PreparedOutfit
            {
                Context = context,
                Casual = casual,
                Owner = owner,
                Relationship = relation,
                Clothing = clothes,
                Coordinate = coordinate
            };
        }

        public void ReuseOrdinary(int month, Func<uint, uint> random)
        {
            if (Completed) throw new InvalidOperationException("The date outfit has already ended.");
            if (!lover.IsActive || lover.GirlId != Girl || !lover.CharacterType.HasValue || !lover.Feeling.HasValue)
                throw new InvalidOperationException("The date outfit no longer has its active Lover owner.");
            var owner = lover.Appearance.Copy();
            var relationship = lover.FashionRelationship.Copy();
            var result = LovePlusLoverDateCoordinate.Reuse(Girl, month, lover.CharacterType.Value,
                LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value), CapturedCharm,
                owner, relationship, Prepared.Coordinate, ownsItem, ownsSpecialItem, random);
            Prepared.Owner = owner;
            Prepared.Relationship = relationship;
            Prepared.Coordinate = result;
            Prepared.Context = 3;
            var clothing = new LovePlusLoverDateClothing.Result
            {
                BodyStyle = LovePlusLoverDateAccessories.GetBody(Girl, result.Appearance.Cloth[0])?.style ?? -1,
                PreferredStyleSatisfied = Prepared.Clothing?.PreferredStyleSatisfied ?? false
            };
            Array.Copy(result.Appearance.Cloth, clothing.Selectors, 4);
            for (var i = 0; i < 4; i++) clothing.Variants[i] = (byte)result.Appearance.Variants[i];
            Prepared.Clothing = clothing;
            lover.ApplyPreparedDateAppearance(Prepared);
            ReuseCount++;
        }

        //3b1a94 stage11/305 writes+6e from3ac724's effective Date weather.
        public void ObserveBeachArrival(uint weather)
        {
            if (Completed) throw new InvalidOperationException("The date outfit has already ended.");
            exposureGate6e = weather == 0 ? (byte)1 : (byte)0;
        }

        //Explicit restoration boundary for an externally captured Fashion owner.
        //Unknown fields remain null and prevent an unsafe completion.
        public void ObserveExposureState(byte? gate6d, byte? gate6e, short? selector50)
        {
            if (Completed) throw new InvalidOperationException("The date outfit has already ended.");
            exposureGate6d = gate6d; exposureGate6e = gate6e; exposureSelector50 = selector50;
        }

        public LovePlusLoverDateOutfitCompletion.Result CompleteOrdinary(bool loverMode)
            => CompleteOrdinaryCore(loverMode, null, -1, 0);

        public LovePlusLoverDateOutfitCompletion.Result CompleteOrdinaryWithDisplay(bool loverMode,
            byte equipment, sbyte suntanOverride = -1, byte overrideStrength = 0)
            => CompleteOrdinaryCore(loverMode, equipment, suntanOverride, overrideStrength);

        private LovePlusLoverDateOutfitCompletion.Result CompleteOrdinaryCore(bool loverMode,
            byte? equipment, sbyte suntanOverride, byte overrideStrength)
        {
            if (Completed) throw new InvalidOperationException("The date outfit has already ended.");
            if (!lover.IsActive || lover.GirlId != Girl)
                throw new InvalidOperationException("The date outfit no longer has its active Lover owner.");
            var completion = LovePlusLoverDateOutfitCompletion.Complete(lover.Appearance,
                lover.FashionRelationship, Prepared.Coordinate.Temporary, exposureGate6d,
                exposureGate6e, exposureSelector50, loverMode);
            if (equipment.HasValue)
            {
                var rebuilt = LovePlusLoverOrdinaryAppearance.Rebuild(Girl, completion.Owner,
                    completion.Relationship, equipment.Value, suntanOverride, overrideStrength);
                completion.VisibleAppearance = rebuilt.Appearance;
                completion.VisibleBodyStyle = rebuilt.BodyStyle;
            }
            Prepared.Owner = completion.Owner;
            Prepared.Relationship = completion.Relationship;
            lover.ApplyPreparedDateAppearance(Prepared);
            //421f18/421f20 release the temporary descriptor and clear changes.
            //The old visible date appearance is invalid after ending. Retain
            //only a rebuilt descriptor when actual Fashion inputs were supplied.
            Prepared.Coordinate.Appearance = completion.VisibleAppearance?.Copy();
            Prepared.Coordinate.Temporary = null;
            Prepared.Coordinate.ChangeFlags = 0;
            exposureGate6d = exposureGate6e = 0;
            Completed = true;
            return completion;
        }

        public static LovePlusLoverDateOutfit PrepareOrdinary(ScenarioGameState transactionGame,
            LovePlusLoverModeState transactionLover, LovePlusLoverDateEntryContext entry)
        {
            if (transactionLover?.Inventory == null) throw new ArgumentNullException(nameof(transactionLover));
            return PrepareOrdinary(transactionGame, transactionLover, entry,
                transactionLover.Inventory.ReadDateAccessoryOwnership);
        }

        public static LovePlusLoverDateOutfit PrepareOrdinary(ScenarioGameState transactionGame,
            LovePlusLoverModeState transactionLover, LovePlusLoverDateEntryContext entry,
            Func<int, bool> ownsSpecialItem, Func<uint, uint> random = null)
        {
            if (transactionGame == null || transactionLover == null || entry == null || ownsSpecialItem == null)
                throw new ArgumentNullException();
            if (entry.DateType < 0 || entry.DateType > 3) throw new ArgumentOutOfRangeException(nameof(entry));
            if (!transactionLover.IsActive || transactionLover.GirlId < 0 || transactionLover.GirlId >= 3 ||
                !transactionLover.CharacterType.HasValue || !transactionLover.Feeling.HasValue ||
                transactionLover.Appearance == null || transactionLover.FashionRelationship == null ||
                transactionLover.Inventory?.secondaryOwned == null)
                throw new InvalidOperationException("Date outfit needs the original Lover, appearance and secondary item ownership records.");
            transactionLover.Inventory.Validate();
            var girl = (uint)transactionLover.GirlId;
            var personality = transactionLover.CharacterType.Value;
            var feeling = transactionLover.Feeling.Value;
            //41d6bc reads ability3+4 as signed16 before native135 consumes it.
            var charm = unchecked((short)new LovePlusPlayerAbilityState(transactionGame).Get(3));
            Func<int, bool> ownsItem = id =>
            {
                if (!transactionLover.Inventory.TryReadSecondaryOwned(id, out var owned))
                    throw new InvalidOperationException("Secondary item ownership is unavailable.");
                return owned;
            };
            //4223c8 initializes itemRequest+84 to0. DatePlay3b1720 passes
            //background0, not the selected destination or rendered background.
            LovePlusLoverDateCoordinate.PreparedOutfit prepared;
            if (entry.DateType == 1)
            {
                var owner = transactionLover.Appearance.Copy();
                var relation = transactionLover.FashionRelationship.Copy();
                //3b1720 selects context1 only for main task type1.
                var school = LovePlusLoverMeetingCoordinate.Prepare(girl, 1, entry.ExecutedAt, 0,
                    personality, feeling, owner, relation, ownsItem, ownsSpecialItem,
                    random ?? transactionGame.NextRandom, 1, charm, transactionGame);
                var clothes = new LovePlusLoverDateClothing.Result { BodyStyle = school.BodyStyle };
                Array.Copy(school.Visible.Cloth, clothes.Selectors, 4);
                for (var i = 0; i < 4; i++) clothes.Variants[i] = (byte)school.Visible.Variants[i];
                prepared = new LovePlusLoverDateCoordinate.PreparedOutfit { Context = 1, Casual = school.Casual,
                    Owner = owner, Relationship = relation, Clothing = clothes,
                    Coordinate = new LovePlusLoverDateCoordinate.Result { Appearance = school.Visible } };
            }
            else prepared = LovePlusLoverDateCoordinate.Prepare(girl, 3, entry.ExecutedAt.Month,
                personality, feeling, LovePlusGirlFeelingRules.Level(personality, feeling), charm, 0, 0,
                transactionLover.Appearance, transactionLover.FashionRelationship, ownsItem,
                ownsSpecialItem, random ?? transactionGame.NextRandom);
            transactionLover.ApplyPreparedDateAppearance(prepared);
            return new LovePlusLoverDateOutfit(girl, charm, prepared, transactionLover, ownsItem, ownsSpecialItem);
        }
    }
}
