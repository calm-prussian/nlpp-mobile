using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class RenewalTutorialUiSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/renewal_tutorial_ui_native.json"));
            foreach (var row in proof["rows"]) CheckVisibility(row, (int)row["mask"]);
            foreach (var row in proof["vm_rows"]) CheckVisibility(row, 63);
            foreach (var row in proof["lifecycle"]) CheckLifecycle(row);
            CheckMotion(proof["motion"]);
            CheckReadinessAndDisposal();
            var resultChecks = CheckTutorialResults();
            Debug.Log("LOVEPLUS_RENEWAL_TUTORIAL_UI_OK visibility=" + proof["rows"].Count() +
                " opcode87=" + proof["vm_rows"].Count() + " lifecycle=" + proof["lifecycle"].Count() +
                " motion=" + proof["motion"]["rows"].Count() + " resultReads=" + resultChecks);
        }

        private static ScenarioRuntime CreateRuntime(int presence)
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            var state = new ScenarioGameState();
            var vm = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null))
            {
                RejectGenericPortableCommands = true
            };
            // presence 0: no scene; 1: scene, no manager; 2: manager, no
            // Renewal; 3: Renewal, no tutorial; 4: fully constructed tutorial.
            if (presence >= 1)
            {
                var manager = presence >= 2 ? new LovePlusLoverSkinshipControlOwner(
                    progression.LoverMode, null, _ => { }) : null;
                vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(interaction: manager);
            }
            if (presence >= 3)
                vm.LoverSkinshipHost = new LovePlusLoverSkinshipHost(state, progression.LoverMode, () => 1, _ => { });
            if (presence >= 4)
            {
                vm.LoverSkinshipHost.SetTutorial(true);
                vm.LoverSkinshipHost.TutorialUi.MarkReady();
            }
            return vm;
        }

        private static void CheckVisibility(JToken row, int mask)
        {
            var vm = CreateRuntime((int)row["presence"]);
            var arguments = row["arguments"].ToObject<uint[]>();
            if (row["before"] != null && vm.LoverSkinshipHost?.TutorialUi != null)
            {
                var slots = new[] { 1, 3, 4 };
                for (var group = 0; group < 3; group++)
                    vm.LoverSkinshipHost.TutorialUi.SetVisible(group, ((uint)row["before"][slots[group]] & 2) != 0);
            }
            var result = LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(1168, arguments));
            Require(result == (uint)row["result"], "1168 result: " + row);
            if (vm.LoverSkinshipHost?.TutorialUi != null && (mask == 26 || mask == 63))
            {
                // Original constructor has exactly three objects, at slots
                // 1, 3, 4. Other arbitrary masks only exercise return semantics.
                var slots = new[] { 1, 3, 4 };
                for (var group = 0; group < 3; group++)
                {
                    // Direct fixtures deliberately seed mixed visibility and
                    // unrelated flag bits; command changes only selected pair.
                    var expected = ((uint)row["after"][slots[group]] & 2) != 0;
                    Require(vm.LoverSkinshipHost.TutorialUi.IsVisible(group) == expected,
                        "1168 selected wrong graphic group: " + row);
                }
            }
            Require(vm.PendingTicket == null, "1168 incorrectly waited for presentation.");
            Require(vm.GameState.SnapshotNativeValues().Count == 0, "1168 persisted compatibility state.");
        }

        private static void CheckLifecycle(JToken row)
        {
            var vm = CreateRuntime((int)row["presence"]);
            var native = (int)row["native"];
            if (native == 1167) vm.LoverSkinshipHost?.SetTutorial(true);
            var old = vm.LoverSkinshipHost?.TutorialUi;
            var result = LoverDateScriptSmokeTest.Execute(vm,
                LoverDateScriptSmokeTest.Call(native, row["arguments"].ToObject<uint[]>()));
            Require(result == (uint)row["result"], "Tutorial lifecycle result: " + row);
            Require((row["calls"].Count() > 0) == (vm.LoverSkinshipHost != null), "Lifecycle called an absent Renewal owner.");
            if (vm.LoverSkinshipHost != null)
            {
                Require(vm.LoverSkinshipHost.Tutorial == (native == 1166), "Tutorial flag mismatch.");
                if (native == 1166)
                    Require(vm.LoverSkinshipHost.TutorialUi != null && !vm.LoverSkinshipHost.TutorialUi.IsReady,
                        "Tutorial constructor did not start with unready graphics.");
                else Require(vm.LoverSkinshipHost.TutorialUi == null && old.IsDisposed, "Tutorial owner was not released.");
            }
            Require(vm.GameState.SnapshotNativeValues().Count == 0, "Lifecycle persisted compatibility state.");
        }

        private static void CheckMotion(JToken motion)
        {
            var owner = new LovePlusRenewalTutorialUiState();
            owner.MarkReady();
            var frame = -1;
            foreach (var row in motion["rows"])
            {
                while (frame < (int)row["frame"]) { owner.Step(); frame++; }
                var group = (int)row["group"];
                var position = owner.GetPosition(group);
                Require(Bits(position.X) == (uint)row["position_bits"][0] &&
                    Bits(position.Y) == (uint)row["position_bits"][1] &&
                    Bits(owner.Phase) == (uint)row["phase_bits"] &&
                    Bits(owner.GetAngleRadians(group)) == (uint)row["angle_bits"], "Native floating motion differs: " + row);
                Require(!owner.IsVisible(group), "Hidden motion made a graphic visible.");
                Require(owner.GetScreen(group) == (group == 2 ? 0 : 1), "Native screen pair differs.");
            }
        }

        private static void CheckReadinessAndDisposal()
        {
            var vm = CreateRuntime(3);
            var host = vm.LoverSkinshipHost;
            host.SetTutorial(true);
            var owner = host.TutorialUi;
            var calls = 0;
            owner.VisibilityChanged += (_, __) => calls++;
            Require(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(1168, 1, 2)) == 0,
                "Resource loading incorrectly waits.");
            owner.Step();
            Require(owner.Phase == 0 && calls == 0, "Unready owner advanced or queued visibility.");
            owner.MarkReady();
            Require(!owner.IsVisible(2), "A pre-readiness request was replayed.");
            foreach (var group in new[] { 0u, 2u, 1u })
            {
                LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(1168, 1, group));
                Require(owner.IsVisible((int)group), "p091 show did not apply.");
                LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(1168, 0, group));
                Require(!owner.IsVisible((int)group), "p091 hide did not apply.");
            }
            Require(calls == 6, "p091 requires all six visibility notifications.");
            host.SetTutorial(false);
            owner.MarkReady(); owner.Step(); owner.SetVisible(0, true);
            Require(owner.IsDisposed && !owner.IsReady && !owner.IsVisible(0), "Released graphics revived.");
            host.SetTutorial(true);
            Require(!ReferenceEquals(owner, host.TutorialUi) && !host.TutorialUi.IsReady, "Tutorial reused stale owner.");
            host.TutorialUi.MarkReady();
            var rejected = false;
            try { host.TutorialUi.SetVisible(3, true); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            Require(rejected, "An unsupported native group was silently normalized.");
        }

        private static int CheckTutorialResults()
        {
            var argumentLists = new[] { Array.Empty<uint>(), new[] { 17u }, new[] { 55u, 3u } };
            var readings = new (uint Touch, uint Kiss)[]
            {
                (0u, 1u), (1u, 0u), (2u, 2u), (3u, uint.MaxValue), (0x87654321u, 0x12345678u)
            };
            var checks = 0;
            for (var presence = 0; presence <= 4; presence++)
            {
                var vm = CreateRuntime(presence);
                var host = vm.LoverSkinshipHost;
                foreach (var (touch, kiss) in readings)
                {
                    if (host != null)
                    {
                        host.TutorialTouchResult = unchecked((int)touch);
                        host.TutorialKissResult = unchecked((int)kiss);
                    }
                    foreach (var arguments in argumentLists)
                    {
                        var absentResult = presence < 2 ? (uint)arguments.Length : 0u;
                        var actualTouch = LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(1169, arguments));
                        var actualKiss = LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(1170, arguments));
                        Require(actualTouch == (host == null ? absentResult : touch) &&
                            actualKiss == (host == null ? absentResult : kiss),
                            $"Tutorial reads differ from the original at owner depth {presence}, argc {arguments.Length}.");
                        Require(vm.PendingTicket == null && vm.GameState.SnapshotNativeValues().Count == 0,
                            "A tutorial result query waited or wrote a compatibility key.");
                        checks += 2;
                    }
                }
            }
            return checks;
        }

        private static uint Bits(float value) => BitConverter.ToUInt32(BitConverter.GetBytes(value), 0);
        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
