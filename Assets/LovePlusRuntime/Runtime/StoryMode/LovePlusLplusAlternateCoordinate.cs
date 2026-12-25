using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Retail Lover 419320 categories 12/13/14 (0x41e268). Produces Fashion state only;
    /// the actual host owns 487/filter1, activity props and descriptor publishing.</summary>
    public static partial class LovePlusLplusAlternateCoordinate
    {
        public sealed class Inputs
        {
            public uint Girl;
            public int Context = 13;
            public DateTime Clock;
            public int Personality,Feeling,Charm;
            public byte Equipment,ActivityMode;
            public sbyte SuntanOverride=-1;
            public byte OverrideStrength;
            public LovePlusLoverAppearanceState Owner;
            public LovePlusLoverFashionRelationship Relationship;
            public LovePlusCoordinateHistory History;
            public ScenarioGameState State;
            public Func<int,bool> OwnsItem,OwnsSpecialItem;
            public Func<uint,uint> NextRandom;
            //Actual SpecialItem.enabled category2/girl mapping. Read once at
            //the original41e268 boundary; absence is not guessed as mask0.
            public Func<uint> ReadEventMask;
            public bool? SpecialContentAvailable,SpecialEvent;
        }
        public sealed class Prepared
        {
            public LovePlusLoverAppearanceState Owner;
            public LovePlusLoverFashionRelationship Relationship;
            public LovePlusCoordinateHistory History;
            public LovePlusCoordinateAppearance Fashion,Casual,Temporary;
            public int BodyStyle,Context=13;
            public LovePlusLoverDateCoordinate.Result Coordinate;
        }
        public readonly struct Choice
        {
            public readonly int Selector;
            public readonly byte Variant;
            public Choice(int selector,byte variant) {Selector=selector;Variant=variant;}
        }
        private sealed class Candidate
        {
            internal readonly int Girl,Selector,Variant,Flags,Item,Unlock,Seen,EventBit,Flag40,RequireSeen;
            internal Candidate(int girl,int selector,int variant,int flags,int item,int unlock,int seen,int eventBit,int flag40,int requireSeen)
            {Girl=girl;Selector=selector;Variant=variant;Flags=flags;Item=item;Unlock=unlock;Seen=seen;EventBit=eventBit;Flag40=flag40;RequireSeen=requireSeen;}
        }
        private sealed class Setter
        {
            internal readonly int Girl,Selector,Variant,Style;
            internal readonly int[] Effects,Seen,ForcedHair;
            internal Setter(int girl,int selector,int variant,int style,int[] effects,int[] seen,int[] forcedHair)
            {Girl=girl;Selector=selector;Variant=variant;Style=style;Effects=effects;Seen=seen;ForcedHair=forcedHair;}
        }

        public static Choice Select(uint girl,DateTime clock,LovePlusLoverAppearanceState owner,
            LovePlusCoordinateHistory history,Func<int,bool> ownsItem,Func<uint,uint> random,
            Func<uint> readEventMask,bool? specialContentAvailable,int context=13)
        {
            if(girl>=3||context<12||context>14)throw new ArgumentOutOfRangeException(girl>=3?nameof(girl):nameof(context));
            if(owner==null||history==null||ownsItem==null||random==null||readEventMask==null)
                throw new NotSupportedException("Original category12..14 owners/readers are unavailable.");
            if(!specialContentAvailable.HasValue || owner.clothing_unlock_2bc?.Length!=2 || owner.clothing_seen_298?.Length!=4)
                throw new NotSupportedException("Original category12..14 availability/unlock/seen observations are unavailable.");
            var contextBit=1<<(context-12);
            var mask=readEventMask();var season=(clock.Month+9)%12/3;
            var band=LovePlusLoverTelephoneRules.TimeBandForHour(clock.Hour);
            var time=new[]{512,32,32,64,128,256,512}[band];
            var eligible=new List<Choice>();var fresh=new List<Choice>();var preferred=new List<Choice>();
            foreach(var row in Candidates)
            {
                if(row.Girl!=girl||(row.Flags&contextBit)==0)continue;
                if((row.Flags&0x400)!=0&&season!=0 || (row.Flags&0x800)!=0&&season!=1 ||
                    (row.Flags&0x1000)!=0&&season!=2 || (row.Flags&0x2000)!=0&&season!=3)continue;
                if(row.Item<513)
                {
                    //Owned variants take the direct72e4f0 branch, bypassing
                    //the separate unlock/event/seen gates of unowned rows.
                    if(!ownsItem(row.Item))continue;
                }
                else
                {
                    if(row.Unlock>=0 && (row.Unlock>=38 || (owner.clothing_unlock_2bc[row.Unlock/32]&(1u<<(row.Unlock%32)))==0))continue;
                    if(row.EventBit>=0)
                    {if((mask&(1u<<row.EventBit))==0)continue;}
                    else if(row.Flag40!=0)
                    {if((owner.flags_20c&0x40)==0)continue;}
                    else if(row.RequireSeen!=0)
                    {if(row.Seen<0||row.Seen>=100||(owner.clothing_seen_298[row.Seen/32]&(1u<<(row.Seen%32)))==0)continue;}
                }
                Add(new Choice(row.Selector,(byte)row.Variant),row.Flags);
            }
            // 0x41e9bc..0x41e9c4: cmp context, #0xd; bne 0x41eab4.
            if(context==13&&specialContentAvailable.Value)Add(new Choice(new[]{1004,1011,1018}[girl],0),-1);
            var pool=preferred.Count!=0?preferred:fresh.Count!=0?fresh:eligible;
            var selected=new Choice(-1,0);
            if(pool.Count!=0)
            {
                var index=random((uint)pool.Count);
                if(index>=pool.Count)throw new InvalidOperationException("Original category12..14 random index is invalid.");
                selected=pool[(int)index];
            }
            history.Remember(selected.Selector,selected.Variant);
            if(selected.Selector>=0)MarkSeen(owner,FindSetter(girl,selected));
            return selected;

            void Add(Choice value,int flags)
            {
                if(eligible.Count>=100)throw new NotSupportedException("Original category12..14 hundred-row buffer domain is exceeded.");
                eligible.Add(value);
                if(history.IsRecent(value.Selector,value.Variant))return;
                fresh.Add(value);
                // 0x41e914..0x41e930: context 12 omits the time-of-day flag filter.
                if(flags==-1 || ((context==12||(time&~flags)==0) && (clock.Month&1)==((flags&8)>>3) && (clock.Day&1)==((flags&16)>>4)))preferred.Add(value);
            }
        }

        public static Prepared Prepare(Inputs input)
        {
            if(input==null)throw new ArgumentNullException(nameof(input));
            if(input.Girl>=3||input.Context<12||input.Context>14||input.Personality<0||input.Personality>3)throw new ArgumentOutOfRangeException();
            if(input.Owner==null||input.Relationship==null||input.History==null||input.OwnsItem==null||input.OwnsSpecialItem==null||input.NextRandom==null||input.ReadEventMask==null||!input.SpecialEvent.HasValue||!input.SpecialContentAvailable.HasValue)
                throw new NotSupportedException("Actual L+ alternate-coordinate owners/inputs are unavailable.");
            //419320 reads this flag before41e268 consumes the shared RNG.
            //Refuse an unknown U8 owner before allowing a partial transaction.
            var specialRestore=input.SpecialEvent.Value &&
                (input.State ?? throw new NotSupportedException("Actual U8 owner is required for special-event accessory restoration.")).ReadU8Flag(0x0400083c)!=0;
            var owner=input.Owner.Copy();var relation=input.Relationship.Copy();var history=CopyHistory(input.History);
            owner.EnsureInitializedForFashion(input.Girl,(uint)input.Personality);
            if(!owner.hair_211.HasValue||!owner.clothing_260.HasValue||!owner.clothing_261.HasValue||!owner.clothing_262.HasValue||
                !owner.clothing_kind_2b7.HasValue||!owner.style_263.HasValue||owner.accessory_requested_26e?.Length!=10||owner.accessory_banned_282?.Length!=10)
                throw new NotSupportedException("Actual alternate-coordinate accessory observations are unavailable.");
            var ordinary=LovePlusLoverOrdinaryAppearance.Rebuild(input.Girl,owner,relation,input.Equipment,input.SuntanOverride,input.OverrideStrength);
            var selected=ordinary.Appearance;
            //419320 constructs missing+44 from saved+0c even when invalid.
            var casual=(history.Casual ?? owner.casual_descriptor_0c ?? throw new NotSupportedException("Original saved casual descriptor observation is unavailable.")).Copy();
            var temporary=history.Temporary;
            var clothes=temporary ?? casual;
            Array.Copy(clothes.Cloth,selected.Cloth,4);Array.Copy(clothes.Variants,selected.Variants,4);
            if(temporary!=null)
            {
                selected.Hair=temporary.Hair;selected.Color=(uint[])temporary.Color.Clone();selected.ColorKind=temporary.ColorKind;
                //41ec18 still obtains HairVariant from actual relationship.
                selected.HairVariant=unchecked((ushort)relation.value_70);
            }
            var initialHair=selected.Hair;
            var initialBodyStyle=LovePlusLoverDateAccessories.GetBody(input.Girl,selected.Cloth[0])?.style??-1;
            var choice=Select(input.Girl,input.Clock,owner,history,input.OwnsItem,input.NextRandom,input.ReadEventMask,input.SpecialContentAvailable,input.Context);
            if(choice.Selector<0)
            {
                var fallback=LovePlusLoverMeetingCoordinate.Prepare(input.Girl,1,input.Clock,-1,input.Personality,input.Feeling,
                    owner,relation,input.OwnsItem,input.OwnsSpecialItem,input.NextRandom,input.Equipment,input.Charm,
                    input.State ?? throw new NotSupportedException("Actual Process state is required for category12..14 school fallback."),false,casual,
                    activityMode:input.ActivityMode,suntanOverride:input.SuntanOverride,overrideStrength:input.OverrideStrength,
                    temporary:temporary);
                history.Casual=fallback.Casual?.Copy();
                return new Prepared {Owner=owner,Relationship=relation,History=history,Fashion=fallback.Visible,Casual=fallback.Casual,
                    Temporary=temporary?.Copy(),BodyStyle=fallback.BodyStyle,Context=1,Coordinate=fallback.Coordinate};
            }
            var setter=FindSetter(input.Girl,choice);ApplySetter(input.Girl,selected,setter,owner);
            //The three system garments have no FSP body row:41d3ec leaves
            //Fashion+56 unchanged, and only clears the coat when it was -1.
            var bodyStyle=setter.Style==127?initialBodyStyle:setter.Style;
            if(setter.Style==127&&bodyStyle==-1){selected.Cloth[3]=-1;selected.Variants[3]=0;}
            var restoreAccessories=temporary ?? input.History.Casual;
            if(restoreAccessories==null && specialRestore)
                restoreAccessories=casual;
            var coordinate=LovePlusLoverDateCoordinate.Complete(input.Girl,input.Context,selected,initialHair,bodyStyle,input.Clock.Month,
                input.Personality,LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(input.Personality,input.Feeling),input.Charm,
                input.ActivityMode,-1,owner,input.OwnsItem,input.OwnsSpecialItem,input.NextRandom,restoreAccessories,
                specialEvent:input.SpecialEvent.Value);
            if(temporary==null)
            {
                casual.CopyItemsFrom(coordinate.SnapshotItems);owner.casual_descriptor_0c=casual.Copy();
            }
            coordinate.Temporary=temporary?.Copy();history.Casual=casual.Copy();
            return new Prepared {Owner=owner,Relationship=relation,History=history,Fashion=coordinate.Appearance,Casual=casual,
                Temporary=temporary?.Copy(),BodyStyle=bodyStyle,Context=input.Context,Coordinate=coordinate};
        }
        private static Setter FindSetter(uint girl,Choice choice)=>Setters.Single(row=>row.Girl==girl&&row.Selector==choice.Selector&&row.Variant==choice.Variant);
        private static void MarkSeen(LovePlusLoverAppearanceState owner,Setter setter)
        {foreach(var index in setter.Seen)owner.clothing_seen_298[index/32]|=1u<<(index%32);}
        private static void ApplySetter(uint girl,LovePlusCoordinateAppearance selected,Setter setter,LovePlusLoverAppearanceState owner)
        {
            foreach(var i in Enumerable.Range(0,setter.Effects.Length/3))
            {var at=i*3;var slot=setter.Effects[at];selected.Cloth[slot]=setter.Effects[at+1];selected.Variants[slot]=(uint)setter.Effects[at+2];}
            var family=selected.Hair<0 ? owner.hair_210 : LovePlusLoverDateAccessories.GetHairBySelector(girl,selected.Hair)?.family ?? -1;
            if(family>=0&&family<3&&setter.ForcedHair[family]>=0)selected.Hair=setter.ForcedHair[family];
        }
        private static LovePlusCoordinateHistory CopyHistory(LovePlusCoordinateHistory source)
        {
            var result=new LovePlusCoordinateHistory {Temporary=source.Temporary?.Copy(),Casual=source.Casual?.Copy(),BathSelector=source.BathSelector,BathVariant=source.BathVariant,LookKind=source.LookKind};
            Array.Copy(source.RecentSelectors,result.RecentSelectors,3);Array.Copy(source.RecentVariants,result.RecentVariants,3);return result;
        }
    }
}
