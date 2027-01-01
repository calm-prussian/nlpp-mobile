using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusHomeStudioPresentationOwner homeStudioPresentation;
        private LovePlusPersistentSession homeStudioSession;

        private LovePlusHomeStudioPresentationOwner EnsureHomeScenePresentation()
        {
            if (homeStudioPresentation != null && !homeStudioPresentation.IsRetired &&
                ReferenceEquals(homeStudioSession, persistentSession)) return homeStudioPresentation;
            RetireHomeScenePresentation();
            homeStudioSession = persistentSession;
            homeStudioPresentation = new LovePlusHomeStudioPresentationOwner();
            return homeStudioPresentation;
        }

        private void RetireHomeScenePresentation()
        {
            if (homeStudioPresentation != null)
                fashionPresentation?.ReleaseScriptItemMaskOwner(homeStudioPresentation.FashionManagerOwner);
            homeStudioPresentation?.Dispose();
            homeStudioPresentation = null;
            homeStudioSession = null;
        }

        private void ReleaseHomeScenePresentationBinding(ScenarioRuntime runtime) => homeStudioPresentation?.Release(runtime);

        private void ConfigureCameraCommandOwners(ScenarioRuntime runtime, Action validateOwner)
        {
            //54d38c/54f304 bind B5.fc to its actual manager slot6 C2. C2+74
            //is the native33 raw argument, not the renderer's converted axis.
            LovePlusHomeStudioPresentationOwner home = null;
            LovePlusOrdinaryScenePresentationState studio = null;
            if (!eventGalleryReplay && (activePlayMode == DemoPlayMode.LplusHome ||
                activePlayMode == DemoPlayMode.CallingDate ||
                IsScheduledLoverScene && ScheduledLoverProgression?.LoverMode.IsActive == true ||
                activePlayMode == DemoPlayMode.LoverArchiveReplay && loverArchiveEvent != null))
                studio = (home = EnsureHomeScenePresentation()).State;
            else if (activePlayMode == DemoPlayMode.LoverDate && ReferenceEquals(renewalDateOwner, loverDateSession))
                studio = ordinaryScenePresentation;
            else if (activePlayMode == DemoPlayMode.LoverTravel)
                studio = loverTravelSession?.ScenePresentation;
            else if (activePlayMode != DemoPlayMode.FriendTelephone && activePlayMode != DemoPlayMode.LoverTelephone)
                studio = new LovePlusOrdinaryScenePresentationState();
            var actualStudio = studio;
            LovePlusCameraPresentationCommands.Bind(runtime, new LovePlusCameraPresentationCommands.Inputs
            {
                ProcessOwner = (object)runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process ?? (object)runtime,
                Studio = actualStudio,
                CameraAxis = () => actualStudio?.CurrentCharacterAxis,
                CanRemapOutdoorCamera = () =>
                {
                    if (!runtime.ScriptWeather.HasValue) return false;
                    var requestedGirl = LovePlusScriptProcessCommands.GetProcess(runtime)?.StudioGirl ?? uint.MaxValue;
                    var body = requestedGirl < LovePlusCharacterAxes.CharacterCount
                        ? CaptureInteractionQueryAppearance(requestedGirl)?.Cloth[0]
                        : null;
                    return LovePlusScriptUmbrella.CameraRemapAllowed(runtime.ScriptWeather.Value,
                        activePlayMode == DemoPlayMode.LplusHome, CaptureUmbrellaQueryBackground(), body);
                },
                PublishCameraAxis = actualStudio == null ? null : (Action<uint>)actualStudio.ObserveCharacterAxis,
                Validate = () =>
                {
                    validateOwner?.Invoke();
                    if (home != null && (home.IsRetired || !ReferenceEquals(homeStudioPresentation, home)))
                        throw new InvalidOperationException("Camera C2 belongs to a retired Home.");
                    if (activePlayMode == DemoPlayMode.LoverDate &&
                        !ReferenceEquals(ordinaryScenePresentation, actualStudio))
                        throw new InvalidOperationException("Camera C2 belongs to a retired DatePlay.");
                    if (activePlayMode == DemoPlayMode.LoverTravel &&
                        !ReferenceEquals(loverTravelSession?.ScenePresentation, actualStudio))
                        throw new InvalidOperationException("Camera C2 belongs to a retired TripHome.");
                }
            });
            //Bind the actual global CameraUI before the VM can synchronously
            //execute954; waiting for the next photography frame would borrow
            //a scene-local placeholder's film/configuration instead.
            var photograph = ActiveStoryCamera ?? loverQuizActivity?.Photography;
            if (photograph != null)
            {
                photograph.BindGlobalCameraOwner(UnityScenarioGyroInputSource.AcquireCameraUiOwner);
                if (actualStudio != null) photograph.Studio.BindPresentation(actualStudio);
            }
        }

        private void PrepareHomeScenePresentation(DemoPlayMode mode)
        {
            if (mode == DemoPlayMode.CallingDate || mode == DemoPlayMode.LoverDeferredEvent ||
                mode == DemoPlayMode.Skip && skipSession != null && !skipMailLimitNotice ||
                mode == DemoPlayMode.ScheduledEvent && persistentSession.Progression.LoverMode.IsActive)
                EnsureHomeScenePresentation();
        }

        private void ConfigureHomeSceneBackup(NativeCommandRegistry commands)
        {
            if (activePlayMode != DemoPlayMode.CallingDate && !IsScheduledLoverScene) return;
            if (ScheduledLoverProgression?.LoverMode.IsActive != true) return;
            var runtime = scenarioDriver?.Runtime ?? throw new InvalidOperationException("Home studio has no active script.");
            var owner = EnsureHomeScenePresentation();
            owner.BindBackup(commands, runtime,
                (camera, duration) => cameraPresentation.RestoreInteractionCamera(camera, duration),
                motion => scenarioFashionSession.PlayMotion(motion, false, new uint[] { 0, 1000, motion }),
                validate: () =>
                {
                    if (!ReferenceEquals(homeStudioPresentation, owner) || !ReferenceEquals(scenarioDriver?.Runtime, runtime))
                        throw new InvalidOperationException("Home studio belongs to a retired root or script.");
                }, dialogueCache: scheduledInteraction == null ? null : scheduledDialogueCache,
                presentation: scenarioPresentation, background: backgroundPresentation);
        }
    }
}
