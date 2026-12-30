using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    /// <summary>Audited Android semantics for the friend-mode commands reached by the M10 route.</summary>
    public static class LovePlusFriendModePortableCommands
    {
        public static void Register(
            NativeCommandRegistry commands,
            LovePlusProgressionState progression,
            Action<bool> setCharacterVisible,
            Action<uint, string> requireCharacter,
            Action<uint> showFaceWindow,
            Action<string> trace,
            Func<ScenarioAsyncTicket> createAllWaitTicket = null,
            Action<uint> commitFashion = null,
            bool preserveNativeCharacterCommands = false)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            if (setCharacterVisible == null) throw new ArgumentNullException(nameof(setCharacterVisible));
            if (requireCharacter == null) throw new ArgumentNullException(nameof(requireCharacter));
            if (trace == null) throw new ArgumentNullException(nameof(trace));

            Portable(commands, 1, _ =>
            {
                var ticket = createAllWaitTicket?.Invoke();
                trace(ticket == null
                    ? "cmdAllWait => presentation already complete"
                    : "cmdAllWait => waiting for asynchronous presentation");
                return ticket == null
                    ? ScenarioCommandResult.Completed()
                    : ScenarioCommandResult.Suspended(ticket);
            });
            // Scene hosts already register the full native on/off handlers:
            // fashion commit, explicit heroine selection, lip sync and visibility.
            // Keep callback-only presentation for headless/legacy callers only.
            if (!preserveNativeCharacterCommands)
            {
                Portable(commands, 33, context =>
                {
                    var girl = context.Arguments.Count == 0 ? 0u : context.RequireLastArgument();
                    requireCharacter(girl, "on");
                    commitFashion?.Invoke(girl);
                    setCharacterVisible(true);
                    trace($"on => fashion committed and character visible, girl={girl}");
                    return ScenarioCommandResult.Completed();
                });
                Portable(commands, 34, _ =>
                {
                    setCharacterVisible(false);
                    trace("off => character hidden");
                    return ScenarioCommandResult.Completed();
                });
            }
            foreach (var flagNative in new uint[] { 81, 664 })
                Portable(commands, flagNative, context =>
                {
                    if (LovePlusSharedFlagCommands.TryGetBoundInputs(context.Runtime, out _))
                        return LovePlusSharedFlagCommands.Execute(context);
                    if (progression == null) return LovePlusSharedFlagCommands.Execute(context);
                    //Explicit legacy Friend component owner. Real scenes bind
                    //their guarded Process before entering the VM.
                    var inputs = LovePlusSharedFlagProcessOwners.ForProgression(context.Runtime,
                        progression, 1, context.Runtime.LoverScriptProcess?.Replay ?? 0, null);
                    inputs.CapturedHour = () => LovePlusFriendTimeFlags.HourForOwnerSlot(progression.Calendar.DayPart);
                    return LovePlusSharedFlagCommands.Execute(context, inputs);
                });
            //Use the real scene binding when present. Explicit standalone
            //components retain a known Friend Process, never a generic KVS.
            foreach (var native in new uint[] { 295, 296, 297, 298, 299, 300, 303, 600 })
                Portable(commands, native, context =>
                {
                    if (LovePlusFriendStateCommands.TryExecuteBound(context, out var result)) return result;
                    return LovePlusFriendStateCommands.Execute(context,
                        LovePlusFriendStateProcessOwners.ForProgression(progression, context.GameState,
                            context.Runtime.LoverScriptProcess?.Replay ?? 0));
                });
            new LovePlusFriendEndingContext(progression, processPresent: progression != null)
                .ConfigureEnding(commands);
            Portable(commands, 583, context =>
            {
                if (context.Arguments.Count == 0)
                {
                    showFaceWindow?.Invoke(0u);
                    trace("setFaceWindow => cleared (no arguments)");
                    return ScenarioCommandResult.Completed();
                }
                var selector = context.RequireLastArgument();
                showFaceWindow?.Invoke(selector);
                trace($"setFaceWindow => host speaker presentation selector={selector}");
                return ScenarioCommandResult.Completed();
            });
            //The opening shares the actual Relationship/Player records. These
            //commands no longer maintain a second set of compatibility values.
            foreach (var native in LovePlusRelationshipParameterCommands.Ids)
                commands.Register(native, context =>
                {
                    if (progression == null || LovePlusRelationshipParameterCommands.TryGetBoundInputs(context.Runtime, out _))
                        return LovePlusRelationshipParameterCommands.Execute(context);
                    return LovePlusRelationshipParameterCommands.Execute(context,
                        new LovePlusRelationshipParameterCommands.Inputs
                        {
                            Replay = context.Runtime.LoverScriptProcess?.Replay ?? 0, ContextMode = 1,
                            Lover = progression.LoverMode, Friends = progression.Relationship,
                            PlayerState = context.GameState, PlayerAxes = progression.FriendMode.MailCallbacks
                        });
                }, replace: true);
        }

        private static void Portable(
            NativeCommandRegistry commands,
            uint functionId,
            NativeCommandHandler handler) =>
            commands.Register(functionId, handler, NativeCommandImplementationStatus.Portable, true);


    }
}
