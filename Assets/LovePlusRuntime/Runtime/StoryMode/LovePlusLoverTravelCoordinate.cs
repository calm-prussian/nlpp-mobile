using System;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>419320 contexts27..32, before TripModeStart sets0400083b.
    /// Both days share this fresh Fashion owner's casual accessory cache.</summary>
    public static partial class LovePlusLoverTravelCoordinate
    {
        private sealed class Setter
        {
            public readonly int Girl, Selector, Variant, Style;
            public readonly int[] Effects, Seen;
            public Setter(int girl,int selector,int variant,int style,int[] effects,int[] seen)
            { Girl=girl;Selector=selector;Variant=variant;Style=style;Effects=effects;Seen=seen; }
        }
        public sealed class Prepared
        {
            public LovePlusCoordinateAppearance Visible, Casual;
            public int Context, BodyStyle;
            public LovePlusLoverDateCoordinate.Result Coordinate;
        }
        public static Prepared Prepare(uint girl,int kind,int day,DateTime clock,int previousTrips,
            int personality,int feeling,LovePlusLoverAppearanceState owner,LovePlusLoverFashionRelationship relationship,
            Func<int,bool> owns,Func<int,bool> ownsSpecial,Func<uint,uint> random,byte equipment,int charm,
            bool atamiHairFlag=false,LovePlusCoordinateAppearance previousCasual=null)
        {
            var context=LovePlusLoverTravelStart.OutfitContext(kind,day);
            if(girl>=3||owner==null||relationship==null)throw new ArgumentException();
            owner.EnsureInitializedForFashion(girl,(uint)personality);
            var casual=(previousCasual??owner.casual_descriptor_0c??new LovePlusCoordinateAppearance()).Copy();
            if(casual.Cloth.All(value=>value==-1))
                casual=LovePlusLoverCasualCoordinate.Prepare(girl,2,clock,personality,feeling,owner,relationship,
                    owns,ownsSpecial,random,equipment,charm,casual).Casual;
            var selected=LovePlusLoverOrdinaryAppearance.Rebuild(girl,owner,relationship,equipment).Appearance;
            Array.Copy(casual.Cloth,selected.Cloth,4);Array.Copy(casual.Variants,selected.Variants,4);
            var initialHair=selected.Hair;var month=clock.Month;var variant=previousTrips&1;int selector;
            if(kind==1)
            {
                if(month<3||month==12)
                {selector=new[]{389,405,420}[girl]+day;Set(girl,new[]{391,407,422}[girl],0,selected,owner);}
                else if(month<6)selector=new[]{945,962,979}[girl]+day;
                else if(month<9){selector=new[]{385,401,416}[girl]+day;variant=0;}
                else selector=new[]{387,403,418}[girl]+day;
            }
            else if(kind==2)selector=(month>=5&&month<=8?new[]{947,964,981}:new[]{953,970,987})[girl]+day;
            else selector=(month>=6&&month<=9?new[]{949,966,983}:new[]{955,972,989})[girl]+day;
            var style=Set(girl,selector,variant,selected,owner);
            //The original creates+44 before its nested context2 call, so that
            //nested call already owns the same accessory slots reused here.
            var result=LovePlusLoverDateCoordinate.Complete(girl,context,selected,initialHair,style,month,personality,
                LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(personality,feeling),charm,0,-1,owner,
                owns,ownsSpecial,random,previousCasual,false,kind==1&&(previousTrips==0||atamiHairFlag));
            if(kind==3&&!result.Appearance.Items.Contains(730))
            {
                var slot=Array.FindIndex(result.Appearance.Items,4,3,value=>value==-1);
                if(slot<0)slot=4; //421d6c replaces slot4 when all three are occupied.
                result.Appearance.Items[slot]=730;
            }
            casual.CopyItemsFrom(result.SnapshotItems);
            owner.casual_descriptor_0c=casual.Copy();
            result.Appearance.Items[2]=-1; //41aa14, after snapshot publication.
            //419320 travel branches leave Fashion+40 null; only +44 owns the casual cache.
            result.Temporary=null;
            return new Prepared{Visible=result.Appearance,Casual=casual,Coordinate=result,Context=context,BodyStyle=style};
        }
        private static int Set(uint girl,int selector,int variant,LovePlusCoordinateAppearance selected,LovePlusLoverAppearanceState owner)
        {
            var setter=Setters.Single(value=>value.Girl==girl&&value.Selector==selector&&value.Variant==variant);
            for(var i=0;i<setter.Effects.Length;i+=3)
            {var slot=setter.Effects[i];selected.Cloth[slot]=setter.Effects[i+1];selected.Variants[slot]=(uint)setter.Effects[i+2];}
            foreach(var index in setter.Seen)owner.clothing_seen_298[index/32]|=1u<<(index%32);
            return setter.Style;
        }
    }
}
