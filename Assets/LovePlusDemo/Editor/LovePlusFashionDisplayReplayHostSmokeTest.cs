using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Demo.Editor
{
    //Actual Bootstrap bindings and FashionController; explicit archive entries
    //are boundary fixtures, not natural gallery unlocks or full story playback.
    public static class LovePlusFashionDisplayReplayHostSmokeTest
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int checks;
        private static LovePlusDemoBootstrap host;
        private static ScenarioRuntimeDriver driver;
        private static LovePlusFashionPresentationController fashion;
        private static UnityScenarioAudioSink audio;
        private static LovePlusPersistentSession persistent;
        public static void RunFromCommandLine() => RunHostChecks(() =>
        {
            AudioMapObservations();
            Gallery();
            FriendAudio();
            SchoolSwimsuitAndNightwear();
            foreach (var girl in Enumerable.Range(0, 3)) Ordinary(girl);
        });

        public static void RunCoordinateFromCommandLine() => RunHostChecks(SchoolSwimsuitAndNightwear, coordinateOnly: true);

        private static void RunHostChecks(Action verify, bool coordinateOnly = false)
        {
            checks = 0;
            var root = new GameObject("490 491 actual replay host binding", typeof(RectTransform), typeof(Canvas));
            root.SetActive(false);
            var safeArea = new GameObject("Replay fixture UI", typeof(RectTransform));
            safeArea.transform.SetParent(root.transform, false);
            var audioRoot = new GameObject("Actual replay audio document and sink");
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-replay-audio-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                host = root.AddComponent<LovePlusDemoBootstrap>();
                driver = root.AddComponent<ScenarioRuntimeDriver>();
                fashion = root.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(LovePlusFashionDocument.FromJson(File.ReadAllText(
                    "build/LovePlusContentFull/v1/performance/unity_fashion_v1.json")));
                audio = audioRoot.AddComponent<UnityScenarioAudioSink>();
                audio.Initialize(NativeAudioVolumeSmokeTest.Document(), null);
                persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory),
                    localNowProvider: () => new DateTime(2026, 7, 18, 12, 0, 0));
                //The real new-session constructor initializes common Band.
                //Replay bindings must preserve that actual baseline byte-for-byte.
                var storageBefore = StorageFingerprint(directory);
                Set("scenarioDriver", driver); Set("fashionPresentation", fashion);
                Set("audioPresentation", audio); Set("persistentSession", persistent);
                Set("canvas", root.GetComponent<Canvas>()); Set("safeAreaRoot", safeArea.GetComponent<RectTransform>());
                Set("uiFont", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
                verify();
                Need(storageBefore.SequenceEqual(StorageFingerprint(directory)),
                    "Replay bindings changed the initialized isolated save/common files.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(audioRoot);
                Directory.Delete(directory, true);
            }
            if (coordinateOnly)
                Debug.Log("LOVEPLUS_SCRIPT_COORDINATE_HOST_PASS checks=" + checks +
                    " actual Bootstrap/three girls/school swimsuit/daytime/owned variation/L+ nightwear/lock/pending-on");
            else
                Debug.Log("LOVEPLUS_FASHION_DISPLAY_REPLAY_HOST_PASS checks=" + checks +
                    " actual Bootstrap/private Gallery/ordinary Home cache/audio Context98/global Map/VM rebind/pending-on/retired/source-isolation; full_scene=0 pixels=0 device=0");
        }

        private static string[] StorageFingerprint(string directory) => Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
            .Select(path => path.Substring(directory.Length) + ":" + Convert.ToBase64String(File.ReadAllBytes(path)))
            .OrderBy(value => value, StringComparer.Ordinal).ToArray();

        private static void Gallery()
        {
            var catalog = LovePlusEventGalleryCatalog.LoadResource();
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            var clock = new DateTime(2026, 7, 12, 21, 37, 42, 123);
            var processRandom = new ScenarioRandomStream(37);
            var observer = new ScenarioGameState(); observer.BindRandomStream(processRandom);
            foreach (var girl in Enumerable.Range(0, 3))
            foreach (var id in new[] { $"memory:{girl}:66", $"minidrama:{girl}:0", $"minidrama:{girl}:1" })
            using (var context = new LovePlusEventGalleryPlaybackContext(catalog.AllEntries.Single(e => e.Id == id), clock, null, text, processRandom))
            {
                var commands = LovePlusNativeCommands.CreateDefault(null, fashion: fashion, audio: audio);
                driver.Initialize(context.State, commands);
                context.BindRuntime(driver.Runtime, commands);
                Set("eventGalleryReplay", true); Set("eventGalleryContext", context);
                Set("activeScenarioState", context.State); Mode("ScriptBankReplay");
                Set("galleryReplayDate", LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(context.Clock));
                Invoke("ConfigureStoryFashionContext");
                //Private relationship/clock/Fashion and independently observed
                //global Map are separate owners, even with a live session.
                Invoke("ConfigureReviewedStateQueryOwners", commands);
                var vm = driver.Runtime;
                Need((int)Invoke("ScriptAudioContextMode") == (context.IsFriendMode ? 1 : 0),
                    "Gallery Context98 was inferred from replay, association or the live relationship.");
                Need(audio.Document.TryResolveGirlBgm((uint)girl, context.IsFriendMode ? (int?)null : context.Lover.CharacterType,
                    !context.IsFriendMode, out var bgm), "Gallery audio table has no original girl row.");
                Need(Execute(vm, Call(23, (uint)girl)) == 1 && audio.ActiveBackgroundMusicSelector == bgm.selector,
                    "Gallery23 did not use the private relationship and actual Context98.");
                if (!context.IsFriendMode) GalleryAudioMap(vm, context);
                Need(Execute(vm, Call(395, (uint)girl)) == 0,
                    "Gallery did not retain the actual constructor's zero action category.");
                Need(Execute(vm, Call(1175, (uint)girl)) == 0 && Execute(vm, Call(952, 1, 16, (uint)girl)) == 3,
                    "New Gallery borrowed an old transient Fashion mask.");
                Need(Execute(vm, Call(1175, (uint)girl)) == 16,
                    "Gallery script did not read its private Fashion mask.");
                var cache = fashion.ShoppingSwimwearCache(context.FashionManagerOwner, (uint)girl);
                Need(cache.Read(1).Selector == -1 && cache.LastHairShowStyle == -1, "Gallery inherited old Fashion caches.");
                Need(vm.ScriptInputClock == new DateTime(2026, 7, 12, 12, 37, 42, 123) &&
                    vm.LoverScriptProcess == context.Process && vm.LoverScriptProcess.Replay == 2, "Gallery clock or Process was borrowed.");
                var randomBefore = observer.CaptureRandomState();
                Need(randomBefore.SequenceEqual(context.State.CaptureRandomState()), "Gallery did not borrow the actual global RNG.");
                var stateBefore = JsonConvert.SerializeObject(context.State.CaptureSnapshot());
                var loverBefore = JsonConvert.SerializeObject(context.Lover.CaptureSnapshot());
                Need(Execute(vm, Call(490, 7)) == 1 && Execute(vm, Call(491, 8, 9)) == 2, "Gallery display arity differs.");
                if (context.IsFriendMode)
                {
                    Need(cache.Read(1).Selector == -1 && cache.LastHairShowStyle == -1 &&
                        stateBefore == JsonConvert.SerializeObject(context.State.CaptureSnapshot()) &&
                        loverBefore == JsonConvert.SerializeObject(context.Lover.CaptureSnapshot()), "Memory/mini0 ran a Lover display or consumed RNG.");
                }
                else
                {
                    Need(cache.Read(1).Selector >= 0 && cache.LastHairShowStyle >= 0, "Private MiniDrama did not execute490/491.");
                    Need(!randomBefore.SequenceEqual(observer.CaptureRandomState()) &&
                        observer.CaptureRandomState().SequenceEqual(context.State.CaptureRandomState()), "Gallery RNG consumption did not reach the global owner.");
                    Need(context.Lover.Appearance.hair_212 == 0, "Display changed Gallery saved hairstyle preference.");
                    var commits = 0;
                    Action<LovePlusCommittedFashionState> on = _ => commits++;
                    fashion.FashionCommitted += on;
                    try { Execute(vm, Call(33, (uint)girl)); Need(commits == 1, "Gallery's actual on did not publish pending Fashion."); }
                    finally { fashion.FashionCommitted -= on; }
                    var first = cache.Read(1); var last = cache.LastHairShowStyle;
                    fashion.ResetCharacter((uint)girl);
                    Need(ReferenceEquals(cache, fashion.ShoppingSwimwearCache(context.FashionManagerOwner, (uint)girl)) &&
                        first.Equals(cache.Read(1)) && last == cache.LastHairShowStyle, "Actor reset destroyed Gallery's private manager cache.");
                    Need(Execute(vm, Call(1175, (uint)girl)) == 16, "Actor replacement reset the actual Fashion mask.");
                    //Real160 and490 share+60;1116 must retain the display's
                    //actual first candidate rather than a second cache.
                    Execute(vm, Call(1116, 1, (uint)girl));
                    Need(context.Lover.Appearance.special_clothing_322 == first.Selector &&
                        context.Lover.Appearance.special_clothing_variant_324 == first.Variant, "Gallery1116 did not share490's candidate.");
                }
                var randomAfter = observer.CaptureRandomState();
                context.Retire();
                Need(randomAfter.SequenceEqual(observer.CaptureRandomState()), "Gallery exit rewound the global RNG.");
                Reject(() => Execute(vm, Call(490)), "Retired Gallery accepted490.");
                Reject(() => Execute(vm, Call(1175, (uint)girl)), "Retired Gallery accepted1175.");
                foreach (var native in new[] { 9, 23, 24 })
                    Reject(() => Execute(vm, native == 9 ? Call(9, 1001) : native == 23 ? Call(23, (uint)girl) : Call(24)),
                        "Retired Gallery accepted audio native" + native + ".");
            }
            Set("eventGalleryReplay", false); Set("eventGalleryContext", null);
            fashion.SetCoordinateEnvironment(LovePlusFashionCoordinateEnvironment.PortableDefault());
        }

        private static void GalleryAudioMap(ScenarioRuntime vm, LovePlusEventGalleryPlaybackContext context)
        {
            var owner = new object();
            var rtc = new DateTime(2026, 5, 3, 0, 0, 0);
            vm.RealTimeClock = () => rtc;
            MapSource(context.State, 15, 3); //Deliberately differs from the global owner.
            LovePlusReviewedStateQueryCommands.ObserveBackground(vm, 10014, 151);
            vm.ScriptBackground = 777;
            //Original audio_process_context_native.json: raw10014=>spot16,
            //RTC May3, target root15; absent/current15/category0=>4/0/3.
            Need(Execute(vm, Call(24)) == 0 && audio.LastSpotBgmResolution.RawSpotId == 10014 &&
                audio.LastSpotBgmResolution.ResolverSpotId == 16 && audio.LastSpotBgmResolution.SpotScheduleState == 4,
                "Cold Gallery borrowed saved/private Map or effective/rendered background.");
            MapSource(persistent.ScenarioState, 15, 3);
            MapSource(context.State, 301, 0);
            Invoke("ObserveAudioGlobalMapInstalled", owner, persistent.ScenarioState);
            Need(Execute(vm, Call(24, 7, 99)) == 2 && audio.LastSpotBgmResolution.SpotScheduleState == 0,
                "Gallery did not read the installed global Map independently of private state.");
            MapSource(persistent.ScenarioState, 301, 0);
            MapSource(context.State, 15, 3);
            Invoke("ObserveAudioGlobalMapInstalled", owner, persistent.ScenarioState);
            Need(Execute(vm, Call(24)) == 0 && audio.LastSpotBgmResolution.SpotScheduleState == 3,
                "Gallery ignored the installed Map refresh or borrowed the private root.");
            Invoke("RetireAudioGlobalMap", owner);
            Need(Execute(vm, Call(24)) == 0 && audio.LastSpotBgmResolution.SpotScheduleState == 4,
                "Gallery used the retired Home Map's saved data.");
        }

        private static void AudioMapObservations()
        {
            var first = new object(); var second = new object();
            LovePlusSpotScheduleContext Read() => (LovePlusSpotScheduleContext)Invoke("ReadAudioGlobalMapContext", 15);
            Need(Read().CurrentSpotRoot == -1 && Read().SpotRootCategory == 3,
                "Cold Title fabricated a Map from the persistent new-player source.");
            MapSource(persistent.ScenarioState, -123, 255);
            Invoke("ObserveAudioGlobalMapInstalled", first, persistent.ScenarioState);
            var before = JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot());
            Need(Read().CurrentSpotRoot == -123 && Read().SpotRootCategory == 255,
                "Installed Map lost signed root or unsigned category.");
            Need(before == JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()),
                "Map observation changed save values or RNG.");
            var replacement = new ScenarioGameState(); MapSource(replacement, 15, 0);
            Invoke("ObserveAudioGlobalMapInstalled", second, replacement);
            Invoke("RetireAudioGlobalMap", first);
            Need(Read().CurrentSpotRoot == 15 && Read().SpotRootCategory == 0,
                "A stale Home retirement removed the installed replacement Map.");
            var refreshed = new ScenarioGameState(); MapSource(refreshed, -17, 5);
            Invoke("RefreshAudioGlobalMapSource", second, refreshed);
            Need(Read().CurrentSpotRoot == -17 && Read().SpotRootCategory == 5,
                "Rollback State replacement left the installed Skip Map on its old source.");
            Invoke("RefreshAudioGlobalMapSource", first, persistent.ScenarioState);
            Need(Read().CurrentSpotRoot == -17 && Read().SpotRootCategory == 5,
                "A stale source refresh replaced the active Map owner.");
            Invoke("ObserveAudioGlobalMapUnknown", second);
            RejectAs<NotSupportedException>(() => Read(), "Unknown Map presence became absent or borrowed a save.");
            Invoke("ObserveAudioGlobalMapInstalled", second, new ScenarioGameState());
            RejectAs<NotSupportedException>(() => Read(), "Installed legacy Map borrowed new-player zero source.");
            var partial = replacement.CaptureSnapshot();
            partial.native_values = partial.native_values.Where(value =>
                value.id != LovePlusDownloadedSpotEventState.KnownKey + 1 + 141).ToArray();
            Invoke("ObserveAudioGlobalMapInstalled", second, ScenarioGameState.FromSnapshot(partial));
            RejectAs<NotSupportedException>(() => Read(), "Partial Map was accepted as a complete0x238 source.");
            Invoke("RetireAudioGlobalMap", second);
            Need(Read().CurrentSpotRoot == -1 && Read().SpotRootCategory == 3,
                "Retired Map did not restore the original absent defaults.");
            var home = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                persistent.StoryMode, LovePlusStoryModeDemoContent.Create());
            Set("storyModeSession", home);
            Invoke("ObserveAudioHomeMap", false);
            Need(Read().CurrentSpotRoot == -1 && Read().SpotRootCategory == 3,
                "Normal Friend Home installed the saved source despite the original Master+540 being null.");
            var otherHome = new LovePlusStoryModeSession(persistent.Progression, new ScenarioGameState(),
                persistent.StoryMode, LovePlusStoryModeDemoContent.Create());
            Set("storyModeSession", otherHome);
            Invoke("ObserveAudioHomeMap", false);
            RejectAs<NotSupportedException>(() => Read(), "An unconfirmed Friend session fabricated source absence.");
            Set("storyModeSession", home);
            Invoke("ObserveAudioHomeMap", false);
            Invoke("RetireAudioHomeMap");
            Need(Read().CurrentSpotRoot == -1 && Read().SpotRootCategory == 3,
                "Friend Home retirement lost its actual lifetime token.");
            Set("storyModeSession", null);
        }

        private static void FriendAudio()
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(2, progression.Relationship(2), progression.Calendar.OriginalDate);
            progression.LoverMode.SuspendForFriendReplay();
            //A retained mode3 partner can remain active in the normal bank;
            //the explicit Friend launch still owns Context98=1.
            typeof(LovePlusProgressionState).GetProperty("Retrospect").SetValue(progression,
                new LovePlusRetrospectSnapshot { active = false });
            var lover = progression.LoverMode;
            Need(lover.NativeMode == 2 && lover.IsActive, "Restored normal mode2 fixture is unavailable.");
            foreach (var mode in new[] { "Story", "StoryOpening", "PostActionReaction", "FriendTelephone", "DailyActivity", "ScheduledEvent" })
            {
                Mode(mode);
                Need((int)Invoke("ScriptAudioContextMode") == 1, "Friend launch inferred Context98 from active mode3: " + mode);
            }
            Mode("FriendTelephone");
            var commands = LovePlusNativeCommands.CreateDefault(null, audio: audio);
            var state = new ScenarioGameState();
            driver.Initialize(state, commands); var vm = driver.Runtime;
            vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            vm.BindScriptClock(new DateTime(2026, 7, 18, 12, 0, 0));
            Set("activeScenarioState", state);
            Action validate = () =>
            {
                if (!ReferenceEquals(driver.Runtime, vm)) throw new InvalidOperationException("Friend audio VM retired.");
            };
            Invoke("ConfigureAudioProcessOwners", vm, lover, (int)Invoke("ScriptAudioContextMode"), validate, false);
            Need(audio.Document.TryResolveGirlBgm(2, null, false, out var bgm), "Missing original Friend BGM row.");
            Need(Execute(vm, Call(23, 2)) == 1 && audio.ActiveBackgroundMusicSelector == bgm.selector,
                "Friend23 used retained relationship instead of Context98's default column.");
            audio.SetGirlBgm(new uint[] { 0 });
            Need(audio.Document.TryResolveDynamic(1001, 2, out var dynamicBgm), "Missing original dynamic BGM row.");
            Need(Execute(vm, Call(9, 1001)) == 1 && audio.ActiveBackgroundMusicSelector == dynamicBgm.selector,
                "Dynamic9 used the sink's previous girl instead of actual retained mode3 partner.");
            driver.Initialize(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null, audio: audio));
            foreach (var native in new[] { 9, 23, 24 })
                Reject(() => Execute(vm, native == 9 ? Call(9, 1001) : native == 23 ? Call(23, 2) : Call(24)),
                    "Replaced Friend VM accepted audio native" + native + ".");
        }

        private static void MapSource(ScenarioGameState state, short currentRoot, byte category)
        {
            var source = new byte[LovePlusDownloadedSpotEventState.SourceSize];
            source[0] = 1; source[4] = 15; source[6] = category;
            source[0x234] = unchecked((byte)currentRoot);
            source[0x235] = unchecked((byte)(currentRoot >> 8));
            new LovePlusDownloadedSpotEventState(state).ImportOriginalSource(source);
        }

        private static void SchoolSwimsuitAndNightwear()
        {
            var first = new[] { 83, 168, 248 };
            var second = new[] { 396, 412, 427 };
            var legs = new[] { 660, 753, 851 };
            for (var girl = 0; girl < 3; girl++)
            {
                var axis = (uint)girl;
                var state = new ScenarioGameState();
                var progression = new LovePlusProgressionState();
                var lover = progression.LoverMode;
                lover.CompleteConfession(girl, progression.Relationship(axis), progression.Calendar.OriginalDate);
                lover.Inventory.secondaryOwned[107 + 61 * girl] = true;
                lover.Appearance.hair_210 = 1;
                var commands = LovePlusNativeCommands.CreateDefault(null, fashion: fashion);
                driver.Initialize(state, commands);
                var vm = driver.Runtime;
                vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                vm.BindScriptClock(new DateTime(2026, 1, 25, 12, 0, 0));
                Set("activeScenarioState", state); Mode("ScheduledEvent");
                Invoke("ConfigureFashionDisplayCommands", vm, lover, (byte)0);
                fashion.ResetCharacter(axis);
                var commits = 0;
                Action<LovePlusCommittedFashionState> on = _ => commits++;
                fashion.FashionCommitted += on;
                try
                {
                    Need(Execute(vm, Call(43, 177, 0x106, axis)) == 3, "School swimsuit native43 lost low-byte kind6 or argc.");
                    var noon = fashion.CaptureCoordinateAppearance(axis);
                    Need(noon.Cloth[0] == second[girl] && noon.Variants[0] == 1 && noon.Cloth[2] == legs[girl],
                        "Noon school swimsuit rotation differs from41cecc.");
                    var prior = lover.Appearance.casual_descriptor_0c.Copy();
                    vm.BindScriptClock(new DateTime(2026, 1, 25, 13, 0, 0));
                    Need(Execute(vm, Call(43, 6, axis)) == 2, "School swimsuit native43 returned the wrong arity.");
                    var afternoon = fashion.CaptureCoordinateAppearance(axis);
                    Need(afternoon.Cloth[0] == first[girl] && afternoon.Variants[0] == 101 &&
                        afternoon.Hair == LovePlusLoverDateHair.Selector(girl, 1, 1) &&
                        prior.Cloth.SequenceEqual(lover.Appearance.casual_descriptor_0c.Cloth),
                        "School swimsuit lost the typed ownership, hairstyle, or independent private outfit.");
                    Need(commits == 0, "Script school swimsuit committed the character before on.");
                    Mode("LplusHome");
                    Invoke("ConfigureFashionDisplayCommands", vm, lover, (byte)0);
                    fashion.SetLockMode(1, axis);
                    Need(Execute(vm, Call(43, 10, axis)) == 2 && fashion.CaptureState(axis).CoordinateContext == 6,
                        "L+ script nightwear ignored the Fashion lock.");
                    fashion.SetLockMode(0, axis);
                    Need(Execute(vm, Call(43, 10, axis)) == 2 && fashion.CaptureState(axis).CoordinateContext == 10 &&
                        lover.Appearance.nightwear_body_308 >= 0 && commits == 0,
                        "Scripted954 nightwear did not reuse the existing pending Fashion owner.");
                }
                finally { fashion.FashionCommitted -= on; }
            }
            Invoke("RetireHomeScenePresentation");
        }

        private static void Ordinary(int girl)
        {
            var processRandom = new ScenarioRandomStream((uint)(53 + girl));
            var source = new ScenarioGameState(); source.BindRandomStream(processRandom);
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
            var lover = progression.LoverMode;
            progression.OpeningProfile.SetRoomStyle((uint)girl);
            for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(source).Set(axis, 20 + axis);
            var profile = new LovePlusPlayerProfile("姓", "名", "せい", "めい", 2, 2);
            var liveClock = new DateTime(2026, 1, 15, 8, 0, 0);
            var liveCommands = LovePlusNativeCommands.CreateDefault(null, fashion: fashion);
            driver.Initialize(source, liveCommands);
            var live = driver.Runtime;
            live.LoverScriptProcess = new LovePlusLoverScriptProcessState(0);
            live.BindScriptInputs(liveClock, profile);
            Set("activeScenarioState", source); Mode("ScheduledEvent");
            Invoke("ConfigureShoppingSwimwearCommands", liveCommands, live, lover, (byte)0);
            Invoke("ConfigureFashionDisplayCommands", live, lover, (byte)0);
            Execute(live, Call(490)); Execute(live, Call(491));
            var otherGirl = (uint)((girl + 1) % 3);
            Execute(live, Call(952, 0, 0, otherGirl));
            Execute(live, Call(952, 0, 0, (uint)girl));
            Need(Execute(live, Call(952, 1, 2, (uint)girl)) == 3 && Execute(live, Call(1175, otherGirl)) == 0,
                "Home Fashion mask wrote beyond its selected girl.");
            var home = Get<LovePlusHomeStudioPresentationOwner>("homeStudioPresentation");
            var cache = fashion.ShoppingSwimwearCache(home.FashionManagerOwner, (uint)girl);
            var garment = cache.Read(1); var style = cache.LastHairShowStyle;
            var sourceBefore = GameplayFingerprint(progression, source);
            var randomBefore = source.CaptureRandomState();
            var archive = LovePlusLoverDateArchive.CreateNew(); var root = archive.BeginRecord();
            new LovePlusLoverEventArchiveWriter(archive).Start(0x1403840000100000UL, 2, 17);
            var replayClock = new DateTime(2026, 7, 12, 18, 23, 45);
            var entry = LovePlusLoverArchiveSummaryState.CreateCaptured(LovePlusLoverArchiveSummaryState.EncodeClock(replayClock),
                LovePlusLoverArchiveSummaryState.EncodeClock(replayClock), 10, root, 0x02000000,
                LovePlusLoverDiaryContextSnapshot.Capture(profile, progression, source));
            using (var context = LovePlusLoverDiaryReplayContext.Apply(entry, source, progression, profile))
            using (var reader = new LovePlusLoverDateArchiveReader(archive))
            {
                Need(reader.Select(root, 0), "Explicit ordinary archive is invalid.");
                using (var session = new LovePlusLoverEventReplaySession(context, reader, 2, fashionManagerOwner: home.FashionManagerOwner, processRandom: processRandom))
                {
                    var commands = LovePlusNativeCommands.CreateDefault(null, fashion: fashion);
                    driver.Initialize(context.State, commands);
                    var vm = driver.Runtime;
                    session.Bind(commands, vm, fashion.ApplyArchivedDateAppearance, _ => { });
                    Set("loverArchiveEvent", session); Set("activeScenarioState", context.State); Mode("LoverArchiveReplay");
                    Invoke("ConfigureReviewedStateQueryOwners", commands);
                    Need(ReferenceEquals(cache, fashion.ShoppingSwimwearCache(session.FashionDisplayManagerOwner, (uint)girl)) &&
                        garment.Equals(cache.Read(1)) && style == cache.LastHairShowStyle, "Ordinary replay reset the actual Home Fashion manager.");
                    Need(LovePlusFashionDisplayCommands.ReadSpecialItemMask(vm, (uint)girl) == 2,
                        "Ordinary replay lost the live Home Fashion mask.");
                    Need(vm.ScriptInputClock == replayClock && vm.LoverScriptProcess.Replay == 1 &&
                        session.ResolveFashionDisplayGirl() == (uint)girl, "Ordinary replay borrowed live clock or selected girl.");
                    var savedSwimwear = context.Progression.LoverMode.Appearance.special_clothing_322;
                    RunOrdinaryRoot(vm, Call(952, 1, 16, (uint)girl), Call(490), Call(491), Call(1116, 1, (uint)girl));
                    Need(LovePlusFashionDisplayCommands.ReadSpecialItemMask(vm, (uint)girl) == 18,
                        "The admitted replay root wrote a different Fashion mask.");
                    Need(!garment.Equals(cache.Read(1)) && style != cache.LastHairShowStyle, "Ordinary replay skipped display or lost repeat rejection.");
                    garment = cache.Read(1); style = cache.LastHairShowStyle;
                    Need(context.Progression.LoverMode.Appearance.special_clothing_322 == savedSwimwear &&
                        garment.Equals(cache.Read(1)), "Ordinary replay lost1116's independent replay1 write gate.");
                    var consumed = source.CaptureRandomState();
                    Need(!randomBefore.SequenceEqual(consumed) && consumed.SequenceEqual(context.State.CaptureRandomState()),
                        "Ordinary display did not consume the actual global random stream.");
                    session.Complete(vm);
                    session.Dispose();
                    Need(consumed.SequenceEqual(source.CaptureRandomState()), "Ordinary replay disposal rewound global RNG.");
                    Reject(() => Execute(vm, Call(491)), "Disposed ordinary replay accepted491.");
                    Reject(() => Execute(vm, Call(952, 0, 0, (uint)girl)), "Disposed ordinary replay wrote the shared Fashion mask.");
                }
            }
            Set("loverArchiveEvent", null);
            Need(sourceBefore == GameplayFingerprint(progression, source),
                "Ordinary replay changed source gameplay/save fields beyond the original process RNG.");
            //The next Home VM borrows the same transient manager. No saved
            //player field is used as display history.
            var nextCommands = LovePlusNativeCommands.CreateDefault(null, fashion: fashion);
            driver.Initialize(source, nextCommands);
            var next = driver.Runtime; next.LoverScriptProcess = new LovePlusLoverScriptProcessState(0); next.BindScriptInputs(liveClock, profile);
            Set("activeScenarioState", source); Mode("ScheduledEvent");
            Invoke("ConfigureFashionDisplayCommands", next, lover, (byte)0);
            Need(ReferenceEquals(home, Get<LovePlusHomeStudioPresentationOwner>("homeStudioPresentation")) &&
                garment.Equals(cache.Read(1)) && style == cache.LastHairShowStyle, "Returning Home discarded replay's Fashion caches.");
            Need(Execute(next, Call(1175, (uint)girl)) == 18, "New Home VM lost the shared transient Fashion mask.");
            Execute(next, Call(952, 0, 0, (uint)girl));
            Need(Execute(next, Call(1175, (uint)girl)) == 0, "Reset left stale Fashion mask bits.");
            Invoke("RetireHomeScenePresentation");
            Reject(() => Execute(next, Call(490)), "Retired Home manager accepted display through the old VM.");
            Reject(() => Execute(next, Call(1175, (uint)girl)), "Retired Home manager accepted1175 through the old VM.");
        }
        private static void RunOrdinaryRoot(ScenarioRuntime runtime, params ScenarioOperation[] operations)
        {
            for (var index = 0; index < operations.Length; index++) operations[index].source_offsets = new[] { index };
            var zero = new ScenarioExpression { kind = "constant", value = 0 };
            var status = runtime.Start(new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = zero, condition_flag = zero },
                    terminator = new ScenarioTerminator { op = "return", value = zero }
                } }
            });
            if (status != ScenarioRuntimeStatus.Completed) throw new InvalidOperationException("Ordinary replay host root failed.", runtime.Error);
        }

        private static string GameplayFingerprint(LovePlusProgressionState progression, ScenarioGameState state)
        {
            var document = LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch);
            document.scenario_state.random_state = 0;
            document.scenario_state.random_state_words = Array.Empty<uint>();
            return JsonConvert.SerializeObject(document);
        }
        private static void Mode(string name) => Set("activePlayMode", Enum.Parse(typeof(LovePlusDemoBootstrap).GetNestedType("DemoPlayMode", BindingFlags.NonPublic), name));
        private static void Set(string name, object value) => typeof(LovePlusDemoBootstrap).GetField(name, Fields).SetValue(host, value);
        private static T Get<T>(string name) => (T)typeof(LovePlusDemoBootstrap).GetField(name, Fields).GetValue(host);
        private static object Invoke(string name, params object[] args)
        {
            try { return typeof(LovePlusDemoBootstrap).GetMethod(name, Fields).Invoke(host, args); }
            catch (TargetInvocationException error) when (error.InnerException != null)
            { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        private static void RejectAs<T>(Action action, string message) where T : Exception
        {
            var rejected = false;
            try { action(); } catch (T) { rejected = true; }
            Need(rejected, message);
        }
        private static void Reject(Action action, string message)
        {
            var rejected = false;
            try { action(); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected, message);
        }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
