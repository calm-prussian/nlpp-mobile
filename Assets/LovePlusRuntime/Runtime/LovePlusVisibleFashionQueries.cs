using System;

namespace LovePlus.Scenario
{
    /// <summary>198/199/824/1091 read3eaad4/41d7ac's projected descriptor.
    /// Projection belongs to the real Fashion owner, not its saved preference
    /// or the renderer's currently published model.</summary>
    public static partial class LovePlusVisibleFashionQueries
    {
        public static bool IsSwimwear(int body) => Array.BinarySearch(SwimwearBodies, unchecked((short)body)) >= 0;

        public static bool IsJapaneseClothing(int body)
        {
            //The existing Title contract is generated from original422d9c.
            var selectors = LovePlusTitleNativeDocument.Load().special_clothing_selectors ??
                throw new InvalidOperationException("Original Japanese clothing selectors are unavailable.");
            return Array.IndexOf(selectors, unchecked((uint)(ushort)body)) >= 0;
        }

        public static uint Evaluate(uint native, LovePlusCoordinateAppearance projected)
        {
            if (native != 198 && native != 199 && native != 824 && native != 1091)
                throw new ArgumentOutOfRangeException(nameof(native));
            if (projected == null) return 0;
            if (native == 1091) return LovePlusLoverDatePreferences.IsWearingHat(projected) ? 1u : 0u;
            if (projected.Cloth == null || projected.Cloth.Length != 4)
                throw new InvalidOperationException("Clothing query received an incomplete Fashion descriptor.");
            var value = native == 198 ? IsJapaneseClothing(projected.Cloth[0]) :
                native == 199 ? unchecked((short)projected.Cloth[3]) != -1 : IsSwimwear(projected.Cloth[0]);
            return value ? 1u : 0u;
        }

        public static void Configure(NativeCommandRegistry commands, Func<uint, LovePlusCoordinateAppearance> visibleAppearance)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var native in new uint[] { 198, 199, 824, 1091 })
            {
                var id = native;
                commands.Register(id, context =>
                {
                    if (LovePlusLightweightQueryCommands.TryExecuteBound(context, id, out var bound)) return bound;
                    if (context.Arguments.Count == 0 || context.RequireLastArgument() >= 3)
                        return ScenarioCommandResult.Completed(0);
                    if (visibleAppearance == null)
                        throw new NotSupportedException("Clothing query has no actual Fashion projection binding.");
                    return ScenarioCommandResult.Completed(Evaluate(id, visibleAppearance(context.RequireLastArgument())));
                }, replace: true);
            }
        }
    }
}
