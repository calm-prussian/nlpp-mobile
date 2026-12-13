using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private ScenarioRuntime nativeRichTextRuntime;

        private void ConfigureTextQueryOwners(ScenarioRuntime runtime, LovePlusLoverModeState lover,
            LovePlusReviewedStateQueryCommands.Inputs captured, Action validate)
        {
            LovePlusRelationshipParameterCommands.TryGetConfigurationInputs(runtime, out var parameters);
            var player = parameters?.PlayerState ?? runtime.GameState;
            var manager = ResolveScriptFashionManager(runtime, lover);
            var validateManager = ScriptFashionManagerValidation(runtime, manager);
            LovePlusLightweightQueryCommands.Bind(runtime, new LovePlusLightweightQueryCommands.Inputs
            {
                ProcessPresent = true, PlayerPresent = true,
                ReadAbilityAxis = axis => LovePlusLightweightQueryCommands.ReadAbilityAxis(player, axis),
                ProjectFashion = girl =>
                {
                    validateManager();
                    return fashionPresentation.CaptureScriptQueryAppearance(girl,
                        LovePlusReviewedStateQueryCommands.BackgroundOverride(runtime));
                },
                Hour = () => runtime.ScriptClockHour.HasValue ? (sbyte?)unchecked((sbyte)runtime.ScriptClockHour.Value) : null,
                RawWeekday = captured.Weekday,
                ClockMode = () => captured.CalendarMode,
                //3f4180 ->3e92c0 creates Process+120's private Today from
                //the captured+50 clock and Profile+68 before executing a root.
                //This is independent of App+ac and the e5 calendar-mode gate.
                TodayPresent = true, Calendar = captured.Calendar, Clock = captured.Clock,
                Validate = validate
            });
            nativeRichTextRuntime = runtime;
            var wallet = lover.Wallet;
            LovePlusProcessRichTextCommands.Bind(runtime, new LovePlusProcessRichTextCommands.Inputs
            {
                ProcessPresent = true, PlayerPresent = true,
                ProcessOwner = (object)runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process ?? (object)runtime,
                //An old unknown wallet remains unknown, rather than creating
                //a successful zero balance for the message buffers.
                WalletPresent = wallet == null ? (bool?)null : true,
                ReadWallet = () => wallet?.balance,
                Validate = () =>
                {
                    validate();
                    if (!ReferenceEquals(lover.Wallet, wallet))
                        throw new InvalidOperationException("System message wallet owner has been replaced.");
                }
            });
        }

        private void BindItemNameText(ScenarioRuntime runtime, LovePlusLoverDateTextScope scope,
            LovePlusLoverScriptTextCommands owner, LovePlusFriendMailTextCatalog catalog)
        {
            LovePlusItemNameTextCommands.Bind(runtime, new LovePlusItemNameTextCommands.Inputs
            {
                ProcessPresent = true, ItemMasterPresent = true,
                CategoryPresent = _ => true, TextManagerPresent = true, OutputPresent = true,
                Catalog = catalog, SetSlot = scope.SetNativeSlot,
                CurrentGirl = () => ResolveItemNameGirl(runtime),
                Validate = () =>
                {
                    if (!ReferenceEquals(scenarioDriver?.Runtime, runtime) || !ReferenceEquals(sceneScriptText, scope) ||
                        !ReferenceEquals(sceneScriptTextCommands, owner) || scope.IsDisposed)
                        throw new InvalidOperationException("Item names belong to a retired scene text scope.");
                }
            });
        }

        private static int ResolveItemNameGirl(ScenarioRuntime runtime)
        {
            if (!LovePlusRelationshipParameterCommands.TryGetBoundInputs(runtime, out var relationship))
                throw new NotSupportedException("Item names have no actual Process relationship binding.");
            relationship.Validate?.Invoke();
            //4019f8 ->7291c0 ->72693c. This is the actual e4/Relationship
            //mode2 getter, independent of the rendered or selected heroine.
            return relationship.ProcessPresent && relationship.ContextMode == 0 && relationship.RelationshipPresent &&
                relationship.Lover?.NativeMode == 2 ? relationship.Lover.GirlId : -1;
        }
    }
}
