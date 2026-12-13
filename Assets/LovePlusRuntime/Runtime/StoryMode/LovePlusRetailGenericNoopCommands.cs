using System;

namespace LovePlus.Scenario
{
    /// <summary>Retail no-op contracts confirmed through opcode87, secondary
    /// dispatch and non-null owners. Names do not imply gameplay writes.</summary>
    public static class LovePlusRetailGenericNoopCommands
    {
        public static void Configure(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var native in new uint[] { 282, 407, 408, 287, 310, 312, 326, 327, 426,
                427, 434, 435, 436, 676, 481, 429, 430, 431, 432, 433, 437, 438, 492, 403, 488, 317,
                289, 313, 314, 318, 826 })
                commands.Register(native, context => ScenarioCommandResult.Completed(
                    (uint)context.Arguments.Count), replace: true);
            //3fc058: literal zero, even with arguments.403/488 instead survive
            //all three retail dispatchers with the original arity unchanged.
            foreach (var native in new uint[] { 404, 405, 409, 388, 309, 401 })
                commands.Register(native, _ => ScenarioCommandResult.Completed(0), replace: true);
            //3fe38c writes literal1; it does not test appearance or purchases.
            foreach (var native in new uint[] { 308, 325 })
                commands.Register(native, _ => ScenarioCommandResult.Completed(1), replace: true);
        }
    }
}
