using System;
using System.IO;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>Actual Bootstrap registration and C0 lifetime, plus the real
    /// Date/Calling/Trip transaction interfaces. Resource loads are cancelled
    /// on retirement; this suite never reports an injected resource as ready.
    /// The separate graphical suite checks the resulting pixels.</summary>
    public static class LovePlusGiftInventoryHostSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly DateTime Clock = new(2012, 4, 15, 12, 0, 0);
        private static int checks;
        private static bool oldOptionsEnabled, stopping;
        private static EnterPlayModeOptions oldOptions;
        private static string playFailure;
        private static int retireFrame;
        private static double retireDeadline;

        //Standalone batch entry: omit -quit so EnteredEditMode can restore
        //the previous Editor options and report the actual PlayMode result.
        public static void RunPlayModeFromCommandLine()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Start the gift host QA from EditMode.");
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            stopping = false; playFailure = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.playModeStateChanged += PlayModeChanged;
            EditorApplication.isPlaying = true;
        }

        private static void PlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                Application.logMessageReceived += PlayLog;
                try
                {
                    RunFromCommandLine();
                    LovePlusStartItemSpriteHostSmokeTest.RunFromCommandLine();
                }
                catch (Exception error) { playFailure = error.ToString(); }
                //Give Unity its normal deferred Destroy turn while the
                //original resource callbacks remain guarded/cancelled.
                retireFrame = Time.frameCount; retireDeadline = EditorApplication.timeSinceStartup + 15;
                EditorApplication.update += WaitForDeferredDestroy;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= PlayModeChanged;
                EditorApplication.update -= WaitForDeferredDestroy;
                Application.logMessageReceived -= PlayLog;
                EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled;
                EditorSettings.enterPlayModeOptions = oldOptions;
                if (playFailure == null) Debug.Log("LOVEPLUS_GIFT_ITEM_HOST_PLAYMODE_PASS suites=2 actual-Bootstrap/real-Sessions/retirement/no-EditMode-Destroy");
                else Debug.LogError("LOVEPLUS_GIFT_ITEM_HOST_PLAYMODE_FAILED: " + playFailure);
                EditorApplication.Exit(playFailure == null ? 0 : 1);
            }
        }
        private static void PlayLog(string message, string stack, LogType kind)
        {
            if (kind == LogType.Error || kind == LogType.Exception || kind == LogType.Assert)
                playFailure = playFailure ?? message + "\n" + stack;
        }
        private static void WaitForDeferredDestroy()
        {
            if (Time.frameCount <= retireFrame && EditorApplication.timeSinceStartup < retireDeadline) return;
            if (Time.frameCount <= retireFrame) playFailure = playFailure ?? "No PlayMode frame completed the deferred UI retirement.";
            EditorApplication.update -= WaitForDeferredDestroy;
            stopping = true; EditorApplication.isPlaying = false;
        }

        public static void RunFromCommandLine()
        {
            if (!Application.isPlaying)
                throw new InvalidOperationException("Real ItemSprite retirement requires PlayMode. Use RunPlayModeFromCommandLine without -quit.");
            checks = 0;
            var folder = Path.Combine(Path.GetTempPath(), "loveplus-gift-host-" + Guid.NewGuid().ToString("N"));
            var root = new GameObject("Gift inventory actual Bootstrap"); root.SetActive(false);
            try
            {
                PrepareMetadata();
                var host = root.AddComponent<LovePlusDemoBootstrap>();
                var driver = root.AddComponent<ScenarioRuntimeDriver>();
                var surface = new GameObject("Existing gift card surface", typeof(RectTransform));
                surface.transform.SetParent(root.transform, false);
                var live = new LovePlusPersistentSession(new LovePlusJsonSaveStore(folder), localNowProvider: () => Clock);
                live.StartNewGame(LovePlusPlayerProfile.CreateDefault(), deleteExistingSave: false);
                live.Progression.LoverMode.CompleteConfession(0, live.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                Set(host, "persistentSession", live); Set(host, "scenarioDriver", driver);
                Set(host, "safeAreaRoot", surface.GetComponent<RectTransform>());
                Set(host, "uiFont", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
                foreach (var replay in new byte[] { 0, 1, 2 })
                    foreach (var spriteFirst in new[] { false, true })
                        foreach (var native in new uint[] { 351, 352, 348 })
                            CheckOrder(host, driver, live, replay, spriteFirst, native);
                CheckReplacement(host, driver, live);
                var liveBeforeSessions = Snapshot(live.ScenarioState, live.Progression);
                CheckCalling(host, driver, live);
                CheckDate(host, driver, live);
                CheckTravel(host, driver, live);
                Need(Snapshot(live.ScenarioState, live.Progression) == liveBeforeSessions,
                    "Actual Date/Calling/Trip gift hosts published an unfinished private transaction.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
            Debug.Log("LOVEPLUS_GIFT_INVENTORY_HOST_PASS checks=" + checks +
                " actual-Bootstrap/both-registration-orders/replay0-1-2/351-352-presentation-before-business/348-349/real-metadata/transaction-identity/Date-Calling-Trip/shared-C0/old-VM-resource-retirement; graphics=separate natural_scene=0 device=0");
        }

        private static void CheckOrder(LovePlusDemoBootstrap host, ScenarioRuntimeDriver driver,
            LovePlusPersistentSession live, byte replay, bool spriteFirst, uint native)
        {
            Call(host, "RetireScenarioItemSprite"); Mode(host, "StoryOpening");
            var state = ScenarioGameState.FromSnapshot(live.ScenarioState.CaptureSnapshot());
            var progression = CopyProgression(live);
            var inventory = progression.LoverMode.Inventory;
            inventory.RecordPurchase(4, Clock.Year, Clock.Month, Clock.Day); inventory.SetStatus(4, 5);
            var liveBefore = Snapshot(live.ScenarioState, live.Progression);
            var before = Snapshot(state, progression);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            driver.Initialize(state, commands);
            Set(host, "activeScenarioState", state);
            var vm = driver.Runtime; vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(replay);
            vm.BindScriptInputs(Clock, LovePlusPlayerProfile.CreateDefault()); vm.RejectGenericPortableCommands = true;
            LovePlusLoverItemSession.AttachForDate(vm, inventory,
                LovePlusLoverDateStageRules.Clock.FromDateTime(Clock), replay != 0);
            BindRelationship(commands, vm, progression, replay);
            Action validate = () =>
            {
                if (!ReferenceEquals(driver.Runtime, vm) || !ReferenceEquals(Get<ScenarioGameState>(host, "activeScenarioState"), state))
                    throw new ObjectDisposedException("Gift test actual VM");
            };
            if (spriteFirst) Call(host, "ConfigureScenarioItemSprite", commands, replay);
            Call(host, "ConfigureGiftInventoryOwners", commands, vm, progression, null,
                progression.LoverMode, replay, 0, validate);
            if (!spriteFirst) Call(host, "ConfigureScenarioItemSprite", commands, replay);
            var presenter = Get<LovePlusItemSpritePresenter>(host, "itemSpritePresenter");
            Need(presenter != null && ReferenceEquals(vm.ItemSpriteProcess, presenter.Process), "Gift adapter lost actual Bootstrap C0.");
            Need(LovePlusGiftInventoryCommands.TryGetBoundInputs(vm, out var input) &&
                ReferenceEquals(input.Inventory, inventory) && ReferenceEquals(input.Inventory, LovePlusLoverItemSession.BoundInventory(vm)),
                "Gift adapter replaced the actual transaction inventory with a second copy.");
            var requests = 0;
            presenter.Process.ResourceRequested += (request, generation) =>
            {
                requests++;
                Need(Snapshot(state, progression) == before, "Gift business ran before the original C0 request.");
            };
            var arguments = native == 348 ? new uint[] { 4 } : new uint[] { 0x10004, 0 };
            Execute(vm, native, arguments);
            var request = presenter.Process.CurrentRequest;
            var category = native == 348 ? (byte)4 : native == 351 ? (byte)6 : (byte)3;
            var metadata = LovePlusInventoryPresentationCatalog.Resolve(category, 4);
            var text = LovePlusFriendMailTextCatalog.LoadFromResources().Resolve((ushort)metadata.NameTable, metadata.NameEntry);
            Need(requests == 1 && request != null && request.Category == category && request.Item == 4 &&
                request.Icon == metadata.IconSelector && request.Name == text && !string.IsNullOrWhiteSpace(text) &&
                !string.IsNullOrEmpty(metadata.Artwork), "Gift card did not use the actual signed16 item/catalog/name/artwork owner.");
            Need(request.Giving == (native == 348 ? (bool?)null : native == 351), "348/351/352 changed the wrong Giving byte.");
            if (native == 351 && replay == 0)
                Need(!inventory.owned[4] && inventory.TryReadSecondaryOwned(4, out var given) && given,
                    "Live351 did not transfer the actual transaction item.");
            else if (native == 352 && replay == 0)
                Need(inventory.ReadDateAccessoryOwnership(4) && new LovePlusLoverReceivedGiftState(state).ReadReceipt(4) != 0,
                    "Live352 did not update the actual category3 receipt and ownership.");
            else Need(Snapshot(state, progression) == before, "Presentation/replay changed inventory, relationship, state or RNG.");
            Need(Snapshot(live.ScenarioState, live.Progression) == liveBefore, "Gift card published an unfinished transaction.");
            Execute(vm, 349, Array.Empty<uint>());
            Need(presenter.Process.CloseRequested, "349 did not close the C0 that displayed348/351/352.");
            var generationBefore = presenter.Process.ResourceGeneration;
            Call(host, "StopScenarioItemSprite", false);
            Need(replay == 0 ? !presenter.IsRetired : presenter.IsRetired,
                "Ordinary replay/live END did not preserve the established Home manager contract.");
            Set(host, "activeScenarioState", null);
            Call(host, "RetireScenarioItemSprite");
            Need(presenter.IsRetired && presenter.Process.IsRetired && vm.ItemSpriteProcess == null &&
                !presenter.Process.CompleteItemResource(generationBefore, true), "Retirement accepted an obsolete C0 resource completion.");
            var after = Snapshot(state, progression);
            Need(vm.Start(StartItemSpriteCommandSmokeTest.Program(native, arguments)) == ScenarioRuntimeStatus.Faulted,
                "Retired gift VM revived its old presentation/business owner.");
            Need(Snapshot(state, progression) == after, "Retired gift VM changed its private inventory or relationship.");
            Need(Snapshot(live.ScenarioState, live.Progression) == liveBefore, "Retired gift callback changed live data.");
        }

        private static void CheckReplacement(LovePlusDemoBootstrap host, ScenarioRuntimeDriver driver,
            LovePlusPersistentSession live)
        {
            Call(host, "RetireScenarioItemSprite"); Mode(host, "StoryOpening");
            var state = ScenarioGameState.FromSnapshot(live.ScenarioState.CaptureSnapshot());
            var progression = CopyProgression(live);
            var commands = LovePlusNativeCommands.CreateDefault(null); driver.Initialize(state, commands);
            var first = driver.Runtime; first.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            first.BindScriptInputs(Clock, LovePlusPlayerProfile.CreateDefault());
            BindRelationship(commands, first, progression, 0);
            Call(host, "ConfigureGiftInventoryOwners", commands, first, progression, null, progression.LoverMode, (byte)0, 0,
                (Action)(() => { if (!ReferenceEquals(driver.Runtime, first)) throw new ObjectDisposedException("old VM"); }));
            Execute(first, 348, new uint[] { 4 });
            var presenter = Get<LovePlusItemSpritePresenter>(host, "itemSpritePresenter");
            var process = presenter.Process; var generation = process.ResourceGeneration;
            var secondCommands = LovePlusNativeCommands.CreateDefault(null); driver.Initialize(state, secondCommands);
            var second = driver.Runtime; second.LoverScriptProcess = first.LoverScriptProcess;
            second.BindScriptInputs(Clock, LovePlusPlayerProfile.CreateDefault());
            BindRelationship(secondCommands, second, progression, 0);
            Call(host, "ConfigureGiftInventoryOwners", secondCommands, second, progression, null, progression.LoverMode, (byte)0, 0,
                (Action)(() => { if (!ReferenceEquals(driver.Runtime, second)) throw new ObjectDisposedException("old VM"); }));
            Need(ReferenceEquals(Get<LovePlusItemSpritePresenter>(host, "itemSpritePresenter"), presenter) &&
                ReferenceEquals(second.ItemSpriteProcess, process) && process.ResourceGeneration == generation,
                "Consecutive Home scripts rebuilt or cleared the actual shared C0.");
            var before = Snapshot(state, progression);
            Need(first.Start(StartItemSpriteCommandSmokeTest.Program(351, new uint[] { 4, 0 })) == ScenarioRuntimeStatus.Faulted,
                "An obsolete VM submitted a gift through the next script's C0.");
            Need(Snapshot(state, progression) == before, "Old VM changed its retired transaction.");
            Execute(second, 349, Array.Empty<uint>());
            Need(process.CloseRequested, "Replacement VM did not control retained C0.");
            Call(host, "RetireScenarioItemSprite");
            Need(!process.CompleteItemResource(generation, true), "A resource continuation survived actual parent retirement.");
        }

        private static void CheckCalling(LovePlusDemoBootstrap host, ScenarioRuntimeDriver driver,
            LovePlusPersistentSession live)
        {
            var state = ScenarioGameState.FromSnapshot(live.ScenarioState.CaptureSnapshot());
            var progression = CopyProgression(live);
            var appointments = progression.LoverMode.Appointments;
            appointments.BeginDraft(2); appointments.SelectDate(Clock); appointments.SelectSpot(101); appointments.CommitDraft(true);
            using var session = new LovePlusLoverCallingDateSession(state, progression, Clock);
            var commands = LovePlusNativeCommands.CreateDefault(null); driver.Initialize(session.State, commands);
            var vm = driver.Runtime; session.Configure(commands, vm); vm.BindScriptInputs(Clock, LovePlusPlayerProfile.CreateDefault());
            Set(host, "callingDateSession", session); Mode(host, "CallingDate");
            CheckActualBinding(host, driver, commands, vm, session.Progression, "Calling", session.Dispose);
            Set(host, "callingDateSession", null);
        }

        private static void CheckDate(LovePlusDemoBootstrap host, ScenarioRuntimeDriver driver,
            LovePlusPersistentSession live)
        {
            var state = ScenarioGameState.FromSnapshot(live.ScenarioState.CaptureSnapshot());
            var progression = CopyProgression(live);
            var appointments = progression.LoverMode.Appointments;
            appointments.BeginDraft(0); appointments.SelectDate(Clock); appointments.SelectSpot(201); appointments.CommitDraft(false);
            var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, Clock);
            var profile = LovePlusPlayerProfile.CreateDefault();
            var calendar = new LovePlusLoverCalendar(profile, progression.ProfileConfessionDate, progression.LoverMode.GirlId);
            var forcedSunny = calendar.ForcedSunny(Clock);
            Need(progression.ProfileConfessionDate == new DateTime(2012, 4, 9) && forcedSunny.HasValue &&
                LovePlusLoverWeatherResolver.TryResolveDateEntry(Clock, entry.ScheduledAt, forcedSunny, out _, out _),
                "The explicit new-save Date fixture has no actual calendar/weather observation.");
            LovePlusLoverWeatherResolver.TryResolveDateEntry(Clock, entry.ScheduledAt, forcedSunny, out var weather, out var wind);
            using var session = new LovePlusLoverDateSession(state, progression, profile, entry,
                LovePlusFriendConditionDatabase.LoadFromResources(), new LovePlusLoverDateMailRequests(
                    new LovePlusLoverDateMailRequests.Snapshot { requests = Array.Empty<LovePlusLoverDateMailRequests.Request>() }), (_, __) => false);
            Need(state.NativeWeather.date.selected == weather.selected && state.NativeWeather.date.baseline == weather.baseline &&
                state.NativeWeather.weather == weather.Weather && state.NativeWeather.wind == wind,
                "The real Date constructor did not publish its original calendar-derived weather.");
            using var free = new LovePlusLoverFreeTimeSession((_, __) => { }, _ => { });
            var commands = LovePlusNativeCommands.CreateDefault(null); driver.Initialize(session.State, commands);
            var vm = driver.Runtime;
            session.BindStage(commands, vm, _ => ScenarioCommandResult.Completed(0), _ => { }, _ => { }, free);
            Set(host, "loverDateSession", session); Mode(host, "LoverDate");
            CheckActualBinding(host, driver, commands, vm, session.Progression, "Date", session.Dispose);
            Set(host, "loverDateSession", null);
        }

        private static void CheckTravel(LovePlusDemoBootstrap host, ScenarioRuntimeDriver driver,
            LovePlusPersistentSession live)
        {
            var clock = Clock.Date.AddHours(8);
            var state = ScenarioGameState.FromSnapshot(live.ScenarioState.CaptureSnapshot());
            var progression = CopyProgression(live);
            state.WriteU8Flag(0x04000885, 1);
            progression.LoverMode.Appointments.BeginDraft(3);
            progression.LoverMode.Appointments.SelectDate(clock.AddMinutes(30));
            progression.LoverMode.Appointments.CommitDraft(false);
            var document = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch,
                new LovePlusStoryModeState(LovePlusPlayerProfile.CreateDefault()));
            document.progression.profile_confession_date = clock.AddDays(-6).ToString("O");
            document.story_mode.opening_completed = true; document.story_mode.phase = (int)LovePlusStoryModePhase.LoverHome;
            document.story_mode.lover_current_day = LovePlusLoverDayState.CreateFreshClock(clock).CaptureSnapshot();
            document.story_mode.lover_current_diary = LovePlusLoverDiaryDay.Create(clock).CaptureSnapshot();
            document.story_mode.lover_diary = Array.Empty<LovePlusLoverDiaryDaySnapshot>(); document.story_mode.lover_diary_separated = true;
            var source = LovePlusSaveCodec.Restore(document);
            using var session = new LovePlusLoverTravelSession(source.ScenarioState, source.Progression, source.StoryMode,
                clock, LovePlusFriendConditionDatabase.LoadFromResources());
            session.OpenHome(clock);
            var due = clock.Date.AddSeconds(session.Queue.Entries[0].DueSeconds); if (due < clock) due = clock;
            var token = session.DueToken(due);
            var commands = LovePlusNativeCommands.CreateDefault(null); driver.Initialize(session.State, commands);
            var vm = driver.Runtime; session.ConfigureCommands(commands, due); session.BindScript(vm, token, due);
            Set(host, "loverTravelSession", session); Mode(host, "LoverTravel");
            CheckActualBinding(host, driver, commands, vm, session.Progression, "Travel", session.Dispose);
            Set(host, "loverTravelSession", null);
        }

        private static void CheckActualBinding(LovePlusDemoBootstrap host, ScenarioRuntimeDriver driver,
            NativeCommandRegistry commands, ScenarioRuntime vm, LovePlusProgressionState progression, string label, Action dispose)
        {
            //Keep each Session's real validation callback when Bootstrap adds
            //its common owner inputs, as ReviewedStateQueries does in play.
            vm.RejectGenericPortableCommands = true;
            Need(LovePlusGiftInventoryCommands.TryGetBoundInputs(vm, out var original), label + " did not install real gift owners.");
            var validate = original.Validate;
            var previousPresenter = Get<LovePlusItemSpritePresenter>(host, "itemSpritePresenter");
            Call(host, "ConfigureGiftInventoryOwners", commands, vm, progression, null, progression.LoverMode, (byte)0, 0, validate);
            var presenter = Get<LovePlusItemSpritePresenter>(host, "itemSpritePresenter");
            Need(presenter != null && ReferenceEquals(vm.ItemSpriteProcess, presenter.Process), label + " did not reuse the existing C0 Presenter.");
            Need(LovePlusGiftInventoryCommands.TryGetBoundInputs(vm, out var input) &&
                ReferenceEquals(input.Inventory, progression.LoverMode.Inventory), label + " did not retain actual transaction inventory identity.");
            if (label == "Travel")
                Need(previousPresenter != null && previousPresenter.IsRetired && !ReferenceEquals(previousPresenter, presenter),
                    "TripHome reused the ordinary Home manager's C0 instead of its own manager.");
            progression.LoverMode.Inventory.RecordPurchase(4, Clock.Year, Clock.Month, Clock.Day);
            var presentedBeforeBusiness = false;
            presenter.Process.ResourceRequested += (_, __) => presentedBeforeBusiness = progression.LoverMode.Inventory.owned[4];
            Execute(vm, 351, new uint[] { 4, 0 });
            Need(presentedBeforeBusiness && !progression.LoverMode.Inventory.owned[4], label + " presentation/business order or inventory is wrong.");
            var generation = presenter.Process.ResourceGeneration;
            Call(host, "StopScenarioItemSprite", false);
            Need(!presenter.IsRetired, label + " root END retired its still-live parent C0.");
            var before = Snapshot(vm.GameState, progression); dispose();
            Need(vm.Start(StartItemSpriteCommandSmokeTest.Program(352, new uint[] { 4, 0 })) == ScenarioRuntimeStatus.Faulted,
                label + " disposed Session accepted a gift command.");
            Need(Snapshot(vm.GameState, progression) == before, label + " disposed gift callback changed transaction data.");
            //Date has retired its stage/session, while the enclosing Home
            //manager still owns C0. The following actual TripHome bind must
            //retire this ordinary manager and construct an independent C0.
            if (label != "Date")
            {
                Call(host, "RetireScenarioItemSprite");
                Need(!presenter.Process.CompleteItemResource(generation, true), label + " parent retirement retained a resource callback.");
            }
        }

        private static void BindRelationship(NativeCommandRegistry commands, ScenarioRuntime vm,
            LovePlusProgressionState progression, byte replay) =>
            LovePlusRelationshipParameterCommands.Configure(commands, vm, new LovePlusRelationshipParameterCommands.Inputs
            {
                Replay = replay, ContextMode = 0, Lover = progression.LoverMode, Friends = progression.Relationship,
                PlayerState = vm.GameState, PlayerAxes = progression.FriendMode.MailCallbacks
            });

        private static void Execute(ScenarioRuntime vm, uint native, uint[] arguments)
        {
            Need(vm.Start(StartItemSpriteCommandSmokeTest.Program(native, arguments)) == ScenarioRuntimeStatus.Completed &&
                vm.ReturnValue == arguments.Length && vm.PendingTicket == null && vm.RegisteredAsyncCommands.Count == 0,
                "Actual gift native" + native + " did not synchronously preserve arity: " + vm.Error);
        }
        private static LovePlusProgressionState CopyProgression(LovePlusPersistentSession live)
        {
            var document = LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState,
                1, DateTimeOffset.UnixEpoch, live.StoryMode);
            //The controlled fixture above completed confession on2012-04-09.
            //Profile+38 is a distinct saved owner, so record that known date
            //through the public save fixture as the existing Date suites do.
            document.progression.profile_confession_date = new DateTime(2012, 4, 9).ToString("O");
            return LovePlusSaveCodec.Restore(document).Progression;
        }
        private static string Snapshot(ScenarioGameState state, LovePlusProgressionState progression) =>
            JsonConvert.SerializeObject(new { state = state.CaptureSnapshot(),
                progression = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch).progression });
        private static void PrepareMetadata()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string Read(string name) => File.ReadAllText(Path.Combine(root, "unity-assets/content/LovePlusDemo/" + name + ".json"));
            LovePlusCoordinateAccessories.PrepareResourceData(Read("NativeCoordinateMetadata"));
            LovePlusLoverDateAccessories.PrepareResourceData(Read("NativeCoordinateMetadata"));
            LovePlusNativeFriendPrelude.PrepareResourceData(Read("NativeFriendPrelude"));
            LovePlusNativeLocationCoordinate.PrepareResourceData(Read("NativeFriendLocation"));
            LovePlusTitleNativeDocument.PrepareResourceData(Read("TitleNative"));
            LovePlusVisibleFashion.PrepareResourceData(Read("NativeVisibleFashion"));
        }
        private static void Mode(object host, string name)
        {
            var field = host.GetType().GetField("activePlayMode", Private);
            field.SetValue(host, Enum.Parse(field.FieldType, name));
        }
        private static void Set(object host, string name, object value) => host.GetType().GetField(name, Private).SetValue(host, value);
        private static T Get<T>(object host, string name) => (T)host.GetType().GetField(name, Private).GetValue(host);
        private static object Call(object host, string name, params object[] args) => host.GetType().GetMethod(name, Private).Invoke(host, args);
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
