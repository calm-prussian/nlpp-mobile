namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateScriptState
    {
        //839 ->3ad934: replace all three map shorts, preserving dining map,
        //waypoint, stage, histories and both replay contexts.
        public void SetAddedDestination(uint map)
        {
            state.main_map = state.extra_map = state.remembered_map = unchecked((short)map);
        }

        //177 ->3af2c0 and178 ->3ae654 read the selected extra map (+0c),
        //not Destination's stage/waypoint-dependent projection.
        public bool IsSelectedDestination => state.extra_map ==
            LovePlusMapBackgroundRules.MainMap(unchecked((uint)state.current_background));
        public bool IsSelectedArea => LovePlusSpotAreaRules.Area(unchecked((uint)state.current_background)) ==
            LovePlusMapAreaRules.Area(unchecked((uint)state.extra_map));

        private void ConfigureAddedMapCommand(NativeCommandRegistry commands)
        {
            commands.Register(177, context => ScenarioCommandResult.Completed(IsSelectedDestination ? 1u : 0u), replace: true);
            commands.Register(178, context => ScenarioCommandResult.Completed(IsSelectedArea ? 1u : 0u), replace: true);
            commands.Register(839, c => LovePlusLoverDateStateCommands.WriteMap(c, this), replace: true);
        }
    }
}
