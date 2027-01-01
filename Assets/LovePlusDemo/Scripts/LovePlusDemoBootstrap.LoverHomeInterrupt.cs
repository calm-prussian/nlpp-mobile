using System;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private const ulong LoverAllowanceToken = 0x1000460064000000UL;
        private LovePlusMyroomSaveDialog loverAllowanceNotice;
        private ScenarioRuntime loverAllowanceNoticeRuntime;
        private LovePlusLoverScriptProcessState loverAllowanceNoticeProcess;
        private ScenarioAsyncTicket loverAllowanceNoticeTicket;
        private bool loverAllowanceNoticeAccepted;

        private void ConfigureLoverAllowance(NativeCommandRegistry commands)
        {
            if (storyModeSession.StoryMode.PendingFollowupEvent?.Token != LoverAllowanceToken) return;
            EnsureLoverRoomShell();
            var runtime = scenarioDriver.Runtime;
            var wallet = persistentSession.Progression.LoverMode.Wallet ??
                throw new NotSupportedException("Original monthly allowance requires the player's wallet.");
            void RequireCurrent(NativeCommandContext context)
            {
                if (!ReferenceEquals(context.Runtime, runtime) || !ReferenceEquals(scenarioDriver?.Runtime, runtime) ||
                    !ReferenceEquals(persistentSession.ScenarioState, runtime.GameState) ||
                    !ReferenceEquals(persistentSession.Progression.LoverMode.Wallet, wallet) ||
                    !persistentSession.HasScheduledEventCheckpoint)
                    throw new InvalidOperationException("Monthly allowance belongs to a retired Home event.");
            }

            commands.Register(1019, context =>
            {
                RequireCurrent(context);
                return LovePlusLoverWallet.ExecuteAllowance(context, wallet);
            }, replace: true);
            commands.Register(1038, context =>
            {
                RequireCurrent(context);
                return LovePlusProcessRichTextCommands.Execute(context);
            }, replace: true);
            commands.Register(1022, context =>
            {
                RequireCurrent(context);
                var count = context.Arguments.Count;
                var process = count >= 4 ? LovePlusScriptProcessCommands.GetProcess(runtime) : null;
                if (process != null)
                {
                    if (context.RequireLastArgument() != 45 || context.Arguments[count - 2] != 1 ||
                        context.Arguments[count - 3] != 1 || context.Arguments[count - 4] != 8)
                        throw new NotSupportedException("Unsupported original monthly allowance notice.");
                    LovePlusProcessRichTextCommands.ConsumePending(runtime, out var amount, out var balance);
                    if (amount == null || balance == null)
                        throw new InvalidOperationException("Monthly allowance has no prepared system message arguments.");
                    var template = LovePlusFriendMailTextCatalog.LoadFromResources().Resolve(0x1901,
                        LovePlusLplusPresentation.DialogTextIndex(45, 1));
                    var fragments = template.Split(new[] { "%s" }, StringSplitOptions.None);
                    if (fragments.Length != 3) throw new FormatException("Monthly allowance notice requires two text slots.");
                    var message = fragments[0] + amount + fragments[1] + balance + fragments[2];
                    ShowLoverAllowanceNotice(runtime, process, message);
                }
                return ScenarioCommandResult.Completed((uint)count);
            }, replace: true);
        }

        private void ShowLoverAllowanceNotice(ScenarioRuntime runtime, LovePlusLoverScriptProcessState process, string message)
        {
            if (loverAllowanceNotice == null)
            {
                loverAllowanceNotice = gameObject.AddComponent<LovePlusMyroomSaveDialog>();
                loverAllowanceNotice.Initialize(safeAreaRoot, uiFont, () => false, null,
                    selector => audioPresentation.PlayFrameSynchronizedEffect(selector));
            }
            var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Dialogue, 1022, "lover-monthly-allowance");
            loverAllowanceNoticeRuntime = runtime;
            loverAllowanceNoticeProcess = process;
            loverAllowanceNoticeTicket = ticket;
            loverAllowanceNotice.ShowMessage(message, () =>
            {
                if (ReferenceEquals(loverAllowanceNoticeTicket, ticket)) TryDismissLoverAllowanceNotice();
            });
        }

        private bool TryDismissLoverAllowanceNotice()
        {
            if (!OwnsLoverAllowanceNotice(scenarioDriver?.Runtime, loverAllowanceNoticeTicket))
                return false;
            var runtime = loverAllowanceNoticeRuntime;
            var pending = runtime.PendingTicket;
            if (ReferenceEquals(pending, loverAllowanceNoticeTicket))
            {
                PublishLoverAllowanceNoticeResult(runtime);
                scenarioDriver.ResumePending();
                return true;
            }
            if (!AllPresentationBarrier.OwnsScopedWait(runtime, pending) ||
                !runtime.RegisteredAsyncCommands.Contains(1022u))
                return false;
            loverAllowanceNoticeAccepted = true;
            if (AllPresentationBarrier.IsComplete(pending)) scenarioDriver.ResumePending();
            return true;
        }

        private bool PollLoverAllowanceNotice(ScenarioRuntime runtime, ScenarioAsyncTicket notice)
        {
            if (!OwnsLoverAllowanceNotice(runtime, notice)) return false;
            if (!loverAllowanceNoticeAccepted) return true;
            PublishLoverAllowanceNoticeResult(runtime);
            return false;
        }

        private bool OwnsLoverAllowanceNotice(ScenarioRuntime runtime, ScenarioAsyncTicket notice) =>
            runtime != null && notice != null && ReferenceEquals(runtime, loverAllowanceNoticeRuntime) &&
            ReferenceEquals(notice, loverAllowanceNoticeTicket) &&
            runtime.Status is not (ScenarioRuntimeStatus.Completed or ScenarioRuntimeStatus.Faulted) &&
            ReferenceEquals(loverAllowanceNoticeProcess, LovePlusScriptProcessCommands.GetProcess(runtime));

        private void PublishLoverAllowanceNoticeResult(ScenarioRuntime runtime)
        {
            // 3ec80c publishes the one-button popup's accepted result to VM global0.
            runtime.GameState.WriteGlobal(0, 1);
            RetireLoverAllowanceNotice();
        }

        private void RetireLoverAllowanceNotice()
        {
            loverAllowanceNoticeRuntime = null;
            loverAllowanceNoticeProcess = null;
            loverAllowanceNoticeTicket = null;
            loverAllowanceNoticeAccepted = false;
            loverAllowanceNotice?.HideImmediately();
        }

        private bool loverWakeupSoonEvaluated;
        private DateTime? loverWakeupSoonDay;

        private void ResetLoverWakeupSoonGate()
        {
            loverWakeupSoonEvaluated = false;
            loverWakeupSoonDay = null;
        }

        private LovePlusLoverDreamConditionContext CreateLoverHomeInterruptConditionContext(
            ScenarioGameState state, DateTime now)
        {
            var progression = persistentSession.Progression;
            var calendar = new LovePlusLoverCalendar(persistentSession.StoryMode.Profile,
                progression.ProfileConfessionDate, progression.LoverMode.GirlId);
            var weather = LovePlusLoverWeatherResolver.TryApply(state, now, calendar.ForcedSunny(now));
            var input = new LovePlusLoverDreamProgressionInput(progression, now,
                bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                scenarioState: state, playerProfile: persistentSession.StoryMode.Profile,
                weatherAvailable: weather, currentDay: storyModeSession.LoverCurrentDay, calendarEnabled: true)
            {
                NativeClockTime = now, IsFriendContext = false, IgnoreFixedStudySessionCapacity = true,
                StorageTaskPresent = false
            };
            return new LovePlusLoverDreamConditionContext(state, input);
        }

        // Original condition295 reads the optional 3DS storage task,
        // which the Unity save store does not create.
        private bool TryDispatchLoverHomeInterrupt(bool includeWakeupSoon = true)
        {
            try
            {
                var now = storyModeSession.LoverCurrentDay.ObservedAt.Value;
                var currentDay = storyModeSession.LoverCurrentDay?.Date;
                if (loverWakeupSoonDay != currentDay)
                {
                    loverWakeupSoonDay = currentDay;
                    loverWakeupSoonEvaluated = false;
                }

                LovePlusEventState selected = null;
                if ((includeWakeupSoon && !loverWakeupSoonEvaluated) ||
                    storyModeSession.StoryMode.PendingFollowupEvent?.Type == 4)
                {
                    // 4b38c8/4b1d24 -> state 0xb (4b7d4c -> 3b38bc wakeup_soon) runs once per
                    // Home entry/wakeup before transitioning to state 0xc (4b8630 rtc_event_interrupt).
                    loverWakeupSoonEvaluated = true;
                    selected = storyModeSession.TryBeginLoverWakeupSoon(now, state =>
                    {
                        var conditions = CreateLoverHomeInterruptConditionContext(state, now);
                        return LovePlusLoverHomeInterruptResolver.ResolveWakeupSoon(state, now, 0x38, 0,
                            LovePlusLoverSleepEventResolver.LoadFromResources(), conditions.Evaluate,
                            count => (int)state.NextRandom((uint)count));
                    });
                }

                selected ??= storyModeSession.TryBeginMandatoryLoverTutorial(now);
                selected ??= storyModeSession.TryBeginLoverHomeInterrupt(now, state =>
                {
                    var conditions = CreateLoverHomeInterruptConditionContext(state, now);
                    return LovePlusLoverHomeInterruptResolver.Resolve(state, now, 0x38, 0,
                        LovePlusLoverSleepEventResolver.LoadFromResources(), conditions.Evaluate,
                        count => (int)state.NextRandom((uint)count));
                });
                if (selected == null) return false;
                StartScheduledStoryEvent(selected);
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning("LOVEPLUS_LOVER_HOME_INTERRUPT_UNAVAILABLE: " + error);
                return storyModeSession.IsExecutingLoverHomeInterrupt;
            }
        }
    }
}
