using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>41f454 owned/new/cached Lover sleep-clothing selection.</summary>
    public static class LovePlusLplusNightwear
    {
        private sealed class Body
        {
            public int Selector,Variant,Owned,Palette,LinkedLeg,LinkedVariant,Style,Type;
        }
        public static void InitializePortableCache(LovePlusLoverAppearanceState owner)
        {
            //This feature did not exist in earlier portable saves; it has no
            //prior portable outfit cache to import. Existing fields survive.
            if(!owner.nightwear_palette_268.HasValue)owner.nightwear_palette_268=0;
            if(!owner.nightwear_body_308.HasValue)owner.nightwear_body_308=-1;
            if(!owner.nightwear_body_variant_30a.HasValue)owner.nightwear_body_variant_30a=0;
            if(!owner.nightwear_leg_30c.HasValue)owner.nightwear_leg_30c=-1;
            if(!owner.nightwear_leg_variant_30e.HasValue)owner.nightwear_leg_variant_30e=0;
        }
        public static LovePlusLoverDateClothing.Result Resolve(int girl,int context,int month,int personality,
            LovePlusLoverAppearanceState owner,Func<int,bool> owns,Func<uint,uint> random)
        {
            return Resolve(girl, context, month, personality, owner, owns, random, out _);
        }

        internal static int ApplyClothing(LovePlusCoordinateAppearance target, int girl, int context,
            int month, int personality, LovePlusLoverAppearanceState owner, Func<int,bool> owns, Func<uint,uint> random)
        {
            var clothing = Resolve(girl, context, month, personality, owner, owns, random, out var bodyType);
            // 41d3ec applies the body's FSP rules even when replacing a saved outfit.
            if (bodyType != 1)
            {
                target.Cloth[1] = -1;
                target.Variants[1] = 0;
            }
            if (clothing.BodyStyle == -1)
            {
                target.Cloth[3] = -1;
                target.Variants[3] = 0;
            }
            foreach (var slot in new[] { 0, 2 })
            {
                target.Cloth[slot] = clothing.Selectors[slot];
                target.Variants[slot] = clothing.Variants[slot];
            }
            return clothing.BodyStyle;
        }

        private static LovePlusLoverDateClothing.Result Resolve(int girl,int context,int month,int personality,
            LovePlusLoverAppearanceState owner,Func<int,bool> owns,Func<uint,uint> random,out int bodyType)
        {
            if(girl<0||girl>2||month<1||month>12||(context!=10&&context!=15&&context!=8))throw new ArgumentOutOfRangeException();
            if(owner==null||owns==null||random==null)throw new ArgumentNullException();
            if(!owner.nightwear_body_308.HasValue||!owner.nightwear_leg_30c.HasValue||!owner.nightwear_palette_268.HasValue||!owner.leg_kind_26a.HasValue)
                throw new NotSupportedException("Original Lover sleep-clothing owner is unavailable.");
            var rows=LovePlusLplusNightwearRows.Bodies[girl];var bodies=new List<Body>();
            for(var i=0;i<rows.Length;i+=8)bodies.Add(new Body{Selector=rows[i],Variant=rows[i+1],Owned=rows[i+2],Palette=rows[i+3],LinkedLeg=rows[i+4],LinkedVariant=rows[i+5],Style=rows[i+6],Type=rows[i+7]});
            Body selected=null;
            if(owner.nightwear_body_308.Value!=-1)
                selected=bodies.Single(value=>value.Selector==owner.nightwear_body_308&&value.Variant==owner.nightwear_body_variant_30a);
            else
            {
                var season=(month+9)%12/3;var selectors=new List<int>();
                var basic=Table(0,girl);if(context==8||basic!=82)selectors.Add(basic);
                if(season==0||season==2)
                {if(month<5||month>10)selectors.Add(Table(3,girl));selectors.Add(Table(1,girl));}
                else selectors.Add(Table(season==1?2:3,girl));
                var owned=new List<Body>();
                foreach(var selector in selectors)
                {
                    foreach(var value in bodies.Where(value=>value.Selector==selector))
                    {
                        if(value.Owned<0||!owns(value.Owned))continue;
                        owned.Add(value);
                        if(!LovePlusLoverDateAccessories.WasUsed(girl,value.Owned,owner))
                        {selected=value;owned.RemoveAt(owned.Count-1);break;}
                    }
                }
                if(selected==null)
                {
                    if(owned.Count==1)selected=owned[0];
                    else
                    {
                        var choices=owned.Count>1?owned:selectors.Select(selector=>bodies.Single(value=>value.Selector==selector&&value.Variant==0)).ToList();
                        var palette=owner.nightwear_palette_268.Value;
                        var preference=palette==0?(personality==0||personality==2?1:2):palette;
                        var highest=choices.Max(value=>LovePlusLoverDateClothing.PaletteScore(value.Palette,preference));
                        choices=choices.Where(value=>LovePlusLoverDateClothing.PaletteScore(value.Palette,preference)==highest).ToList();
                        selected=choices[Draw(random,choices.Count)];
                    }
                }
                owner.nightwear_body_308=(short)selected.Selector;owner.nightwear_body_variant_30a=(byte)selected.Variant;
            }
            bodyType = selected.Type;
            var result=new LovePlusLoverDateClothing.Result{BodyStyle=selected.Style};
            result.Selectors[0]=selected.Selector;result.Variants[0]=(byte)selected.Variant;
            if(selected.LinkedLeg>=0)
            {result.Selectors[2]=selected.LinkedLeg;result.Variants[2]=(byte)selected.LinkedVariant;return result;}
            if(owner.nightwear_leg_30c.Value!=-1)
            {result.Selectors[2]=owner.nightwear_leg_30c.Value;result.Variants[2]=owner.nightwear_leg_variant_30e.Value;return result;}
            var legSelectors=new List<int>();if((month+9)%12/3==3)legSelectors.Add(Table(4,girl));
            for(var i=5;i<8;i++)legSelectors.Add(Table(i,girl));
            var legs=LovePlusLplusNightwearRows.Legs[girl];var chosenLeg=-1;var variant=0;var preferredLeg=-1;var preferredVariant=0;
            foreach(var selector in legSelectors)
            {
                var entries=new List<int>();for(var i=0;i<legs.Length;i+=3)if(legs[i]==selector)entries.Add(i);
                if(entries.Count==0)continue;var requirement=legs[entries[0]+2];
                if(requirement>=0)
                {
                    if(!owns(requirement))continue;
                    if(!LovePlusLoverDateAccessories.WasUsed(girl,requirement,owner))
                    {chosenLeg=selector;variant=legs[entries[Draw(random,entries.Count)]+1];break;}
                }
                if(owner.leg_kind_26a>0&&owner.leg_kind_26a<4&&selector==Table(4+owner.leg_kind_26a.Value,girl))
                {preferredLeg=selector;preferredVariant=legs[entries[Draw(random,entries.Count)]+1];}
            }
            if(chosenLeg==-1){chosenLeg=preferredLeg;variant=preferredVariant;if(chosenLeg==-1)chosenLeg=new[]{660,753,851}[girl];}
            owner.nightwear_leg_30c=(short)chosenLeg;owner.nightwear_leg_variant_30e=(byte)variant;
            result.Selectors[2]=chosenLeg;result.Variants[2]=(byte)variant;return result;
        }
        public sealed class Prepared
        {
            public LovePlusCoordinateAppearance Visible;
            public LovePlusCoordinateAppearance Casual;
            public int BodyStyle;
            public LovePlusLoverDateCoordinate.Result Coordinate;
        }

        public static Prepared Prepare(uint girl,int context,DateTime clock,LovePlusLoverModeState lover,
            Func<int,bool> owns,Func<int,bool> special,Func<uint,uint> random,byte equipment,int charm,LovePlusCoordinateAppearance previousCasual = null,
            byte activityMode = 0, sbyte suntanOverride = -1, byte overrideStrength = 0)
        {
            if(lover==null||lover.GirlId!=girl||!lover.CharacterType.HasValue||!lover.Feeling.HasValue)
                throw new InvalidOperationException("L+ clothing requires the actual Lover owner.");
            return Prepare(girl,context,clock,lover.CharacterType.Value,lover.Feeling.Value,lover.Appearance,lover.FashionRelationship,owns,special,random,equipment,charm,previousCasual, activityMode,suntanOverride,overrideStrength);
        }

        public static Prepared Prepare(uint girl,int context,DateTime clock,int personality,int feeling,
            LovePlusLoverAppearanceState owner,LovePlusLoverFashionRelationship relationship,
            Func<int,bool> owns,Func<int,bool> special,Func<uint,uint> random,byte equipment,int charm,LovePlusCoordinateAppearance previousCasual = null,
            byte activityMode = 0, sbyte suntanOverride = -1, byte overrideStrength = 0)
        {
            InitializePortableCache(owner);
            owner.EnsureInitializedForFashion(girl,(uint)personality);
            var ordinary=LovePlusLoverOrdinaryAppearance.Rebuild(girl,owner,relationship,equipment,suntanOverride,overrideStrength);
            var selected=ordinary.Appearance;var initialHair=selected.Hair;
            if(previousCasual!=null)
            {Array.Copy(previousCasual.Cloth,selected.Cloth,4);Array.Copy(previousCasual.Variants,selected.Variants,4);}
            var style = ApplyClothing(selected, (int)girl, context, clock.Month, personality, owner, owns, random);
            // Runtime Fashion+44 is distinct from the persistent +0c descriptor.
            // Even an invalid runtime descriptor preserves its item slots.
            var oldCasual=previousCasual;
            var completion=LovePlusLoverDateCoordinate.Complete(girl,context,selected,initialHair,style,
                clock.Month,personality,
                LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(personality,feeling),
                charm,activityMode,0,owner,owns,special,random,oldCasual);
            var casual=oldCasual?.Copy()??new LovePlusCoordinateAppearance();
            casual.CopyItemsFrom(completion.SnapshotItems);
            owner.casual_descriptor_0c=casual.Copy();
            return new Prepared{Visible=completion.Appearance,Casual=casual,BodyStyle=style,Coordinate=completion};
        }

        private static int Table(int row,int girl)=>LovePlusLplusNightwearRows.Tables[row*3+girl];
        private static int Draw(Func<uint,uint> random,int count)
        {var result=random((uint)count);if(result>=count)throw new InvalidOperationException("Invalid sleep-clothing random result.");return (int)result;}
    }
}
