using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateScriptState
    {
        //829/3ac564 and830/3ac258 rebuild these temporary Date-owned lists,
        //then count the actual category1 acquired bank. No arity/replay gate.
        public uint RefreshMediaCandidates(bool dvd, LovePlusLoverItemInventory inventory)
        {
            var owned = inventory?.mediaOwned;
            if (owned == null || owned.Length != 36)
                throw new InvalidOperationException("The original category1 media inventory is unavailable.");
            uint count = 0;
            if (dvd)
            {
                state.dvd_candidates = new[] { -1, -1, -1, -1, -1, -1 };
                for (var item = 30; item < 36; item++)
                    if (owned[item]) state.dvd_candidates[count++] = item - 30;
            }
            else
            {
                state.cd_candidates = new byte[30];
                Array.Fill(state.cd_candidates, (byte)36);
                for (var item = 0; item < 30; item++)
                    if (owned[item]) state.cd_candidates[count++] = (byte)item;
            }
            return count;
        }

        //3ae8e4/3ae088 count the current inventory but read the existing
        //Date candidate cache. They do not rebuild or repair that cache.
        public uint SelectedMedia(bool dvd, uint selection, LovePlusLoverItemInventory inventory)
        {
            var owned = inventory?.mediaOwned;
            if (owned == null || owned.Length != 36)
                throw new NotSupportedException("The original category1 media inventory is unavailable.");
            var count = 0;
            for (var item = dvd ? 30 : 0; item < (dvd ? 36 : 30); item++) if (owned[item]) count++;
            var index = unchecked((int)selection);
            if (index < 1 || index > count) return 0;
            if (dvd)
            {
                if (state.dvd_candidates == null) throw new NotSupportedException("Original DVD candidates are unavailable.");
                var value = state.dvd_candidates[index - 1];
                return value == -1 ? 0u : unchecked((uint)value);
            }
            if (state.cd_candidates == null) throw new NotSupportedException("Original CD candidates are unavailable.");
            var cd = state.cd_candidates[index - 1];
            return cd == 36 ? 0u : (uint)cd;
        }

        public void ConfigureMediaCommands(NativeCommandRegistry commands, LovePlusLoverItemInventory inventory)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(829, c => ScenarioCommandResult.Completed(RefreshMediaCandidates(true, inventory)), replace: true);
            commands.Register(830, c => ScenarioCommandResult.Completed(RefreshMediaCandidates(false, inventory)), replace: true);
            commands.Register(806, c => ScenarioCommandResult.Completed(SelectedMedia(true,
                c.Arguments.Count == 0 ? 0u : c.RequireLastArgument(), inventory)), replace: true);
            commands.Register(808, c => ScenarioCommandResult.Completed(SelectedMedia(false,
                c.Arguments.Count == 0 ? 0u : c.RequireLastArgument(), inventory)), replace: true);
        }
    }
}
