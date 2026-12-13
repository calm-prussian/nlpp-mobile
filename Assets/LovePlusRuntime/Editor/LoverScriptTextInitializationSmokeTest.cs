using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverScriptTextInitializationSmokeTest
    {
        private static LovePlusFriendMailTextCatalog Text;
        public static void RunFromCommandLine()
        {
            Text = LovePlusFriendMailTextCatalog.Parse(File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/Mail/textresource_jpn.bytes"));
            Profile(); Programmes(); Commands(); Persistence(); Gallery();
            RetrospectSessionSmokeTest.RunAll(Directory.GetCurrentDirectory());
            Debug.Log("LOVEPLUS_SCRIPT_TEXT_INITIALIZATION_OK profile=32 native102=832 band=336+edges calendar=384 clocks=12 gallery=9 common/cross-slot/checkpoint/rollback/unknown/literal/retirement");
        }
        private static JObject Fixture(string name) => JObject.Parse(File.ReadAllText("tools/data/" + name + ".json"));
        private static LovePlusDialogueTextResolver Resolver() => new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo());
        private static ScenarioRuntime VM(ScenarioGameState state) => new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null));
        private static void Need(bool value, string why) { if (!value) throw new InvalidOperationException(why); }
        private static void Expect<T>(Action action) where T : Exception
        { try { action(); } catch (Exception error) { for (var current = error; current != null; current = current.InnerException) if (current is T) return; throw; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
        private static string Resolve(LovePlusDialogueTextResolver resolver, int slot) => resolver.Resolve(Text.Resolve(0x200, slot), false).Text;

        private static void Profile()
        {
            foreach (var row in Fixture("script-profile-initialization-native")["initialization"])
            {
                var state = new ScenarioGameState(); state.WriteNativeValue(0x4c510197, (uint)row["style"]);
                var actual = new Dictionary<int, string>(); var order = new List<int>();
                var empty = (bool)row["empty_profile_strings"];
                LovePlusLoverScriptNameText.InitializeProfileText(state, empty ? "" : "姓氏", empty ? "" : "名前",
                    (bool)row["profile"], (bool)row["player"], Text, (s,v) => { actual[s] = v; order.Add(s); }, s => actual[s] = null);
                Need(order.SequenceEqual(new[] { 0,2,1,3 }), "Profile native write order differs.");
                Need(actual[0] == (!(bool)row["profile"] ? "苗字無し" : empty ? "" : "姓氏") && actual[2] == actual[0] &&
                    actual[1] == (!(bool)row["profile"] ? "名無し" : empty ? "" : "名前"), "Profile absence/empty differs.");
                var style = (bool)row["player"] && (int)row["style"] == 1 ? 1 : 0;
                Need(actual[3] == Text.Resolve(0x201, style), "Canonical first-person field differs.");
            }
            var resolver = Resolver();
            using (var scope = new LovePlusLoverDateTextScope(resolver, Text))
            {
                scope.SetNativeSlot(0, "<姓●>&"); scope.SetNativeSlot(3, "actual");
                Need(resolver.Resolve("○○○○○○○○●").Text == "&lt;姓●&gt;&amp;actual", "Literal text was recursively expanded or not escaped.");
                scope.SetNativeSlotUnavailable(0); scope.SetNativeSlotUnavailable(3);
                Need(!resolver.Resolve("○○○○○○○○●").IsFullyResolved, "Unknown literals fell back to defaults.");
                scope.SetNativeSlot(0, ""); scope.SetNativeSlot(3, "");
                Need(resolver.Resolve("○○○○○○○○●").IsFullyResolved && resolver.Resolve("○○○○○○○○●").Text == "○○○○○○○○●", "Known length0 did not preserve original literal tokens.");
                var next = Resolver(); scope.Rebind(next); scope.SetNativeSlot(3, "live");
                Need(Resolve(next, 3) == "live" && Resolve(resolver, 3) != "live", "Literal binding survived on old resolver.");
            }
            var missing = new Dictionary<int,string>();
            LovePlusLoverScriptNameText.InitializeProfileText(new ScenarioGameState(), null, "", true, true, Text,
                (s,v) => missing[s] = v, s => missing[s] = null);
            Need(missing[0] == null && missing[2] == null && missing[1] == "" && missing[3] == null, "Partial profile fabricated a first person or name.");
        }

        private static void Programmes()
        {
            var type = typeof(ScenarioGameState).Assembly.GetType("LovePlus.Scenario.LovePlusLoverSpotProgrammes");
            var raw = type.GetMethod("Raw", BindingFlags.NonPublic | BindingFlags.Static, null,
                new[] { typeof(LovePlusLoverDateStageRules.Clock), typeof(int) }, null);
            foreach (var row in Fixture("script-programme-text-native")["calendar"])
            {
                var clock = new LovePlusLoverDateStageRules.Clock { year = (uint)row["year"], month = (byte)row["month"], day = (byte)row["day"] };
                for (var i = 0; i < 4; i++) Need((int)raw.Invoke(null, new object[] { clock, i }) == (int)row["channels"][i], "Original calendar channel differs: " + row);
            }
            foreach (var row in Fixture("script-programme-text-native")["full_initializations"])
            {
                var resolver = Resolver();
                using (var scope = new LovePlusLoverDateTextScope(resolver, Text))
                {
                    var clock = new LovePlusLoverDateStageRules.Clock { year = (uint)row["year"], month = (byte)row["month"], day = (byte)row["day"], weekday = (byte)row["weekday"], hour = (byte)row["hour"] };
                    scope.SetStageClock(clock);
                    foreach (var lookup in row["lookups"])
                        Need(Resolve(resolver, (int)lookup[0]) == Text.Resolve((ushort)lookup[1], (int)lookup[2]), "Full initialization programme lookup differs.");
                    Need(Resolve(resolver, 12) == Text.Resolve(0x104, clock.weekday <= 6 ? clock.weekday : 0), "Raw weekday was reconstructed.");
                    var old = Resolve(resolver, 23); scope.SetAppointmentDate(new DateTime(2026, 4, 1));
                    Need(Resolve(resolver, 23) == old, "Appointment setter changed programme text.");
                }
            }
        }

        private static void Commands()
        {
            foreach (var row in Fixture("script-profile-initialization-native")["opcode102"])
            {
                var state = new ScenarioGameState(); state.WriteNativeValue(0x4c510197, (uint)row["initial_style"]);
                var vm = VM(state); var resolver = Resolver();
                using (var scope = new LovePlusLoverDateTextScope(resolver, Text))
                using (var owner = new LovePlusLoverScriptTextCommands(vm, scope, Text, (bool)row["process"], (bool)row["player"], (byte)row["replay"], true, true))
                {
                    scope.SetNativeSlot(3, "old-text"); vm.ScriptTextCommands = owner;
                    Need(Execute(vm, Call(102, row["args"].Values<uint>().ToArray())) == (uint)row["result"], "102 arity differs.");
                    Need(state.ReadNativeValue(0x4c510197) == (uint)row["style_after"], "102 did not preserve original low-byte/replay/owner rules.");
                    var writes = row["setter_slots"].Any(); var style = (int)row["style_after"] == 1 ? 1 : 0;
                    Need(Resolve(resolver, 3) == (writes ? Text.Resolve(0x201, style) : "old-text"), "102 refreshed the wrong text.");
                }
            }
            foreach (var row in Fixture("script-band-native")["abi"]["rows"])
            {
                var shape = (string)row[1]; var state = new ScenarioGameState(); state.WriteU8Flag(LovePlusLoverScriptTextCommands.BandFlag, 3);
                state.RestoreSharedBandSettings(new LovePlusSharedBandSettingsSnapshot { band = 1 });
                var vm = VM(state); var resolver = Resolver();
                var flags = shape == "flags" || shape == "both" || shape.StartsWith("flag_");
                var settings = shape == "descriptor" || shape == "both" || shape.StartsWith("flag_");
                using (var scope = new LovePlusLoverDateTextScope(resolver, Text))
                using (var owner = new LovePlusLoverScriptTextCommands(vm, scope, Text, shape != "no_process", true, (byte)row[2], flags, settings, !shape.StartsWith("flag_")))
                {
                    scope.SetNativeSlot(31, "old-band"); vm.ScriptTextCommands = owner;
                    Need(Execute(vm, Call((int)row[0], row[3].Values<uint>().ToArray())) == (uint)row[4], "Band ABI differs: " + row);
                    Need(state.ReadU8Flag(LovePlusLoverScriptTextCommands.BandFlag) == (uint)row[5] &&
                        state.SharedBandSettings.TryRead(out var band) && band == (byte)row[6], "Band owner writes differ: " + row);
                    Need(Resolve(resolver, 31) == ((int)row[7] == 0 ? "old-band" : Text.Resolve(0x208, unchecked((byte)(uint)row[3].Last()))), "Band text write differs: " + row);
                }
            }
            foreach (var value in new byte[] { 0, 255 })
            {
                var state = new ScenarioGameState(); state.WriteU8Flag(LovePlusLoverScriptTextCommands.BandFlag, value);
                state.RestoreSharedBandSettings(new LovePlusSharedBandSettingsSnapshot { band = 2 }); var vm = VM(state);
                using (var owner = new LovePlusLoverScriptTextCommands(vm, null, null, true, true, 2, true, true))
                { vm.ScriptTextCommands = owner; Need(Execute(vm, Call(765, 123)) == value, "765 normalized the raw byte or read fallback."); Execute(vm, Call(764, 1)); Need(state.SharedBandSettings.TryRead(out var actual) && actual == 1, "Missing text owner suppressed settings write."); }
            }
            var partial = new ScenarioGameState(); var machine = VM(partial); var target = Resolver();
            using (var scope = new LovePlusLoverDateTextScope(target, Text))
            {
                var owner = new LovePlusLoverScriptTextCommands(machine, scope, Text, true, true, 0, true, null); machine.ScriptTextCommands = owner;
                Expect<NotSupportedException>(() => Execute(machine, Call(764, 2)));
                Need(!partial.TryReadU8Flag(LovePlusLoverScriptTextCommands.BandFlag, out _), "Unknown settings attachment left partial flag write.");
                owner.Dispose(); Expect<NotSupportedException>(() => Execute(machine, Call(765)));
                using (var unknown = new LovePlusLoverScriptTextCommands(machine, scope, Text, true, true, 0, true, true))
                { machine.ScriptTextCommands = unknown; unknown.InitializeBandText(); Need(!target.Resolve(Text.Resolve(0x200,31)).IsFullyResolved, "Missing old Band was guessed."); Execute(machine, Call(764, 2)); Need(Execute(machine, Call(765)) == 2, "Actual writer failed to observe missing fields."); scope.Dispose(); Expect<ObjectDisposedException>(() => Execute(machine, Call(764, 1))); }
            }
        }

        private static void Persistence()
        {
            var root = Path.Combine(Path.GetTempPath(), "loveplus-band-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LovePlusJsonSaveStore(root); var a = new LovePlusPersistentSession(store, "a");
                Need(a.ScenarioState.SharedBandSettings.TryRead(out var zero) && zero == 0, "Native common constructor missing.");
                a.ScenarioState.WriteU8Flag(LovePlusLoverScriptTextCommands.BandFlag, 1); a.ScenarioState.ObserveSharedBandWrite(1); a.Save();
                var b = new LovePlusPersistentSession(store, "b"); Need(b.ScenarioState.SharedBandSettings.TryRead(out var common) && common == 1, "New slot reset common settings.");
                b.ScenarioState.WriteU8Flag(LovePlusLoverScriptTextCommands.BandFlag, 3); b.ScenarioState.ObserveSharedBandWrite(3); b.Save();
                Need(a.TryLoad() && a.ScenarioState.ReadU8Flag(LovePlusLoverScriptTextCommands.BandFlag) == 1 && a.ScenarioState.SharedBandSettings.TryRead(out common) && common == 3, "Slot flags and common authority were conflated.");
                var copied = ScenarioGameState.FromSnapshot(a.ScenarioState.CaptureSnapshot()); copied.ObserveSharedBandWrite(2);
                Need(a.ScenarioState.SharedBandSettings.TryRead(out common) && common == 3 && store.LoadSharedBandSettings().band == 3, "Private replay mutated live or saved common settings.");
                Need(!LovePlusSaveCodec.Serialize(a.Save()).Contains("shared_band_settings"), "Common settings leaked into per-slot JSON.");
                //Saved boundary is the pre-script owner even if live private state has newer writes.
                a.StoryMode.BeginOpening(); a.StoryMode.CompleteOpening();
                a.Progression.FriendMode.Complete(0);
                a.Progression.LoverMode.CompleteConfession(0, a.Progression.Relationship(0), a.Progression.Calendar.OriginalDate);
                a.StoryMode.CompleteFriendMode();
                var host = new LovePlusStoryModeSession(a.Progression, a.ScenarioState, a.StoryMode, LovePlusStoryModeDemoContent.Create());
                var at = new DateTime(2026,10,25,9,0,0); host.InitializeLoverHome(observedTime: at);
                Need(LovePlusStoryModeSession.IsMandatoryTutorialEvent(host.TryBeginMandatoryLoverTutorial(at)), "No real tutorial checkpoint boundary.");
                a.BeginLoverInterruptCheckpoint(); a.BeginEvent("band-checkpoint-fixture"); a.ScenarioState.ObserveSharedBandWrite(2); a.AbortEvent(); a.Save();
                Need(store.LoadSharedBandSettings().band == 3, "Pending script settings escaped its checkpoint.");
                a.RollbackScheduledEventCheckpoint(); Need(a.ScenarioState.SharedBandSettings.TryRead(out common) && common == 3, "Checkpoint rollback restored stale common data.");
                host = new LovePlusStoryModeSession(a.Progression, a.ScenarioState, a.StoryMode, LovePlusStoryModeDemoContent.Create());
                a.BeginLoverInterruptCheckpoint(); a.BeginEvent("band-checkpoint-fixture"); a.ScenarioState.ObserveSharedBandWrite(2);
                a.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1);
                a.CompleteEvent(); host.CompleteScheduledEvent(); a.SaveCompletedLoverHomeInterrupt();
                Need(store.LoadSharedBandSettings().band == 2, "Completed script did not publish common settings.");
                var commonPath = Path.Combine(root, "common-band-settings.json"); var before = File.ReadAllBytes(commonPath);
                a.ScenarioState.ObserveSharedBandWrite(1); Directory.CreateDirectory(Path.Combine(root, "blocked.json"));
                var failed = false;
                try { store.SaveWithSharedBandSettings("blocked", store.Load("a"), a.ScenarioState.SharedBandSettings); }
                catch (IOException) { failed = true; } catch (UnauthorizedAccessException) { failed = true; }
                Need(failed, "Blocked slot path unexpectedly succeeded.");
                Need(File.ReadAllBytes(commonPath).SequenceEqual(before), "Failed slot publication left a new shared setting.");
                //Corrupt primary must preserve and use a valid backup.
                File.WriteAllText(commonPath, "broken"); Need(store.LoadSharedBandSettings().band.HasValue, "Valid common backup was ignored.");
                File.WriteAllText(commonPath + ".bak", "broken"); Expect<FormatException>(() => store.LoadSharedBandSettings());
                File.Delete(commonPath); File.Delete(commonPath + ".bak");
                Need(store.LoadSharedBandSettings(true) == null, "Old saves without common data were initialized as empty.");
                a.ScenarioState.RestoreSharedBandSettings(new LovePlusSharedBandSettingsSnapshot { band = 255, pending_write = true });
                store.SaveWithSharedBandSettings("c", b.Save(), a.ScenarioState.SharedBandSettings);
                Need(store.LoadSharedBandSettings().band == 255, "Common serialization normalized a raw byte.");
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        private static void Gallery()
        {
            foreach (var category in new[] { "memory", "minidrama" })
            for (var girl = 0; girl < 3; girl++)
            foreach (var friend in category == "memory" ? new[] { true } : new[] { true, false })
            {
                var entry = new LovePlusEventGalleryEntry { category = category, heroine = girl, replayFriendMode = friend };
                var state = LovePlusEventGalleryReplayContext.CreateState(entry, new LovePlusSharedBandSettingsSnapshot { band = 3 }); var resolver = Resolver();
                using (var scope = new LovePlusLoverDateTextScope(resolver, Text))
                {
                    LovePlusEventGalleryReplayContext.InitializeText(state, entry, scope, Text, new DateTime(2026,11,1,19,28,31));
                    Need(Resolve(resolver, 0) == Text.Resolve(0x718a,2) && Resolve(resolver,1) == Text.Resolve(0x718a,3) && Resolve(resolver,3) == Text.Resolve(0x201,0), "Gallery borrowed live profile text.");
                    Need(LovePlusLoverPlayerNameSession.TryReadPronunciation(state,0,out var code) && code == (category == "memory" ? 0u : 0xb77u), "Gallery constructor name code differs.");
                    Need(Resolve(resolver,12) == Text.Resolve(0x104,0) && Resolve(resolver,17) == Text.Resolve(0x101,12), "Gallery clock raw weekday/noon differs.");
                    Need(friend ? !resolver.Resolve(Text.Resolve(0x200,9)).IsFullyResolved : Resolve(resolver,9) == Text.Resolve((ushort)(0x202+girl),0), "Gallery selected girl text differs.");
                    var vm = VM(state); using (var owner = new LovePlusLoverScriptTextCommands(vm, scope, Text, true,true,2,true,true))
                    { vm.ScriptTextCommands = owner; owner.InitializeBandText(); Need(Execute(vm,Call(765)) == 0 && Resolve(resolver,31) == Text.Resolve(0x208,0), "Default gallery copied common Band into private flags."); Execute(vm,Call(102,1)); Need(state.ReadNativeValue(0x4c510197) == 0, "Gallery first-person write escaped replay gate."); }
                }
            }
        }
    }
}
