using System;

namespace LovePlus.Scenario
{
    /// <summary>Original1009 at40131c: category3 event gift selection.
    /// DatePlay's ScriptProcess+dc is absent; no recording owner is invented.</summary>
    public static class LovePlusLoverEventGiftSelection
    {
        private static readonly int[] MonthlyItems =
            { 0,1,2,3,4,5,6,7,8,9,10,11,18,19,20,21,22,23,24,25,26,27,28,29,30,31,32 };

        public static uint Select(uint girl, uint eventKind, DateTime clock, int birthMonth,
            int birthDay, uint eventCounter, Func<int, bool> owns)
        {
            if (girl >= 3) return 0;
            if (TryFixed(girl, eventKind, eventCounter, out var fixedItem)) return fixedItem;
            if (owns == null) throw new ArgumentNullException(nameof(owns));
            if (birthMonth < 1 || birthMonth > 12 || birthDay < 1 || birthDay > DateTime.DaysInMonth(2000, birthMonth))
                throw new ArgumentOutOfRangeException(nameof(birthMonth));
            //3f2608 creates mode1 shuffle,3a730c seeds from actual script date
            //and Profile birthday. The first3a715c draw has history count0:
            //seed14=(birthday month+day+script year+day+hour), result%27.
            //It does not consume the persistent RNG stream.
            var first = (birthMonth + birthDay + clock.Year + clock.Day + clock.Hour) % 27;
            return SelectMonthly(first, owns);
        }

        /// <summary>1009's live selection after the host has resolved the actual
        /// Process, replay, ItemMaster and category3 owner. Fixed kinds leave
        /// Process+17c untouched. The random branch replaces it, draws once and
        /// destroys it BEFORE querying ownership, exactly as40131c does.</summary>
        public static uint SelectForProcess(ScenarioRuntime runtime, uint girl, uint eventKind,
            Func<ScenarioUniqueRandom.Seed> seed, uint eventCounter, Func<int, bool> owns,
            Action preflightOwnership = null)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (girl >= 3) return 0;
            if (TryFixed(girl, eventKind, eventCounter, out var fixedItem)) return fixedItem;
            if (seed == null) throw new NotSupportedException("Event gift selection requires its actual Process/Profile seed.");
            if (owns == null) throw new ArgumentNullException(nameof(owns));
            var captured = seed();
            //Validate even a default(Seed), which bypassed its constructor.
            captured = new ScenarioUniqueRandom.Seed(captured.Clock, captured.BirthMonth, captured.BirthDay);
            //Only reject unsupported imported data before mutation. This must
            //be a side-effect-free availability/shape check, NOT a query that
            //selects an item or changes the ownership bank.
            preflightOwnership?.Invoke();
            var replacement = new ScenarioUniqueRandom();
            replacement.Initialize(1, captured);
            var processRandom = runtime.UniqueRandom;
            processRandom.ReplaceFrom(replacement);
            var first = (int)processRandom.Next(27);
            processRandom.Clear();
            return SelectMonthly(first, owns);
        }

        private static bool TryFixed(uint girl, uint eventKind, uint eventCounter, out uint item)
        {
            item = eventKind == 0 ? 36 + girl : eventKind == 2 ? 39 + girl * 3 + Math.Min(2u, eventCounter) : 33 + girl;
            return eventKind == 0 || eventKind == 2 || eventKind == 3;
        }

        private static uint SelectMonthly(int first, Func<int, bool> owns)
        {
            for (var step = 0; step < 27; step++)
            {
                var index = (first + step) % 27;
                //Original queries index itself, BEFORE7c7fa5's nonidentity map.
                if (!owns(index)) return (uint)MonthlyItems[index];
            }
            return (uint)MonthlyItems[first];
        }

        public static void ConfigureDate(NativeCommandRegistry commands,
            LovePlusLoverItemInventory inventory, LovePlusPlayerProfile profile,
            Func<DateTime> clock, bool replay = false)
        {
            if (commands == null || clock == null) throw new ArgumentNullException();
            commands.Register(1009, context =>
            {
                if (replay || context.Arguments.Count < 2 || inventory == null)
                    return ScenarioCommandResult.Completed(0);
                var girl = context.RequireLastArgument();
                var kind = context.RequireArgument(context.Arguments.Count - 2);
                if (girl >= 3) return ScenarioCommandResult.Completed(0);
                return ScenarioCommandResult.Completed(SelectForProcess(context.Runtime, girl, kind,
                    () => profile == null
                        ? throw new NotSupportedException("Event gift selection requires the original player birthday.")
                        : new ScenarioUniqueRandom.Seed(clock(), profile.BirthMonth, profile.BirthDay),
                    context.GameState.ReadU8Flag(0x040001f3), inventory.ReadDateAccessoryOwnership,
                    () => inventory.ReadDateAccessoryOwnership(0)));
            }, replace: true);
        }
    }
}
