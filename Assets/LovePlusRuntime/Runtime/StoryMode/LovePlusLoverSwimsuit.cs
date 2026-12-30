using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Original41fb88. The cache belongs to a live Fashion owner;
    /// appearance preferences and acquired clothes remain in the Lover owner.</summary>
    public static partial class LovePlusLoverSwimsuit
    {
        public sealed class Cache
        {
            public short Selector = -1;
            public byte Variant, ExposureOverride;
        }
        private sealed class Setter
        {
            public readonly int Girl, Selector, Variant, Kind, Style;
            public readonly int[] Effects;
            public readonly uint[] Seen;
            public Setter(int girl,int selector,int variant,int kind,int style,int[] effects,uint[] seen)
            { Girl=girl;Selector=selector;Variant=variant;Kind=kind;Style=style;Effects=effects;Seen=seen; }
        }
        public static int Resolve(int girl, int personality, int feelingCategory,
            bool relationshipFlag15, LovePlusLoverAppearanceState owner, Cache cache,
            Func<int,bool> owns, Func<uint,uint> random, byte specialMode, byte flag886, bool flag69e)
        {
            if(girl<0||girl>=3)throw new ArgumentOutOfRangeException(nameof(girl));
            if(owner==null||cache==null||owns==null||random==null)throw new ArgumentNullException();
            if(cache.Selector!=-1)return cache.Selector;
            if(specialMode!=0)
            {
                if(!owner.special_clothing_322.HasValue||!owner.special_clothing_variant_324.HasValue)
                    throw new NotSupportedException("Original special swim clothing is unknown.");
                var saved=owner.special_clothing_322.Value;
                if(saved==-1||!Setters.Any(row=>row.Girl==girl&&row.Selector==saved&&row.Kind==4))
                    cache.Selector=(short)new[]{79,162,244}[girl];
                else {cache.Selector=saved;cache.Variant=owner.special_clothing_variant_324.Value;}
                if(specialMode==1)cache.ExposureOverride=(byte)(flag886==0||flag69e?1:0);
                return cache.Selector;
            }
            if(!owner.gift_clothing_310.HasValue||!owner.gift_clothing_variant_312.HasValue||
                !owner.gift_clothing_secondary_314.HasValue||!owner.gift_clothing_secondary_variant_316.HasValue||
                !owner.swimsuit_palette_269.HasValue)
                throw new NotSupportedException("Original swim clothing preferences are unknown.");
            var first=owner.gift_clothing_310.Value;var second=owner.gift_clothing_secondary_314.Value;
            if(first!=-1&&(owner.flags_20c&8)==0)
            {owner.flags_20c|=8;return Set(cache,first,owner.gift_clothing_variant_312.Value);}
            if(second!=-1&&(owner.flags_20c&16)==0)
            {owner.flags_20c|=16;return Set(cache,second,owner.gift_clothing_secondary_variant_316.Value);}
            var palette=owner.swimsuit_palette_269.Value;
            var special=relationshipFlag15&&palette!=2;
            var chooseSpecial=false;
            if(first==-1&&second==-1)
            {if(special)chooseSpecial=Draw(random,100)<(feelingCategory<3?30:5);}
            else if(first==-1||second==-1)
            {
                var value=Draw(random,special?100:feelingCategory<3?80:95);
                if(value<=(feelingCategory<3?50:40))
                    return second==-1?Set(cache,first,owner.gift_clothing_variant_312.Value):
                        Set(cache,second,owner.gift_clothing_secondary_variant_316.Value);
                chooseSpecial=special&&value>(feelingCategory<3?80:75);
            }
            else
            {
                var value=Draw(random,special?100:feelingCategory<3?90:95);
                if(value<=40)return Set(cache,second,owner.gift_clothing_secondary_variant_316.Value);
                if(value<=(feelingCategory<3?70:75))return Set(cache,first,owner.gift_clothing_variant_312.Value);
                chooseSpecial=special&&value>(feelingCategory<3?90:95);
            }
            if(chooseSpecial){cache.Selector=(short)new[]{398,163,429}[girl];return cache.Selector;}
            if(palette==0)palette=(byte)(personality>1?1:2);
            if(owner.clothing_unlock_2bc?.Length!=2)throw new NotSupportedException("Original swimsuit unlock bank is unknown.");
            var choices=new List<int>();var rows=Candidates[girl];
            for(var i=0;i<rows.Length;i+=5)
            {
                if(rows[i]!=palette)continue;
                var item=rows[i+3];var unlock=rows[i+4];
                if(item<513) {if(!owns(item))continue;}
                else if(unlock!=-1&&(unlock>37||(owner.clothing_unlock_2bc[unlock/32]&(1u<<(unlock%32)))==0))continue;
                choices.Add(i);if(choices.Count==30)break;
            }
            if(choices.Count==0)return -1;
            var picked=choices[Draw(random,choices.Count)];
            return Set(cache,(short)rows[picked+1],(byte)rows[picked+2]);
        }
        public static LovePlusLoverDateCoordinate.PreparedOutfit Prepare(uint girl, DateTime clock, int background,
            int personality, int feeling, int charm, LovePlusLoverAppearanceState source,
            LovePlusLoverFashionRelationship sourceRelationship, Func<int,bool> owns, Func<int,bool> ownsSpecial,
            Func<uint,uint> random, Cache cache, ScenarioGameState state,
            LovePlusCoordinateAppearance previousTemporary = null, LovePlusCoordinateAppearance previousCasual = null,
            uint previousChangeFlags = 0, int previousAccessory = -1,
            byte equipment = 1, sbyte suntanOverride = -1, byte overrideStrength = 0, byte activityMode = 0)
        {
            var specialMode=(byte)state.ReadU8Flag(0x0400083b);
            var owner = source.Copy();var relationship = sourceRelationship.Copy();
            owner.EnsureInitializedForFashion(girl,(uint)personality);
            var selected = previousTemporary?.Copy() ??
                LovePlusLoverOrdinaryAppearance.Rebuild(girl,owner,relationship,equipment,suntanOverride,overrideStrength).Appearance;
            if (previousTemporary == null)
            {
                var entry = previousCasual ?? owner.casual_descriptor_0c ?? new LovePlusCoordinateAppearance();
                Array.Copy(entry.Cloth,selected.Cloth,4);Array.Copy(entry.Variants,selected.Variants,4);
            }
            if (suntanOverride != -1)
            {
                selected.SuntanMode = unchecked((byte)suntanOverride);
                selected.SuntanStrength = overrideStrength;
            }
            else
            {
                var tan = Math.Min(3,owner.progress_26c*171>>10);
                if ((owner.flags_20c&1)!=0)tan--;
                selected.SuntanStrength=unchecked((byte)tan);
                selected.SuntanMode=(byte)tan!=0?unchecked((byte)owner.suntan_26b):0;
            }
            selected.HairVariant=unchecked((ushort)relationship.value_70);
            var initialHair=selected.Hair;
            var feelingCategory=LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(personality,feeling);
            cache.ExposureOverride=0; //419320 resets+88 before every coordinate.
            Resolve((int)girl,personality,feelingCategory,relationship.flags_84[15]!=0,owner,cache,owns,random,
                specialMode,(byte)state.ReadU8Flag(0x04000886),state.ReadBitFlag(0x0400069e)!=0);
            var style=Apply(girl,cache,selected,owner);
            var restore=previousTemporary??previousCasual;
            if (restore==null&&specialMode!=0&&state.ReadU8Flag(0x0400083c)!=0)
                restore=owner.casual_descriptor_0c??new LovePlusCoordinateAppearance();
            var result=LovePlusLoverDateCoordinate.Complete(girl,4,selected,initialHair,style,clock.Month,personality,
                feelingCategory,charm,activityMode,background,owner,owns,ownsSpecial,random,restore,swimEventHair:cache.ExposureOverride!=0,specialEvent:specialMode!=0);
            if(cache.ExposureOverride==0)result.ChangeFlags=previousChangeFlags;
            result.AccessoryToCheck=previousAccessory;
            var casual=(previousCasual??owner.casual_descriptor_0c??new LovePlusCoordinateAppearance()).Copy();
            if(previousTemporary==null)
            {casual.CopyItemsFrom(result.SnapshotItems);owner.casual_descriptor_0c=casual.Copy();result.Temporary=null;}
            else result.Temporary=previousTemporary.Copy();
            var clothing=new LovePlusLoverDateClothing.Result{BodyStyle=style};
            Array.Copy(result.Appearance.Cloth,clothing.Selectors,4);
            for(var i=0;i<4;i++)clothing.Variants[i]=(byte)result.Appearance.Variants[i];
            return new LovePlusLoverDateCoordinate.PreparedOutfit{Context=4,Owner=owner,Relationship=relationship,
                Clothing=clothing,Casual=casual,Coordinate=result};
        }
        public static LovePlusLoverDateCoordinate.PreparedOutfit PrepareSchool(uint girl, DateTime clock, int background,
            LovePlusLoverModeState lover, ScenarioGameState state, LovePlusFashionDocument database, byte equipment,
            LovePlusCoordinateAppearance temporary, LovePlusCoordinateAppearance casual, sbyte tanMode, byte tanStrength,
            byte activityMode = 0)
        {
            var personality = lover.CharacterType ?? throw new InvalidOperationException("School swimsuit needs its Lover personality.");
            var feeling = lover.Feeling ?? throw new InvalidOperationException("School swimsuit needs its Lover feeling.");
            var owner = lover.Appearance.Copy();
            var relationship = lover.FashionRelationship.Copy();
            owner.EnsureInitializedForFashion(girl, (uint)personality);
            bool Owns(int item) => lover.Inventory != null && (lover.Inventory.TryReadSecondaryOwned(item, out var owned) ? owned :
                throw new NotSupportedException("Original school-swimsuit ownership is unavailable."));
            Func<int, bool> ownsSpecial = lover.Inventory == null ? (Func<int, bool>)(_ => false) : lover.Inventory.ReadDateAccessoryOwnership;
            var assignment = LovePlusNativeSpecialCoordinate.ResolveSchoolSwimsuit(girl, clock, Owns);
            var axis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl);
            if (!database.TryResolveCloth(axis, assignment.Selector, assignment.Variant, out var body) ||
                !database.TryResolveCloth(axis, assignment.Selector, 0, out var baseBody))
                throw new NotSupportedException("Original school-swimsuit FSP is unavailable.");
            var bodyStyle = unchecked((sbyte)Convert.ToByte(baseBody.Record.raw_hex.Substring(10, 2), 16));
            var selected = LovePlusLoverOrdinaryAppearance.Rebuild(girl, owner, relationship, equipment, tanMode, tanStrength).Appearance;
            var entry = temporary ?? casual;
            if (entry != null)
            {
                Array.Copy(entry.Cloth, selected.Cloth, 4);
                Array.Copy(entry.Variants, selected.Variants, 4);
            }
            var initialHair = selected.Hair;
            selected.Cloth[0] = (int)assignment.Selector;
            selected.Variants[0] = assignment.Variant;
            if (baseBody.Record.type != 1)
            {
                selected.Cloth[1] = -1;
                selected.Variants[1] = 0;
            }
            if (body.Record.linked_leg_selector >= 0)
            {
                selected.Cloth[2] = body.Record.linked_leg_selector;
                selected.Variants[2] = Convert.ToByte(body.Record.raw_hex.Substring(28, 2), 16);
            }
            if (bodyStyle == -1)
            {
                selected.Cloth[3] = -1;
                selected.Variants[3] = 0;
            }
            //41cecc uses the real Appearance+210 hair family, with style1.
            selected.Hair = LovePlusLoverDateHair.Selector((int)girl, owner.hair_210, 1);
            var result = LovePlusLoverDateCoordinate.Complete(girl, 6, selected, initialHair, bodyStyle,
                clock.Month, personality, LovePlusGirlFeelingRules.Level(personality, feeling),
                unchecked((short)new LovePlusPlayerAbilityState(state).Get(3)), activityMode, background, owner,
                Owns, ownsSpecial, state.NextRandom, entry,
                specialEvent: state.ReadU8Flag(0x0400083b) != 0);
            //419320 restores +40 if present. Its +8a gate keeps +44's
            //accessory snapshot and casual clothes separate from swimwear.
            result.Temporary = temporary?.Copy();
            casual = casual?.Copy() ?? owner.casual_descriptor_0c?.Copy() ?? new LovePlusCoordinateAppearance();
            if (temporary == null) owner.casual_descriptor_0c = casual.Copy();
            return new LovePlusLoverDateCoordinate.PreparedOutfit
            {
                Context = 6, Owner = owner, Relationship = relationship, Casual = casual, Coordinate = result,
                Clothing = new LovePlusLoverDateClothing.Result { BodyStyle = bodyStyle }
            };
        }

        private static int Set(Cache cache,short selector,byte variant)
        {cache.Selector=selector;cache.Variant=variant;return selector;}
        private static int Draw(Func<uint,uint> random,int count)
        {var value=random((uint)count);if(value>=count)throw new InvalidOperationException("Invalid original swim selection random index.");return (int)value;}
        public static int Apply(uint girl,Cache cache,LovePlusCoordinateAppearance selected,LovePlusLoverAppearanceState owner)
        {
            if(cache.Selector==-1)return -1;
            var row=Setters.SingleOrDefault(value=>value.Girl==girl&&value.Selector==cache.Selector&&value.Variant==cache.Variant);
            if(row==null)throw new NotSupportedException("The original swimsuit setter is unavailable for this saved garment.");
            for(var i=0;i<row.Effects.Length;i+=3)
            {var slot=row.Effects[i];selected.Cloth[slot]=row.Effects[i+1];selected.Variants[slot]=(uint)row.Effects[i+2];}
            for(var i=0;i<4;i++)owner.clothing_seen_298[i]|=row.Seen[i];
            return row.Style;
        }
    }
}
