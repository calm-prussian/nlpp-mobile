using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class FashionAccessoryCommandSmokeTest
    {
        private static int checks;
        private static void Need(bool value, string message)
        { checks++; if (!value) throw new InvalidOperationException(message); }

        public static void RunFromCommandLine()
        {
            checks = 0;
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/fashion_accessory_native.json")));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Wrong original accessory proof.");
            var positions = proof["positions"].ToDictionary(row => (short)row[0], row => (uint)row[1]);
            for (var value = (int)short.MinValue; value <= short.MaxValue; value++)
                Need(LovePlusFashionAccessoryCommands.AccessoryPosition((short)value) ==
                    (positions.TryGetValue((short)value, out var position) ? position : 0), "Original accessory position differs: " + value);
            VerifyNativeCases(proof);
            VerifyCapturedCheck();
            VerifyDateOwner(root);
            Debug.Log("LOVEPLUS_FASHION_ACCESSORY_PASS checks=" + checks +
                " original signed16 positions/195/197/609; captured182 owner; real Date producer/preferences/reuse/save/retirement; natural_scene=0 device=0");
        }

        private static ScenarioRuntime Runtime(NativeCommandRegistry commands = null)
        {
            commands = commands ?? LovePlusNativeCommands.CreateDefault(null);
            LovePlusFashionAccessoryCommands.ConfigureDefault(commands);
            return new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
        }

        private static void VerifyNativeCases(JObject proof)
        {
            var runtime = Runtime();
            foreach (var native in new[] { 195, 196, 197, 609 }) runtime.GameState.WriteNativeValue((uint)native, 99);
            var before = JsonConvert.SerializeObject(runtime.GameState.CaptureSnapshot());
            Need(Execute(runtime, Call(195, 0)) == 0 && Execute(runtime, Call(196, 0)) == 0 &&
                Execute(runtime, Call(197, 0)) == 2 && Execute(runtime, Call(609, 1, 0)) == 2,
                "Original absent-owner defaults or609 arity differs.");
            var unbound = Runtime();
            unbound.LoverScriptProcess = new LovePlusLoverScriptProcessState(1);
            Need(Execute(unbound, Call(195, uint.MaxValue)) == 0 && Execute(unbound, Call(609, 1, 0)) == 2,
                "Known invalid girl or609 replay gate unnecessarily accessed an unbound Fashion manager.");
            uint flags = 0; short selector = -1;
            var view = new LovePlusLoverFashionCheckAppearance(() => selector, () => flags);
            using (var check = new LovePlusLoverFashionCheckContext(girl => view, () => null,
                () => LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2012, 4, 9))))
            {
                check.Start(0);
                var input = new LovePlusFashionAccessoryCommands.Inputs
                {
                    Fashion = girl => girl == 0 ? view : new LovePlusLoverFashionCheckAppearance(() => -1, () => 0),
                    Check = () => check
                };
                LovePlusFashionAccessoryCommands.Bind(runtime, input);
                foreach (var row in proof["queries"])
                {
                    flags = (uint)row["flags"]; selector = (short)row["selector"];
                    input.ProcessPresent = (bool)row["process"];
                    Need(Execute(runtime, Call((int)row["native"], row["arguments"].Values<uint>().ToArray())) == (uint)row["result"],
                        "Original query differs: " + row);
                }
                foreach (var row in proof["absent_queries"])
                {
                    selector = -1; input.ProcessPresent = false;
                    input.Check = () => (bool)row["singleton"] ? check : null;
                    Need(Execute(runtime, Call((int)row["native"], row["arguments"].Values<uint>().ToArray())) == (uint)row["result"],
                        "Original absent check query differs.");
                }
                foreach (var row in proof["mutations"])
                {
                    selector = (short)row["selector"];
                    input.ProcessPresent = true; input.Replay = (byte)row["replay"];
                    var owner = LovePlusLoverAppearanceState.CreateNew();
                    var pending = owner.Copy();
                    var acquired = 0; var published = 0;
                    input.Appearance = girl => { acquired++; return girl == 0 ? owner : null; };
                    input.AppearanceChanged = _ => { published++; pending = owner.Copy(); };
                    var args = row["arguments"].Values<uint>().ToArray();
                    Need(Execute(runtime, Call(609, args)) == (uint)row["result"] &&
                        owner.accessory_requested_26e.SequenceEqual(row["requested"].Values<short>()) &&
                        owner.accessory_banned_282.SequenceEqual(row["banned"].Values<short>()), "Original609 write differs: " + row);
                    var actualOwner = args.Length >= 2 && input.Replay == 0 && args[args.Length - 1] == 0 && selector != -1;
                    Need(published == (actualOwner ? 1 : 0) && pending.accessory_requested_26e.SequenceEqual(owner.accessory_requested_26e) &&
                        pending.accessory_banned_282.SequenceEqual(owner.accessory_banned_282), "Actual preference and pending transaction diverged.");
                    if (args.Length >= 2 && input.Replay == 0 && args[args.Length - 1] == 0 && selector != -1)
                        Need(acquired == 1, "609 skipped original Appearance acquisition for a non-writing response.");
                }
            }
            Need(JsonConvert.SerializeObject(runtime.GameState.CaptureSnapshot()) == before,
                "Accessory commands wrote generic save keys or consumed global RNG.");
        }

        private static void VerifyCapturedCheck()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = Runtime(commands);
            short first = 11, second = 14; uint firstFlags = 32, secondFlags = 64;
            var selected = new LovePlusLoverFashionCheckAppearance(() => first, () => firstFlags);
            var next = new LovePlusLoverFashionCheckAppearance(() => second, () => secondFlags);
            using (var check = new LovePlusLoverFashionCheckContext(_ => selected, () => null,
                () => LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2012, 4, 9))))
            {
                var current = true;
                LovePlusFashionAccessoryCommands.Bind(runtime, new LovePlusFashionAccessoryCommands.Inputs
                {
                    ProcessPresent = false, Check = () => check,
                    Validate = () => { if (!current) throw new InvalidOperationException("retired test owner"); }
                });
                check.Configure(commands);
                Execute(runtime, Call(182, 0)); selected = next;
                Need(Execute(runtime, Call(196, uint.MaxValue)) == LovePlusFashionAccessoryCommands.AccessoryPosition(first) &&
                    Execute(runtime, Call(197, 2)) == 0, "196/197 followed a later selected record instead of182's capture.");
                firstFlags = 96;
                Need(Execute(runtime, Call(197, 0)) == 1, "Captured record's live flags orbit6 priority differs.");
                Execute(runtime, Call(189));
                Need(Execute(runtime, Call(196, 0)) == 0 && Execute(runtime, Call(197, 0)) == 2, "189 retained the old check record.");
                Execute(runtime, Call(182, 0));
                Need(Execute(runtime, Call(196, 0)) == LovePlusFashionAccessoryCommands.AccessoryPosition(second), "Replacement182 did not capture the new record.");
                current = false;
                var rejected = false;
                try { Execute(runtime, Call(197, 0)); } catch (InvalidOperationException) { rejected = true; }
                Need(rejected, "Retired binding remained callable.");
            }
        }

        private static void VerifyDateOwner(string root)
        {
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root,
                "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            var source = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_outfit_native.json")));
            foreach (var row in source["cases"].Where(value => (int)value["accessory_to_check"] != -1))
            {
                var girl = (uint)row["girl"];
                var initial = new LovePlusProgressionState();
                initial.LoverMode.CompleteConfession((int)girl, initial.Relationship(girl),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var state = new ScenarioGameState();
                var document = LovePlusSaveCodec.Capture(initial, state, 1, DateTimeOffset.UnixEpoch);
                var saved = document.progression.lover_mode;
                saved.shared.character_type = (int)row["personality"]; saved.feeling = (int)row["feeling"];
                saved.appearance = row["appearance"].ToObject<LovePlusLoverAppearanceState>();
                saved.fashion_relationship = row["relationship"].ToObject<LovePlusLoverFashionRelationship>();
                foreach (var item in row["inventory"].Values<int>()) saved.inventory.secondaryOwned[item] = true;
                var frozenSource = JsonConvert.SerializeObject(document);
                var loaded = LovePlusSaveCodec.Restore(JsonConvert.DeserializeObject<LovePlusSaveDocument>(frozenSource));
                var lover = loaded.Progression.LoverMode;
                state = loaded.ScenarioState;
                //This original Date fixture supplies charm only. Explicitly establish
                //the other actual Player axes; missing old-save fields remain unknown.
                var abilities = new LovePlusPlayerAbilityState(state);
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, 0);
                abilities.Set(3, (int)row["charm"]);
                var appointment = new LovePlusLoverAppointmentState();
                appointment.BeginDraft(0); appointment.SelectDate(new DateTime(2012, 4, 15, 12, 0, 0));
                appointment.SelectSpot(201); appointment.CommitDraft(false);
                var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointment,
                    new DateTime(2026, (int)row["month"], 15, 12, 0, 0));
                var draw = 0;
                var outfit = LovePlusLoverDateOutfit.PrepareOrdinary(state, lover, entry, _ => false,
                    bound => { Need(bound == (uint)row["draws"][draw][0], "Date producer RNG order changed."); return (uint)row["draws"][draw++][1]; });
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusFashionAccessoryCommands.ConfigureDefault(commands);
                var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                var stage = new LovePlusLoverDateStageContext(new LovePlusLoverDateScriptState(), entry);
                stage.BindProcess(commands, new LovePlusLoverScriptProcessState()); stage.Bind(runtime);
                stage.BindFashion(commands, runtime, outfit, null);
                Execute(runtime, Call(182, girl));
                var selector = unchecked((short)outfit.Prepared.Coordinate.AccessoryToCheck);
                Need(selector == (short)row["accessory_to_check"] &&
                    Execute(runtime, Call(196, 999)) == LovePlusFashionAccessoryCommands.AccessoryPosition(selector),
                    "196 did not consume the actual date producer and captured check.");
                Execute(runtime, Call(609, 1, girl));
                Need(lover.Appearance.accessory_requested_26e[0] == selector && outfit.Prepared.Owner.accessory_requested_26e[0] == selector,
                    "609 did not publish to the actual date Appearance and pending owner.");
                outfit.ReuseOrdinary(entry.ExecutedAt.Month, state.NextRandom);
                Need(lover.Appearance.accessory_requested_26e[0] == selector, "Reusing ordinary clothes overwrote609's preference.");
                outfit.CompleteOrdinary(true);
                var roundtrip = LovePlusSaveCodec.Restore(JsonConvert.DeserializeObject<LovePlusSaveDocument>(
                    JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(loaded.Progression, state, 2, DateTimeOffset.UnixEpoch))));
                Need(roundtrip.Progression.LoverMode.Appearance.accessory_requested_26e[0] == selector &&
                    JsonConvert.SerializeObject(document) == frozenSource, "Date completion/save lost the preference or changed the source transaction.");
                stage.Dispose();
                var rejected = false;
                try { Execute(runtime, Call(609, 3, girl)); } catch (InvalidOperationException) { rejected = true; }
                Need(rejected, "Disposed date stage still accepted preference writes.");
            }
        }
    }
}
