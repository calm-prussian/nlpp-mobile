using System;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class ReviewedStateQuerySmokeTest
    {
        public static void RunFromCommandLine() => Verify();
        public static void Verify()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/reviewed_state_queries_native.json"));
            var count = 0;
            foreach (var row in proof["rows"])
            {
                var state = new ScenarioGameState();
                var commands = new NativeCommandRegistry();
                var camera = new Camera { CurrentSelector = unchecked((uint)(int)(row["raw"] ?? 0)) };
                LovePlusReviewedStateQueryCommands.Configure(commands,
                    (string)row["kind"] == "camera_group" && !(bool)row["active"] ? null : camera);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                var present = row["present"] == null || (bool)row["present"];
                var inputs = new LovePlusReviewedStateQueryCommands.Inputs
                {
                    ProcessPresent = present,
                    PlayerPresent = row["player"] == null || (bool)row["player"],
                    Replay = row["replay"] == null ? (byte)0 : (byte)row["replay"],
                    RawBackground = () => (int)row["raw"],
                    EffectiveBackground = () => (int)row["override"] == -1 ? (int)row["raw"] : (int)row["override"],
                    ActionCategory = () => (byte)row["category"],
                    Validate = () => { }
                };
                LovePlusReviewedStateQueryCommands.Bind(vm, inputs);
                var kind = (string)row["kind"];
                LovePlusLoverModeState lover = null;
                LovePlusLoverDateScriptState date = null;
                LovePlusScriptTextBank bank = null;
                LovePlusLoverDateTextScope scope = null;
                if (kind == "ability")
                    for (uint i = 0; i < 4; i++) state.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbility(i),
                        unchecked((uint)(short)row["points"][(int)i]));
                if (kind == "saved_camera" && present && (bool)row["camera"])
                {
                    var studio = new LovePlusOrdinaryScenePresentationState { CameraSelector = (short)row["raw"] };
                    if ((bool)row["saved"]) studio.Backup();
                    LovePlusOrdinarySceneCommands.Bind(commands, studio, (_,__) => { }, _ => { });
                }
                if (kind == "period") inputs.Clock = () => new DateTime(2026,(int)row["month"],4,(int)row["hour"],59,59);
                if (kind == "friend_clock")
                {
                    var raw = row["clock"];
                    inputs.Clock = () => new DateTime((int)raw[0],(int)raw[1],(int)raw[2],(int)raw[4],(int)raw[5],(int)raw[6],(int)raw[7]);
                }
                if (kind == "favorite")
                {
                    var progression = new LovePlusProgressionState();
                    var girl = (uint)row["girl"];
                    progression.Relationship(girl).SetCharacterType((int)row["character"]);
                    progression.LoverMode.CompleteConfession((int)girl, progression.Relationship(girl), progression.Calendar.OriginalDate);
                    lover = progression.LoverMode; lover.ApplyClockFeeling((int)row["feeling"]);
                    var a = lover.Appearance; a.hair_210 = 0; a.style_263 = (sbyte)row["style"];a.preference_264 = -1;
                    a.style_score_265=(byte)row["scores"][0];a.style_score_266=(byte)row["scores"][1];a.style_score_267=(byte)row["scores"][2];
                    lover.FashionRelationship.flags_84[4]=1;lover.FashionRelationship.flags_84[5]=(bool)row["locked"]?(sbyte)1:(sbyte)0;
                    lover.FashionRelationship.flags_84[12]=1;
                    inputs.FavoriteFashion=(selected,preference)=>LovePlusLoverFavoriteFashion.Apply(selected,preference,lover);
                }
                if (kind == "theater" && (bool)row["date"])
                {
                    date = new LovePlusLoverDateScriptState(); var snapshot = date.CaptureSnapshot();
                    snapshot.theater_count_3fc = (short)row["count"];date=LovePlusLoverDateScriptState.Restore(snapshot);
                    date.ConfigureTheaterCommands(commands);
                }
                if (kind == "premium")
                    commands.Register(1093, _ => ScenarioCommandResult.Completed((bool)row["date"] && (bool)row["context"] &&
                        (int)row["date_kind"]==3 && LovePlusReviewedStateQueryCommands.IsPremiumTwilightMap((short)row["spot"])?1u:0u),replace:true);
                if (kind == "event_history")
                {
                    inputs.PlayerPresent=(bool)row["owner"];
                    inputs.Clock=()=>new DateTime(2026,5,3,23,59,58,987);
                }
                if (kind == "special_day" || kind == "school_holiday")
                {
                    var clock=DateTime.Parse((string)row["date"]);
                    var profile=new LovePlusPlayerProfile("A","B","C","D",2,29);
                    inputs.Clock=()=>clock;
                    inputs.Calendar=new LovePlusLoverCalendar(profile,new DateTime(2025,11,4),(int)row["girl"]);
                    inputs.CalendarMode = row["calendar_mode"]==null ? (byte)1 : (byte)row["calendar_mode"];
                }
                if (kind == "replacement")
                {
                    var text=LovePlusFriendMailTextCatalog.Parse(File.ReadAllBytes("extracted/partition0/romfs/SystemData/TextResource/textresource_jpn.trb"));
                    bank=new LovePlusScriptTextBank();
                    scope=new LovePlusLoverDateTextScope(new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()),text,bank);
                    vm.ScriptTextCommands=new LovePlusLoverScriptTextCommands(vm,scope,text,true,true,0,true,true);
                }
                var arguments = row["arguments"]?.Values<uint>().ToArray() ??
                    (kind=="special_day" ? new[] { (uint)row["selector"] } : Array.Empty<uint>());
                var result=Execute(vm,Call((int)row["native"],arguments));
                var expected=row["result"]==null?3u:(uint)row["result"];
                Need(result==expected, "Original query return differs: "+kind+" "+row);
                Need(vm.PendingTicket==null && vm.RegisteredAsyncCommands.Count==0,"A reviewed synchronous query registered a wait.");
                if (kind == "favorite")
                {
                    var a=lover.Appearance;var actual=new[] { (int)a.style_263.Value,(int)a.preference_264.Value,(int)a.style_score_265.Value,(int)a.style_score_266.Value,(int)a.style_score_267.Value };
                    Need(actual.SequenceEqual(row["expected"].Values<int>()) && lover.FashionRelationship.flags_84.Select(v=>(byte)v).SequenceEqual(row["flags"].Values<byte>()),"Native346 preference writes differ.");
                }
                if (kind=="theater")
                {
                    Need(Execute(vm,Call(167,19))==(uint)row["producer_return"],"Native167 arity differs.");
                    if (date!=null) Need(date.TheaterCount==(short)row["after"],"Native167 increment/cap differs.");
                }
                if (kind=="event_history")
                {
                    var history=new LovePlusLoverEventDateHistory(state);
                    var known=history.TryReadNativeClock((uint)row["girl"],(uint)row["event_kind"]&255u,out var clock);
                    Need(known==(bool)row["changed"] && (!known || clock==new DateTime(2026,5,3,23,59,58,987)),"Native852 clock or replay gate differs.");
                    var restored=ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(JsonConvert.SerializeObject(state.CaptureSnapshot())));
                    Need(new LovePlusLoverEventDateHistory(restored).TryReadNativeClock((uint)row["girl"],(uint)row["event_kind"]&255u,out var round)==known && (!known || round==clock),"Native event clock lost JSON fidelity.");
                }
                if (kind=="replacement")
                {
                    Need(bank.TryRead(unchecked((byte)arguments[2]),out var value) &&
                        Convert.ToBase64String(Encoding.UTF8.GetBytes(value))==Convert.ToBase64String(Hex((string)row["value_hex"])),"Native703 TRB/slot/capacity differs.");
                    scope.Dispose();vm.ScriptTextCommands.Dispose();bank.Dispose();
                }
                count++;
            }
            VerifyBackgroundLifetime();
            VerifyTravelSceneBackup();
            VerifyHomeStudioLifetime();
            Debug.Log("LOVEPLUS_REVIEWED_STATE_QUERIES_PASS original="+count+"; backgroundLifetime=5; travelBackup=6; homeStudioLifetime=8; raw owners, signed queries, preferences, clocks, text and date counters");
        }

        private static void VerifyHomeStudioLifetime()
        {
            using var home = new LovePlusHomeStudioPresentationOwner();
            var clock = new DateTime(2026, 5, 3, 12, 0, 0);
            uint camera = 31, motion = 300; var restores = 0;
            ScenarioRuntime Bind(bool calling, LovePlusHomeStudioPresentationOwner studio = null)
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var state = new ScenarioGameState();
                var vm = new ScenarioRuntime(state, commands);
                if (calling)
                {
                    var progression = new LovePlusProgressionState();
                    progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                        new LovePlusOriginalCalendarDate(2026, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                    new LovePlusLoverDateArchiveHistory(state).InitializeNewSave();
                    var appointment = progression.LoverMode.Appointments;
                    appointment.BeginDraft(2); appointment.SelectDate(clock); appointment.SelectSpot(12); appointment.CommitDraft(true);
                    var session = new LovePlusLoverCallingDateSession(state, progression, clock);
                    session.Configure(commands, vm);
                    Need(ReferenceEquals(vm.LoverScriptProcess, session.ScriptProcess), "CallingDate lost its actual ScriptProcess binding.");
                }
                (studio ?? home).BindBackup(commands, vm,
                    (value, _) => { camera = value; restores++; }, value => motion = value);
                return vm;
            }
            var scheduled = Bind(false);
            Need(Execute(scheduled, Call(815)) == uint.MaxValue, "A new Home C1 has no backup.");
            home.State.CameraSelector = 31; home.State.MotionSelector = 300;
            Execute(scheduled, Call(516));
            home.Release(scheduled);
            var call1 = Bind(true);
            Need(Execute(call1, Call(815)) == 31, "CallingDate did not borrow the same Home C1 snapshot.");
            camera = 44; motion = 500;
            Execute(call1, Call(517));
            Need(camera == 31 && motion == 300 && restores == 1 && Execute(call1, Call(815)) == uint.MaxValue,
                "CallingDate517 did not consume Home516's backup.");
            home.State.CameraSelector = 44; Execute(call1, Call(516)); home.Release(call1);
            var call2 = Bind(true);
            Need(Execute(call2, Call(815)) == 44, "A second CallingDate replaced the Home C1 with a session-local state.");
            var rejected = false;
            try { Execute(call1, Call(815)); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected && call1.Status == ScenarioRuntimeStatus.Faulted, "An old CallingDate VM read a later Home binding.");
            home.Release(call2);
            var returned = Bind(false);
            Need(Execute(returned, Call(815)) == 44, "Returning from CallingDate lost the retained Home C1.");
            var dateStudio = new LovePlusOrdinaryScenePresentationState { CameraSelector = 99 };
            dateStudio.Backup();
            Need(dateStudio.SavedCameraSelector == 99 && home.State.SavedCameraSelector == 44,
                "DatePlay and Home share a presentation snapshot.");
            home.Dispose(); rejected = false;
            try { Execute(returned, Call(815)); } catch (InvalidOperationException) { rejected = true; }
            using var nextHome = new LovePlusHomeStudioPresentationOwner();
            var next = Bind(false, nextHome);
            Need(rejected && returned.Status == ScenarioRuntimeStatus.Faulted && Execute(next, Call(815)) == uint.MaxValue,
                "A retired Home C1 or its backup survived into a new manager.");
        }

        private static void VerifyTravelSceneBackup()
        {
            var root = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_REFERENCE_ROOT") ?? Directory.GetCurrentDirectory();
            var resource = Path.Combine(root, "unity-assets/content/LovePlusDemo");
            var metadata = File.ReadAllText(Path.Combine(resource, "NativeCoordinateMetadata.json"));
            LovePlusCoordinateAccessories.PrepareResourceData(metadata);
            LovePlusLoverDateAccessories.PrepareResourceData(metadata);
            LovePlusNativeFriendPrelude.PrepareResourceData(File.ReadAllText(Path.Combine(resource, "NativeFriendPrelude.json")));
            LovePlusNativeLocationCoordinate.PrepareResourceData(File.ReadAllText(Path.Combine(resource, "NativeFriendLocation.json")));
            LovePlusTitleNativeDocument.PrepareResourceData(File.ReadAllText(Path.Combine(resource, "TitleNative.json")));
            var db = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(resource, "Runtime/FriendMode/condition_database.bytes")));
            var clock = new DateTime(2012, 4, 15, 8, 0, 0);
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var state = new ScenarioGameState(); var profile = LovePlusPlayerProfile.CreateDefault();
            LovePlusCameraWork.InitializeNewPlayer(state);
            LovePlusLoverPlayerNameSession.InitializeNewPlayer(state, profile);
            LovePlusLoverHerNameSession.InitializeNewPlayer(state);
            state.WriteU8Flag(0x04000885, 1);
            var appointment = progression.LoverMode.Appointments;
            appointment.BeginDraft(3); appointment.SelectDate(clock.AddMinutes(30)); appointment.CommitDraft(false);
            var source = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch, new LovePlusStoryModeState(profile));
            source.progression.profile_confession_date = clock.AddDays(-6).ToString("O");
            source.story_mode.opening_completed = true; source.story_mode.phase = (int)LovePlusStoryModePhase.LoverHome;
            source.story_mode.lover_current_day = LovePlusLoverDayState.CreateFreshClock(clock).CaptureSnapshot();
            source.story_mode.lover_current_diary = LovePlusLoverDiaryDay.Create(clock).CaptureSnapshot();
            source.story_mode.lover_diary = Array.Empty<LovePlusLoverDiaryDaySnapshot>(); source.story_mode.lover_diary_separated = true;
            var live = LovePlusSaveCodec.Restore(source);
            using var session = new LovePlusLoverTravelSession(live.ScenarioState, live.Progression, live.StoryMode, clock, db);
            session.OpenHome(clock);
            uint camera = 17, motion = 300; var restores = 0; var scriptClock = clock;
            ScenarioRuntime NextVm()
            {
                Need(session.Queue.Entries.Count != 0, "Travel backup fixture has no actual due event.");
                var due = clock.Date.AddSeconds(session.Queue.Entries[0].DueSeconds);
                if (due < clock) due = clock;
                scriptClock = due;
                var commands = new NativeCommandRegistry();
                var vm = new ScenarioRuntime(session.State, commands);
                session.BindScript(vm, session.DueToken(due), due);
                session.ConfigureSceneBackupCommands(commands,
                    (value, duration) => { Need(duration == 123, "Travel camera restore duration differs."); camera = value; restores++; },
                    value => motion = value);
                return vm;
            }
            var first = NextVm();
            Need(Execute(first, Call(815)) == uint.MaxValue, "Actual TripHome without a backup must returnFFFF.");
            var before = JsonConvert.SerializeObject(session.State.CaptureSnapshot());
            session.ScenePresentation.CameraSelector = 17;
            session.ScenePresentation.MotionSelector = 300;
            Need(Execute(first, Call(516, 31, 41)) == 2, "Travel backup lost its opcode87 arity.");
            camera = 29; motion = 500;
            Need(Execute(first, Call(815)) == 17, "Travel815 did not read516's saved camera.");
            Need(before == JsonConvert.SerializeObject(session.State.CaptureSnapshot()), "Travel camera backup wrote player/save state.");
            session.CompleteScript(scriptClock);
            var second = NextVm();
            Need(Execute(second, Call(815)) == 17, "The same TripHome lost its backup when the VM changed.");
            var oldRejected = false;
            try { Execute(first, Call(815)); } catch (InvalidOperationException) { oldRejected = true; }
            Need(oldRejected && first.Status == ScenarioRuntimeStatus.Faulted,
                "A previous Travel VM read a new script's shared snapshot.");
            Need(Execute(second, Call(517, 123)) == 1 && camera == 17 && motion == 300 && restores == 1 &&
                Execute(second, Call(815)) == uint.MaxValue, "Travel517 did not restore and clear the same snapshot.");
            Execute(second, Call(516));
            session.Dispose();
            var rejected = false;
            try { Execute(second, Call(815)); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected && second.Status == ScenarioRuntimeStatus.Faulted,
                "A retired TripHome retained usable camera-backup commands.");
        }

        private static ScenarioRuntime BackgroundVm(NativeCommandRegistry commands, LovePlusLoverScriptProcessState process = null)
        {
            var vm = new ScenarioRuntime(new ScenarioGameState(), commands) { LoverScriptProcess = process };
            LovePlusReviewedStateQueryCommands.Bind(vm, new LovePlusReviewedStateQueryCommands.Inputs
            {
                RawBackground = () => LovePlusReviewedStateQueryCommands.RawBackground(vm),
                EffectiveBackground = () => LovePlusReviewedStateQueryCommands.EffectiveBackground(vm)
            });
            return vm;
        }

        private static void VerifyBackgroundLifetime()
        {
            //The shared renderer deliberately begins on another script's
            //background. Actual55 must publish both fields into this process.
            var background = new Background();
            background.SetBackground(10739, 0, 0);
            var commands = LovePlusNativeCommands.CreateDefault(null, background: background);
            var process = new LovePlusLoverScriptProcessState();
            var first = BackgroundVm(commands, process);
            Need(Execute(first, Call(1173)) == uint.MaxValue && Execute(first, Call(62)) == 0,
                "A fresh process borrowed the renderer's previous background.");
            Execute(first, Call(55, 10739));
            Need(Execute(first, Call(1173)) == 10739 && Execute(first, Call(62)) == 1 &&
                LovePlusReviewedStateQueryCommands.BackgroundOverride(first) == 151,
                "Actual55 did not publish its independent raw and override fields.");
            var nextStage = BackgroundVm(commands, process);
            Need(Execute(nextStage, Call(1173)) == 10739 && Execute(nextStage, Call(62)) == 1,
                "DatePlay process reuse lost its background fields.");
            var another = BackgroundVm(commands, new LovePlusLoverScriptProcessState());
            Need(Execute(another, Call(1173)) == uint.MaxValue && Execute(another, Call(62)) == 0,
                "Another process borrowed a previous process's background fields.");
            var unavailable = BackgroundVm(LovePlusNativeCommands.CreateDefault(null, background: new MissingOriginalBackground()));
            Execute(unavailable, Call(55, 10739));
            var rejected = false;
            try { LovePlusReviewedStateQueryCommands.RawBackground(unavailable); }
            catch (NotSupportedException) { rejected = true; }
            Need(rejected, "An unresolved raw resource ID was treated as an initialized background field.");
        }

        private sealed class Background : IScenarioBackgroundSink, IScenarioBackgroundIdentitySource,
            IScenarioOriginalBackgroundIdentitySource
        {
            public int CurrentRawBackground { get; private set; } = -1;
            public int CurrentBackgroundOverride { get; private set; } = -1;
            public int CurrentScriptBackground => CurrentBackgroundOverride == -1 ? CurrentRawBackground : CurrentBackgroundOverride;
            public void SetBackground(uint selector, uint optionMask0, uint optionMask1)
            {
                //A direct physical ID needs no BGParam choice. The original
                //3624cc table maps10739 to logical151.
                CurrentRawBackground = unchecked((short)selector);
                CurrentBackgroundOverride = LovePlusReviewedStateQueryCommands.RawBackgroundOverride(selector, selector);
            }
        }

        private sealed class MissingOriginalBackground : IScenarioBackgroundSink
        {
            public void SetBackground(uint selector, uint optionMask0, uint optionMask1) { }
        }
        private static byte[] Hex(string hex) => Enumerable.Range(0,hex.Length/2).Select(i=>Convert.ToByte(hex.Substring(i*2,2),16)).ToArray();
        private static void Need(bool value,string message) { if(!value)throw new InvalidOperationException(message); }
        private sealed class Camera : IScenarioCameraSink, IScenarioCameraSelectorSource
        {
            public uint CurrentSelector { get; set; }
            public void SetCamera(uint selector) { CurrentSelector=selector; }
            public void MoveCamera(uint selector,uint duration) { CurrentSelector=selector; }
            public void PanCamera(uint delay) { }
            public void ShakeCamera() { }
        }
    }
}
