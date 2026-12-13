using System;

namespace LovePlus.Scenario
{
    /// <summary>1f9ea8 original ordered L+ feedback. The real keyword owner
    /// commits mode/minigame fields; actual task context callbacks stay scoped
    /// to that task. There is no script-replay gate in this original routine.</summary>
    public sealed class LovePlusLplusKeywordFeedback
    {
        public sealed class Inputs
        {
            public LovePlusLplusSharedState Shared;
            public LovePlusLplusTimeTools TimeTools;
            public LovePlusLoverModeState Lover;
            //The original skips an observed NULL Context+0c Player owner.
            //A missing legacy portable Active field is unknown, not NULL.
            public bool? ActivePresent;
            public LovePlusPlayerActiveState Active;
            public Func<DateTime> Clock;
            public Func<int,int> NextRandom;
            public Action<DateTime?> SetInteractionStarted;
            public Action<DateTime> SetLastInteraction;
            public Action<sbyte> AddResponseCount;
            public Action ClearResponseCount;
            public Action<byte> SetFeedbackKind;
            public Action RequestContextChange;
            public Action Validate;
        }
        private readonly Inputs input;
        public LovePlusLplusKeywordFeedback(Inputs input)
        {
            this.input=input ?? throw new ArgumentNullException(nameof(input));
            if(input.Shared==null || input.Clock==null)throw new ArgumentException("Actual L+ shared owner and clock required.");
        }
        public void Apply(short type,short value)
        {
            input.Validate?.Invoke();
            switch(type)
            {
                case 1:
                    if(!input.ActivePresent.HasValue)throw Missing("observed Context+0c Player presence");
                    if(!input.ActivePresent.Value)return;
                    (input.Active ?? throw Missing("actual Player Active owner")).Add(value);return;
                case 2: Lover().ApplyDateFeelingDelta(value); return;
                case 4: case 5: case 6: case 7:
                    var relation=Lover().FashionRelationship;
                    if(relation?.flags_84?.Length!=20)throw Missing("Lover+84 flags");
                    relation.flags_84[4]=0; relation.flags_84[5]=1;
                    Appearance().preference_264 = type==4 ? (sbyte)1 : type==5 ? (sbyte)0 : type==6 ? (sbyte)2 : (sbyte)3;
                    return;
                case 8: (input.RequestContextChange ?? throw Missing("Context+78/+79 writer"))(); return;
                case 10:
                    var lover=Lover();
                    if(!lover.CharacterType.HasValue || !lover.Feeling.HasValue)throw Missing("Lover personality/feeling");
                    var level=LovePlusGirlFeelingRules.Level(lover.CharacterType.Value,lover.Feeling.Value);
                    if(level<0 || level>4)throw Missing("safe original feeling category");
                    var first=new[]{100,100,60,40,30}[level];var second=new[]{0,0,10,20,10}[level];
                    var draw=(input.NextRandom ?? throw Missing("actual shared RNG"))(100);
                    if(draw<0 || draw>=100)throw new InvalidOperationException("L+ feedback RNG is outside the original bound.");
                    input.Shared.SetAnswerChoice(draw<=first ? (byte)1 : draw<first+second ? (byte)2 : (byte)0);
                    return;
                case 14: case 15: case 16: case 17: case 22:
                    if(input.TimeTools==null || !input.TimeTools.TryApplyFeedback(type,value,input.Clock()))
                        throw Missing("actual alarm/timer feedback owner");
                    return;
                case 34: (input.SetInteractionStarted ?? throw Missing("Context+48 writer"))(input.Clock()); return;
                case 35: (input.SetInteractionStarted ?? throw Missing("Context+48 writer"))(null); return;
                case 36:
                    var appearance=Appearance();
                    if(!appearance.style_263.HasValue)throw Missing("Appearance+263 style");
                    //4254f8 rejects signed-negative/out-of-range style as uint.
                    var style=appearance.style_263.Value;
                    if(style<0 || style>=3)return;
                    var old=style==0 ? appearance.style_score_265 : style==1 ? appearance.style_score_266 : appearance.style_score_267;
                    if(!old.HasValue)throw Missing("Appearance+265..267 style score");
                    var next=(byte)Math.Max(0,Math.Min(128,old.Value+value));
                    if(style==0)appearance.style_score_265=next;else if(style==1)appearance.style_score_266=next;else appearance.style_score_267=next;
                    return;
                case 37:
                    var hair=Appearance();
                    hair.CommitHairPreference(hair.hair_210,hair.hair_212,true); return;
                case 38:
                    var clear=Appearance();
                    var index=HairIndex(clear);
                    clear.hair_preferences_215[index]=0;return;
                case 39: (input.AddResponseCount ?? throw Missing("Context+5d writer"))(unchecked((sbyte)value)); return;
                case 52: (input.SetLastInteraction ?? throw Missing("Context+50 writer"))(input.Clock());return;
                case 53: (input.ClearResponseCount ?? throw Missing("Context+5d writer"))();return;
                case 59: (input.SetFeedbackKind ?? throw Missing("Context+5b writer"))(unchecked((byte)value));return;
                //The keyword owner's own+58/+59,+118/+11c are committed by
                //CompletePlayback after this callback, preserving row order.
                case 31: case 55: case 56: case 60: case 61:return;
                default:
                    if(input.Shared.TryApplyFeedback(type,value))return;
                    throw new NotSupportedException("Original L+ feedback type has no restored writer: "+type);
            }
        }
        private LovePlusLoverModeState Lover()=>input.Lover?.IsActive==true ? input.Lover :
            throw Missing("actual active Lover relationship");
        private LovePlusLoverAppearanceState Appearance()=>Lover().Appearance ?? throw Missing("actual Lover+98 appearance");
        private static int HairIndex(LovePlusLoverAppearanceState appearance)
        {
            if(appearance.hair_210<0 || appearance.hair_210>=3 || appearance.hair_212<0 || appearance.hair_212>=24)
                throw Missing("safe original hair preference indices");
            if(appearance.hair_preferences_215?.Length!=72)throw Missing("Appearance+215 hair preferences");
            return appearance.hair_210*24+appearance.hair_212;
        }
        private static NotSupportedException Missing(string owner)=>new("L+ feedback requires "+owner+".");
    }
}
