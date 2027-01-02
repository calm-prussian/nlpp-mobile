using System;
using LovePlus.Diagnostics;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Presents structurally verified SceneData record dispatches and creates
    /// explicit VM suspension tickets. Choice tickets use the original state-16
    /// result contract: a 1-based selection is written to argument[0] on resume.
    /// Opcode 0x16 is a nested script call handled by ScenarioRuntime and never
    /// enters this SceneData presentation adapter.
    /// </summary>
    public sealed class SceneDataPresentationDispatchHandler : IScenarioDispatchHandler
    {
        private readonly SceneDataDispatchBinding dispatchBinding;
        private readonly SceneDataPresentationBinding presentationBinding;
        private readonly SceneDataPresentationCatalog catalog;
        private readonly IScenarioPresentationSink presentation;
        private readonly IScenarioScreenSink screen;
        private readonly bool autoFadeInOnDispatch;

        public SceneDataPresentationDispatchHandler(
            SceneDataDispatchBinding dispatchBinding,
            SceneDataPresentationBinding presentationBinding,
            IScenarioPresentationSink presentation,
            IScenarioScreenSink screen = null,
            bool autoFadeInOnDispatch = true)
        {
            this.dispatchBinding = dispatchBinding ??
                throw new ArgumentNullException(nameof(dispatchBinding));
            this.presentationBinding = presentationBinding ??
                throw new ArgumentNullException(nameof(presentationBinding));
            this.presentation = presentation ??
                throw new ArgumentNullException(nameof(presentation));
            this.screen = screen;
            this.autoFadeInOnDispatch = autoFadeInOnDispatch;
        }

        public SceneDataPresentationDispatchHandler(
            SceneDataPresentationCatalog catalog,
            IScenarioPresentationSink presentation,
            IScenarioScreenSink screen = null,
            bool autoFadeInOnDispatch = true)
        {
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            this.presentation = presentation ??
                throw new ArgumentNullException(nameof(presentation));
            this.screen = screen;
            this.autoFadeInOnDispatch = autoFadeInOnDispatch;
        }

        public ScenarioCommandResult Execute(
            ScenarioRuntime runtime,
            ScenarioOperation operation)
        {
            var activeDispatch = catalog == null
                ? dispatchBinding
                : catalog.RequireDispatchBinding(runtime.CurrentScenarioObject);
            var activePresentation = catalog == null
                ? presentationBinding
                : catalog.RequirePresentationBinding(runtime.CurrentScenarioObject);
            var resolution = activeDispatch.Resolve(operation);
            if (!resolution.IsRecordDispatch)
            {
                throw new InvalidOperationException(
                    "DISPATCH_TOKEN64 must be executed by ScenarioRuntime, not a SceneData handler.");
            }

            if (resolution.Operation == "dispatch_id_group")
            {
                if (autoFadeInOnDispatch)
                    (screen as IScenarioAutoFadeScreenSink)?.AutoFadeInOnSceneDispatch();
                (presentation as IScenarioVoiceSequenceSink)?.StopVoiceSequence();
                activePresentation.PresentChoiceRecords(resolution.Records, presentation);
                LovePlusDiagnosticLogger.RuntimeService?.LogVmSceneRecord(
                    DiagnosticSceneRecordKind.ChoiceGroup,
                    activePresentation.SceneObjectId,
                    resolution.Records.Count > 0 ? resolution.Records[0].index : -1,
                    0u,
                    0,
                    checked((uint)resolution.Records.Count));
                return ScenarioCommandResult.Suspended(
                    new ScenarioAsyncTicket(
                        ScenarioTicketKind.Choice,
                        checked((uint)resolution.Records.Count),
                        $"{activePresentation.SceneObjectId} choice group",
                        ScenarioResumeValueBinding.ArgumentSlot0AndOperationResult));
            }

            if (resolution.Records.Count == 1)
            {
                if (autoFadeInOnDispatch)
                    (screen as IScenarioAutoFadeScreenSink)?.AutoFadeInOnSceneDispatch();
                var record = resolution.Records[0];
                var line = activePresentation.PresentSingleRecord(record.index, presentation);
                (presentation as IScenarioDialogueCacheSink)?.CacheDispatchedDialogue(line);
                if (line.VoiceCues.Count > 0)
                {
                    (presentation as IScenarioVoiceSequenceSink)?.PlayVoiceSequence(
                        line.VoiceCues);
                }
                LovePlusDiagnosticLogger.RuntimeService?.LogVmSceneRecord(
                    DiagnosticSceneRecordKind.Dialogue,
                    activePresentation.SceneObjectId,
                    record.index,
                    line.VoiceCues.Count > 0 ? line.VoiceCues[0].VoiceId : 0u,
                    line.VoiceCues.Count,
                    0u);
                return ScenarioCommandResult.Suspended(
                    new ScenarioAsyncTicket(
                        ScenarioTicketKind.Dialogue,
                        checked((uint)record.index),
                        $"{activePresentation.SceneObjectId} dialogue record {record.index}"));
            }

            throw new FormatException("SceneData dispatch resolution has an unsupported record kind.");
        }
    }
}
