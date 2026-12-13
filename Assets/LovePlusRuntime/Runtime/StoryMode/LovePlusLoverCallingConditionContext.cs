using System;

namespace LovePlus.Scenario
{
    /// <summary>Calling-date ScriptProcess3f1d9c snapshot with the live
    /// background selector and per-girl conversation query bytes.</summary>
    public sealed class LovePlusLoverCallingConditionContext
    {
        private readonly ScenarioGameState state;
        private readonly ILovePlusLoverDreamConditionInput input;
        private readonly LovePlusLoverDreamConditionContext common;
        private readonly Func<int> background;
        private readonly DateTime clock;
        private readonly LovePlusPlayerProfile profile;
        private readonly LovePlusLoverModeState lover;
        private static readonly uint[][] ConversationFlags =
        {
            new uint[] { 0x01000018,0x0200001a,0x03000017 },
            new uint[] { 0x01000019,0x0200001b,0x03000018 }
        };
        public LovePlusLoverCallingConditionContext(ScenarioGameState state, ILovePlusLoverDreamConditionInput input, Func<int> background, DateTime clock, LovePlusPlayerProfile profile, LovePlusLoverModeState lover = null)
        {
            this.state=state ?? throw new ArgumentNullException(nameof(state));
            this.input=input;
            common=new LovePlusLoverDreamConditionContext(state,input);
            this.background=background ?? throw new ArgumentNullException(nameof(background));
            this.clock=clock;this.profile=profile;this.lover=lover;
        }
        public bool Evaluate(LovePlusFriendConditionPredicate predicate) => Evaluate(predicate.Selector,predicate.Argument,predicate.AuxiliaryArgument,predicate.Operand);
        public bool Evaluate(short selector,uint argument,uint auxiliary,short operand)
        {
            if(selector==275)
            {
                uint total=0;for(uint i=0;i<5;i++)total+=state.ReadU8Flag(0x0400020a+i);
                return Compare(total,argument,operand); //726274, full uint sum.
            }
            if(selector>=74 && selector<=76)
            {
                //268f5c selects the active or suspended Lover only; operands
                //are ignored and726ba8 returns the signed flag directly.
                if(lover == null) throw new InvalidOperationException("Calling Lover condition owner is unavailable.");
                if(!lover.HasNativeRecord || lover.GirlId != argument) return false;
                var flags=lover.FashionRelationship?.flags_84;
                if(flags?.Length!=20) throw new InvalidOperationException("Original Lover+84 flags are unavailable.");
                return flags[selector==74?4:selector==75?1:0]!=0;
            }
            if(selector==89)
            {
                var ability=new LovePlusPlayerAbilityState(state);
                var sum=0;for(var i=0;i<4;i++)sum+=unchecked((short)ability.Get(i));
                return Compare(unchecked((short)(sum>>2)),unchecked((short)argument),operand);
            }
            if(selector==9) return BackgroundMatches(background(),argument)!=(operand!=0); //729a88/362d04
            if(selector==226 || selector==227)
            {
                var value=auxiliary<3?state.ReadU8Flag(ConversationFlags[selector-226][auxiliary]):0;
                return Compare(value,unchecked((byte)argument),operand); //726288 ->78b52c
            }
            if(selector==228) return Compare(state.ReadU8Flag(0x04000815),unchecked((byte)argument),operand);
            if(selector==229)
            {
                var flags=new uint[]{0x0100001a,0x0200001c,0x03000019};
                return Compare(auxiliary<3?state.ReadU8Flag(flags[auxiliary]):0,unchecked((byte)argument),operand);
            }
            if(selector==133 || selector==134)
            {
                //7c9020 is the three-girl native A/B/O table (0,1,2).
                if (selector == 133 && auxiliary >= 3)
                    throw new ArgumentOutOfRangeException(nameof(auxiliary));
                var blood = selector == 133 ? auxiliary :
                    (uint)(LovePlusLocalWebPages.NativeBloodType(profile?.BloodType ??
                        throw new InvalidOperationException("Player blood type is unavailable.")) ??
                        throw new InvalidOperationException("Native player blood type is unavailable."));
                return Compare(DailyBloodRank(clock,blood),argument,operand); //40b7c0/4b0164/78b5a8
            }
            try { return common.Evaluate(selector,argument,auxiliary,operand); }
            catch(NotSupportedException error)
            { throw new NotSupportedException("Calling condition " + selector + "(" + argument + "," + auxiliary + "," + operand + "): " + error.Message,error); }
        }
        public static bool BackgroundMatches(int background,uint argument)
        {
            switch(argument)
            {
                case 0:return background==11078;case 1:return background==11079;
                case 2:return background==11080;case 3:return background==11081;
                case 4:return background==11080||background==11081;case 5:return background==11082;
                case 6:return background==11085;case 7:return background==11086;
                case 8:return background==11085||background==11086;case 9:return background==11087;
                case 10:return background==11088;case 11:return background==11087||background==11088;
                case 12:return background==11089;case 13:return background==11090;case 14:return background==11091;
                default:return false;
            }
        }
        public static uint DailyBloodRank(DateTime date,uint bloodType)
        {
            var rng=new ScenarioGameState();
            rng.BindRandomStream(new ScenarioRandomStream(unchecked((uint)(date.Year*365+date.Month*30+date.Day))));
            var values=new uint[]{0,1,2,3};
            for(var i=0;i<4;i++)
            {
                var index=i+(int)rng.NextRandom((uint)(4-i));
                var value=values[i];values[i]=values[index];values[index]=value;
            }
            for(var i=0;i<4;i++)if(values[i]==bloodType)return (uint)(4-i);
            return 0;
        }
        private static bool Compare(long actual,long expected,short operand)
        {
            switch(operand){case 0:return actual==expected;case 1:return actual!=expected;case 2:return actual>=expected;
                case 3:return actual<=expected;case 4:return actual>expected;case 5:return actual<expected;default:return false;}
        }
    }
}
