using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    public sealed class LovePlusFashionItemMaskState
    {
        private readonly byte[] girls = new byte[3];

        public byte Read(uint girl) => girl < girls.Length ? girls[girl] : (byte)0;

        internal void Update(uint girl, uint bits, bool clear)
        {
            if (girl < girls.Length)
                girls[girl] = clear ? (byte)0 : unchecked((byte)(girls[girl] | bits));
        }
    }

    public static class LovePlusFashionDisplayCommands
    {
        public sealed class Owner
        {
            public LovePlusShoppingSwimwear.Cache Cache;
            public Func<LovePlusLoverAppearanceState> AcquireAppearance;
            public Action<int, short, byte> ApplyClothing;
            public Action<short, int, int> ApplyHair;
            public Action<DateTime> ApplySchoolFallback;
        }

        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public Func<uint> CurrentGirl;
            public Func<DateTime> Clock;
            public Func<uint, Owner> AcquireOwner;
            public LovePlusFashionItemMaskState ItemMask;
            public Action<byte, uint> Coordinate;
            public Action Validate;
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, Inputs> bindings =
            new ConditionalWeakTable<ScenarioRuntime, Inputs>();
        private static readonly ConditionalWeakTable<object, LovePlusFashionItemMaskState> itemMasks = new();

        public static LovePlusFashionItemMaskState ItemMaskForManager(object manager) => manager == null ? null :
            itemMasks.GetValue(manager, _ => new LovePlusFashionItemMaskState());

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            bindings.Remove(runtime); bindings.Add(runtime, inputs);
        }

        private static LovePlusFashionItemMaskState ItemMaskForProcess(ScenarioRuntime runtime)
        {
            if (!bindings.TryGetValue(runtime, out var input))
                return ItemMaskForManager(LovePlusScriptProcessCommands.GetProcess(runtime));
            input.Validate?.Invoke();
            return input.ProcessPresent ? input.ItemMask : null;
        }

        public static byte ReadSpecialItemMask(ScenarioRuntime runtime, uint girl) =>
            girl < 3 ? ItemMaskForProcess(runtime)?.Read(girl) ?? 0 : (byte)0;

        internal static ScenarioCommandResult ExecuteItemMask(NativeCommandContext command)
        {
            var count = command.Arguments.Count;
            var write = command.Operation.function_id == 952;
            if (count < (write ? 2 : 1)) return ScenarioCommandResult.Completed(write ? (uint)count : 0);

            //3f7890/3f78e8 use the last pushed girl, and an optional full-word
            //enable. Clearing resets the entire Fashion+5e byte.
            var girl = command.RequireLastArgument();
            if (!write) return ScenarioCommandResult.Completed(ReadSpecialItemMask(command.Runtime, girl));
            if (girl < 3)
            {
                var bits = command.RequireArgument(count - 2);
                var clear = count >= 3 && command.RequireArgument(count - 3) == 0;
                ItemMaskForProcess(command.Runtime)?.Update(girl, bits, clear);
            }
            return ScenarioCommandResult.Completed((uint)count);
        }

        public static bool TryReadCoordinate(NativeCommandContext command, out byte kind, out uint girl)
        {
            kind = 0;
            girl = uint.MaxValue;
            var count = command.Arguments.Count;
            if (count < 2 || LovePlusScriptProcessCommands.GetProcess(command.Runtime) == null) return false;
            kind = unchecked((byte)command.RequireArgument(count - 2));
            girl = command.RequireLastArgument();
            return true;
        }

        internal static ScenarioCommandResult ExecuteCoordinate(NativeCommandContext command, IScenarioFashionSink fashion)
        {
            if (TryReadCoordinate(command, out var kind, out var girl) && girl < 3)
            {
                if (bindings.TryGetValue(command.Runtime, out var input))
                {
                    input.Validate?.Invoke();
                    if (input.ProcessPresent && input.Coordinate != null) input.Coordinate(kind, girl);
                }
                else fashion?.Coordinate(kind, girl);
            }
            return ScenarioCommandResult.Completed((uint)command.Arguments.Count);
        }

        internal static ScenarioCommandResult ExecuteEquipment(NativeCommandContext command, IScenarioFashionSink fashion)
        {
            var count = command.Arguments.Count;
            var handled = ScenarioCommandResult.Completed((uint)count);
            var native = command.Operation.function_id;
            if (count < (native == 45 ? 1 : 2) || fashion == null) return handled;
            if (bindings.TryGetValue(command.Runtime, out var input))
            {
                input.Validate?.Invoke();
                if (!input.ProcessPresent) return handled;
            }
            else if (LovePlusScriptProcessCommands.GetProcess(command.Runtime) == null) return handled;

            // 3ee3a0 -> 423c28 uses the full story-girl index; the items and
            // equip flags are separate s16 and u8 argument domains.
            var girl = native == 45 ? 1u : command.RequireLastArgument();
            if (girl >= 3) return handled;
            var value = command.RequireArgument(count - (native == 45 ? 1 : 2));
            switch (native)
            {
                case 37:
                    if (unchecked((short)value) != -1)
                        fashion.AddItem(unchecked((uint)(short)value), girl);
                    break;
                case 38:
                    fashion.RemoveItem(unchecked((uint)(short)value), girl);
                    break;
                case 45:
                    fashion.SetMp3Equip(unchecked((byte)value), girl);
                    break;
                case 46:
                    fashion.SetCoatEquip(unchecked((byte)value), girl);
                    break;
            }
            return handled;
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var id in new uint[] { 490, 491 })
            {
                var native = id;
                commands.Register(id, context =>
                {
                    if (!bindings.TryGetValue(context.Runtime, out var input))
                        throw new NotSupportedException("Fashion display requires the actual ScriptProcess and Fashion binding.");
                    input.Validate?.Invoke();
                    //Original7291c0 dereferences Process before checking its
                    //relationship. Its null-Process caller is invalid.
                    if (!input.ProcessPresent) throw new NotSupportedException("Fashion display has no original ScriptProcess.");
                    var girl = (input.CurrentGirl ?? throw new NotSupportedException("The actual current Lover is unknown."))();
                    var owner = girl < 3 ? input.AcquireOwner?.Invoke(girl) : null;
                    var arity = (uint)context.Arguments.Count;
                    if (owner == null) return ScenarioCommandResult.Completed(arity);
                    var appearance = owner.AcquireAppearance?.Invoke();
                    if (native == 490)
                    {
                        var clock = (input.Clock ?? throw new NotSupportedException("Fashion display needs its actual Process clock."))();
                        LovePlusFashionDisplayRules.Clothing(girl, clock, owner.Cache, appearance, context.GameState.NextRandom,
                            owner.ApplyClothing, () => (owner.ApplySchoolFallback ??
                                throw new NotSupportedException("The original fashion show school fallback is unavailable."))(clock));
                    }
                    else LovePlusFashionDisplayRules.Hair(girl, owner.Cache, appearance,
                        context.GameState.NextRandom, owner.ApplyHair);
                    return ScenarioCommandResult.Completed(arity);
                }, replace: true);
            }
        }
    }
}
