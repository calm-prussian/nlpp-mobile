using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusNaturalDateUiSmokeTest
    {
        private static string interactionProgressKey;
        private static double interactionProgressAt, interactionDiagnosticAt;

        private static void ObserveInteractionProgress(ScenarioRuntime runtime, LovePlusLoverSkinshipHost host,
            UnityRenewalSkinshipInput input)
        {
            if (!LovePlusObentoCompositionProof.Enabled || host == null) return;
            var kiss = Get<LovePlusRenewalTutorialKissSession>("loverRenewalKiss");
            // Only bound the actual Kiss result poll. Other Date stages
            // can legitimately retain a long timer or a user selection.
            if (kiss == null || host.Stage != LovePlusRenewalSkinshipStage.Kiss ||
                runtime?.PendingTicket?.Kind != ScenarioTicketKind.Timer || runtime.PendingTicket.Label != "renewalKissResult")
            { interactionProgressKey = null; return; }
            var voice = Get<ScenarioRuntimeDriver>("loverRenewalVoiceDriver")?.Runtime;
            var key = host.Stage + ":" + kiss.NativeState + ":" + kiss.Cue + ":" +
                kiss?.AttemptCount + ":" + kiss?.Rounds + ":" + voice?.Status + ":" + voice?.PendingTicket?.Id;
            var now = EditorApplication.timeSinceStartup;
            if (key != interactionProgressKey) { interactionProgressKey = key; interactionProgressAt = now; }
            if (now < interactionDiagnosticAt && now - interactionProgressAt < 90) return;
            interactionDiagnosticAt = now + 5;
            var camera = Get<Camera>("worldCamera");
            var controller = Get<LovePlusCameraPresentationController>("cameraPresentation");
            var leases = (System.Collections.IEnumerable)typeof(LovePlusCameraPresentationController)
                .GetField("activityFramingLeases", Private).GetValue(controller);
            var value = new
            {
                stage = lastStage, pending = runtime?.PendingTicket?.ToString(), stableSeconds = now - interactionProgressAt,
                host.Stage, host.PersonEyes, host.InterruptEnabled, inputActive = input?.Active,
                inputOwner = Get<string>("loverRenewalInputOwner"), paused = Get<bool>("loverRenewalPaused"),
                kiss = kiss == null ? null : new { kiss.NativeState, kiss.Cue, kiss.AttemptCount, kiss.Rounds,
                    kiss.AcceptingInput, kiss.Completed, kiss.GoodCount, kiss.BadCount, kiss.RemainingHearts },
                voiceBusy = VoiceBusy(), voiceLoading = Get<bool>("loverRenewalVoiceLoading"),
                voiceRuntime = voice?.Status.ToString(), voicePending = voice?.PendingTicket?.ToString(),
                voiceSequence = Get<UnityScenarioPresentationSink>("scenarioPresentation").IsVoiceSequencePlaying,
                // Diagnostic inventory only: the shared host also owns BGM/SE.
                audioSources = demo.GetComponents<AudioSource>().Select(s => new { s.name, clip = s.clip?.name,
                    s.isPlaying, s.time, s.volume, s.mute, s.loop }).ToArray(),
                camera.fieldOfView, camera.aspect, cameraPosition = new[] { camera.transform.position.x,
                    camera.transform.position.y, camera.transform.position.z }, framingLeases = leases.Cast<object>().Count()
            };
            var json = JsonConvert.SerializeObject(value, Formatting.Indented);
            File.WriteAllText(Path.Combine(output, "interaction-progress.json"), json);
            Debug.Log("LOVEPLUS_DATE_INTERACTION_PROGRESS: " + JsonConvert.SerializeObject(value));
            if (now - interactionProgressAt >= 90)
            {
                Capture("interaction-no-progress");
                throw new InvalidOperationException("Interaction had no actual state/ticket/attempt progress for90s: " + json);
            }
        }
    }
}
