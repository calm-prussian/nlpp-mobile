using System;

namespace LovePlus.Scenario
{
    /// <summary>Retail4061ec feature predicates for L+ type0. Offsets refer to
    /// the real backend:40625c copies the raw3f1d9c context at backend+4.
    /// No temporary Date or inventory owner is constructed for a query.</summary>
    public sealed class LovePlusLplusFeatureConditions
    {
        public sealed class Inputs
        {
            public ScenarioGameState State;
            public LovePlusLoverModeState Lover;
            public LovePlusProgressionState Progression;
            public LovePlusLoverCalendar Calendar;
            public Func<DateTime> Clock;
            //Observed Process+5c. The Home context initializes this once;
            //1f875c refreshes the query clock, but does not reroll weather.
            public Func<uint> Weather;
            public Func<short> RawBackground;
            public bool? CookingDebugOverride;
            public bool? StatisticsPresent;
            public bool? RelationshipPresent;
            public bool? ItemMasterPresent, Category6Present;
            public LovePlusLoverItemInventory Inventory;
            public Func<bool?> CurrentBodyDescriptorPresent;
            public Func<LovePlusLplusBodyDescriptor> CurrentBodyDescriptor;
            public LovePlusFashionDocument Fashion;
            //Observed output of original3ae3b4/3ad18c. Absent global Date
            //produces -1/5 respectively, not a synthetic DatePlaySession.
            public Func<short> SelectedDateMap;
            public Func<uint> DateType;
            //A supplied reader returning null is an observed missing+128 task.
            //A missing reader is unobserved and is rejected when required.
            public Func<LovePlusLoverFreeTimeTaskState> FreeTimeTask;
            //Optional observed native descriptor boundary for a host which
            //already retains all39 original bytes (including its three slots).
            public Func<byte[]> NativeFreeTimeDescriptor;
            public Action Validate;
        }
        private readonly Inputs input;
        private readonly LovePlusLoverStatisticsState statistics;
        private static readonly byte[] PermissionIndices={0,2,4,5,6,7,8,9,10,11,12,13,14,15};
        public LovePlusLplusFeatureConditions(Inputs input)
        {
            this.input=input ?? throw new ArgumentNullException(nameof(input));
            if(input.State==null || input.Clock==null)throw new ArgumentException("Actual L+ State and captured query clock required.");
            statistics=new LovePlusLoverStatisticsState(input.State);
        }
        public bool TryEvaluate(LovePlusFriendConditionPredicate predicate,out bool result)
        {
            if(predicate==null)throw new ArgumentNullException(nameof(predicate));
            return TryEvaluate(predicate.Selector,predicate.Argument,predicate.AuxiliaryArgument,predicate.Operand,out result);
        }
        public bool TryEvaluate(short selector,uint argument,uint auxiliary,short operand,out bool result)
        {
            input.Validate?.Invoke();
            switch(selector)
            {
                case 49:
                    if(!(input.Calendar ?? throw Missing("actual Today calendar")).TryEvaluateUpcoming(
                        input.Clock(),argument,30,operand,out result,useFiveAmBoundary:false,preserveAnniversaryTime:true))
                        throw Missing("original calendar descriptor/event "+argument);
                    return true;
                case 55:
                    var weather=(input.Weather ?? throw Missing("Process+5c weather snapshot"))();
                    result=(argument==4 ? weather==0||weather==1 : argument==5 ? weather==2||weather==3 : weather==argument)!=(operand!=0);
                    return true;
                case 62: case 63: case 64: case 65: case 66: case 67:
                    uint personality=4;
                    if(Present(input.RelationshipPresent,"Process+74 relationship"))
                    {
                        var progression=input.Progression ?? throw Missing("actual three-girl relationship bank");
                        var reader=new LovePlusLoverDreamProgressionInput(progression,input.Clock());
                        if(!reader.TryRead(LovePlusLoverDreamField.RelationshipType,selector<65 ? selector-62 : selector-65,out var observed))
                            throw Missing("original268d84 relationship type");
                        personality=unchecked((uint)observed);
                    }
                    uint kind=selector<65 ? (personality==0||personality==2 ? 0u : 1u) : (personality<2 ? 1u : 0u);
                    result=(argument==kind)!=(operand!=0);return true;
                case 80:
                    var hasBody=input.CurrentBodyDescriptorPresent?.Invoke() ?? throw Missing("actual backend+64 body-descriptor presence");
                    var changed=false;
                    if(hasBody)
                    {
                        var body=(input.CurrentBodyDescriptor ?? throw Missing("actual model body descriptor"))();
                        changed=LovePlusLplusBodyRules.ResolveOuterBody(input.Fashion,body.Body,body.Variant,auxiliary)!=body.Body;
                    }
                    result=(argument==0 ? !changed : changed)!=(operand!=0);return true;
                case 153:
                    if(!Present(input.StatisticsPresent,"Process+90 statistics")){result=false;return true;}
                    if(!statistics.TryReadLatestDateResult(out var evaluation))throw Missing("Statistics+b0 latest date evaluation");
                    if(evaluation<3){result=false;return true;}
                    if(!statistics.TryReadLatestDateClock(out var date))throw Missing("Statistics+90 latest date clock");
                    var last=new DateTime(checked((int)date.year),date.month,date.day,date.hour,date.minute,date.second,date.millisecond);
                    //7336a0 truncates signed hours. A future stored date also
                    //passes this original <24 test; no lower bound is added.
                    result=(long)(input.Clock()-last).TotalHours<24;return true;
                case 161:
                    result=LovePlusLoverDateLocationConditionRules.MatchesSelectedMap(
                        (input.SelectedDateMap ?? throw Missing("global Date selected-map observation"))(),argument);return true;
                case 163:
                    var type=(input.DateType ?? throw Missing("global Date context type observation"))();
                    result=(argument switch {0=>type==0,1=>type==1,2=>type==2,3=>type==1||type==2,4=>type==3,_=>type==argument}) != (operand!=0);
                    return true;
                case 164:
                    var descriptor=FreeTimeDescriptor();var mode=descriptor==null ? 13 : unchecked((sbyte)descriptor[4]);
                    result=(argument switch {0=>mode==0,1=>mode==1,2=>mode==2,3=>mode==3,4=>mode==4,5=>mode==5,6=>mode==6,7=>mode==7,8=>mode==8,9=>mode==11||mode==12,14=>mode==1||mode==2,15=>mode==5||mode==6,_=>false}) != (operand!=0);
                    return true;
                case 175:
                    if(argument>=14){result=false;return true;}
                    var flags=FreeTimeDescriptor();
                    result=flags!=null && unchecked((sbyte)flags[5+PermissionIndices[argument]])!=0;return true;
                case 176:
                    if(argument>=27){result=false;return true;}
                    var slots=FreeTimeDescriptor();
                    result=slots!=null && (BitConverter.ToUInt32(slots,0x18)==argument || BitConverter.ToUInt32(slots,0x1c)==argument || BitConverter.ToUInt32(slots,0x20)==argument);return true;
                case 177:
                    var hunger=FreeTimeDescriptor();
                    result=hunger!=null && Compare(BitConverter.ToInt16(hunger,0x24),unchecked((short)argument),operand);return true;
                case 178:
                    result=argument>3 || input.State.ReadBitFlag(0x040005fe+argument)!=0;return true;
                case 179:
                    var raw=(input.RawBackground ?? throw Missing("global background raw identity"))();
                    var spot=LovePlusNativeResolvedBackground.Normalize(raw);
                    var map=LovePlusMapBackgroundRules.MainMap(unchecked((uint)spot));
                    result=LovePlusLoverDateLunchBoxMap.Background(unchecked((uint)map))!=-1;return true;
                case 184:
                    var counter=0;
                    if(Present(input.RelationshipPresent,"Process+74 relationship"))
                    {
                        if(input.Lover?.HasNativeRecord!=true)throw Missing("actual Lover record");
                        counter=input.Lover.DaysSinceCounterReset ?? throw Missing("Lover statistics+0c counter");
                    }
                    result=Compare(counter,unchecked((int)argument),operand);return true;
                case 192:result=(argument==0)!=(operand!=0);return true;
                case 212:
                    var background=(input.RawBackground ?? throw Missing("global background raw identity"))();
                    var flag=LovePlusLplusFeatureConditionRows.BackgroundFlag(LovePlusNativeResolvedBackground.Normalize(background));
                    result=(argument==1 ? flag : !flag)!=(operand==1);return true;
                case 213:result=false;return true; //Original discards78b5a8's result.
                case 232:result=RecentGivenGift(argument,operand);return true;
                case 254:
                    if(argument>=5)throw Missing("safe native cooking genre");
                    var debug=input.CookingDebugOverride ?? throw Missing("SystemRoot+c0 cooking override");
                    if(input.Lover?.HasNativeRecord!=true)throw Missing("actual profile-selected girl");
                    result=Compare(LovePlusLoverFoodSession.CookingRating(input.State,(uint)input.Lover.GirlId,(int)argument,debug),unchecked((int)auxiliary),operand);return true;
                case 255:result=Compare(RecentMealCount(),unchecked((int)argument),operand);return true;
                case 256:
                    var now=input.Clock();
                    result=Compare(LovePlusLoverFoodSession.QueryRecordedMealDate(now.Month,now.Day,
                        (int)input.State.ReadU8Flag(0x0400022f),(int)input.State.ReadU8Flag(0x04000230)),unchecked((int)argument),operand);return true;
                default:result=false;return false;
            }
        }
        private byte[] FreeTimeDescriptor()
        {
            if(input.NativeFreeTimeDescriptor!=null)
            {
                var descriptor=input.NativeFreeTimeDescriptor();
                if(descriptor!=null && descriptor.Length!=0x27)throw new FormatException("Original FreeTime descriptor must contain39 bytes.");
                return descriptor;
            }
            var task=(input.FreeTimeTask ?? throw Missing("actual Process+128 observation"))();
            if(task==null)return null;
            if(task.IsRetired)throw new InvalidOperationException("L+ condition reads a retired FreeTime task.");
            if(task.Request!=null)return task.Request.CaptureNativeDescriptor();
            //3b5cfc's actual idle constructor, used before any request is set.
            var bytes=new byte[0x27];for(var i=0;i<4;i++)bytes[i]=255;
            bytes[0x18]=bytes[0x1c]=bytes[0x20]=28;bytes[0x26]=1;return bytes;
        }
        private int RecentMealCount()
        {
            var now=input.Clock();var current=now.Month*31+now.Day;var count=0;
            for(var i=0;i<20;i++)
            {
                var month=(int)input.State.ReadU8Flag(0x0400019b+(uint)i*2);var day=(int)input.State.ReadU8Flag(0x0400019c+(uint)i*2);
                if(month==0 || day==0)break;
                var previous=month*31+day;var distance=Math.Abs(current-previous);
                if(distance>=186)distance=372-distance;
                if(current<previous)distance=-distance;
                //264070 clamps signed distance to[-100,100], then only>31
                //stops. Future records retain the original asymmetric result.
                if(Math.Max(-100,Math.Min(100,distance))>31)break;
                count++;
            }
            return count;
        }
        private bool RecentGivenGift(uint argument,short operand)
        {
            if(!Present(input.ItemMasterPresent,"Process+84 ItemMaster") || !Present(input.Category6Present,"ItemMaster+24"))return false;
            var inventory=input.Inventory ?? throw Missing("actual ItemMaster category6 inventory");
            DateTime? latest=null;
            for(var i=0;i<513;i++)
            {
                if(!inventory.TryReadSecondaryOwned(i,out var given))throw Missing("secondary gift ownership "+i);
                if(!given)continue;
                if(!inventory.TryReadStatus(i,out var status))throw Missing("gift status "+i);
                if(status<6 || status>12)continue;
                if(!inventory.TryReadGivenDate(i,out var date))throw Missing("given gift date "+i);
                if(date.HasValue && (!latest.HasValue || date.Value>latest.Value))latest=date;
            }
            return latest.HasValue && Compare((input.Clock().Date-latest.Value).Days,argument,operand);
        }
        private static bool Present(bool? value,string owner)=>value ?? throw Missing(owner+" presence");
        private static bool Compare(long actual,long expected,short operand)=>operand switch
        {0=>actual==expected,1=>actual!=expected,2=>actual>=expected,3=>actual<=expected,4=>actual>expected,5=>actual<expected,_=>false};
        private static NotSupportedException Missing(string field)=>new("L+ feature condition requires "+field+".");
    }
}
