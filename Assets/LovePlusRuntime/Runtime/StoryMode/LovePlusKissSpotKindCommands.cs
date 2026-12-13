using System;

namespace LovePlus.Scenario
{
    /// <summary>Native272: 404348 -> 57a1f0 -> 3624bc/3624cc/35f030.
    /// This reads the current global background, not a captured kiss background
    /// or the ScriptProcess's separate raw/override fields.</summary>
    public static class LovePlusKissSpotKindCommands
    {
        public static void ConfigureDefault(NativeCommandRegistry commands, IScenarioBackgroundSink background)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(272, context =>
            {
                var process = context.Runtime.LoverScriptProcess ?? context.Runtime.LoverDateStageContext?.Process;
                // 404348 starts with zero; neither a manager alone nor the
                // separate Renewal +7c host establishes its shared +58 child.
                if (process?.InteractionLegacyState == null) return ScenarioCommandResult.Completed(0);
                var raw = background == null ? -1 :
                    background is IScenarioOriginalBackgroundIdentitySource source ? source.CurrentRawBackground :
                    throw new NotSupportedException("Native272 requires the current background's original raw resource ID.");
                // The third dispatch initializes argument0 to zero before
                // loading the reversed stack, including argc0. Keep uint32.
                var selector = context.Arguments.Count == 0 ? 0u : context.RequireLastArgument();
                return ScenarioCommandResult.Completed(Resolve(raw, selector));
            }, replace: true);
        }

        public static uint Resolve(int rawBackground, uint selector)
        {
            var spot = LovePlusNativeResolvedBackground.Normalize(rawBackground);
            if (spot == -1) return 0;
            if (selector == 0 && (spot == 151 || spot == 152 || spot == 154)) return 2;
            if (selector == 1 && spot >= 145 && spot <= 149) return 3;
            if (selector == 2 && spot >= 8 && spot <= 12) return 4;
            return LovePlusSpotAreaRules.Area(unchecked((uint)spot)) == 5 ? 1u : 0u;
        }
    }
}
