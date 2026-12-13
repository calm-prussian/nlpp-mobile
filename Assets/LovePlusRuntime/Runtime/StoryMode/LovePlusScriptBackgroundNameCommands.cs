using System;

namespace LovePlus.Scenario
{
    public static class LovePlusScriptBackgroundNameCommands
    {
        // 3f0048 and 3eab44 use the same Process+322 compatibility mapping.
        internal static short NormalizeSelector(short selector, byte? launchResourceSelector)
        {
            if (launchResourceSelector != 0) return selector;
            var value = (int)selector;
            if (IsGeneratedSelector(selector))
            {
                if (value >= 10993) value += 23;
                if (value >= 11093) value++;
            }
            else
            {
                if (value > 452) value += 14;
                if (value >= 482) value++;
            }
            return unchecked((short)value);
        }

        // 35deec and 361058. 11077 is absent from the direct-id domain.
        private static bool IsGeneratedSelector(short selector) =>
            (selector >= 10001 && selector <= 11105 && selector != 11077) ||
            (selector >= 20000 && selector <= 20196) ||
            (selector >= 25000 && selector <= 25005) ||
            selector == 30000;

        public static void Configure(NativeCommandRegistry commands, Func<short, int> resolve,
            Action<int> presentName, Func<bool> nameEnabled = null)
        {
            if (resolve == null) throw new ArgumentNullException(nameof(resolve));
            Register(commands, (_, selector) => resolve(selector), presentName, nameEnabled);
        }

        public static void ConfigureForProcess(NativeCommandRegistry commands,
            Func<short, bool, DateTime?, int> resolve, Action<int> presentName, Func<bool> hasCaptionOwner)
        {
            if (resolve == null) throw new ArgumentNullException(nameof(resolve));
            if (hasCaptionOwner == null) throw new ArgumentNullException(nameof(hasCaptionOwner));
            Register(commands, (runtime, selector) =>
            {
                var process = LovePlusScriptProcessCommands.GetProcess(runtime);
                if (process?.BackgroundNameEnabled != true) return null;
                return resolve(NormalizeSelector(selector, process.LaunchResourceSelector),
                    IsGeneratedSelector(selector), runtime.ScriptInputClock);
            }, presentName, hasCaptionOwner);
        }

        private static void Register(NativeCommandRegistry commands,
            Func<ScenarioRuntime, short, int?> resolve, Action<int> presentName, Func<bool> nameEnabled)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            if (presentName == null) throw new ArgumentNullException(nameof(presentName));
            commands.Register(1148, context =>
            {
                var count = (uint)context.Arguments.Count;
                if (count != 0 && (nameEnabled == null || nameEnabled()))
                {
                    var name = resolve(context.Runtime, unchecked((short)context.RequireLastArgument()));
                    if (name.HasValue) presentName(name.Value);
                }
                return ScenarioCommandResult.Completed(count);
            }, replace: true);
        }
    }
}
