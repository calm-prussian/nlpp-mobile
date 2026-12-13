using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Retail cooking queries and records. Flag banks, shared RNG,
    /// relationship and ItemMaster belong to the actual script transaction.</summary>
    public static partial class LovePlusFoodProgressionCommands
    {
        public sealed class Inputs
        {
            public LovePlusSharedFlagCommands.Inputs Flags;
            public Func<int?> Month, Day;
            public Func<int> EffectiveBackground;
            public Func<uint, uint> NextRandom;
            public bool? RelationshipPresent;
            public int? RelationshipMode;
            public uint? Girl;
            //Explicit result of7291c0, only for existing isolated components.
            public Func<uint> ComponentGirl;
            public bool DebugCookingOverride;
            public bool? ItemMasterPresent;
            public Func<int, bool?> CategoryPresent;
            public LovePlusLoverItemInventory Inventory;
            public Action Validate;
        }

        private sealed class Binding
        {
            public Inputs Input;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public DateTime? Clock;
            public Action Validate;
        }
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();
        private static readonly uint[] ids =
            { 871, 872, 879, 880, 881, 882, 883, 884, 885, 886, 899, 900, 901, 915, 916, 917, 918, 919, 920, 923, 924, 930 };
        public static IReadOnlyList<uint> Ids => ids;

        public static void Bind(ScenarioRuntime runtime, Inputs input)
        {
            if (runtime == null || input == null) throw new ArgumentNullException();
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding { Input = input, State = runtime.GameState,
                Process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process,
                Stage = runtime.LoverDateStageContext, Clock = runtime.ScriptInputClock });
        }

        //Seal the final host lifetime without replacing its archive wrappers or
        //capturing a second copy of the actual Process's independent owners.
        public static void BindProcess(ScenarioRuntime runtime, Action validate = null)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding { State = runtime.GameState,
                Process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process,
                Stage = runtime.LoverDateStageContext, Clock = runtime.ScriptInputClock, Validate = validate });
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var id in ids) commands.Register(id, Execute, replace: true);
        }

        public static ScenarioCommandResult Execute(NativeCommandContext c)
        {
            if (c == null) throw new ArgumentNullException(nameof(c));
            if (!HasArity(c)) return Done((uint)c.Arguments.Count);
            if (c.Operation.function_id == 871 || c.Operation.function_id == 872)
                return LovePlusLoverFoodMenuCatalog.ExecuteQuery(c);
            if (!bindings.TryGetValue(c.Runtime, out var binding))
                return Execute(c, c.Operation.function_id == 915 ? null : FromRuntime(c));
            if (!ReferenceEquals(binding.State, c.GameState) ||
                !ReferenceEquals(binding.Process, c.Runtime.LoverScriptProcess ?? c.Runtime.LoverDateStageContext?.Process) ||
                !ReferenceEquals(binding.Stage, c.Runtime.LoverDateStageContext) || binding.Stage?.IsDisposed == true ||
                binding.Clock != c.Runtime.ScriptInputClock)
                throw new InvalidOperationException("Cooking commands belong to a retired or replaced Process.");
            binding.Validate?.Invoke();
            return Execute(c, binding.Input ?? (c.Operation.function_id == 915 ? null : FromRuntime(c)));
        }

        public static ScenarioCommandResult Execute(NativeCommandContext c, Inputs input)
        {
            if (c == null) throw new ArgumentNullException(nameof(c));
            var argc = (uint)c.Arguments.Count;
            if (!HasArity(c)) return Done(argc);
            var native = c.Operation.function_id;
            if (native == 871 || native == 872) return LovePlusLoverFoodMenuCatalog.ExecuteQuery(c);
            input?.Validate?.Invoke();
            //260cf0 only reads the immutable food table. It needs no Process,
            //Flags, Date or FoodDraw, even when those owners are absent.
            if (native == 915)
            {
                input?.Flags?.Validate?.Invoke();
                return Done(LovePlusLoverFoodRecord.RecipeQuery(null, 915, 1, c.RequireLastArgument(), 0));
            }
            var flags = input?.Flags ?? throw Unknown("actual Process/flag inputs");
            flags.Validate?.Invoke();
            if (!flags.ProcessPresent)
            {
                if (native == 879) return Done(argc);
                if (native == 930) return Done(1);
                throw Unknown("required Process (original unsafe input)");
            }
            if (flags.Replay == 1 && (native == 879 || native == 880 || native == 881 || native == 882 || native == 883 || native == 884 ||
                native == 885 || native == 886 || native == 899 || native == 900 || native == 901 || native == 916)) return Done(argc);
            var first = argc == 0 ? 0u : c.RequireLastArgument();
            var second = argc < 2 ? 0u : c.RequireArgument(c.Arguments.Count - 2);
            switch (native)
            {
                case 879:
                    if (!Present(flags.BitOwnerPresent, "Bit") || !Present(flags.U8OwnerPresent, "U8")) return Done(argc);
                    var bits = Owner(flags.BitState, "Bit");
                    var bytes = Owner(flags.U8State, "U8");
                    var tag24 = LovePlusLoverFoodRecord.HasTag(second, 24);
                    //Missing TIME here is an original unsafe input, unlike880.
                    //Reject before partial writes instead of inventing a no-op.
                    var mealTime = tag24 ? RequiredTime(flags) : null;
                    var mealDay = tag24 ? ProgressDay(flags) : 0u;
                    var mealMonth = Byte(input.Month, "Process+54");
                    var mealDate = Byte(input.Day, "Process+55");
                    var background = input.EffectiveBackground?.Invoke() ?? throw Unknown("Process25e/25c background");
                    LovePlusLoverFoodRecord.Record(bits, bytes, mealTime, bound => Random(input)(bound), first, second,
                        mealMonth, mealDate, unchecked((short)background), mealDay);
                    return Done(argc);
                case 880:
                    if (!Present(flags.TimeOwnerPresent, "TIME")) return Done(argc);
                    var dinnerTime = Owner(flags.TimeState, "TIME");
                    LovePlusFriendTimeFlags.SetDeadline(dinnerTime, 0x04000013, unchecked(ProgressDay(flags) + 30), 5, 0);
                    return Done(argc);
                case 881:
                    if (flags.BitOwnerPresent == false || flags.U8OwnerPresent == false) return Done(argc);
                    if (!Present(flags.BitOwnerPresent, "Bit") || !Present(flags.U8OwnerPresent, "U8")) return Done(argc);
                    var recipeBits = Owner(flags.BitState, "Bit");
                    var recipeBytes = Owner(flags.U8State, "U8");
                    var recipeFlag = unchecked(first + 0x0400004eu);
                    if (LovePlusSharedFlagCommands.ContainsBitFlag(recipeFlag) && recipeBits.ReadBitFlag(recipeFlag) != 0)
                        return Done(argc);
                    var recipeMonth = Byte(input.Month, "Process+54");
                    var recipeDate = Byte(input.Day, "Process+55");
                    LovePlusLoverFoodRecord.AwardRecipe(recipeBits, recipeBytes, first, recipeMonth, recipeDate);
                    return Done(argc);
                case 882:
                    var teasingBytes = RequiredBytes(flags);
                    teasingBytes.WriteU8Flag(0x04000816, Math.Min(255u, teasingBytes.ReadU8Flag(0x04000816) + 1));
                    teasingBytes.WriteU8Flag(0x04000817, 1);
                    teasingBytes.WriteU8Flag(0x04000818, 1);
                    return Done(argc);
                case 883:
                    if (!Present(flags.BitOwnerPresent, "Bit") || !Present(flags.U8OwnerPresent, "U8")) return Done(argc);
                    LovePlusLoverFoodRecord.RecordFeeding(Owner(flags.BitState, "Bit"), Owner(flags.U8State, "U8"), first != 0, second != 0);
                    return Done(argc);
                case 884:
                    var main = (first & 0xfffff) >> 14;
                    var advanced = main + 180 > 185;
                    var obentoTime = advanced ? RequiredTime(flags) : null;
                    var obentoBytes = RequiredBytes(flags);
                    //The original seven-bit comparison against0xf7 is never
                    //true:884 does not require a Bit owner for actual writes.
                    LovePlusLoverFoodRecord.RecordObento(null, obentoBytes, obentoTime, first,
                        advanced ? ProgressDay(flags) : 0u);
                    return Done(argc);
                case 885:
                    var recipe = LovePlusLoverFoodRecord.Recipe(first);
                    if (recipe <= 0 || recipe >= 135) return Done(argc);
                    if (!Present(flags.BitOwnerPresent, "Bit") || !Present(flags.U8OwnerPresent, "U8")) return Done(argc);
                    LovePlusLoverFoodRecord.RecordHomeCooking(Owner(flags.BitState, "Bit"), Owner(flags.U8State, "U8"),
                        first, second, unchecked((byte)c.RequireArgument(0)), Byte(input.Month, "Process+54"), Byte(input.Day, "Process+55"));
                    return Done(argc);
                case 886:
                    //The out-of-range arithmetic remains the original full
                    //word/bank test, not an invented403..417-only filter.
                    if (unchecked(first - 388) > 14 && !LovePlusFriendByteFlagTable.Contains(unchecked(first + 0x03ffffa9)))
                        return Done(argc);
                    LovePlusLoverFoodSession.ApplyFoodItem(RequiredBytes(flags), first);
                    return Done(argc);
                case 899:
                case 900:
                case 901:
                    var genre = native == 901 ? first : LovePlusLoverFoodRecord.FoodGenre(first);
                    if (genre >= 5) return Done(argc);
                    LovePlusLoverFoodRecord.AddSkillByGenre(RequiredBytes(flags), genre, unchecked((int)second));
                    return Done(argc);
                case 916:
                    if (!Present(flags.U8OwnerPresent, "U8")) return Done(100);
                    var dateBytes = Owner(flags.U8State, "U8");
                    return Done(LovePlusLoverFoodSession.QueryRecordedMealDate(
                        SignedByte(input.Month, "Process+54"), SignedByte(input.Day, "Process+55"),
                        (int)dateBytes.ReadU8Flag(0x0400022f), (int)dateBytes.ReadU8Flag(0x04000230)));
                case 917:
                    var flag = unchecked(0x0400020a + first);
                    return Done(LovePlusFriendByteFlagTable.Contains(flag) ? RequiredBytes(flags).ReadU8Flag(flag) : 0u);
                case 918:
                    return Done((uint)Rating(input, first));
                case 919:
                    if (!Present(flags.BitOwnerPresent, "Bit")) throw Unknown("required recipe Bit owner (original unsafe input)");
                    return Done(LovePlusLoverFoodRecord.RecipeQuery(Owner(flags.BitState, "Bit"), 919, 2, first, second,
                        bound => Random(input)(bound)));
                case 920:
                    if (!Present(input.ItemMasterPresent, "ItemMaster")) return Done(0);
                    return Done(LovePlusLoverFoodManagerData.HasUpgradedDish(first,
                        input.Inventory ?? throw Unknown("actual ItemMaster inventory"), category =>
                        {
                            if (!Present(input.CategoryPresent?.Invoke(category), "ItemMaster category" + category))
                                throw Unknown("required ItemMaster child (original unsafe input)");
                        }) ? 1u : 0u);
                case 923:
                case 924:
                    var foodGenre = native == 923 ? LovePlusLoverFoodRecord.FoodGenre(first) :
                        LovePlusLoverFoodRecord.ElementGenre(unchecked(second + (first == 0 ? 199u : 180u)));
                    var rating = Rating(input, foodGenre, native == 924 ? (uint?)1u : null);
                    var draw = Random(input)(10000);
                    var good = rating == 0 ? 1000u : rating == 2 ? 5000u : 8000u;
                    var middle = rating == 0 ? 4000u : rating == 2 ? 8000u : 9500u;
                    return Done(draw < good ? 2u : draw < middle ? 1u : 0u);
                case 930:
                    return Done(LovePlusLoverFoodRecord.SelectBreakfast(c.GameState, argc == 0 ? uint.MaxValue : first,
                        SignedByte(input.Month, "Process+54"), Random(input)));
                default: throw new ArgumentOutOfRangeException(nameof(c));
            }
        }

        private static int Rating(Inputs input, uint genre, uint? fixedGirl = null)
        {
            if (input.DebugCookingOverride) return 5;
            var girl = fixedGirl ?? CookingGirl(input);
            return LovePlusLoverFoodSession.CookingRating(RequiredBytes(input.Flags), girl, unchecked((int)genre), false);
        }
        private static uint CookingGirl(Inputs input)
        {
            if (input.ComponentGirl != null) return input.ComponentGirl();
            var mode = input.Flags.ContextMode ?? throw Unknown("Process+e4");
            if (unchecked((sbyte)mode) != 0 || !Present(input.RelationshipPresent, "relationship")) return uint.MaxValue;
            if (!input.RelationshipMode.HasValue) throw Unknown("relationship mode");
            return input.RelationshipMode.Value == 2 ? input.Girl ?? throw Unknown("relationship girl") : uint.MaxValue;
        }
        private static uint ProgressDay(LovePlusSharedFlagCommands.Inputs flags) =>
            Present(flags.PlayerPresent, "statistics") ? flags.PlayerDayCounter?.Invoke() ?? throw Unknown("statistics+24 progress") : 0u;
        private static ScenarioGameState RequiredBytes(LovePlusSharedFlagCommands.Inputs flags) =>
            Present(flags.U8OwnerPresent, "U8") ? Owner(flags.U8State, "U8") : throw Unknown("required U8 owner (original unsafe input)");
        private static ScenarioGameState RequiredTime(LovePlusSharedFlagCommands.Inputs flags) =>
            Present(flags.TimeOwnerPresent, "TIME") ? Owner(flags.TimeState, "TIME") : throw Unknown("required TIME owner (original unsafe input)");
        private static ScenarioGameState Owner(ScenarioGameState value, string name) => value ?? throw Unknown(name + " storage");
        private static bool Present(bool? value, string name) => value ?? throw Unknown(name + " presence");
        private static byte Byte(Func<int?> read, string name)
        {
            var value = read?.Invoke() ?? throw Unknown(name);
            if (value < -128 || value > 255) throw Unknown(name + " byte range");
            return unchecked((byte)value);
        }
        private static int SignedByte(Func<int?> read, string name) => unchecked((sbyte)Byte(read, name));
        private static Func<uint, uint> Random(Inputs input) => input.NextRandom ?? throw Unknown("shared Process RNG");
        private static bool HasArity(NativeCommandContext c)
        {
            switch (c.Operation.function_id)
            {
                case 880: case 916: case 930: return true;
                case 882: return c.Arguments.Count == 0;
                case 871: case 872: case 879: case 883: case 899: case 900: case 901: case 919: case 924: return c.Arguments.Count == 2;
                case 884: case 885: return c.Arguments.Count == 3;
                case 881: case 886: case 915: case 917: case 918: case 920: case 923: return c.Arguments.Count == 1;
                default: throw new ArgumentOutOfRangeException(nameof(c));
            }
        }
        private static NotSupportedException Unknown(string field) => new("Cooking command has no observed " + field + ".");
        private static ScenarioCommandResult Done(uint value) => ScenarioCommandResult.Completed(value);
    }
}
