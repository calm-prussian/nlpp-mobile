using System;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverReplayCommandRules
    {
        internal static void Configure(NativeCommandRegistry commands, Action<NativeCommandContext> validate)
        {
            if (commands == null || validate == null) throw new ArgumentNullException();
            for (uint id = 0; id <= 1181; id++)
                if (TryGetReturn(id, 0, out _))
                {
                    var native = id;
                    commands.Register(native, c =>
                    {
                        validate(c);
                        if (!TryGetReturn(native, c.Arguments.Count, out var value))
                            throw new InvalidOperationException("The verified replay gate disappeared.");
                        return native == 968 ? ScenarioCommandResult.CompletedNativeWait(value) : ScenarioCommandResult.Completed(value);
                    }, replace: true);
                }
            ConfigureMovie(commands, validate);
        }

        //The generated matrix is for an absent Date singleton. DateHost keeps
        //its separately verified gates and shares only this presentation rule.
        internal static void ConfigureMovie(NativeCommandRegistry commands, Action<NativeCommandContext> validate)
        {
            if (commands == null || validate == null) throw new ArgumentNullException();
            //Native73's EventBg and BGM preparation precede its visit-write
            //gate. Run the real presentation adapter with replay visit mode.
            if (commands.TryGetHandler(73, out var movie))
                commands.Register(73, c =>
                {
                    validate(c);
                    if (c.Runtime.SpotVisitContext?.Mode != 1)
                        throw new InvalidOperationException("Movie replay requires its actual replay visit context.");
                    var result = movie(c);
                    if (result.IsSuspended || result.ScriptCallToken != 0)
                        throw new NotSupportedException("Movie replay preparation has an unrestored completion boundary.");
                    return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
                }, replace: true);
        }
    }
}
