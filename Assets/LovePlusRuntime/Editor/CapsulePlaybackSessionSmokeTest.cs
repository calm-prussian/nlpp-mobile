using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Actual Process input oracle plus private-VM and synchronous
    /// common-file boundary checks. No full-page or natural-unlock claim.</summary>
    public static class CapsulePlaybackSessionSmokeTest
    {
        private static int checks;
        private static readonly DateTime Clock = new DateTime(2030, 5, 17, 23, 24, 25, 678);
        private static LovePlusFriendMailTextCatalog text;
        private static LovePlusCapsuleGalleryCatalog catalog;
        private static LovePlusCapsuleAssociatedSave empty;

        public static void RunFromCommandLine()
        {
            checks = 0;
            catalog = LovePlusCapsuleGalleryCatalog.FromJson(File.ReadAllText(Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_CATALOG")));
            text = LovePlusFriendMailTextCatalog.LoadFromResources();
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-capsule-playback-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var store = new LovePlusJsonSaveStore(directory);
                empty = store.LoadCapsuleAssociatedSlot(0);
                VerifyNativeProcess();
                VerifyNativeBandAndExit();
                foreach (var entry in catalog.AllEntries) VerifyExit(entry, store, directory);
                VerifyBandOrder();
                VerifyUnobservedBand();
                VerifyConcertReplayBandChoice();
                VerifyOwnerAndFailures(store, directory);
                VerifyRevocation();
                VerifyDispatchAndDriver();
                Need(!Directory.GetFiles(directory).Any(p => Path.GetFileName(p).StartsWith("save", StringComparison.Ordinal)), "no private slot ever published");
            }
            finally { Directory.Delete(directory, true); }
            CapsulePlaybackInputsSmokeTest.RunFromCommandLine();
            LoverScriptProcessSmokeTest.RunFromCommandLine();
            LoverSharedScriptTextSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_CAPSULE_PLAYBACK_SESSION_OK: " + checks + " input/VM/lifetime/Band/common-save checks");
        }

        //A separate approved-batch entry point. The original full suite above
        //retains its independent3/4 assertions and is not called or weakened.
        public static void RunApprovedFriendStateFromCommandLine()
        {
            checks = 0;
            catalog = LovePlusCapsuleGalleryCatalog.FromJson(File.ReadAllText(Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_CATALOG")));
            text = LovePlusFriendMailTextCatalog.LoadFromResources();
            var proof = JObject.Parse(File.ReadAllText("tools/data/capsule_process_native.json"));
            Need((string)proof["code_sha256"] == LovePlusCapsuleGalleryCatalog.CodeSha256 &&
                (bool)proof["passed"] && proof["components"].Count() == 3, "approved Capsule original component identity");
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-capsule-friend-state-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var contexts = 0;
            try
            {
                var store = new LovePlusJsonSaveStore(directory);
                foreach (var component in proof["components"])
                {
                    var girl = (int)component["girl"];
                    var entry = catalog.RequireEntry($"capsule:{girl}:{(int)component["original_index"]}");
                    empty = store.LoadCapsuleAssociatedSlot(girl);
                    VerifyApprovedFriendState(entry, empty);
                    contexts++;
                    //Use the existing real normal-bank save fixture. The
                    //private playback must neither publish nor change it.
                    var name = "save" + (girl + 1).ToString("00");
                    var source = CapsuleAssociationSmokeTest.BuildNormalSource(Path.GetFullPath("."), store, name, girl);
                    source.Save();
                    var sourceFile = Path.Combine(directory, name + ".json");
                    var bytes = File.ReadAllBytes(sourceFile);
                    empty = store.LoadCapsuleAssociatedSlot(girl);
                    Need(empty.HasSave, "approved associated fixture did not load its actual save");
                    var before = JsonConvert.SerializeObject(source.ScenarioState.CaptureSnapshot());
                    VerifyApprovedFriendState(entry, empty);
                    Need(File.ReadAllBytes(sourceFile).SequenceEqual(bytes) &&
                        JsonConvert.SerializeObject(source.ScenarioState.CaptureSnapshot()) == before,
                        "private approved Capsule queries changed the associated source file or live Player");
                    contexts++;
                }
                Need(contexts == 6, "approved Capsule comparison lost known-empty/associated contexts");
            }
            finally { Directory.Delete(directory, true); }
            Debug.Log("LOVEPLUS_CAPSULE_APPROVED_FRIEND_STATE_PASS contexts=" + contexts + " checks=" + checks +
                " actual-private-VM/known-empty-and-normal-associated/Profile1900/captured-noon/671-u32/11-Friend-queries-replay-writes/102/History-preserved/RNG-private-isolation/retired; native3-4=separate-unchanged-suite natural=0 pixels=0 device=0");
        }

        private static void VerifyApprovedFriendState(LovePlusCapsuleGalleryCatalog.Entry entry,
            LovePlusCapsuleAssociatedSave associated)
        {
            using var scope = Scope();
            var session = NewSession(entry, settings: false);
            try
            {
                var vm = Bind(session, scope);
                Need(session.Process.Replay == 2 && vm.ScriptInputClock == Clock.AddHours(12 - Clock.Hour) &&
                    ReferenceEquals(vm.LoverScriptProcess, session.Process), "approved Capsule actual replay2 Process and noon clock");
                Need(associated.ProfileDate.HasValue, "approved fixture has no actual Profile+38 source");
                //A nonempty private history makes a suppressed302 observable.
                //This is controlled component input, not a formal-script edit.
                session.Context.State.PushEncounterLog((uint)((entry.Girl + 1) % 3));
                session.Context.State.PushEncounterLog((uint)entry.Girl);
                var before = ApprovedFriendFingerprint(session);
                var history = session.Context.State.SnapshotEncounterLog();
                foreach (var selector in new uint[] { 0, 1, 2, 3, 4, 256, uint.MaxValue })
                {
                    var axis = selector < 4 ? (int)selector : 1;
                    var expected = (uint)LovePlusLoverBiorhythm.Grade(LovePlusLoverBiorhythm.Value(
                        associated.BirthMonth, associated.BirthDay, associated.ProfileDate.Value, vm.ScriptInputClock.Value, axis));
                    Need(Execute(vm, Call(671, selector)) == expected, "approved Capsule671 borrowed a different Profile or Process clock");
                }
                Need(Execute(vm, Call(671)) == 0 && Execute(vm, Call(671, 0, 1)) == 2,
                    "approved Capsule671 arity contract");
                foreach (uint girl in new uint[] { 0, 1, 2, uint.MaxValue })
                {
                    var ordinary = girl < 3 && !(session.Context.Lover.NativeMode == 2 && session.Context.Lover.GirlId == girl);
                    var record = girl < 3 ? session.Context.OrdinaryRecord(girl) : null;
                    var route = ordinary ? (uint)LovePlusFriendModeNativeRules.ResolveQuestResultRoute(girl, session.Context.State) : 3u;
                    var affection = ordinary ? unchecked((uint)(short)record.Tokimeki) : 0u;
                    var wanted = ordinary ? (uint)LovePlusFriendModeNativeRules.ResolveWantedCharacterType(girl, record.CharacterTypePoints) : 4u;
                    Need(Execute(vm, Call(293, girl)) == route && Execute(vm, Call(294, girl)) == affection &&
                        Execute(vm, Call(299, girl)) == wanted, "approved Capsule Friend queries selected another relationship record");
                    foreach (var native in new[] { 295, 296, 297, 298, 300, 302, 303, 600 })
                    {
                        var arguments = native == 296 ? new uint[] { girl, 1 } :
                            native == 295 || native == 297 || native == 300 ? new uint[] { 8, girl } : new uint[] { girl };
                        Need(Execute(vm, Call(native, arguments)) == (uint)arguments.Length,
                            "approved Capsule replay writer argc differs: " + native);
                        Need(Execute(vm, Call(native, new uint[] { 17 }.Concat(arguments).ToArray())) == (uint)arguments.Length + 1,
                            "approved Capsule replay writer dropped extra arguments: " + native);
                        Need(Execute(vm, Call(native)) == 0, "approved Capsule replay writer zero arity differs: " + native);
                    }
                }
                Need(Execute(vm, Call(293)) == 3 && Execute(vm, Call(294)) == 0 && Execute(vm, Call(299)) == 4,
                    "approved Capsule Friend query empty arity differs");
                Need(Execute(vm, Call(102, 1)) == 1 && Execute(vm, Call(102, 9, 0)) == 2,
                    "approved Capsule102 did not use its actual replay-gated text owner");
                Need(session.Context.State.SnapshotEncounterLog().SequenceEqual(history) &&
                    ApprovedFriendFingerprint(session) == before,
                    "approved replay queries/writers changed actual History, private records, flags, names or RNG");
                var fresh = associated.CreateRelationship(entry.Girl, Inputs(entry).CaptureAppearance());
                Need(!ReferenceEquals(fresh.State, session.Context.State) && !ReferenceEquals(fresh.Lover, session.Context.Lover) &&
                    !fresh.State.SnapshotEncounterLog().SequenceEqual(history), "approved Capsule launches aliased the private Player history");
                session.Stop(LovePlusCapsulePlaybackSession.ExitKind.End, () => { });
                foreach (var native in LovePlusFriendStateCommands.Ids.Concat(new uint[] { 102, 671 }))
                {
                    Need(vm.Start(NativeAsyncRegistrationSmokeTest.Program(new[] { Call((int)native, 0) })) == ScenarioRuntimeStatus.Faulted &&
                        vm.Error is ObjectDisposedException, "retired Capsule accepted approved command " + native);
                }
            }
            finally
            {
                if (!session.IsStopped) session.Stop(LovePlusCapsulePlaybackSession.ExitKind.PreparationFailure, () => { });
                session.Dispose();
            }
        }

        private static string ApprovedFriendFingerprint(LovePlusCapsulePlaybackSession session) =>
            JsonConvert.SerializeObject(new
            {
                state = session.Context.State.CaptureSnapshot(), lover = session.Context.Lover.CaptureSnapshot(),
                friends = Enumerable.Range(0, 3).Select(girl =>
                {
                    var record = session.Context.OrdinaryRecord((uint)girl);
                    return new { snapshot = record, record.PreviousTokimeki,
                        record.PreviousEncounterCount, record.PreviousCharacterTypePoints };
                }).ToArray()
            });

        private static LovePlusCapsulePlaybackSession NewSession(LovePlusCapsuleGalleryCatalog.Entry entry,
            byte? band = 2, bool settings = true, bool flag = true, bool prepare = true)
        {
            var result = new LovePlusCapsulePlaybackSession(entry, settings, settings,
                settings ? new LovePlusSharedBandSettingsSnapshot { band = band } : null);
            if (prepare) result.Prepare(empty, Inputs(entry), flag, null); //explicit absent interaction fixture.
            return result;
        }
        private static LovePlusCapsulePlaybackInputs.Result Inputs(LovePlusCapsuleGalleryCatalog.Entry entry) =>
            LovePlusCapsulePlaybackInputs.Prepare(entry, Clock, LovePlusCapsulePlaybackInputs.OwnerPresence.Absent, null, empty.ProfileGirl);

        private static ScenarioRuntime Bind(LovePlusCapsulePlaybackSession session, LovePlusLoverDateTextScope scope,
            NativeCommandRegistry commands = null)
        {
            var vm = session.CreateRuntime(commands ?? LovePlusNativeCommands.CreateDefault(null));
            session.InitializeText(scope, text);
            return vm;
        }
        private static LovePlusLoverDateTextScope Scope(LovePlusScriptTextBank bank = null) =>
            new LovePlusLoverDateTextScope(new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()), text, bank ?? new LovePlusScriptTextBank());

        private static void VerifyNativeProcess()
        {
            var data = JObject.Parse(File.ReadAllText("tools/data/capsule_process_native.json"));
            Need((string)data["code_sha256"] == LovePlusCapsuleGalleryCatalog.CodeSha256 && (bool)data["passed"], "locked native input identity");
            foreach (var native in data["components"])
            {
                var entry = catalog.RequireEntry($"capsule:{(int)native["girl"]}:{(int)native["original_index"]}");
                using var scope = Scope(); var session = NewSession(entry); var vm = Bind(session, scope);
                Need(session.Process.Replay == Convert.ToByte(((string)native["launch_prefix"]["after"]["replay_neighbors"]).Substring(2, 2), 16),
                    "native replay STRB result2");
                Need(session.Process.Replay == 2 && session.Process.ContextClockMode == (byte)native["launch_prefix"]["after"]["clock_e5"] && session.Process.LaunchResourceSelector == 2,
                    "clock/replay/resource selector are independent actual bytes");
                Need(vm.ScriptInputClock == Clock.AddHours(12 - Clock.Hour) && ReferenceEquals(vm.LoverScriptProcess, session.Process), "actual private Process and noon clock bound");
                for (uint axis = 0; axis < 4; axis++)
                    Need(Execute(vm, Call(671, axis)) == (uint)LovePlusLoverBiorhythm.Grade(
                        LovePlusLoverBiorhythm.Value(1, 1, new DateTime(1900, 1, 1),
                            vm.ScriptInputClock.Value, (int)axis)),
                        "Known-empty Capsule671 did not use its initialized private Profile and captured noon clock.");
                Need(Execute(vm, Call(293, (uint)entry.Girl)) == 3 &&
                    Execute(vm, Call(294, (uint)entry.Girl)) == 0 && Execute(vm, Call(299, (uint)entry.Girl)) == 4 &&
                    Execute(vm, Call(295, 8, (uint)entry.Girl)) == 2 && Execute(vm, Call(302, (uint)entry.Girl)) == 1,
                    "Capsule Friend queries/writer argc did not bind the actual private relationship.");
                foreach (var query in native["getters"])
                    Need(Execute(vm, Call((int)query["native"], query["arguments"].ToObject<uint[]>())) == (uint)query["result"], "same native3/4 inputs and arities");
                Need(Execute(vm, Call(90)) == (uint)entry.Girl && Execute(vm, Call(83, (uint)entry.Girl)) == 1 && Execute(vm, Call(83, (uint)((entry.Girl + 1) % 3))) == 0,
                    "private Lover selection and XP query");
                for (uint girl = 0; girl < 3; girl++)
                {
                    Need(Execute(vm, Call(88, girl)) == session.Context.Reads.RawFeeling(girl), "private raw feeling");
                    Need(Execute(vm, Call(85, girl)) == (uint)LovePlusGirlFeelingRules.Level((int)session.Context.Reads.CharacterType(girl), (short)session.Context.Reads.RawFeeling(girl)), "private feeling level");
                    Need(Execute(vm, Call(91, girl)) == session.Context.Reads.CharacterType(girl), "private personality");
                }
                session.Stop(LovePlusCapsulePlaybackSession.ExitKind.End, () => { });
                session.SaveExitCommon(true, _ => { }); session.Dispose();
            }
        }

        private static void VerifyExit(LovePlusCapsuleGalleryCatalog.Entry entry, LovePlusJsonSaveStore store, string directory)
        {
            foreach (var kind in new[] { LovePlusCapsulePlaybackSession.ExitKind.End, LovePlusCapsulePlaybackSession.ExitKind.StartStop, LovePlusCapsulePlaybackSession.ExitKind.PreparationFailure })
            {
                var session = NewSession(entry); using var scope = Scope(); var vm = Bind(session, scope);
                Need(Execute(vm, Call(764, 3)) == 1 && Execute(vm, Call(765)) == 3, "764 writes same private U8 and descriptor, with arity");
                var privateBefore = JsonConvert.SerializeObject(session.Context.Lover.CaptureSnapshot());
                var stops = 0;
                session.Stop(kind, () => { stops++; Expect<ObjectDisposedException>(() => session.CreateRuntime(new NativeCommandRegistry())); });
                var shouldSave = entry.Girl == 1 && entry.Index == 11;
                Need(stops == 1 && session.HasPendingCommonSave == shouldSave, "all exit reasons use sparse original index gate");
                var saves = 0;
                Need(session.SaveExitCommon(true, snapshot => { saves++; store.SaveCapsuleBandSettings(snapshot); snapshot.band = 1; }) == shouldSave && saves == (shouldSave ? 1 : 0), "only original Rinko11 publishes a common Band");
                if (shouldSave) Need(store.LoadSharedBandSettings().band == 3, "actual shared file readback");
                Need(!session.SaveExitCommon(true, _ => { throw new Exception("duplicate save"); }) && !session.HasPendingCommonSave, "exit saves exactly once");
                Need(JsonConvert.SerializeObject(session.Context.Lover.CaptureSnapshot()) == privateBefore, "exit did not publish/change private Relationship");
                Expect<InvalidOperationException>(() => session.Stop(kind, () => { })); session.Dispose();
            }
        }

        private static void VerifyBandOrder()
        {
            var entry = catalog.RequireEntry("capsule:1:11");
            foreach (var common in new byte[] { 0, 1, 2, 3, 4, 255 })
            foreach (var u8 in new byte[] { 0, 3, 255 })
            foreach (var flagOwner in new[] { true, false })
            {
                using var bank = new LovePlusScriptTextBank(); using var scope = Scope(bank);
                scope.SetNativeSlot(31, "earlier actual shared slot31");
                var session = NewSession(entry, common, flag: flagOwner);
                session.Context.State.WriteU8Flag(LovePlusLoverScriptTextCommands.BandFlag, u8);
                var vm = Bind(session, scope);
                var expectedU8 = flagOwner && common < 4 ? common : u8;
                var query = flagOwner ? expectedU8 : common;
                Need(session.Context.State.ReadU8Flag(LovePlusLoverScriptTextCommands.BandFlag) == expectedU8 && Execute(vm, Call(765)) == query, "restore then Process-init U8 priority");
                Need(bank.TryRead(31, out var label) && label == (query < 4 ? text.Resolve(0x208, query) : "earlier actual shared slot31"), "valid Band text or preserve previous shared observation");
                var before = JsonConvert.SerializeObject(session.Context.State.CaptureSnapshot());
                Need(Execute(vm, Call(764, 255)) == 1 && JsonConvert.SerializeObject(session.Context.State.CaptureSnapshot()) == before, "invalid Band writer is a complete no-op");
                session.Stop(LovePlusCapsulePlaybackSession.ExitKind.End, () => { });
                session.SaveExitCommon(true, s => Need(s.band == common, "invalid restore never normalizes descriptor byte")); session.Dispose();
            }
        }

        private static void VerifyNativeBandAndExit()
        {
            var data = JObject.Parse(File.ReadAllText("tools/data/capsule_band_exit_native.json"));
            Need((string)data["code_sha256"] == LovePlusCapsuleGalleryCatalog.CodeSha256 && (bool)data["passed"], "locked Band/exit original oracle");
            var entry = catalog.RequireEntry("capsule:1:11");
            foreach (var native in data["restore_and_post_init"])
            {
                var input = native["input"];
                //The production text bank is actually present. The native-only
                //global-pointer-absent fixtures remain separately identified.
                if (!(bool)input["global_text_pointer_present"]) continue;
                var root = (bool)input["common_root_pointer_present"];
                var child = root && (bool)input["capsule_child_pointer_present"];
                var session = new LovePlusCapsulePlaybackSession(entry, root, child,
                    child ? new LovePlusSharedBandSettingsSnapshot { band = (byte)input["band"] } : null);
                session.Prepare(empty, Inputs(entry), (bool)input["u8_pointer_present"], null);
                session.Context.State.WriteU8Flag(LovePlusLoverScriptTextCommands.BandFlag, (byte)input["old_actual_u8"]);
                using var bank = new LovePlusScriptTextBank(); using var scope = Scope(bank);
                scope.SetNativeSlot(31, "earlier actual shared slot31");
                var vm = Bind(session, scope);
                Need(Execute(vm, Call(765)) == (uint)native["query765_actual"] && session.Context.State.ReadU8Flag(LovePlusLoverScriptTextCommands.BandFlag) == (byte)native["flag_after"], "original restore and post-init owner priority");
                var writes = (int)native["state11_slot31_writes"] + (int)native["post_state11_actual3f144c_slot31_writes"];
                Need(bank.TryRead(31, out var value) && value == (writes == 0 ? "earlier actual shared slot31" : text.Resolve(0x208, (int)native["query765_actual"])), "original post-init text gate");
                if (child) Need(session.Context.State.SharedBandSettings.Capture().band == (byte)native["descriptor_after"], "original descriptor byte including invalid values");
                session.Stop(LovePlusCapsulePlaybackSession.ExitKind.End, () => { });
                session.SaveExitCommon(true, _ => { }); session.Dispose();
            }
            foreach (var native in data["state15_pointer_cases"])
            {
                var root = (bool)native["common_root_pointer_present"];
                var child = root && (bool)native["capsule_child_pointer_present"];
                var session = new LovePlusCapsulePlaybackSession(entry, root, child,
                    child ? new LovePlusSharedBandSettingsSnapshot { band = 3 } : null);
                session.Stop(LovePlusCapsulePlaybackSession.ExitKind.PreparationFailure, () => { });
                var calls = 0;
                Need(session.SaveExitCommon((bool)native["save_manager_pointer_present"], s =>
                {
                    calls++; Need(child ? s?.band == 3 : s == null, "actual child presence, no fabricated Band0");
                }) == ((int)native["commit_requests"] != 0) && calls == (int)native["commit_requests"], "original manager/root gate, independent of child pointer");
                session.Dispose();
            }
        }

        private static void VerifyUnobservedBand()
        {
            var entry = catalog.RequireEntry("capsule:1:11");
            using var bank = new LovePlusScriptTextBank();
            using var scope = Scope(bank);
            scope.SetNativeSlot(31, "stale Band text");
            var session = new LovePlusCapsulePlaybackSession(entry, true, true, null, allowUnobservedBand: true);
            session.Prepare(empty, Inputs(entry), true, null);
            session.Context.State.WriteU8Flag(LovePlusLoverScriptTextCommands.BandFlag, 3);
            Bind(session, scope);
            Need(!bank.TryRead(31, out _) && !session.Context.State.SharedBandSettings.TryRead(out _),
                "Legacy playback leaves the common Band and its replacement text unavailable.");
            session.Stop(LovePlusCapsulePlaybackSession.ExitKind.StartStop, () => { });
            Need(!session.SaveExitCommon(true, _ => throw new InvalidOperationException("Unknown Band was published")),
                "Legacy playback without a Band write exits without changing the common file.");
            session.Dispose();
        }

        private static void VerifyConcertReplayBandChoice()
        {
            var entry = catalog.RequireEntry("capsule:1:39");
            for (byte band = 0; band < 4; band++)
            {
                using var bank = new LovePlusScriptTextBank();
                using var scope = Scope(bank);
                using var session = new LovePlusCapsulePlaybackSession(entry, true, true, null, allowUnobservedBand: true);
                session.Prepare(empty, Inputs(entry), true, null);
                Need(session.NeedsConcertBandChoice, "Unobserved concert Band offers a playback choice.");
                session.SelectConcertReplayBand(band);
                var vm = Bind(session, scope);
                Need(Execute(vm, Call(765)) == band && bank.TryRead(31, out var name) && name == text.Resolve(0x208, band),
                    "Concert script and its replacement text use the chosen Band.");
                Need(!session.Context.State.SharedBandSettings.TryRead(out _) &&
                    session.Context.State.ReadU8Flag(LovePlusLoverScriptTextCommands.BandFlag) == 0,
                    "Concert selection is private to this replay.");
                session.Stop(LovePlusCapsulePlaybackSession.ExitKind.End, () => { });
                Need(!session.SaveExitCommon(true, _ => throw new InvalidOperationException("Replay Band was published")),
                    "Concert choice cannot write common Band settings.");
            }
        }

        private static void VerifyOwnerAndFailures(LovePlusJsonSaveStore store, string directory)
        {
            var entry = catalog.RequireEntry("capsule:1:11");
            //Preparation can fail before any Process exists, but the original
            //state14/15 gate still owns the child common data.
            var early = NewSession(entry, 255, prepare: false);
            early.Stop(LovePlusCapsulePlaybackSession.ExitKind.PreparationFailure, () => { });
            early.SaveExitCommon(true, s => Need(s.band == 255, "preparation failure preserves actual child byte")); early.Dispose();
            var absent = NewSession(entry, settings: false, prepare: false);
            absent.Stop(LovePlusCapsulePlaybackSession.ExitKind.PreparationFailure, () => { });
            Need(!absent.HasPendingCommonSave && !absent.SaveExitCommon(true, null), "known absent settings has no Band to publish"); absent.Dispose();
            var unknown = NewSession(entry, null); using var unknownScope = Scope(); unknown.CreateRuntime(new NativeCommandRegistry());
            Expect<NotSupportedException>(() => unknown.InitializeText(unknownScope, text));
            unknown.Stop(LovePlusCapsulePlaybackSession.ExitKind.PreparationFailure, () => { });
            Expect<NotSupportedException>(() => unknown.SaveExitCommon(true, _ => { throw new Exception("unknown escaped"); }));
            Expect<InvalidOperationException>(() => unknown.Dispose()); //retain unknown exit for explicit owner repair; never invent0.

            var session = NewSession(entry); using var scope = Scope(); var vm = Bind(session, scope); Execute(vm, Call(764, 1));
            Expect<InvalidOperationException>(() => session.Dispose());
            Expect<IOException>(() => session.Stop(LovePlusCapsulePlaybackSession.ExitKind.StartStop, () => { throw new IOException("explicit presentation-stop failure"); }));
            Expect<InvalidOperationException>(() => session.SaveExitCommon(true, _ => { }));
            session.Stop(LovePlusCapsulePlaybackSession.ExitKind.StartStop, () => { });
            session.Context.State.ObserveSharedBandWrite(3); //late external mutation cannot change frozen exit.
            var attempts = 0;
            Expect<IOException>(() => session.SaveExitCommon(true, s => { attempts++; Need(s.band == 1, "frozen first attempt"); s.band = 3; throw new IOException("explicit storage failure"); }));
            Need(session.HasPendingCommonSave, "failed storage remains retryable");
            Need(session.SaveExitCommon(true, s =>
            {
                attempts++; Need(s.band == 1, "same frozen retry independent of callback/private state");
                Expect<InvalidOperationException>(() => session.SaveExitCommon(true, _ => { }));
                Expect<InvalidOperationException>(() => session.Dispose());
                store.SaveCapsuleBandSettings(s);
            }) && attempts == 2 && store.LoadSharedBandSettings().band == 1, "real disk retry publishes once");
            session.Dispose();
            File.WriteAllText(Path.Combine(directory, "save01.json"), "unrelated selected slot sentinel");
            File.WriteAllText(Path.Combine(directory, "save01.bak"), "unrelated backup sentinel");
            var before = Files(directory);
            var tmp = Path.Combine(directory, "common-band-settings.json.tmp"); Directory.CreateDirectory(tmp);
            Expect<IOException>(() => store.SaveCapsuleBandSettings(new LovePlusSharedBandSettingsSnapshot { band = 0 }));
            Directory.Delete(tmp); Need(Files(directory) == before, "actual disk failure preserves common primary/backup and player files");
            foreach (var leaf in new[] { "common-band-settings.json", "common-band-settings.json.bak" })
            {
                var occupied = Path.Combine(directory, leaf); var held = occupied + ".fixture-hold";
                var existed = File.Exists(occupied); if (existed) File.Move(occupied, held);
                Directory.CreateDirectory(occupied); var occupiedBefore = Files(directory);
                Expect<IOException>(() => store.SaveCapsuleBandSettings(new LovePlusSharedBandSettingsSnapshot { band = 1 }));
                Need(Files(directory) == occupiedBefore && !Directory.EnumerateFileSystemEntries(occupied).Any(),
                    "occupied exact primary/backup cannot become a successful Mono directory copy or partial publication");
                Directory.Delete(occupied); if (existed) File.Move(held, occupied);
            }
            store.SaveCapsuleBandSettings(new LovePlusSharedBandSettingsSnapshot { band = 2 });
            Need(File.ReadAllText(Path.Combine(directory, "save01.json")) == "unrelated selected slot sentinel" && File.ReadAllText(Path.Combine(directory, "save01.bak")) == "unrelated backup sentinel", "common-only save never writes a player slot");
            File.Delete(Path.Combine(directory, "save01.json")); File.Delete(Path.Combine(directory, "save01.bak"));
            before = Files(directory); Expect<ArgumentException>(() => store.SaveCapsuleBandSettings(new LovePlusSharedBandSettingsSnapshot()));
            Need(Files(directory) == before, "unknown Band cannot write files");
        }

        private static void VerifyRevocation()
        {
            var entry = catalog.RequireEntry("capsule:2:39");
            var session = NewSession(entry); using var scope = Scope(); var commands = LovePlusNativeCommands.CreateDefault(null);
            var sideEffects = 0; commands.Register(0x600d0001, c => { sideEffects++; return ScenarioCommandResult.Completed(17); });
            var vm = Bind(session, scope, commands);
            Need(session.Context.State.ReadU8Flag(0x03000016) == 1 && Execute(vm, Call(0x600d0001)) == 17 && sideEffects == 1, "actual Nene sparse index and collected scene handler");
            var guarded = (NativeCommandRegistry)typeof(ScenarioRuntime).GetField("commands", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(vm);
            var other = new ScenarioRuntime(session.Context.State, guarded) { LoverScriptProcess = session.Process };
            Expect<InvalidOperationException>(() => Execute(other, Call(0x600d0001)));
            Need(sideEffects == 1, "another VM cannot use scene closures");
            //A late external scene callback still needs to execute an actual
            //native handler; retirement guards all collected handlers.
            session.Stop(LovePlusCapsulePlaybackSession.ExitKind.StartStop, () =>
                Expect<InvalidOperationException>(() => Execute(vm, Call(0x600d0001))));
            Need(sideEffects == 1 && vm.LoverScriptProcess == null && vm.ScriptTextCommands == null, "stopping revokes handlers and detaches only its own bindings");
            session.Dispose();
            Expect<InvalidOperationException>(() => Execute(vm, Call(764, 0)));
            Need(sideEffects == 1, "retired callbacks cannot mutate scene state");
            var mismatch = NewSession(entry, prepare: false);
            Expect<ArgumentException>(() => mismatch.Prepare(empty, Inputs(catalog.RequireEntry("capsule:0:0")), true, null));
            mismatch.Stop(LovePlusCapsulePlaybackSession.ExitKind.PreparationFailure, () => { }); mismatch.Dispose();
            var fallback = NewSession(entry);
            Expect<NotSupportedException>(() => fallback.CreateRuntime(new NativeCommandRegistry(true)));
            fallback.Stop(LovePlusCapsulePlaybackSession.ExitKind.PreparationFailure, () => { }); fallback.Dispose();
        }

        private static string Files(string path) => string.Join("\n", Directory.GetFiles(path).OrderBy(p => p).Select(p => Path.GetFileName(p) + ":" + Convert.ToBase64String(File.ReadAllBytes(p))));

        private sealed class CountingDispatch : IScenarioDispatchHandler
        {
            public int Count;
            public ScenarioCommandResult Execute(ScenarioRuntime runtime, ScenarioOperation operation)
            { Count++; return ScenarioCommandResult.Completed(); }
        }

        private static void VerifyDispatchAndDriver()
        {
            var session = NewSession(catalog.RequireEntry("capsule:0:0"));
            using var scope = Scope(); var sink = new CountingDispatch();
            var vm = session.CreateRuntime(LovePlusNativeCommands.CreateDefault(null), dispatch: sink);
            session.InitializeText(scope, text);
            var zero = new ScenarioExpression { kind = "constant", value = 0 };
            var scene = new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main",
                    operations = new[] { new ScenarioOperation { op = "dispatch_id", source_offsets = new[] { 0 } } },
                    state_out = new ScenarioBlockState { accumulator = zero, condition_flag = zero },
                    terminator = new ScenarioTerminator { op = "return", value = zero } } }
            };
            var host = new GameObject("Capsule borrowed driver");
            try
            {
                var driver = host.AddComponent<ScenarioRuntimeDriver>(); driver.Initialize(vm);
                Need(ReferenceEquals(driver.Runtime, vm), "Unity driver borrows the actual guarded Process VM");
                Need(driver.StartScenario(scene) == ScenarioRuntimeStatus.Completed && sink.Count == 1,
                    "real dispatch operation reaches the live presentation sink exactly once");
                Expect<ArgumentException>(() => driver.Initialize(vm));
                var dispatch = (IScenarioDispatchHandler)typeof(ScenarioRuntime).GetField("dispatchHandler", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(vm);
                var other = new ScenarioRuntime(session.Context.State, new NativeCommandRegistry(), dispatchHandler: dispatch) { LoverScriptProcess = session.Process };
                Need(other.Start(scene) == ScenarioRuntimeStatus.Faulted && sink.Count == 1,
                    "another runtime cannot borrow Capsule dispatch closures");
                session.Stop(LovePlusCapsulePlaybackSession.ExitKind.End, () => { }); session.Dispose();
                Need(vm.Start(scene) == ScenarioRuntimeStatus.Faulted && vm.Error is ObjectDisposedException && sink.Count == 1,
                    "retired VM cannot present SceneData even when no native command precedes dispatch");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
        private static void Expect<T>(Action action) where T : Exception
        { checks++; try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
    }
}
