using System;
using System.Linq;
using System.Threading.Tasks;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLplusSceneObjectPresenter actorShadow;
        private Task actorShadowLoad;
        private int actorShadowGirl;
        private GameObject actorShadowVisual;
        private Transform actorShadowHipBone;
        private bool actorShadowHipBoneResolved;

        private void UpdateActorShadow()
        {
            if (actorShadow == null) return;
            var model = actorShadow.VisibleObject;
            var visible = scenarioSessionActive && characterRoot.activeSelf &&
                (scenarioFashionSession?.IsActive != true || scenarioFashionSession.HasVisiblePublishedAppearance);
            if (model != null)
            {
                var motion = scenarioFashionSession?.IsActive == true
                    ? scenarioFashionSession.CurrentMotionSelector
                    : characterPresentation.CurrentMotionSelector;
                model.transform.localPosition = ActorShadowPosition();
                model.SetActive(visible && LovePlusNativeSceneObjects.AllowsShadow(motion));
            }
            else if (visible && actorShadowLoad == null)
                actorShadowLoad = LoadActorShadow();
        }

        private Transform ResolveActorShadowHipBone()
        {
            var visual = scenarioFashionSession?.IsActive == true
                ? scenarioFashionSession.ActiveVisual
                : characterAvatar?.ActiveVisual;
            if (visual == null)
            {
                actorShadowVisual = null;
                actorShadowHipBone = null;
                actorShadowHipBoneResolved = false;
                return null;
            }
            if (!ReferenceEquals(visual, actorShadowVisual))
            {
                actorShadowVisual = visual;
                actorShadowHipBone = null;
                actorShadowHipBoneResolved = false;
            }
            if (!actorShadowHipBoneResolved)
            {
                var identity = visual.GetComponent<LovePlusModelIdentity>();
                if (identity != null && (identity.BoneIds != null || identity.ControllerBoneIds != null))
                {
                    identity.BoneTransforms().TryGetValue(12, out actorShadowHipBone);
                    actorShadowHipBoneResolved = true;
                }
            }
            return actorShadowHipBone;
        }

        private Vector3 ActorShadowPosition()
        {
            var zOffsetMeters = .01f * LovePlusNativeSceneObjects.ShadowOffsetCentimeters(actorShadowGirl);
            var hipBone = ResolveActorShadowHipBone();
            if (hipBone == null || actorShadowVisual == null || originalCharacterCoordinateRoot == null)
                return Vector3.forward * zOffsetMeters;
            // Native 0x5bda4c..0x5bdac8: read bone 12 (hip) translation in model space,
            // add DAT_0079d700[girl] (cm) to model-space Z, transform into scene space,
            // and project onto floor (x, 0, z).
            var modelPosition = actorShadowVisual.transform.InverseTransformPoint(hipBone.position);
            modelPosition.z += zOffsetMeters;
            var worldPosition = actorShadowVisual.transform.TransformPoint(modelPosition);
            var scenePosition = originalCharacterCoordinateRoot.InverseTransformPoint(worldPosition);
            return new Vector3(scenePosition.x, 0f, scenePosition.z);
        }

        private async Task LoadActorShadow()
        {
            try
            {
                await actorShadow.PrepareModelAsync(LovePlusNativeSceneObjects.ShadowModel,
                    ActorShadowPosition, configure: LovePlusNativeSceneObjects.ConfigureMaterials, visible: () => false);
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { if (this != null) Debug.LogException(error, this); }
        }

        private void ConfigureScenarioBackgroundPersonality(LovePlusProgressionState progression)
        {
            // 3626e8 reads all three master girl records; 274e60 maps their
            // current personality through 7bd478. The active Lover record is
            // independent of the preserved Friend record. Rebind every scene
            // so selectors 483..485 cannot retain another save's room variant.
            var variants = new int[3];
            for (var girl = 0; girl < variants.Length; girl++)
            {
                var lover = progression.LoverMode;
                var type = lover.IsActive && lover.GirlId == girl
                    ? lover.CharacterType.Value : progression.Relationship((uint)girl).CharacterType;
                variants[girl] = LovePlusLoverQuizContext.BackgroundVariant(girl, type);
            }
            backgroundPresentation.ConfigureStateBytes(variants[0], variants[1], variants[2]);
        }

        private uint ConfigureScenarioBackgroundOwner(
            LovePlusOpeningProfileState profile, bool useFriendScheduleClock, DateTime? presentationClock = null)
        {
            // The controller survives FileSelect and scene changes. Selector 489
            // reads the selected player's room owner, never the title preview.
            backgroundPresentation.ConfigureRoomStyle(profile.RoomStyle);
            var progression = IsDeferredScene ? loverDeferred.Progression :
                activePlayMode == DemoPlayMode.LoverArchiveReplay ? LoverArchiveProgression :
                activePlayMode == DemoPlayMode.LoverDate ? loverDateSession.Progression :
                activePlayMode == DemoPlayMode.LoverTravel ? loverTravelSession.Progression :
                activePlayMode == DemoPlayMode.Skip ? skipSession.Progression :
                activePlayMode == DemoPlayMode.CallingDate ? callingDateSession.Progression :
                activePlayMode == DemoPlayMode.DokodemoDate && dokodemoDateSession != null ? dokodemoDateSession.Progression :
                persistentSession.Progression;
            ConfigureScenarioBackgroundPersonality(progression);
            var season = ResolveScenarioSeason();
            var context = LovePlusDemoStoryFlow.OpeningBackgroundContextMask(season);
            var loverTime = presentationClock ?? CurrentLoverScriptTime;
            if (loverTime.HasValue)
            {
                // 3626e8 / 70e14c consume the script owner's date. Lover
                // events retain their selected timestamp across checkpoint
                // reloads; Friend calendar and opening noon are different owners.
                var loverSeason = LovePlusFriendModeHomeRoomResolver.SeasonIndexForMonth(loverTime.Value.Month);
                var time = LovePlusFriendModeHomeRoomResolver.TimeIndexForSeasonalHour(
                    loverSeason, loverTime.Value.Hour);
                context = (1u << loverSeason) | (0x10u << time);
            }
            else if (useFriendScheduleClock && !persistentSession.Progression.FriendMode.IsCompleted)
            {
                // 4b2964 builds the script date from the current action owner's
                // slot, independently of its grade/history observation slot.
                // 3eab44 passes that date to 3626e8 / 70e14c. MailOwnerSlot may
                // observe a different boundary and must not drive this clock.
                var story = persistentSession.StoryMode;
                var slot = story.Phase == LovePlusStoryModePhase.DayComplete ||
                    LovePlusNaturalDreamTransaction.HasDeferredDayAdvance(persistentSession.ScenarioState)
                    ? LovePlusFriendModeHomeSlot.Completed
                    : (LovePlusFriendModeHomeSlot)persistentSession.Progression.Calendar.DayPart;
                if (story.Phase == LovePlusStoryModePhase.PresentingNormalResult)
                {
                    // Estimate's background is prepared before settlement moves
                    // Calendar to the next slot. A saved playback must restore the
                    // same result's date, not its already-advanced calendar.
                    slot = (LovePlusFriendModeHomeSlot)story.CurrentDaySchedule.Slots
                        .Last(value => value.State == LovePlusScheduleSlotState.Completed).Slot;
                }
                // SleepDream still owns completed slot 4 until its script returns
                // (4cdcd0 / 54ba20 -> 4b26f8), even though Unity cleared the schedule.
                var hour = LovePlusFriendModeHomeRoomResolver.VirtualHourForSlot(slot);
                var time = LovePlusFriendModeHomeRoomResolver.TimeIndexForSeasonalHour(
                    checked((int)season), hour);
                context = (1u << checked((int)season)) | (0x10u << time);
            }
            backgroundPresentation.ConfigureRuntimeContext(context);
            return context;
        }
    }
}
