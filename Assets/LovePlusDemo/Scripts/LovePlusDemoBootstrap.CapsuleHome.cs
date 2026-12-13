using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusCapsuleHomeGallery loverCapsuleGallery;
        private LovePlusPersistentSession loverCapsuleOwner;
        private LovePlusCapsuleYouthCapture loverYouthCapture;
        private LovePlusCoordinateAppearance loverYouthEntryAppearance;
        private bool capsuleCommonEmptyAtBoot;

        private void ObserveCapsuleBootSource(string saveRoot)
        {
            //Run before creating per-player/common files. Only actual absence
            //of every old record permits the native empty-header initialization.
            capsuleCommonEmptyAtBoot = !File.Exists(saveRoot) && (!Directory.Exists(saveRoot) ||
                !Directory.EnumerateFileSystemEntries(saveRoot).Any(p => p.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                    p.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)));
        }

        private LovePlusCapsuleHomeGallery EnsureLoverCapsuleHomeGallery()
        {
            if (loverCapsuleGallery != null && ReferenceEquals(loverCapsuleOwner, persistentSession)) return loverCapsuleGallery;
            RetireLoverCapsuleHomeGallery();
            var catalog = LovePlusCapsuleGalleryCatalog.LoadResource();
            var history = saveStore.LoadCapsuleHistory(); var progress = saveStore.LoadCapsuleProgress(catalog);
            loverCapsuleGallery = capsuleCommonEmptyAtBoot && history == null && progress == null
                ? LovePlusCapsuleHomeGallery.CreateNativeEmpty(catalog)
                : new LovePlusCapsuleHomeGallery(catalog, history, progress, exportHistory: true);
            loverCapsuleOwner = persistentSession;
            return loverCapsuleGallery;
        }

        private void BeginLoverYouthCapture(LovePlusEventState entry)
        {
            if (entry?.Type != 2 || entry.Subtype != 0x2c) return;
            if (loverYouthCapture?.IsPrepared == true && !loverYouthCapture.IsRetired &&
                !loverYouthCapture.HasStartedProcess && loverYouthCapture.Matches(entry)) return;
            loverYouthCapture?.Dispose(); loverYouthEntryAppearance = null;
            var gallery = EnsureLoverCapsuleHomeGallery();
            loverYouthCapture = new LovePlusCapsuleYouthCapture(gallery, entry, persistentSession.Progression.ProfileGirl);
            loverYouthCapture.Prepare((girl, clock) =>
            {
                var mode = fashionPresentation.BeginActivityAppearanceMode(girl, 1);
                loverYouthEntryAppearance = fashionPresentation.PrepareYouthEntry(girl, clock,
                    persistentSession.Progression, persistentSession.ScenarioState);
                return mode;
            }, _ => loverYouthEntryAppearance?.Copy());
        }

        private void BindLoverYouthCapture(NativeCommandRegistry commands)
        {
            var capture = loverYouthCapture;
            if (capture == null || capture.IsRetired || activePlayMode != DemoPlayMode.ScheduledEvent) return;
            if (!capture.Matches(persistentSession.StoryMode.PendingFollowupEvent) || scheduledInteraction == null)
                throw new InvalidOperationException("Youth loader no longer owns its selected Home descriptor.");
            var runtime = scenarioDriver.Runtime;
            loverCapsuleGallery.BindHistoryCommand(commands, runtime, scheduledInteraction.Process, capture.ValidateCommand);
        }

        private void MarkLoverYouthProcessStarted()
        {
            if (loverYouthCapture == null || activePlayMode != DemoPlayMode.ScheduledEvent) return;
            if (!loverYouthCapture.Matches(persistentSession.StoryMode.PendingFollowupEvent))
                throw new InvalidOperationException("Youth start no longer owns its selected descriptor.");
            loverYouthCapture.MarkProcessStarted();
        }

        private void CompleteLoverYouthReturn()
        {
            var capture = loverYouthCapture; loverYouthCapture = null; loverYouthEntryAppearance = null;
            if (capture == null) return;
            if (capture.HasStartedProcess && !capture.IsRetired) capture.CompleteReturn();
            else capture.Dispose(); //original preparation-failure path retains mode1.
        }

        private void RetireLoverCapsuleHomeGallery()
        {
            CompleteLoverYouthReturn();
            loverCapsuleGallery?.Dispose(); loverCapsuleGallery = null; loverCapsuleOwner = null;
            fashionPresentation?.ResetActivityAppearanceModes();
        }

        private bool IsCurrentYouthPreparation(LovePlusCapsuleYouthCapture capture) =>
            capture == null || ReferenceEquals(capture, loverYouthCapture) && !capture.IsRetired;
    }
}
