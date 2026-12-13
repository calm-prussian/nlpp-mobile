using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateScriptState
    {
        public byte GirlRoomLeavingCounter => state.girl_room_leaving_counter;
        public uint WaypointDirection => state.waypoint_direction;
        private void ConfigureWaypointCommands(NativeCommandRegistry commands)
        {
            //3ae624: compares signed16 current+44c against maximum+44e.
            //Independent of ScriptProcess+298 replay; no argument requirement.
            commands.Register(170, c =>
            {
                if (state.waypoint < state.extra_spots_remaining)
                    state.waypoint = unchecked((short)(state.waypoint + 1));
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            commands.Register(173, c =>
            {
                if (c.Arguments.Count != 0 && c.RequireLastArgument() < 2)
                    state.waypoint_direction = c.RequireLastArgument();
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            commands.Register(860,c=>ScenarioCommandResult.Completed(state.girl_room_leaving_counter),replace:true);
            commands.Register(861,c=>
            {
                state.girl_room_leaving_counter=unchecked((byte)(state.girl_room_leaving_counter+1));
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            },replace:true);
            commands.Register(174, c => ScenarioCommandResult.Completed(state.waypoint_direction), replace: true);
        }
    }
}
