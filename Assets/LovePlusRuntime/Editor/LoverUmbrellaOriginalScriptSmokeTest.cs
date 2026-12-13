using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverUmbrellaOriginalScriptSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var configured = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT");
            var root = string.IsNullOrWhiteSpace(configured)
                ? Path.GetFullPath(Path.Combine(Application.dataPath, "../build/LovePlusContentFull/v1")) : configured;
            var scan = LovePlusExternalContentScanner.Scan(root);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var tokens = new[] { 0x1400670258000002ul, 0x0b00670258000002ul, 0x0100670258000002ul };
            var flags = new[] { 0x0100001au, 0x0200001cu, 0x03000019u };
            for (var girl = 0; girl < 3; girl++) for (var heldByPlayer = 0; heldByPlayer < 2; heldByPlayer++)
            {
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, tokens[girl]);
                var live = new ScenarioGameState();
                var state = ScenarioGameState.FromSnapshot(live.CaptureSnapshot());
                using (var player = new LovePlusScenarioPlayerSession(loaded))
                {
                    var runtime = new ScenarioRuntime(state, player.CreateCommandRegistry(),
                        new SceneDataPresentationDispatchHandler(loaded.Presentations, player.Presentation), loaded.Scripts);
                    //The production Friend host can observe its Process without a
                    //typed Date/interaction object. Its transient mode is still real.
                    LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs());
                    var process = LovePlusScriptProcessCommands.GetProcess(runtime);
                    var umbrellaModes = new List<uint>();
                    var choiceValues = new List<uint>();
                    runtime.NativeCommandExecuted += (context, result) =>
                    {
                        if (context.Operation.function_id == 601 && context.Arguments.Count != 0)
                        {
                            Require(result.ReturnValue == (uint)context.Arguments.Count, "601 did not preserve the formal call's arity.");
                            umbrellaModes.Add(context.RequireLastArgument());
                        }
                    };
                    // The current a/k/t103 IR entry 2 first calls entry 0. Its
                    // 0x2e4 choice group [1,2] writes argument[0], which entry 2
                    // compares with 1 at 0x6a. This is player input, not a Start
                    // argument: option 0 selects mode 2, option 1 selects mode 3.
                    var status = runtime.Start(loaded.ScenarioObject, 2);
                    for (var step = 0; status == ScenarioRuntimeStatus.Suspended && step < 8192; step++)
                    {
                        var ticket = runtime.PendingTicket;
                        var input = 0u;
                        if (ticket.Kind == ScenarioTicketKind.Choice)
                        {
                            input = ticket.EncodeChoiceIndex(heldByPlayer == 1 ? 0 : 1);
                            choiceValues.Add(input);
                        }
                        status = runtime.Resume(ticket, input);
                    }
                    var finalMode = process.UmbrellaMode;
                    var details = "girl=" + girl + " held=" + heldByPlayer +
                        " choices=" + string.Join(",", choiceValues) +
                        " modes=" + string.Join(",", umbrellaModes) + " final=" + finalMode;
                    Debug.Log("LOVEPLUS_LOVER_UMBRELLA_MODES: " + details);
                    Require(status == ScenarioRuntimeStatus.Completed, "Umbrella script did not finish: " + runtime.Error + "; " + details);
                    Require(choiceValues.Count == 1 && choiceValues[0] == (heldByPlayer == 1 ? 1u : 2u),
                        "Original umbrella entry did not consume its two-option choice: " + details);
                    Require(state.ReadU8Flag(flags[girl]) == 1 && live.ReadU8Flag(flags[girl]) == 0,
                        "Original umbrella script counter or clone isolation differs: " + details);
                    Require(umbrellaModes.Contains(heldByPlayer == 1 ? 2u : 3u) &&
                        umbrellaModes.All(value => value < 4) &&
                        finalMode == umbrellaModes.Last() && state.ReadNativeValue(LovePlusScriptUmbrella.TypeStateKey) == 0,
                        "Original shared umbrella mode or later cleanup was not applied: " + details);
                }
            }
            Debug.Log("LOVEPLUS_LOVER_UMBRELLA_ORIGINAL_SCRIPT_OK girls=3 choices=2 isolated");
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
