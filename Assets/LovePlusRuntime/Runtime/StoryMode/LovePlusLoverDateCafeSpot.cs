using System;

namespace LovePlus.Scenario
{
    /// <summary>Native169: current Date+0a to cafe background, 3ac6ec/361130.</summary>
    public static class LovePlusLoverDateCafeSpot
    {
        // Original 7dfb7c: map, normal background, alternate background.
        private static readonly short[,] Rows =
        {
            { 11, 5, 6 },
            { 111, 268, 6 },
            { 212, 294, 6 },
            { 313, 334, 6 },
            { 410, 373, 6 },
            { 610, 447, 6 },
            { 14, 243, 49 },
            { 106, 48, 49 },
            { 211, 293, 49 },
            { 312, 333, 49 },
            { 409, 372, 49 },
            { 609, 446, 49 },
            { 607, 437, 438 },
            { 20, 248, 74 },
            { 116, 275, 74 },
            { 206, 73, 74 },
            { 317, 339, 74 },
            { 415, 378, 74 },
            { 614, 451, 74 },
            { 21, 249, 370 },
            { 117, 276, 370 },
            { 218, 299, 370 },
            { 318, 340, 370 },
            { 408, 369, 370 },
            { 615, 452, 370 },
            { 16, 244, 261 },
            { 110, 260, 261 },
            { 214, 295, 261 },
            { 314, 336, 261 },
            { 411, 374, 261 },
            { 611, 448, 261 },
            { 17, 245, 53 },
            { 109, 50, 53 },
            { 215, 296, 53 },
            { 315, 337, 53 },
            { 412, 375, 53 },
            { 612, 449, 53 },
            { 18, 246, 432 },
            { 114, 273, 432 },
            { 216, 297, 432 },
            { 316, 338, 432 },
            { 413, 376, 432 },
            { 605, 431, 432 },
            { 19, 247, 329 },
            { 115, 274, 329 },
            { 217, 298, 329 },
            { 310, 328, 329 },
            { 414, 377, 329 },
            { 613, 450, 329 },
            { 12, 8, 10 },
            { 13, 238, 239 },
            { 207, 285, 286 },
            { 307, 98, 99 },
            { 308, 324, 325 },
            { 407, 121, 122 },
            { 601, 409, 411 },
            { 606, 435, 436 },
            { 11301, 117, 118 },
            { 305, 117, 118 },
            { 10801, 86, 96 },
            { 202, 86, 96 },
            { 507, 393, 394 },
        };

        public static int Resolve(int? diningMap, bool alternate)
        {
            if (!diningMap.HasValue || diningMap.Value == -1) return 5;
            for (var i = 0; i < Rows.GetLength(0); i++)
                if (Rows[i, 0] == diningMap.Value) return Rows[i, alternate ? 2 : 1];
            return -1;
        }

        public static void Configure(NativeCommandRegistry commands, LovePlusLoverDateScriptState date)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            // Dining is Date+0a, not the main destination+08 or extra spot+0c.
            // No ScriptProcess replay guard exists on the original169 branch.
            commands.Register(169, c => ScenarioCommandResult.Completed(unchecked((uint)Resolve(
                date?.DiningMap, c.Arguments.Count != 0 && c.RequireLastArgument() != 0))), replace: true);
            commands.Register(841, c => LovePlusLoverDateStateCommands.WriteMap(c, date), replace: true);
        }
    }
}
