using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateScriptState
    {
        //Live DatePlay process across stage VMs; intentionally not part of the
        //Date-only snapshot, which cannot restore an entire rendered session.
        internal LovePlusLoverScriptProcessState LiveProcess { get; set; }
        // Bind again when a subsequent stage creates a new script VM. ScriptProcess
        // replay (+298==1) is distinct from DatePlay context replay (+6e!=0).
        public void Configure(NativeCommandRegistry commands, bool scriptReplay = false,
            Func<uint, uint> liveGirlFeeling = null, byte? rawScriptReplay = null) =>
            Configure(commands, scriptReplay, liveGirlFeeling, rawScriptReplay, null);

        internal void Configure(NativeCommandRegistry commands, bool scriptReplay,
            Func<uint, uint> liveGirlFeeling, byte? rawScriptReplay, Action<NativeCommandContext> validateStageOwner)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            ConfigureTheaterCommands(commands);
            LovePlusLoverDateBitFlag.Configure(commands, this, rawScriptReplay ?? (scriptReplay ? (byte)1 : (byte)0),
                validate: validateStageOwner);
            commands.Register(133, c =>
            {
                if (c.Arguments.Count > 0) SetPart(c.RequireLastArgument());
                return ScenarioCommandResult.Completed();
            }, replace: true);
            commands.Register(134, c => ScenarioCommandResult.Completed(Stage), replace: true);
            commands.Register(147, c =>
            {
                validateStageOwner?.Invoke(c);
                var replay = c.Runtime.LoverScriptProcess?.Replay ?? c.Runtime.LoverDateStageContext?.Process?.Replay ??
                    rawScriptReplay ?? (scriptReplay ? (byte)1 : (byte)0);
                if (c.Arguments.Count > 0) SelectSpot(c.RequireLastArgument(), replay);
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            commands.Register(817, c =>
            {
                validateStageOwner?.Invoke(c);
                return ScenarioCommandResult.Completed(unchecked((uint)SelectedSpot));
            }, replace: true);
            commands.Register(1005, c => ScenarioCommandResult.Completed(UmbrellaFlags), replace: true);
            commands.Register(1006, c => { MarkUmbrellaDialogue(); return ScenarioCommandResult.Completed(); }, replace: true);
            commands.Register(1007, c => ScenarioCommandResult.Completed(unchecked((uint)UmbrellaDialogue)), replace: true);
            commands.Register(152, c => ScenarioCommandResult.Completed(c.Arguments.Count == 0 ? 0u :
                unchecked((uint)GetActionPlan(c.RequireLastArgument()))), replace: true);
            commands.Register(143, c => ScenarioCommandResult.Completed(unchecked((uint)Destination)), replace: true);
            commands.Register(840, c => LovePlusLoverDateStateCommands.WriteMap(c, this), replace: true);
            commands.Register(139, c =>
            {
                validateStageOwner?.Invoke(c);
                if (c.Arguments.Count < 2) return ScenarioCommandResult.Completed();
                // The native dispatcher reads from the stack top: VM [bound,index].
                return ScenarioCommandResult.Completed(GetRandom(c.RequireLastArgument(),
                    c.RequireArgument(c.Arguments.Count - 2), c.GameState.NextRandom));
            }, replace: true);
            commands.Register(837, c =>
            {
                validateStageOwner?.Invoke(c);
                if (c.Arguments.Count >= 2)
                    SetFlag(c.RequireLastArgument(), c.RequireArgument(c.Arguments.Count - 2) != 0);
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            commands.Register(838, c =>
            {
                validateStageOwner?.Invoke(c);
                return ScenarioCommandResult.Completed(c.Arguments.Count == 0 ? 0u :
                    unchecked((uint)GetFlag(c.RequireLastArgument())));
            }, replace: true);
            commands.Register(857, c =>
            {
                if (c.Arguments.Count < 2) return ScenarioCommandResult.Completed();
                var index = c.RequireArgument(c.Arguments.Count - 2);
                if (scriptReplay) return ScenarioCommandResult.Completed(GetCachedFeeling(index));
                if (liveGirlFeeling == null)
                    throw new InvalidOperationException("Date script requires its live girl feeling owner.");
                var value = liveGirlFeeling(c.RequireLastArgument());
                StoreFeeling(index, value);
                return ScenarioCommandResult.Completed(value);
            }, replace: true);
            commands.Register(165, c =>
            {
                //The original reads a supplied stack word without an argc
                //guard. Reject its unprovided-slot domain instead of clearing.
                SetFlag(0, c.RequireLastArgument() != 0);
                return ScenarioCommandResult.Completed();
            }, replace: true);
            commands.Register(166, c => ScenarioCommandResult.Completed(unchecked((uint)GetFlag(0))), replace: true);
            commands.Register(998, c =>
            {
                if ((rawScriptReplay ?? (scriptReplay ? (byte)1 : (byte)0)) != 1)
                    SetCarriedPresent(c.RequireLastArgument());
                return ScenarioCommandResult.Completed();
            }, replace: true);
            commands.Register(999, c => ScenarioCommandResult.Completed(CarriedPresent), replace: true);
            ConfigureWaypointCommands(commands);
            ConfigureAddedMapCommand(commands);
            commands.Register(171, c => ScenarioCommandResult.Completed(unchecked((uint)state.waypoint)), replace: true);
            commands.Register(868, c =>
            {
                validateStageOwner?.Invoke(c);
                DecrementInviteToEatRest();
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            commands.Register(1076, c =>
            {
                validateStageOwner?.Invoke(c);
                var process = LovePlusScriptProcessCommands.GetProcess(c.Runtime);
                var observed = LovePlusReviewedStateQueryCommands.TryGetInputs(c.Runtime, out var inputs);
                if (observed && !inputs.ProcessPresent) return ScenarioCommandResult.Completed();
                var replay = process?.Replay ?? inputs?.Replay ?? rawScriptReplay ?? (scriptReplay ? (byte)1 : (byte)0);
                return ScenarioCommandResult.Completed(replay == 1 ? 0u : InviteToEatRest);
            }, replace: true);
            ConfigureHungerCommands(commands, validateStageOwner);
            commands.Register(586, c => ScenarioCommandResult.Completed(c.Arguments.Count == 0 ? 0u :
                CheckDateEffect(unchecked((int)c.RequireLastArgument())) ? 1u : 0u), replace: true);
        }
    }
}
