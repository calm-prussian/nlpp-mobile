using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private const uint EnoshimaInvited = 0x94003a17, EnoshimaInviteDaily = 0x04000642, EnoshimaOutingDaily = 0x0400063d;
        private static bool testEnoshima, enoshimaInvited, enoshimaEntered;
        private static int enoshimaBackgroundPixels;
        private static bool enoshimaEventPhotographSeen;
        private static string enoshimaPhotograph;
        private static int enoshimaFilm, enoshimaPhotographs;
        private static GameObject enoshimaLastShotView;
        private static LovePlusRenewalUiInputDriver enoshimaInteraction;
        private static DateTime enoshimaClock;
        private static uint enoshimaCount;
        private static ScenarioRuntime enoshimaObserved;
        private static readonly List<object> enoshimaCommands = new List<object>();
        private static readonly List<ulong> enoshimaRoots = new List<ulong>();

        public static void RunEnoshimaFromCommandLine()
        {
            Run(false);
            testEnoshima = true; enoshimaInvited = enoshimaEntered = false;
            enoshimaBackgroundPixels = 0;
            enoshimaEventPhotographSeen = false;
            enoshimaClock = new DateTime(2027, 8, 6, 12, 0, 0);
            enoshimaPhotograph = null;
            enoshimaFilm = enoshimaPhotographs = 0;
            enoshimaLastShotView = null;
            enoshimaInteraction = null;
            enoshimaObserved = null; enoshimaCommands.Clear(); enoshimaRoots.Clear();
            ResetDeferredObento(6); deferredPhase = 8;
        }

        private static void InitializeEnoshima(LovePlusPersistentSession live)
        {
            var path = Environment.GetEnvironmentVariable("LOVEPLUS_ENOSHIMA_UI_SOURCE_SAVE");
            var document = LovePlusSaveCodec.Deserialize(File.ReadAllText(path));
            var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
            store.Save(live.SlotName, document);
            Require(live.TryLoad() && live.Progression.LoverMode.GirlId == 0 &&
                live.ScenarioState.ReadBitFlag(EnoshimaInvited) == 0 && AdvancedObentoCounts(live.ScenarioState)[0] == 1,
                "Expected an actual earlier Manaka main6 save without the Enoshima invitation.");
            enoshimaCount = live.ScenarioState.ReadU8Flag(0x04000208);
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private)
                .SetValue(host, (Func<DateTime>)(() => enoshimaClock));
            Call("RecreateStoryModeSession"); Call("StartOrContinueStory", true, true);
        }

        private static void TickEnoshima(LovePlusPersistentSession live, GameObject home)
        {
            enoshimaInteraction?.Tick();
            var vm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            Require(vm?.Status != ScenarioRuntimeStatus.Faulted, "Enoshima script fault: " + vm?.Error);
            if (vm != null && !ReferenceEquals(vm, enoshimaObserved))
            {
                enoshimaObserved = vm;
                var scheduler = Get<LovePlusStoryModeSession>("storyModeSession");
                if (scheduler.CurrentExecutingEvent != null)
                {
                    var token = scheduler.CurrentExecutingEvent.Token;
                    enoshimaRoots.Add(token);
                    Debug.Log("LOVEPLUS_ENOSHIMA_UI_ROOT " + token.ToString("x16"));
                }
                vm.NativeCommandExecuted += (context, result) =>
                {
                    var id = context.Operation.function_id;
                    if (id == 76 || id == 89 || id == 660 || id == 884 || id >= 1098 && id <= 1109)
                        enoshimaCommands.Add(new { id, arguments = context.Arguments.ToArray(), result = result.ReturnValue,
                            feeling = live.Progression.LoverMode.Feeling, previous = live.Progression.LoverMode.PreviousFeeling });
                };
            }
            if (enoshimaEntered)
            {
                ObserveDeferredObento();
                ObserveEnoshimaBackground(vm);
                var eventPhoto = Get<GameObject>("scheduledPhotographView");
                if (!enoshimaEventPhotographSeen && eventPhoto?.activeInHierarchy == true &&
                    Get<UnityScenarioScreenSink>("screenPresentation").OverlayAlpha < .01f)
                {
                    var image = eventPhoto.GetComponentInChildren<RawImage>();
                    Require(image != null && image.texture != null && image.texture.width > 16 && !image.raycastTarget,
                        "Enoshima lost the live photo texture or blocked dialogue input.");
                    enoshimaEventPhotographSeen = true;
                    Capture("enoshima-event-photograph");
                }
            }
            if (DriveEnoshimaPhotography()) return;
            if (home?.activeInHierarchy == true && !live.HasScheduledEventCheckpoint &&
                live.StoryMode.Phase == LovePlusStoryModePhase.LoverHome)
            {
                if (!enoshimaInvited && live.ScenarioState.ReadBitFlag(EnoshimaInvited) == 1)
                {
                    Require(enoshimaRoots.Contains(0x140092000a000000UL) &&
                        live.ScenarioState.ReadBitFlag(EnoshimaInviteDaily) == 1 && live.TryLoad(),
                        "Natural invitation did not write both of its original flags or save.");
                    Capture("enoshima-invitation-return");
                    enoshimaInvited = true; enoshimaClock = enoshimaClock.AddDays(1);
                    Call("RecreateStoryModeSession"); Call("StartOrContinueStory", true, true);
                    return;
                }
                if (enoshimaInvited && !enoshimaEntered)
                {
                    if (live.ScenarioState.ReadBitFlag(EnoshimaInviteDaily) != 0) return;
                    var secondary = Get<Button>("loverSleepButton");
                    Require(secondary.IsActive() && secondary.GetComponentInChildren<Text>().text == "特别活动",
                        "Home has no original Enoshima secondary action at " + enoshimaClock);
                    Capture("enoshima-home-entry");
                    if (TryClick(secondary))
                    {
                        enoshimaEntered = true;
                        enoshimaInteraction = new LovePlusRenewalUiInputDriver(host, Capture);
                    }
                    return;
                }
                if (enoshimaEntered && live.ScenarioState.ReadBitFlag(EnoshimaOutingDaily) == 1)
                {
                    Require(enoshimaRoots.Contains(0x14006c03b6000000UL) && deferredObentoGenerated == 1 &&
                        deferredObentoRecorded == 1 && deferredObentoLivePixels == 2 && enoshimaBackgroundPixels > 0 &&
                        live.ScenarioState.ReadU8Flag(0x04000208) == enoshimaCount + 1,
                        "Enoshima lost the actual original route, display or settlement.");
                    Require(live.TryLoad() && AdvancedObentoCounts(live.ScenarioState)[0] == 2 &&
                        live.ScenarioState.ReadBitFlag(EnoshimaOutingDaily) == 1 &&
                        live.ScenarioState.ReadU8Flag(0x04000208) == enoshimaCount + 1,
                        "Complete Enoshima return failed normal disk reload.");
                    LovePlusPhotoAlbum.WaitPendingSaves();
                    var album = new LovePlusPhotoAlbum(Path.Combine(Get<string>("gallerySaveRoot"), "photographs"));
                    Require(enoshimaPhotographs == 2 && enoshimaFilm == 5 && enoshimaEventPhotographSeen &&
                        Get<GameObject>("scheduledPhotographView") == null &&
                        album.Read().Count(entry => entry.IsAvailable && entry.Record.girl == 0) == 2,
                        "Enoshima lost photos from its scripted camera stops.");
                    Capture("enoshima-reloaded");
                    WriteEnoshimaEvidence();
                    Finish(); return;
                }
            }
            if (vm?.PendingTicket?.Kind == ScenarioTicketKind.Choice && enoshimaEntered)
            {
                var choice = Get<Canvas>("canvas").GetComponentsInChildren<Button>()
                    .FirstOrDefault(b => b.name == "Scenario Choice 1" && b.IsActive() && b.IsInteractable());
                if (choice != null && EditorApplication.timeSinceStartup > nextInput)
                {
                    Capture("enoshima-choice-" + enoshimaCommands.Count);
                    WriteEnoshimaEvidence();
                }
            }
            if (!WaitForDeferredObentoPresentation(vm)) TickActivities(live, home);
        }

        private static void ObserveEnoshimaBackground(ScenarioRuntime vm)
        {
            if (enoshimaBackgroundPixels > 0 || vm?.PendingTicket?.Kind != ScenarioTicketKind.Dialogue ||
                Get<UnityScenarioScreenSink>("screenPresentation").OverlayAlpha > .01f) return;
            var background = Get<LovePlusBackgroundPresentationController>("backgroundPresentation");
            var dynamicScene = background.GetComponent<LovePlusDynamicBackgroundPresentationController>();
            if (dynamicScene?.CurrentScene?.BackgroundId != 11093 || !dynamicScene.IsReady || !dynamicScene.PresentationVisible) return;
            Require(dynamicScene.LoadedPartCount == 4 && dynamicScene.MaterialAnimationCount == 0,
                "Enoshima walking background has the wrong original model or MANM slots.");
            const string shown = "enoshima-moving-11093", hidden = shown + "-hidden";
            LovePlusScenarioCapture.Capture(host, output, shown, 720, 1592);
            try
            {
                dynamicScene.SetVisible(false);
                LovePlusScenarioCapture.Capture(host, output, hidden, 720, 1592);
            }
            finally { dynamicScene.SetVisible(true); }
            var first = new Texture2D(2, 2);
            var second = new Texture2D(2, 2);
            try
            {
                Require(first.LoadImage(File.ReadAllBytes(Path.Combine(output, shown + ".png"))) &&
                    second.LoadImage(File.ReadAllBytes(Path.Combine(output, hidden + ".png"))), "Enoshima pixel pair is unreadable.");
                var a = first.GetPixels32();
                var b = second.GetPixels32();
                for (var i = 0; i < a.Length; i++)
                    if (Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b) > 12)
                        enoshimaBackgroundPixels++;
                Require(enoshimaBackgroundPixels > 1000, "The loaded Enoshima background contributes no scene pixels.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(first);
                UnityEngine.Object.DestroyImmediate(second);
            }
            Debug.Log("LOVEPLUS_ENOSHIMA_BACKGROUND_PIXELS " + enoshimaBackgroundPixels);
        }

        private static bool DriveEnoshimaPhotography()
        {
            var root = Get<GameObject>("loverPhotographyRoot");
            if (!enoshimaEntered || root?.activeInHierarchy != true) return false;
            var owner = Get<LovePlusPhotographySession>("loverPhotography");
            var scene = Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction");
            Require(owner != null && ReferenceEquals(owner, scene?.Photography), "Enoshima lost its original camera owner.");
            if (!owner.IsReady) return true;
            var buttons = root.GetComponentsInChildren<Button>();
            if (owner.Remaining > 0 && !ReferenceEquals(root, enoshimaLastShotView))
            {
                if (enoshimaFilm == 0) { enoshimaFilm = owner.Remaining; Capture("enoshima-camera"); }
                var before = owner.Remaining;
                var eventPhotograph = owner.HasEventPhotographView;
                var beforeCompleted = owner.CompletedPhotographs;
                if (!TryClick(buttons.Single(b => b.name == "Photography Shutter"))) return true;
                LovePlusPhotoAlbum.WaitPendingSaves();
                var album = new LovePlusPhotoAlbum(Path.Combine(Get<string>("gallerySaveRoot"), "photographs"));
                var photos = album.Read();
                enoshimaPhotographs++;
                Require(owner.Remaining == before - 1 && owner.CompletedPhotographs == beforeCompleted + 1 &&
                    photos.Count(entry => entry.IsAvailable && entry.Record.girl == 0) == enoshimaPhotographs &&
                    (!eventPhotograph || owner.CapturedFilterItem == 0),
                    "Enoshima's shutter lost film accounting, capture ownership or the special filter.");
                enoshimaPhotograph ??= photos.First().ImagePath;
                enoshimaLastShotView = root;
                WriteEnoshimaEvidence();
                return true;
            }
            TryClick(buttons.Single(b => b.name == "Photography Finish"));
            return true;
        }

        private static void WriteEnoshimaEvidence() => File.WriteAllText(Path.Combine(output, "enoshima.json"),
            JsonConvert.SerializeObject(new { enoshimaClock, enoshimaInvited, enoshimaEntered,
                roots = enoshimaRoots.Select(token => token.ToString("x16")).ToArray(), commands = enoshimaCommands,
                lunch = DeferredObentoReport, photograph = enoshimaPhotograph, enoshimaPhotographs, enoshimaFilm,
                enoshimaBackgroundPixels, enoshimaEventPhotographSeen, touch = enoshimaInteraction?.Accepted }, Formatting.Indented));
    }
}
