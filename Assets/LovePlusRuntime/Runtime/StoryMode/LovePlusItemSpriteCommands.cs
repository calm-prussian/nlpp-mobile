using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Original ItemSpriteProcess requests before351/352's replay gate.
    /// The real view owns resources; business handlers retain their transaction.</summary>
    public static class LovePlusItemSpriteCommands
    {
        private sealed class Output
        {
            public LovePlusItemSpriteProcess Process;
            public Func<byte, short, LovePlusItemSpriteProcess.Request> Resolve;
            public Action<ScenarioRuntime> Validate;
        }
        private static readonly ConditionalWeakTable<ScenarioRuntime, Output> outputs = new();
        public static void ConfigureDefault995(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(995, context =>
            {
                //3f885c checks argc before reading Process or its item owner.
                if (context.Arguments.Count < 2)
                    return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
                Present(context);
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
        }

        public static void BindOutput(ScenarioRuntime owner, LovePlusItemSpriteProcess process,
            Func<byte, short, LovePlusItemSpriteProcess.Request> resolve, Action<ScenarioRuntime> validate = null)
        {
            if (owner == null || process == null || resolve == null) throw new ArgumentNullException();
            owner.ItemSpriteProcess = process;
            outputs.Remove(owner);
            outputs.Add(owner, new Output { Process = process, Resolve = resolve, Validate = validate });
        }

        public static void Configure(NativeCommandRegistry commands, ScenarioRuntime owner, LovePlusItemSpriteProcess process,
            Func<byte, short, LovePlusItemSpriteProcess.Request> resolve, byte replay,
            Action<ScenarioRuntime> validate = null)
        {
            if (commands == null || owner == null || process == null || resolve == null) throw new ArgumentNullException();
            BindOutput(owner, process, resolve, validate);
            foreach (var id in new uint[] { 348, 349, 351, 352, 995 })
            {
                var native = id;
                NativeCommandHandler business = null;
                if (native == 351 || native == 352)
                    commands.TryGetHandler(native, out business);
                var apply = business;
                commands.Register(native, c =>
                {
                    if (process.IsRetired || !ReferenceEquals(c.Runtime, owner) || !ReferenceEquals(owner.ItemSpriteProcess, process))
                        throw new ObjectDisposedException("ItemSpriteProcess VM binding");
                    if (native != 995 && LovePlusGiftInventoryCommands.TryGetBoundInputs(c.Runtime, out var input))
                        return LovePlusGiftInventoryCommands.Execute(c, input);
                    Present(c);
                    //Presentation precedes replay's no-business gate. There is
                    //no native async registration for these commands.995
                    //only changes presentation and preserves Giving(+93).
                    if (replay == 0 && c.Arguments.Count >= 2 && (native == 351 || native == 352))
                    {
                        if (apply == null) throw new NotSupportedException("Gift business owner is unavailable.");
                        var result = apply(c);
                        if (result.IsSuspended) throw new InvalidOperationException("Original gift dispatch is immediate.");
                    }
                    return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
                }, replace: true);
            }
        }

        //Both registration orders use the same view/metadata owner. The
        //shared gift dispatcher can be installed after the output wrapper
        //without losing presentation or requesting the same card twice.
        public static void Present(NativeCommandContext c)
        {
            if (c.Runtime.ItemSpriteProcess == null) return;
            if (!outputs.TryGetValue(c.Runtime, out var output))
                throw new NotSupportedException("The actual ItemSprite metadata/view binding is unavailable.");
            var process = output.Process;
            if (process.IsRetired || !ReferenceEquals(c.Runtime.ItemSpriteProcess, process))
                throw new ObjectDisposedException("ItemSpriteProcess VM binding");
            output.Validate?.Invoke(c.Runtime);
            var native = c.Operation.function_id;
            if (native == 349) { process.Close(); return; }
            if (native == 995)
            {
                if (c.Arguments.Count < 2) return;
                var category = unchecked((byte)c.RequireLastArgument());
                var raw = c.RequireArgument(c.Arguments.Count - 2);
                var limit = category == 1 ? 36u : category == 2 ? 30u : category == 3 ? 60u :
                    category == 4 ? 71u : category == 5 ? 0u : category == 6 ? 513u : 64u;
                if (raw < limit)
                {
                    var request = output.Resolve(category <= 6 ? category : (byte)0, unchecked((short)raw));
                    if (request != null) process.TryRequest(new LovePlusItemSpriteProcess.Request(
                        request.Category, request.Item, request.Icon, request.Name, null));
                }
                return;
            }
            if (c.Arguments.Count < (native == 348 ? 1 : 2)) return;
            var argument = c.RequireArgument(c.Arguments.Count - (native == 348 ? 1 : 2));
            var item = unchecked((short)argument);
            //348 checks u32 first;351/352 pass signed16 to metadata.
            if (native == 348 ? argument <= 70 : item < (native == 351 ? 513 : 60))
            {
                var category = (byte)(native == 348 ? 4 : native == 351 ? 6 : 3);
                var request = output.Resolve(category, item);
                if (request != null) process.TryRequest(new LovePlusItemSpriteProcess.Request(
                    request.Category, request.Item, request.Icon, request.Name,
                    native == 348 ? (bool?)null : native == 351));
            }
        }
    }
}
