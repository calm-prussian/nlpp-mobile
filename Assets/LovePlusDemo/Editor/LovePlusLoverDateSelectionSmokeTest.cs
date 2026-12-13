using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusLoverDateSelectionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = new GameObject("Date Selection Test Canvas", typeof(RectTransform), typeof(Canvas));
            ((RectTransform)root.transform).sizeDelta = new Vector2(268, 430);
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            try
            {
                VerifyAbility(root.transform, font);
                VerifyGifts(root.transform, font);
                VerifyEmptyAndAbort(root.transform, font);
                VerifyOriginalPreparation(root.transform, font);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            Debug.Log("LOVEPLUS_LOVER_DATE_SELECTION_UI_OK: real heart Button callbacks, capacity0/1/3/6, repeated last-heart decrement, ability confirm/retired callbacks, gift filter/pages/cancel; original p900 through ScenarioRuntimeDriver actual tickets; no rendered frame claim.");
        }

        private static LovePlusLoverDatePreparation Preparation(ScenarioGameState state, LovePlusLoverItemInventory inventory)
        {
            return new LovePlusLoverDatePreparation(state, inventory, 0, new[] { 0, 0, 0, 0 }, _ => true, false);
        }

        private static void VerifyAbility(Transform parent, Font font)
        {
            var game = new ScenarioGameState();
            var abilities = new LovePlusPlayerAbilityState(game);
            var raw = new[] { 255, 126, 42, 0 };
            for (var i = 0; i < 4; i++) abilities.Set(i, raw[i]);
            var owner = Preparation(game, new LovePlusLoverItemInventory());
            var available = owner.AvailableGrades();
            var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
            var completions = 0;
            var panel = LovePlusLoverDateSelectionPanel.ShowAbility(parent, font, owner, () => completions++);
            var view = AbilityView(panel);
            Require(view.Selected.SequenceEqual(new[] { 0, 0, 0, 0 }) && available.SequenceEqual(new[] { 6, 3, 1, 0 }),
                "Ability view did not start with zero selection and the actual four capacities");
            for (var axis = 0; axis < 4; axis++)
            {
                var prefix = "Ability Heart " + axis + " ";
                var buttons = panel.Root.GetComponentsInChildren<Button>().Where(button => button.name.StartsWith(prefix)).ToArray();
                Require(buttons.Length == available[axis] && buttons.All(button => button.interactable),
                    "Ability row invented unavailable heart inputs or disabled a legal heart");
                for (var heart = 1; heart <= available[axis]; heart++)
                    Require(buttons.Any(button => button.name == prefix + heart), "Available ability heart is missing");
            }
            var firstHeart = Button(panel, "Ability Heart 0 1").onClick;
            firstHeart.Invoke();
            Require(view.Selected.SequenceEqual(new[] { 1, 0, 0, 0 }), "Clicking the first heart did not select grade1");
            firstHeart.Invoke();
            Require(view.Selected.SequenceEqual(new[] { 0, 0, 0, 0 }), "Clicking the selected first heart did not return to grade0");
            var fourthHeart = Button(panel, "Ability Heart 0 4").onClick;
            fourthHeart.Invoke(); fourthHeart.Invoke();
            Require(view.Selected.SequenceEqual(new[] { 3, 0, 0, 0 }),
                "Repeated current last-heart input must decrement4 to3, rather than clear the entire row");
            var maximumHeart = Button(panel, "Ability Heart 0 " + available[0]).onClick;
            maximumHeart.Invoke();
            Require(view.Selected.SequenceEqual(new[] { available[0], 0, 0, 0 }) &&
                Button(panel, "Ability Heart 0 " + available[0]).interactable &&
                !panel.Root.GetComponentsInChildren<Button>().Any(button => button.name == "Ability Heart 0 " + (available[0] + 1)),
                "Ability maximum did not select exactly its capacity or exposed a higher heart");
            Require(!owner.AbilitySelected && JsonConvert.SerializeObject(game.CaptureSnapshot()) == before,
                "Unconfirmed ability input changed the transaction");
            var confirm = Button(panel, "Ability Confirm").onClick;
            confirm.Invoke(); confirm.Invoke();
            Require(owner.AbilitySelected && completions == 1 && abilities.Get(0) == LovePlusLoverDatePowerRules.GradeValue(available[0]) &&
                abilities.Get(1) == 0 && abilities.Get(2) == 0 && abilities.Get(3) == 0,
                "Ability confirmation did not follow original selected grade values exactly once");
            var published = JsonConvert.SerializeObject(game.CaptureSnapshot());
            firstHeart.Invoke(); fourthHeart.Invoke(); maximumHeart.Invoke(); confirm.Invoke();
            Require(completions == 1 && JsonConvert.SerializeObject(game.CaptureSnapshot()) == published,
                "Retired ability callbacks changed the transaction or invoked completion again");

            var abortedGame = new ScenarioGameState();
            var abortedAbilities = new LovePlusPlayerAbilityState(abortedGame);
            for (var axis = 0; axis < 4; axis++) abortedAbilities.Set(axis, 255);
            var abortedOwner = Preparation(abortedGame, new LovePlusLoverItemInventory());
            var abortedBefore = JsonConvert.SerializeObject(abortedGame.CaptureSnapshot());
            var abortedPanel = LovePlusLoverDateSelectionPanel.ShowAbility(parent, font, abortedOwner, () => completions++);
            var abortedHeart = Button(abortedPanel, "Ability Heart 0 1").onClick;
            var abortedConfirm = Button(abortedPanel, "Ability Confirm").onClick;
            abortedPanel.Dispose();
            abortedHeart.Invoke(); abortedConfirm.Invoke();
            Require(completions == 1 && !abortedOwner.AbilitySelected && !abortedOwner.AbilitySelectionActive &&
                abortedOwner.AbilitySelectionAvailableGrades == null && JsonConvert.SerializeObject(abortedGame.CaptureSnapshot()) == abortedBefore,
                "Aborted ability view accepted stale heart/confirm input or retained its owned135 snapshot");
        }

        private static void VerifyGifts(Transform parent, Font font)
        {
            var game = new ScenarioGameState();
            var inventory = new LovePlusLoverItemInventory();
            foreach (var id in new[] { 0, 4, 10, 30, 235, 247, 403 }) inventory.RecordPurchase(id, 2012, 4, 15);
            inventory.SetStatus(0, 0); inventory.SetStatus(4, 6); inventory.SetStatus(403, 5);
            var before = JsonConvert.SerializeObject(inventory);
            var owner = Preparation(game, inventory);
            var completions = 0;
            var panel = LovePlusLoverDateSelectionPanel.ShowGift(parent, font, owner, id => "Gift " + id, () => completions++);
            Require(!panel.Root.GetComponentsInChildren<Button>().Any(b => b.name == "Gift Item 0" || b.name == "Gift Item 4"),
                "Gift selector included unavailable status");
            Require(!Button(panel, "Gift Confirm").interactable, "Gift confirmation has no selection");
            Button(panel, "Gift Next").onClick.Invoke();
            Button(panel, "Gift Item 403").onClick.Invoke();
            var confirm = Button(panel, "Gift Confirm").onClick;
            confirm.Invoke(); confirm.Invoke();
            Require(game.ReadGlobal(0) == 403 && game.ReadGlobal(1) == 0 && completions == 1 && owner.PresentToTake == 513 &&
                JsonConvert.SerializeObject(inventory) == before, "Gift input committed inventory or skipped original p900998");
            panel = LovePlusLoverDateSelectionPanel.ShowGift(parent, font, owner, id => "Gift " + id, () => completions++);
            Button(panel, "Gift Item 10").onClick.Invoke();
            var staleConfirm = Button(panel, "Gift Confirm").onClick;
            Button(panel, "Gift Cancel").onClick.Invoke();
            staleConfirm.Invoke();
            Require(game.ReadGlobal(0) == 513 && game.ReadGlobal(1) == 1 && completions == 2,
                "Gift cancellation did not write the original selector result");
        }

        private static void VerifyEmptyAndAbort(Transform parent, Font font)
        {
            var game = new ScenarioGameState();
            var owner = Preparation(game, new LovePlusLoverItemInventory());
            var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
            var completions = 0;
            var panel = LovePlusLoverDateSelectionPanel.ShowGift(parent, font, owner, id => "Gift " + id, () => completions++);
            Require(owner.GiftCandidates().Count == 0 && !Button(panel, "Gift Confirm").interactable,
                "UI invented the native968 empty-list gift");
            var cancel = Button(panel, "Gift Cancel").onClick;
            panel.Dispose(); cancel.Invoke();
            Require(completions == 0 && JsonConvert.SerializeObject(game.CaptureSnapshot()) == before,
                "Aborting input invoked a stale completion or changed globals");
        }

        private static void VerifyOriginalPreparation(Transform parent, Font font)
        {
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(Application.dataPath, "../build/LovePlusContent/v1"));
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            foreach (var cancelGift in new[] { false, true })
            {
                var game = new ScenarioGameState(); var inventory = LovePlusLoverItemInventory.CreateNew();
                inventory.RecordPurchase(4, 2012, 4, 15); inventory.SetStatus(4, 5);
                var beforeInventory = JsonConvert.SerializeObject(inventory);
                var abilities = new LovePlusPlayerAbilityState(game);
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, 255);
                var owner = Preparation(game, inventory);
                var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, 0x1003840001000000UL);
                var presentation = new Presentation();
                var commands = LovePlusNativeCommands.CreateDefault(presentation, sceneDataCatalog: route.Presentations);
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Preparation UI fallback: " + fallback.FunctionId);
                var node = new GameObject("Original p900 UI driver", typeof(ScenarioRuntimeDriver));
                var driver = node.GetComponent<ScenarioRuntimeDriver>();
                LovePlusLoverDateSelectionPanel panel = null; var abilitySelected = 0; var giftsSelected = 0;
                try
                {
                    driver.Initialize(game, commands, new SceneDataPresentationDispatchHandler(route.Presentations, presentation), route.Scripts);
                    owner.Configure(commands, driver.Runtime, new DateTime(2012, 4, 15, 12, 0, 0),
                        id => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Platform, id, "date selector")));
                    driver.Suspended += ticket =>
                    {
                        if (ticket.Kind != ScenarioTicketKind.Platform || (ticket.Payload != 135 && ticket.Payload != 968)) return;
                        Action done = () =>
                        {
                            Require(ReferenceEquals(driver.Runtime.PendingTicket, ticket), "UI completed a different suspended VM ticket");
                            panel = null;
                            if (ticket.Payload == 135) abilitySelected++; else giftsSelected++;
                            driver.ResumePending();
                        };
                        panel = ticket.Payload == 135
                            ? LovePlusLoverDateSelectionPanel.ShowAbility(parent, font, owner, done)
                            : LovePlusLoverDateSelectionPanel.ShowGift(parent, font, owner, id => "Gift " + id, done);
                    };
                    driver.StartScenario(route.ScenarioObject);
                    for (var step = 0; driver.Runtime.Status == ScenarioRuntimeStatus.Suspended && step < 10000; step++)
                    {
                        var ticket = driver.Runtime.PendingTicket;
                        if (ticket.Kind == ScenarioTicketKind.Platform && ticket.Payload == 135)
                        {
                            Require(panel != null, "Native135 did not show ability UI");
                            var view = AbilityView(panel);
                            var beforeSelection = JsonConvert.SerializeObject(game.CaptureSnapshot());
                            for (var axis = 0; axis < 4; axis++) Button(panel, "Ability Heart " + axis + " 1").onClick.Invoke();
                            Require(view.Selected.SequenceEqual(new[] { 1, 1, 1, 1 }) && !owner.AbilitySelected &&
                                JsonConvert.SerializeObject(game.CaptureSnapshot()) == beforeSelection,
                                "Formal p900 heart input published before confirmation or selected the wrong grades");
                            var staleHeart = Button(panel, "Ability Heart 0 1").onClick;
                            var confirm = Button(panel, "Ability Confirm").onClick;
                            confirm.Invoke();
                            var afterConfirmation = JsonConvert.SerializeObject(game.CaptureSnapshot());
                            staleHeart.Invoke(); confirm.Invoke();
                            Require(abilitySelected == 1 && JsonConvert.SerializeObject(game.CaptureSnapshot()) == afterConfirmation,
                                "Retired formal p900 ability callbacks repeated completion or changed its next ticket");
                        }
                        else if (ticket.Kind == ScenarioTicketKind.Platform && ticket.Payload == 968)
                        {
                            Require(panel != null, "Native968 did not show gift UI");
                            if (cancelGift) Button(panel, "Gift Cancel").onClick.Invoke();
                            else { Button(panel, "Gift Item 4").onClick.Invoke(); Button(panel, "Gift Confirm").onClick.Invoke(); }
                        }
                        else driver.ResumePending(ticket.Kind == ScenarioTicketKind.Choice && cancelGift && giftsSelected > 0 ? 2u : 1u);
                    }
                    Require(driver.Runtime.Status == ScenarioRuntimeStatus.Completed && owner.Stage == 2 && abilitySelected == 1 && giftsSelected == 1,
                        "Original p900 UI route failed: " + driver.Runtime.Status + " " + driver.Runtime.Error);
                    Require(owner.PresentToTake == (cancelGift ? 513 : 4) && game.ReadBitFlag(0x04000610) == 1 &&
                        JsonConvert.SerializeObject(inventory) == beforeInventory, "p900 original998/cancellation or inventory transaction differs");
                }
                finally { panel?.Dispose(); UnityEngine.Object.DestroyImmediate(node); }
            }
        }

        private sealed class Presentation : IScenarioPresentationSink
        {
            public void PlayVoice(uint value) { }
            public void PlayMotion(uint value, bool queued) { }
            public void SetFace(uint value, bool queued) { }
            public void SetBackground(uint value) { }
            public void ShowDialogue(SceneDialogueLine line) { }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
        }

        private static Button Button(LovePlusLoverDateSelectionPanel panel, string name) =>
            panel.Root.GetComponentsInChildren<Button>().Single(value => value.name == name);
        private static LovePlusDatePreparationView AbilityView(LovePlusLoverDateSelectionPanel panel) =>
            panel.Root.GetComponentsInChildren<LovePlusDatePreparationView>().Single();
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
