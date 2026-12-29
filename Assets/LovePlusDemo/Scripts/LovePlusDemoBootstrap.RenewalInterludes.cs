using System;
using System.Collections;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private uint renewalInterludeCommand;
        private int renewalInterludeRevision;
        private double renewalResponseDeadline = double.NegativeInfinity;
        private double renewalResponsePausedAt;
        private Coroutine renewalRomanticHeartbeat;
        private int renewalRomanticHeartbeatGeneration = -1;

        private void SetRenewalResponseTimer(double seconds) =>
            renewalResponseDeadline = Time.realtimeSinceStartupAsDouble + seconds;

        private static bool IsRenewalInterludeCommand(uint command) => command is >= 1151 and <= 1158 or 1177;

        private void ConfigureRenewalInterludes(NativeCommandRegistry commands, bool debugTransition = false)
        {
            loverRenewalHost.BindNativeKissPresentation(loverRenewalParent, ScheduleNativeKissProgress, BeginRenewalInterlude);
            if (!debugTransition) return;
            // The Myroom preview runs a presentation slice in its own VM.
            // Its parent keeps the scripted controller and save transaction.
            foreach (var command in new uint[] { 1153, 1154, 1155 })
                commands.Register(command, context =>
                {
                    if (!ReferenceEquals(context.Runtime, myroomDebugTransitionDriver?.Runtime) || loverRenewalHost == null)
                        throw new InvalidOperationException("The debug renewal transition has lost its parent controller.");
                    BeginRenewalInterlude(command);
                    return ScenarioCommandResult.Completed(1);
                }, replace: true);
        }

        private void BeginRenewalInterlude(uint command)
        {
            var kissInterlude = command is >= 1155 and <= 1158;
            renewalInterludeCommand = command;
            var revision = ++renewalInterludeRevision;
            StartCoroutine(GuardRenewalInterlude(kissInterlude
                ? PresentNativeKissInterlude((int)command, loverRenewalGeneration, revision)
                : PresentRenewalInterlude((int)command, loverRenewalGeneration, revision)));
        }

        private bool ClaimRenewalInterludeInput(int command)
        {
            var owner = loverRenewalInputOwner;
            if (owner == null) return true;
            var completingInput = command switch
            {
                1152 => loverRenewalTouch?.Result > 0,
                1154 or 1177 => loverRenewalRomantic?.Result > 0,
                1156 => loverRenewalKiss?.Result > 0,
                _ => false
            };
            if (loverRenewalHost.OwnsProgress(owner))
            {
                if (completingInput) return false;
                loverRenewalHost.Close(owner);
            }
            RetireRenewalStageInput();
            return true;
        }

        private IEnumerator GuardRenewalInterlude(IEnumerator routine)
        {
            while (true)
            {
                object current;
                try
                {
                    if (!routine.MoveNext()) yield break;
                    current = routine.Current;
                }
                catch (Exception exception) { FailLoverRenewal(exception); yield break; }
                yield return current;
            }
        }

        private bool OwnsRenewalInterlude(int generation, int revision) =>
            generation == loverRenewalGeneration && revision == renewalInterludeRevision;

        private IEnumerator PresentNativeKissInterlude(int command, int generation, int revision)
        {
            bool Current() => OwnsRenewalInterlude(generation, revision);
            while (Current())
            {
                yield return null;
                if (!Current()) yield break;
                if (!loverRenewalPaused && ClaimRenewalInterludeInput(command)) break;
            }
            if (!Current()) yield break;
            var host = loverRenewalHost;
            if (command is 1155 or 1156)
            {
                if (command == 1155) host.PrepareKissPresentation();
                ShowLoverRenewalFeedback();
                loverRenewalFeedback.PlayNativeTransition(command == 1155 ? 7 : 9);
                if (command == 1155)
                {
                    loverRenewalFeedback.PlayNativeTransition(8); // 559a00 replaces both slots in the same update.
                    loverRenewalFeedback.HideStageHud();
                }
                do
                {
                    yield return null;
                    if (!Current()) yield break;
                    if (!loverRenewalPaused) loverRenewalFeedback.AdvanceHiddenNativeInterlude();
                } while (loverRenewalPaused || !loverRenewalFeedback.NativeKissTransitionReady);

                if (command == 1155)
                {
                    loverRenewalFeedback.PlayNativeKissEntrance(host.Hearts);
                    do
                    {
                        yield return null;
                        if (!Current()) yield break;
                        if (!loverRenewalPaused) loverRenewalFeedback.AdvanceHiddenNativeInterlude();
                    } while (loverRenewalPaused || !loverRenewalFeedback.FinishNativeKissEntrance());
                    do
                    {
                        yield return null;
                        if (!Current()) yield break;
                    } while (loverRenewalPaused || !loverRenewalFeedback.NativeKissLayoutReady);
                }
                else
                {
                    loverRenewalFeedback.HideStageHud();
                    loverRenewalFeedback.ResetStage();
                    loverRenewalFeedback.ClearNativeTransition();
                    loverRenewalFeedback.gameObject.SetActive(false);
                }
            }
            else
            {
                if (command == 1158) loverRenewalFeedback?.ClearNativeTransition();
                do
                {
                    yield return null;
                    if (!Current()) yield break;
                } while (loverRenewalPaused);
                if (command == 1157) host.PublishNativeKissInterludeResult();
                var voice = host.SelectInterlude(command, loverRenewalKiss?.HighestMode ?? 0, loverRenewalKiss?.ChainCount ?? 0);
                if (voice.HasValue)
                {
                    var request = voice.Value;
                    var token = loverRenewalVoices.Select(host.GirlId, request.Category, 0, request.Context, request.Reaction);
                    if (token != 0) QueueLoverRenewalVoice(token, fadeCurrent: true, replaceScene: true);
                }
                if (command == 1158)
                {
                    // 56ec90 polls timer 2 already running on this controller.
                    do
                    {
                        yield return null;
                        if (!Current()) yield break;
                    } while (loverRenewalPaused || Time.realtimeSinceStartupAsDouble < renewalResponseDeadline || LoverRenewalVoiceBusy);
                }
            }

            if (command is 1155 or 1156) host.PublishNativeKissInterludeResult();
            do
            {
                yield return null;
                if (!Current()) yield break;
            } while (loverRenewalPaused);
            if (command == 1156)
                scenarioFashionSession.PlayMotion(692, false, new uint[] { 10, 1000, 692 });
            if (command == 1158)
            {
                host.PublishNativeKissInterludeResult();
                if (loverRenewalSubtitle != null) loverRenewalSubtitle.gameObject.SetActive(false);
                if (loverRenewalFeedback != null) loverRenewalFeedback.gameObject.SetActive(false);
            }
            renewalInterludeCommand = 0;
        }

        private IEnumerator PresentRenewalInterlude(int command, int generation, int revision)
        {
            bool Current() => OwnsRenewalInterlude(generation, revision);
            do
            {
                yield return null;
                if (!Current()) yield break;
            } while (loverRenewalPaused || !ClaimRenewalInterludeInput(command));

            var host = loverRenewalHost;
            var slot = command switch
            {
                1151 => 0,
                1152 => 2,
                1153 => 3,
                1154 when host.TotalResult == 0 => 6,
                1154 when host.TotalResult == 2 => 5,
                _ => -1
            };
            if (command is 1151 or 1152 or 1154) StopRenewalRomanticHeartbeat();
            if (command == 1151)
            {
                var budget = PrepareNativeRenewalTouch();
                loverRenewalTouch = null;
                loverRenewalRomantic = null;
                loverRenewalKiss = null;
                ShowLoverRenewalFeedback();
                loverRenewalFeedback.PlayNativeTouchEntrance(budget, host.TouchScore);
            }
            else if (slot >= 0 || command == 1177) ShowLoverRenewalFeedback();

            if (slot >= 0) loverRenewalFeedback.PlayNativeTransition(slot);
            if (command == 1152) loverRenewalFeedback.StopNativeTouchPulse();
            switch (command)
            {
                case 1152 when host.TouchScore < LovePlusRenewalParameters.At(0x208):
                    loverRenewalFeedback.PlayNativeGaugeExit(7);
                    PlayLoverRenewalSound(0x010003c7);
                    break;
                case 1153:
                    loverRenewalFeedback.PlayNativeRomanticEntrance();
                    StartRenewalRomanticHeartbeat();
                    break;
                case 1154 when slot >= 0:
                    loverRenewalFeedback.PlayNativeGaugeExit(6);
                    break;
                case 1177:
                    loverRenewalFeedback.PlayNativeKissDecline();
                    break;
            }

            //56ef64/56f344/56fbb0/56ed8c wait the selected DMST pair.
            //56f9dc instead polls the icon controllers running act03.
            if (slot >= 0 || command == 1177)
            {
                do
                {
                    yield return null;
                    if (!Current()) yield break;
                    if (!loverRenewalPaused) loverRenewalFeedback.AdvanceHiddenNativeInterlude();
                } while (loverRenewalPaused || (slot >= 0 ? !loverRenewalFeedback.NativeKissTransitionReady :
                    !loverRenewalFeedback.NativeKissDeclineReady));
            }

            if (command == 1151)
            {
                do
                {
                    yield return null;
                    if (!Current()) yield break;
                } while (loverRenewalPaused || !loverRenewalFeedback.NativeKissLayoutReady);
            }
            if (command == 1153)
                LovePlusProcessPersonEyesCommands.ForProcess(loverRenewalParent)?.SetMode(2);

            if (slot >= 0 || command == 1177)
            {
                do
                {
                    yield return null;
                    if (!Current()) yield break;
                } while (loverRenewalPaused);
            }

            if (command == 1153)
            {
                var voice = host.SelectInterlude(command, 0, 0);
                if (voice is { } request)
                {
                    var token = loverRenewalVoices.Select(host.GirlId, request.Category, 0, request.Context, request.Reaction);
                    if (token != 0) QueueLoverRenewalVoice(token, fadeCurrent: true, replaceScene: true);
                }
                //56fcc4 polls timer2 already running on this controller.
                do
                {
                    yield return null;
                    if (!Current()) yield break;
                } while (loverRenewalPaused || Time.realtimeSinceStartupAsDouble < renewalResponseDeadline || LoverRenewalVoiceBusy);
                do
                {
                    yield return null;
                    if (!Current()) yield break;
                } while (loverRenewalPaused);
            }

            if (command == 1152) host.FinishTouchPresentation();
            if (command == 1154 && host.TotalResult == 0)
                loverRenewalFeedback.FinishNativeRomanticSuccessInterlude();
            host.PublishNativeKissInterludeResult();
            if (command == 1177) FinishRenewalInterludeLayout();
            do
            {
                yield return null;
                if (!Current()) yield break;
            } while (loverRenewalPaused);

            if (command == 1152)
            {
                FinishRenewalInterludeLayout();
                LovePlusProcessPersonEyesCommands.ForProcess(loverRenewalParent)?.SetMode(2);
            }
            if (command == 1154 && host.TotalResult == 2)
            {
                FinishRenewalInterludeLayout();
                scenarioFashionSession.PlayMotion(692, false, new uint[] { 10, 1000, 692 });
            }
            if (command is 1151 or 1153) loverRenewalFeedback.ClearNativeTransition();
            if (command == 1153 && loverRenewalSubtitle != null)
                loverRenewalSubtitle.gameObject.SetActive(false);
            renewalInterludeCommand = 0;
        }

        private void FinishRenewalInterludeLayout()
        {
            loverRenewalFeedback.HideStageHud();
            loverRenewalFeedback.ClearNativeTransition();
            loverRenewalFeedback.gameObject.SetActive(false);
        }

        private void StartRenewalRomanticHeartbeat()
        {
            if (renewalRomanticHeartbeat != null && renewalRomanticHeartbeatGeneration == loverRenewalGeneration) return;
            StopRenewalRomanticHeartbeat();
            renewalRomanticHeartbeatGeneration = loverRenewalGeneration;
            renewalRomanticHeartbeat = StartCoroutine(PumpRenewalRomanticHeartbeat(loverRenewalGeneration));
        }

        private void StopRenewalRomanticHeartbeat()
        {
            if (renewalRomanticHeartbeat == null) return;
            StopCoroutine(renewalRomanticHeartbeat);
            renewalRomanticHeartbeat = null;
        }

        private IEnumerator PumpRenewalRomanticHeartbeat(int generation)
        {
            var delay = 0f;
            while (generation == loverRenewalGeneration)
            {
                yield return null;
                if (generation != loverRenewalGeneration) yield break;
                if (loverRenewalPaused || (delay -= Time.unscaledDeltaTime) > 0) continue;
                //56fbb0 and the Romantic mark updates use the processed mark count.
                var kisses = loverRenewalRomantic?.Kisses ?? 0;
                delay = .8f + (5 - kisses) * .7f * .2f;
                PlayLoverRenewalSound(0x41000013);
            }
        }
    }
}
