using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusScenarioCharacterTargetSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var scan = LovePlusExternalContentScanner.ScanFast(LovePlusExternalContentRoot.DefaultPath);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            // Device failure: a055/object4, first choice, followed by native87
            // for girls 0, 1, 2 while the visible/opening heroine remains Nene.
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, 0x0100370004040000ul);
            Require(loaded.Entry.script == "a055" && loaded.ScenarioObject.index == 4,
                "Regression route no longer identifies the device's a055/object4.");
            var host = new GameObject("Scenario character target regression");
            host.SetActive(false);
            try
            {
                var bootstrap = host.AddComponent<LovePlusDemoBootstrap>();
                var progression = new LovePlusProgressionState();
                progression.OpeningProfile.SetCharacter(2);
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(LovePlusDemoBootstrap).GetField("activeOpeningProfile", flags)
                    .SetValue(bootstrap, progression.OpeningProfile);
                var requireVisible = (Action<uint, string>)Delegate.CreateDelegate(
                    typeof(Action<uint, string>), bootstrap,
                    typeof(LovePlusDemoBootstrap).GetMethod("RequireOpeningCharacter", flags));
                using (var player = new LovePlusScenarioPlayerSession(loaded))
                {
                    var commands = player.CreateCommandRegistry();
                    var visibleGirls = new List<uint>();
                    LovePlusFriendModePortableCommands.Register(commands, progression, _ => { },
                        (girl, command) => { requireVisible(girl, command); visibleGirls.Add(girl); },
                        _ => { }, _ => { });
                    var state = new ScenarioGameState();
                    var runtime = new ScenarioRuntime(state, commands,
                        new SceneDataPresentationDispatchHandler(loaded.Presentations, player.Presentation),
                        loaded.Scripts);
                    var status = runtime.Start(loaded.ScenarioObject);
                    for (var resumes = 0; status == ScenarioRuntimeStatus.Suspended && resumes < 128; resumes++)
                    {
                        var ticket = runtime.PendingTicket;
                        status = runtime.Resume(ticket, ticket.Kind == ScenarioTicketKind.Choice
                            ? ticket.EncodeChoiceIndex(0) : 0);
                    }
                    Require(status == ScenarioRuntimeStatus.Completed,
                        "Original a055 failed through the real scene-host character guard: " + runtime.Error);
                    Require(Enumerable.Range(0, 3).Select(girl => progression.Relationship((uint)girl).Feeling)
                        .SequenceEqual(new[] { 118, 118, 148 }),
                        "a055 must apply original Feeling deltas -10/-10/+20 to the three explicit targets.");
                    Require(progression.OpeningProfile.Character == 2 &&
                        visibleGirls.Count > 0 && visibleGirls.All(girl => girl == 2),
                        "Relationship commands changed the presented heroine.");
                }
                Debug.Log("LOVEPLUS_SCENARIO_CHARACTER_TARGET_OK: a055/object4, all three Feeling targets, visible Nene");
                VerifyCrossCharacterRoute(scan, catalog, bootstrap, requireVisible, progression);
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        private static void VerifyCrossCharacterRoute(
            LovePlusContentScanResult scan, LovePlusScenarioPlayerCatalogDocument catalog,
            LovePlusDemoBootstrap bootstrap, Action<uint, string> requireVisible,
            LovePlusProgressionState progression)
        {
            // Phone day 26: Manaka's questionnaire calls k142/object107 and
            // brings Rinko on screen without changing the opening profile.
            var savePath = Environment.GetEnvironmentVariable("LOVEPLUS_SCENARIO_REGRESSION_SAVE");
            var fullRoute = !string.IsNullOrEmpty(savePath);
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog,
                fullRoute ? 0x1403cb04c4000005ul : 0x0b008e0093040000ul);
            Require(fullRoute ? loaded.Entry.script == "t971" && loaded.ScenarioObject.index == 18 :
                loaded.Entry.script == "k142" && loaded.ScenarioObject.index == 107,
                "Questionnaire regression route changed.");
            progression.OpeningProfile.SetCharacter(0);
            using var player = new LovePlusScenarioPlayerSession(loaded);
            var presentation = bootstrap.gameObject.AddComponent<UnityScenarioPresentationSink>();
            var commands = LovePlusNativeCommands.CreateDefault(presentation,
                sceneDataCatalog: loaded.Presentations);
            var visibleGirls = new List<uint>();
            var hidden = false;
            presentation.CharacterVisibleRequested += (visible, arguments) =>
            {
                if (visible) visibleGirls.Add(arguments[arguments.Count - 1]);
                else hidden = true;
            };
            LovePlusFriendModePortableCommands.Register(commands, progression, _ => { },
                requireVisible, _ => { }, _ => { }, preserveNativeCharacterCommands: true);
            var state = string.IsNullOrEmpty(savePath) ? new ScenarioGameState() :
                LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(savePath))).ScenarioState;
            var runtime = new ScenarioRuntime(state, commands,
                new SceneDataPresentationDispatchHandler(loaded.Presentations, player.Presentation), loaded.Scripts);
            var status = runtime.Start(loaded.ScenarioObject, fullRoute ? 5 : 0);
            for (var resumes = 0; status == ScenarioRuntimeStatus.Suspended && resumes < 512; resumes++)
            {
                var ticket = runtime.PendingTicket;
                status = runtime.Resume(ticket, ticket.Kind == ScenarioTicketKind.Choice
                    ? ticket.EncodeChoiceIndex(0) : 0);
            }
            Require(status == ScenarioRuntimeStatus.Completed,
                "Phone questionnaire route failed through the scene-host guard: " + runtime.Error);
            Require(visibleGirls.Contains(1), "Questionnaire did not bring Rinko on screen.");
            if (fullRoute) Require(hidden, "Questionnaire did not hide its guest character.");
            Require(progression.OpeningProfile.Character == 0,
                "A guest character overwrote the opening profile.");
            Debug.Log($"LOVEPLUS_SCENARIO_CHARACTER_SWITCH_OK: fullRoute={fullRoute}, k142/object107 completed, opening profile preserved");
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
