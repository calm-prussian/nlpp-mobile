using System;
using System.Collections;
using System.Threading.Tasks;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LplusScriptWait lplusPendingScript;
        private DateTime? lplusScriptClock;
        private ScenarioRuntime lplusScriptRuntime;
        private LovePlusLoverDateTextScope lplusScriptText;
        private LovePlusLoverPlayerNameSession lplusScriptVoiceNames;

        private bool IsCurrentLplusScript(LplusScriptWait pending) => pending != null &&
            ReferenceEquals(lplusPendingScript, pending) && ReferenceEquals(lplusHomeSession, pending.Owner);

        private void BindLplusScriptContext(LplusScriptWait pending, ScenarioRuntime runtime)
        {
            if (!IsCurrentLplusScript(pending) || !ReferenceEquals(runtime.GameState, persistentSession.ScenarioState) ||
                runtime.ScriptInputClock != pending.Clock)
                throw new InvalidOperationException("L+ VM must use its actual task state and selection clock.");
            lplusScriptRuntime = runtime;
            runtime.ScriptWeather = lplusProcessWeather ?? throw new InvalidOperationException("L+ has no actual B5 weather snapshot.");
            LovePlusFoodProgressionCommands.BindProcess(runtime, () =>
            {
                if (!IsCurrentLplusScript(pending) || !ReferenceEquals(lplusScriptRuntime, runtime) ||
                    !ReferenceEquals(scenarioDriver?.Runtime, runtime))
                    throw new InvalidOperationException("L+ cooking commands belong to a retired script.");
            });
            RefreshDialogueTextResolver();
            lplusScriptText = CreateLoverHomeTextScope();
            BindLoverCallingNameText(lplusScriptText, runtime.GameState,
                persistentSession.Progression.LoverMode, persistentSession.StoryMode.Profile);
            lplusScriptText.SetStageClock(LovePlusLoverDateStageRules.Clock.FromDateTime(pending.Clock));
            BindSceneCallingNameVoice(ref lplusScriptVoiceNames, lplusScriptText, runtime.GameState,
                persistentSession.Progression.LoverMode, persistentSession.StoryMode.Profile);
        }

        private void ConfigureLplusScriptTable(NativeCommandRegistry commands, LplusScriptWait pending, int girl)
        {
            void RequireCurrent(NativeCommandContext command)
            {
                if (!IsCurrentLplusScript(pending) || !ReferenceEquals(lplusScriptRuntime, command.Runtime) ||
                    !ReferenceEquals(scenarioDriver?.Runtime, command.Runtime))
                    throw new InvalidOperationException("L+ table command belongs to a retired VM.");
            }

            pending.Owner.ScriptState.Configure(commands, lplusScriptRuntime, RequireCurrent);
            pending.Owner.Conversation?.BindNative487(commands, lplusScriptRuntime, () =>
            {
                if (!IsCurrentLplusScript(pending) || !ReferenceEquals(lplusScriptRuntime, scenarioDriver?.Runtime))
                    throw new InvalidOperationException("L+ keyword query belongs to a retired script.");
            });

            commands.Register(485, command =>
            {
                RequireCurrent(command);
                var result = LovePlusLplusTableCommands.Execute(command);
                var load = EnsureLplusTableTask().Loading ?? Task.CompletedTask;
                pending.TableLoad = load.Status == TaskStatus.RanToCompletion ? null : load;
                if (pending.TableLoad != null)
                    StartCoroutine(ObserveLplusScriptTable(pending, command.Runtime, load));
                return result;
            }, replace: true);
            commands.Register(486, command =>
            {
                RequireCurrent(command);
                pending.TableLoad = null;
                return LovePlusLplusTableCommands.Execute(command);
            }, replace: true);
        }

        private IEnumerator ObserveLplusScriptTable(LplusScriptWait pending, ScenarioRuntime runtime, Task load)
        {
            yield return null;
            while (IsCurrentLplusScript(pending) && ReferenceEquals(pending.TableLoad, load))
            {
                if (!load.IsCompleted) { yield return null; continue; }
                pending.TableLoad = null;
                if (load.IsFaulted)
                    runtime.ReportExternalFailure(load.Exception.GetBaseException());
                yield break;
            }
        }

        private void ConfigureLplusObento(NativeCommandRegistry commands, LplusScriptWait pending, ScenarioRuntime runtime)
        {
            var lover = persistentSession.Progression.LoverMode;
            var inventory = lover.Inventory;
            var foodCommands = new NativeCommandRegistry();
            if (commands.TryGetHandler(563, out var fallback))
                foodCommands.Register(563, fallback, commands.GetImplementationStatus(563));
            var manager = new LovePlusLoverFoodManagerState(inventory, (uint)lover.GirlId,
                value => PresentLoverDateFood(value, true), value => PresentLoverDateFood(value, false), () => { });
            pending.FoodManager = manager;
            manager.BindRegisteredLoadWait(CreateRegisteredFoodLoadWait);
            manager.Configure(foodCommands, runtime);
            LovePlusFoodDrawCommands.BindProcessOwners(runtime, lover, runtime.GameState);
            manager.BindRecipeMenuTextSlots(lplusScriptText.SetNativeSlot);

            var input = new LovePlusFoodInputSession(
                () => unchecked((ulong)(System.Diagnostics.Stopwatch.GetTimestamp() *
                    (1000000000.0 / System.Diagnostics.Stopwatch.Frequency))),
                selector => audioPresentation?.PlayFrameSynchronizedEffect(selector));
            pending.FoodInput = input;
            input.BindReadinessPhase(loverFoodReadinessPhase);
            input.BindProcessKvs(runtime.ProcessKvs);
            input.BindRegisteredWait(CreateRegisteredFoodInputWait);
            input.Configure(foodCommands, runtime);
            var kvs = LovePlusProcessKvsCommands.WaitForProcess(runtime);
            kvs.BindRegisteredWait(CreateRegisteredFoodKvsWait);
            pending.FoodKvs = kvs;
            kvs.Configure(foodCommands, runtime);
            foodCommands.TryGetHandler(563, out var get);
            foodCommands.Register(563, command => command.Arguments.Count == 1 &&
                input.TryReadProcessPending(command.RequireLastArgument(), out _)
                ? ScenarioCommandResult.Completed(input.Read(command.RequireLastArgument())) : get(command), replace: true);
            LovePlusLoverFoodSession.ConfigureMenuQueries(foodCommands, pending.Clock.Month);
            LovePlusLoverObentoCommands.ConfigureDefault(foodCommands);
            LovePlusLoverObentoCommands.Bind(runtime, scriptGlobalInputs, () =>
            {
                if (!IsCurrentLplusScript(pending) || !ReferenceEquals(scenarioDriver?.Runtime, runtime))
                    throw new InvalidOperationException("L+ obento inputs belong to a retired VM.");
            });
            foodCommands.Register(186, command =>
            {
                return LovePlusFashionFeedbackPreferenceCommands.Execute(command);
            }, replace: true);
            foodCommands.CopyHandlersTo(commands, command =>
            {
                if (!IsCurrentLplusScript(pending) || !ReferenceEquals(command.Runtime, runtime) ||
                    !ReferenceEquals(scenarioDriver?.Runtime, runtime))
                    throw new InvalidOperationException("L+ food command belongs to a retired VM.");
            });
        }

        private void UpdateLplusFoodKvs()
        {
            var kvs = lplusPendingScript?.FoodKvs;
            var ticket = kvs?.Ticket;
            if (ticket != null && ReferenceEquals(lplusScriptRuntime?.PendingTicket, ticket) && kvs.Advance())
                scenarioDriver.ResumePending(kvs.ResumeValue);
        }

        private void CompleteLplusScript(LplusScriptWait pending, ScenarioRuntime runtime)
        {
            if (!IsCurrentLplusScript(pending) || !ReferenceEquals(lplusScriptRuntime, runtime)) return;
            RetireLplusScriptContext();
            pending.Finished = true;
        }

        private void FailLplusScript(LplusScriptWait pending, Exception error)
        {
            if (!IsCurrentLplusScript(pending)) return;
            pending.Failure = error;
            RetireLplusScriptContext(error);
        }

        private void RetireLplusScriptContext(Exception failure = null)
        {
            var runtime = lplusScriptRuntime;
            var pending = lplusPendingScript;
            if (runtime?.ScriptWeather.HasValue == true) lplusProcessWeather = runtime.ScriptWeather.Value;
            if (ReferenceEquals(tutorialPopupRuntime, runtime)) RetireTutorialPopup();
            if (ReferenceEquals(sceneScriptText, lplusScriptText)) RetireSceneScriptTextCommands();
            lplusPendingScript = null; lplusScriptRuntime = null; lplusScriptClock = null;
            lplusScriptCoroutine = null;
            if (pending != null)
            {
                pending.Loading = false;
                pending.TableLoad = null;
                lplusSceneObjects?.Clear();
                if (pending.FoodManager != null)
                {
                    pending.FoodKvs?.Dispose();
                    pending.FoodInput?.Dispose();
                    pending.FoodManager.Dispose();
                    loverDateFoodPresenter?.Dispose();
                    loverDateFoodPresenter = null;
                    subscribedFoodManager = null;
                    if (loverFoodPointer != null) loverFoodPointer.gameObject.SetActive(false);
                }
            }
            ReleaseSceneCallingNameVoice(ref lplusScriptVoiceNames);
            lplusScriptText?.Dispose(); lplusScriptText = null;
            LovePlusProcessKvsCommands.RetireStandalone(runtime);
            //A destroyed driver does not retire its platform-neutral VM.
            //Release this owner's bindings before notifying fault observers,
            //which may enter another task synchronously.
            if (runtime != null && (runtime.Status == ScenarioRuntimeStatus.Running ||
                runtime.Status == ScenarioRuntimeStatus.Suspended || runtime.Status == ScenarioRuntimeStatus.DebugPaused))
                runtime.ReportExternalFailure(failure ?? new OperationCanceledException("L+ script was retired."));
        }
    }
}
