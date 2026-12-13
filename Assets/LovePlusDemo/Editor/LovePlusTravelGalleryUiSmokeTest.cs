using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTravelGalleryUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void RunFromCommandLine()
        {
            var output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_TRAVEL_GALLERY_OUTPUT") ??
                "build/travel-gallery-20261121");
            var source = Environment.GetEnvironmentVariable("LOVEPLUS_TRAVEL_GALLERY_SOURCE") ??
                Path.Combine(Path.GetDirectoryName(output), "natural-travel-ui/20261025-162207/saves/save01.json");
            var files = Path.Combine(output, "qa-" + DateTime.UtcNow.ToString("HHmmssfff"));
            var store = new LovePlusJsonSaveStore(files);
            var empty = store.LoadTravelGallery();
            Need(!empty.IsVisible, "no archive and no qualifying flags");
            var flagState = new ScenarioGameState();
            flagState.WriteBitFlag(0x94000b8e, 1);
            empty.ObserveFlags(flagState);
            Need(empty.IsVisible && empty.Slots(0).Length == 0, "flags alone reveal the menu");
            var save = LovePlusSaveCodec.Deserialize(File.ReadAllText(source));
            var natural = save.story_mode.lover_travel.records[0];
            var fixture = CreateFixture(natural);
            var overnightTrip = fixture.records[1];
            var atamiTokens = LovePlusLoverTravelTables.LogIndex(0, 1);
            var firstOvernight = Array.FindIndex(overnightTrip.events,
                entry => LovePlusLoverTravelTables.IsOvernight(0, atamiTokens[entry.script_index]));
            Need(firstOvernight >= 0, "the fixture includes an overnight replay");
            var room = new LovePlusLoverTravelOvernight(new ScenarioGameState(), 0, 1);
            var openingToken = atamiTokens.First(token => LovePlusLoverTravelTables.OvernightOpeningIndex(0, 1, token) == 0);
            var opened = room.BeginReplay(openingToken, DateTime.Today);
            Need(opened.Status == 6u && opened.VoiceId == 0 && room.LayoutSlot == 0 && room.Phase == 0,
                "the first opening restores native scenario value 0");
            var reactionToken = atamiTokens.First(token => LovePlusLoverTravelTables.OvernightReactionIndex(0, token) == 0);
            var reacted = room.BeginReplay(reactionToken, DateTime.Today);
            Need(reacted.Status == 2u && reacted.VoiceId == 0 && room.LayoutSlot == 2 && room.Phase == 4,
                "a reaction restores native status, value and phase");
            var catalog = LovePlusFriendMailTextCatalog.LoadFromResources();
            var exact = new LovePlusTravelGallery(LovePlusLoverTravelState.Restore(fixture), false);
            Need(exact.IsVisible, "archive alone reveals the menu");
            Need(Enumerable.Range(0, 3).All(girl => exact.Slots(girl).Length == 6), "six trips per heroine");
            for (var girl = 0; girl < 3; girl++)
                foreach (var slot in exact.Slots(girl))
                {
                    var row = exact.Archive.Record(girl, slot);
                    Need(LovePlusTravelGallery.TripTitle(row, catalog).Length > 12, "localized trip title");
                    for (var entry = 0; entry < row.events.Length; entry++)
                        Need(!string.IsNullOrWhiteSpace(LovePlusTravelGallery.EventTitle(girl, row, entry, catalog)),
                            $"localized native event title for {girl}/{slot}/{entry}");
                }
            for (var slot = 0; slot < 5; slot++) exact.ToggleLock(0, slot);
            Need(!exact.CanToggleLock(0, 5) && exact.CanToggleLock(0, 0), "five-lock limit and release");
            for (var slot = 0; slot < 5; slot++) exact.ToggleLock(0, slot);
            save.story_mode.lover_travel = fixture;
            store.Save("save01", save);
            var storyPath = Path.Combine(files, "save01.json");
            var migrated = store.LoadTravelGallery();
            Need(migrated.Archive.CaptureSnapshot().records.Sum(row => row.events.Length) == 678,
                "legacy story archive migrates all native rows");
            var naturalSave = LovePlusSaveCodec.Restore(save);
            using (var otherGirl = LovePlusLoverTravelSession.CreateGalleryReplay(naturalSave.ScenarioState,
                naturalSave.Progression, naturalSave.StoryMode, migrated.Archive, 1, 0, 0))
            {
                Need(otherGirl.Progression.LoverMode.GirlId == 1 &&
                    otherGirl.Progression.LoverMode.RelationshipStartedDate == null &&
                    naturalSave.Progression.LoverMode.GirlId == 0, "a different heroine has a private gallery relationship");
            }
            store.SaveTravelGallery(migrated);
            var defaultSession = new LovePlusPersistentSession(store, "save01");
            defaultSession.Save();
            var archiveSource = Environment.GetEnvironmentVariable("LOVEPLUS_TRAVEL_GALLERY_ARCHIVE_ROOT");
            if (!string.IsNullOrEmpty(archiveSource))
                CheckReplayContexts(new LovePlusJsonSaveStore(archiveSource).LoadTravelGallery(), defaultSession);
            var storyBytes = File.ReadAllBytes(storyPath);
            Debug.Log("LOVEPLUS_TRAVEL_GALLERY_FIXTURE " + files);

            var oldRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            var oldSkip = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            var oldOptions = EditorSettings.enterPlayModeOptions;
            var oldEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", files);
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            var stage = 0;
            var next = 0d;
            var deadline = EditorApplication.timeSinceStartup + 220;
            var advanced = 0;
            string failure = null;
            void Log(string message, string _, LogType type)
            {
                if (message.StartsWith("LOVEPLUS_TRAVEL_REPLAY_ABORT:") ||
                    message.StartsWith("LOVEPLUS_TRAVEL_GALLERY_START_FAILED:")) failure = message;
            }
            void StateChanged(PlayModeStateChange state)
            {
                if (state == PlayModeStateChange.EnteredPlayMode) { EditorApplication.update += Tick; return; }
                if (state != PlayModeStateChange.EnteredEditMode) return;
                EditorApplication.update -= Tick;
                EditorApplication.playModeStateChanged -= StateChanged;
                Application.logMessageReceived -= Log;
                EditorApplication.UnlockReloadAssemblies();
                AssetDatabase.AllowAutoRefresh();
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = oldSkip;
                EditorSettings.enterPlayModeOptionsEnabled = oldEnabled;
                EditorSettings.enterPlayModeOptions = oldOptions;
                if (failure != null) Debug.LogError(failure);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
            void Tick()
            {
                if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup < next) return;
                next = EditorApplication.timeSinceStartup + .08;
                try
                {
                    if (failure != null) throw new InvalidOperationException(failure);
                    if (EditorApplication.timeSinceStartup >= deadline) throw new TimeoutException("Travel gallery stalled at step " + stage);
                    var host = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                    if (host == null) return;
                    T Get<T>(string name) => (T)typeof(LovePlusDemoBootstrap).GetField(name, Private).GetValue(host);
                    void Call(string name, params object[] args) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(host, args);
                    var ui = Get<LovePlusEventGalleryUi>("eventGalleryUi");
                    var vm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                    var skip = Get<Button>("eventGallerySkipButton");
                    void Click(string name)
                    {
                        var owner = ui.GetComponentsInChildren<Transform>().Single(node => node.name == name);
                        var button = owner.GetComponentInChildren<Button>();
                        Need(button != null && button.IsInteractable(), name + " is clickable");
                        button.onClick.Invoke();
                    }
                    void Capture(string name, Action verify = null) => LovePlusScenarioCapture.Capture(host, output, name, 608, 1344,
                        verify: verify,
                        reflow: () => { if (ui?.IsVisible == true) ui.SendMessage("LateUpdate"); });
                    void CheckLockButton(string label)
                    {
                        var button = ui.GetComponentsInChildren<LovePlusTexturedButton>().Single(item => item.name == "Travel Lock");
                        Need(button.Label.text == label && ((RectTransform)button.transform).sizeDelta == new Vector2(39, 26),
                            "the travel lock uses the compact textured control: " + label);
                    }
                    void CheckTripLayout(int lockedRow = -1)
                    {
                        var height = ((RectTransform)ui.transform).rect.height;
                        var viewport = ui.GetComponentsInChildren<RectTransform>().Single(item => item.name == "Gallery List Viewport");
                        Need(Mathf.Abs(height / 2 - viewport.anchoredPosition.y - height * .46f) < 1,
                            "the trip list sits lower on a portrait screen");
                        if (lockedRow < 0) return;
                        var row = ui.GetComponentsInChildren<LovePlusOptionMenuItem>().Single(item => item.name == "Gallery Entry " + lockedRow);
                        var title = row.Label.rectTransform;
                        var icon = row.GetComponentsInChildren<RectTransform>().Single(item => item.name == "Travel Protected");
                        ui.AdvanceEntryListTitle(1);
                        var titleEnd = title.TransformPoint(new Vector3(title.rect.xMax, 0));
                        var iconStart = icon.TransformPoint(new Vector3(icon.rect.xMin, 0));
                        var expected = LovePlusTravelGallery.TripTitle(store.LoadTravelGallery().Archive.Record(0, lockedRow), catalog);
                        var clipWidth = ((RectTransform)title.parent).rect.width;
                        Need(row.Label.text == expected && title.anchoredPosition == Vector2.zero && titleEnd.x < iconStart.x &&
                            row.Label.preferredWidth * title.localScale.x <= clipWidth,
                            "the complete selected trip title stays in view beside the padlock");
                        var control = ui.GetComponentsInChildren<LovePlusTexturedButton>().Single(item => item.name == "Travel Lock");
                        var listTop = viewport.anchoredPosition.y + viewport.rect.height / 2 + 8;
                        var controlY = height / 2 + ((RectTransform)control.transform).anchoredPosition.y;
                        Need(Mathf.Abs(controlY - listTop - 21) < 1, "the lock control stays above the moved list");
                    }
                    if (!Get<bool>("demoInitialized") || Get<bool>("titleSettingsTransitionBusy") ||
                        ui?.CategoryTransitionActive == true || ui?.EntryListTransitionActive == true) return;
                    var cover = Get<Image>("eventGalleryEntryCover");
                    switch (stage)
                    {
                        case 0:
                            if (Get<LovePlusTitlePresentationController>("titlePresentation")?.Phase != LovePlusTitlePhase.TouchStart) return;
                            Need(!Get<LovePlusPersistentSession>("persistentSession").Progression.LoverMode.IsActive,
                                "shared gallery playback starts with a save outside Lover mode");
                            storyBytes = File.ReadAllBytes(storyPath); // Login observes and persists its clock before Title opens.
                            Call("DispatchTitleSelection", new LovePlusTitleDispatch(2, 0x16, false));
                            break;
                        case 1:
                            Click("事件画廊");
                            break;
                        case 2:
                            Capture("event-gallery");
                            Click("旅行回忆画廊");
                            break;
                        case 3:
                            Capture("travel-heroines");
                            Click("Gallery Girl 0");
                            break;
                        case 4:
                            Capture("travel-trips", () => CheckTripLayout());
                            Click("Gallery Entry 0");
                            Need(!LovePlusTravelGallery.IsNew(store.LoadTravelGallery().Archive.Record(0, 0)), "selection clears NEW persistently");
                            CheckLockButton("锁定");
                            Click("Travel Lock");
                            break;
                        case 5:
                            Need(LovePlusTravelGallery.IsLocked(store.LoadTravelGallery().Archive.Record(0, 0)), "lock survives reload");
                            CheckLockButton("解除");
                            Capture("travel-trip-locked", () => CheckTripLayout(0));
                            Click("Gallery OK"); // Protection does not prevent opening the trip.
                            break;
                        case 6:
                            Capture("travel-events");
                            Click("Gallery Entry 0");
                            Click("Gallery OK");
                            break;
                        case 7:
                            if (cover != null || !skip.gameObject.activeInHierarchy) return;
                            Need(!ui.IsVisible, "replay owns its canvas");
                            LovePlusEventGalleryReplaySmokeTest.VerifyGalleryChrome(host);
                            Capture("travel-replay");
                            skip.onClick.Invoke();
                            break;
                        case 8:
                            if (!ui.IsVisible || Get<bool>("eventGallerySkipInProgress")) return;
                            Need(ui.CurrentPage == LovePlusEventGalleryUi.Page.TravelEntries, "skip returned to the same trip");
                            Click("Gallery Entry 0");
                            Click("Gallery OK");
                            break;
                        case 9:
                            if (cover != null) return;
                            if (!ui.IsVisible)
                            {
                                if (vm?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                                {
                                    Call("OnScenarioAdvance");
                                    advanced++;
                                }
                                return;
                            }
                            if (Get<LovePlusLoverTravelSession>("loverTravelSession") != null || advanced == 0) return;
                            Need(ui.CurrentPage == LovePlusEventGalleryUi.Page.TravelEntries, "natural completion returns to event rows");
                            Click("Gallery Back");
                            break;
                        case 10:
                            Need(ui.CurrentPage == LovePlusEventGalleryUi.Page.TravelTrips, "back returns to trips");
                            Click("Travel Lock");
                            Need(!LovePlusTravelGallery.IsLocked(store.LoadTravelGallery().Archive.Record(0, 0)), "unlock survives reload");
                            Click("Gallery Entry 2");
                            Click("Travel Lock");
                            Capture("travel-trip-locked-long-title", () => CheckTripLayout(2));
                            Click("Travel Lock");
                            Click("Gallery Entry 1");
                            Click("Gallery OK");
                            break;
                        case 11:
                            Click("Gallery Entry " + firstOvernight);
                            Click("Gallery OK");
                            break;
                        case 12:
                            if (cover != null || !skip.gameObject.activeInHierarchy) return;
                            Need(Get<LovePlusLoverTravelSession>("loverTravelSession").IsOvernightReplay &&
                                Get<LovePlusTravelOvernightPlayback>("travelOvernight") != null, "overnight uses its original room host");
                            Capture("travel-overnight-replay");
                            skip.onClick.Invoke();
                            break;
                        case 13:
                            if (!ui.IsVisible || Get<bool>("eventGallerySkipInProgress")) return;
                            Need(ui.CurrentPage == LovePlusEventGalleryUi.Page.TravelEntries, "overnight skip returns to its event rows");
                            Need(storyBytes.SequenceEqual(File.ReadAllBytes(storyPath)), "replay and gallery edits left the story file byte-identical");
                            Debug.Log($"LOVEPLUS_TRAVEL_GALLERY_UI_OK events=678 dialogueAdvances={advanced}");
                            EditorApplication.isPlaying = false;
                            break;
                    }
                    Debug.Log("LOVEPLUS_TRAVEL_GALLERY_SMOKE_STEP " + stage);
                    stage++;
                }
                catch (Exception error)
                {
                    failure = "Step " + stage + ": " + error;
                    EditorApplication.isPlaying = false;
                }
            }
            EditorApplication.playModeStateChanged += StateChanged;
            Application.logMessageReceived += Log;
            AssetDatabase.DisallowAutoRefresh();
            EditorApplication.LockReloadAssemblies();
            EditorApplication.isPlaying = true;
        }

        private static void CheckReplayContexts(LovePlusTravelGallery gallery, LovePlusPersistentSession source)
        {
            var entries = 0;
            for (var girl = 0; girl < 3; girl++)
                foreach (var slot in gallery.Slots(girl))
                {
                    var count = gallery.Archive.Record(girl, slot).events.Length;
                    for (var index = 0; index < count; index++)
                    {
                        using var replay = LovePlusLoverTravelSession.CreateGalleryReplay(source.ScenarioState,
                            source.Progression, source.StoryMode, gallery.Archive, girl, slot, index);
                        Need(replay.IsGalleryReplay && replay.Progression.LoverMode.GirlId == girl &&
                            replay.Progression.LoverMode.RelationshipStartedDate == null && !source.Progression.LoverMode.IsActive,
                            $"travel archive entry {girl}/{slot}/{index} has a private relationship");
                        entries++;
                    }
                }
            Need(entries > 0, "the supplied archive contains playable entries");
            Debug.Log($"LOVEPLUS_TRAVEL_GALLERY_ARCHIVE_CONTEXTS_OK entries={entries}");
        }

        private static LovePlusLoverTravelSnapshot CreateFixture(LovePlusLoverTravelRecordSnapshot natural)
        {
            var archive = LovePlusLoverTravelState.CreateNew().CaptureSnapshot();
            for (var girl = 0; girl < 3; girl++)
                for (var kind = 1; kind <= 3; kind++)
                {
                    var count = LovePlusLoverTravelTables.LogIndex(girl, kind).Length;
                    var preserveNatural = girl == 0 && kind == 1;
                    var recorded = preserveNatural ? natural.events.GroupBy(item => item.script_index).Select(group => group.First()).ToArray()
                        : Array.Empty<LovePlusLoverTravelEventSnapshot>();
                    var rows = recorded.Concat(Enumerable.Range(0, count)
                        .Where(index => !recorded.Any(item => item.script_index == index))
                        .Select(index => new LovePlusLoverTravelEventSnapshot
                        {
                            script_index = (ushort)index, second_day = (byte)(index >= count / 2 ? 1 : 0),
                            hour = (byte)(9 + index % 12), minute = 15
                        })).ToArray();
                    for (var part = 0; part < 2; part++)
                    {
                        var useNatural = preserveNatural && part == 0;
                        var date = new DateTime(2012, (kind + part) * 2 + 2, 15, 8, 0, 0);
                        archive.records[girl * 6 + (kind - 1) * 2 + part] = new LovePlusLoverTravelRecordSnapshot
                        {
                            status = 2, kind = (byte)kind, flags = 2,
                            started = useNatural ? natural.started : date.ToString("O"),
                            context = useNatural ? natural.context : new LovePlusLoverDiaryContextSnapshot
                                { girl = girl, profile = natural.context.profile },
                            heroine_calling_name = useNatural ? natural.heroine_calling_name : null,
                            calling_names = useNatural ? natural.calling_names : null,
                            original_profile_only = !useNatural, outfits = natural.outfits, primary = natural.primary,
                            locations = useNatural ? natural.locations : Array.Empty<byte>(),
                            events = rows.Skip(part * 50).Take(50).ToArray()
                        };
                    }
                }
            return archive;
        }

        private static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
