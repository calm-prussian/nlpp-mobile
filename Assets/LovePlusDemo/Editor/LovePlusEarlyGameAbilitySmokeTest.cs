using System;
using System.Reflection;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusEarlyGameAbilitySmokeTest
    {
        private static void VerifyScheduleMeters()
        {
            var root = new GameObject("Schedule Ability Regression");
            root.SetActive(false);
            var path = Path.Combine(Path.GetTempPath(), "loveplus-ability-" + Guid.NewGuid().ToString("N"));
            Material heartMaterial = null;
            try
            {
                var bootstrap = root.AddComponent<LovePlusDemoBootstrap>();
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(path));
                var initial = new LovePlusPlayerAbilityState(session.ScenarioState);
                for (var index = 0; index < 4; index++)
                    if (initial.Get(index) != 0)
                        throw new InvalidOperationException("New game must use player reset values, not record constructor defaults.");
                // Existing earned values must survive load; no guessed subtraction/migration.
                initial.Set(0, 128);
                session.Save();
                var loaded = new LovePlusPersistentSession(new LovePlusJsonSaveStore(path));
                if (!loaded.TryLoad() || new LovePlusPlayerAbilityState(loaded.ScenarioState).Get(0) != 128)
                    throw new InvalidOperationException("Loading an existing save must preserve its stored abilities.");
                session.StartNewGame();
                for (var index = 0; index < 4; index++)
                    if (new LovePlusPlayerAbilityState(session.ScenarioState).Get(index) != 0)
                        throw new InvalidOperationException("Explicit restart must reset all abilities.");
                typeof(LovePlusDemoBootstrap).GetField("persistentSession", flags).SetValue(bootstrap, session);
                var panelField = typeof(LovePlusDemoBootstrap).GetField("friendScheduleAbilities", flags);
                panelField.SetValue(bootstrap, Activator.CreateInstance(panelField.FieldType, bootstrap, root.transform, 58f, null));
                var panel = root.transform.Find("Ability Meters");
                var meters = Enumerable.Range(0, 4).Select(index => panel.Find("Ability " + index)).ToArray();
                Image[] Fills(string name) => meters.Select(meter =>
                    meter.Find("Track Border/Track/" + name).GetComponent<Image>()).ToArray();
                var current = Fills("Current");
                var projected = Fills("Projected");
                var decrease = Fills("Decrease");
                var hearts = meters.Select(meter => meter.Find("Heart Row").GetComponentsInChildren<Image>(true)).ToArray();
                heartMaterial = hearts[0][0].material;
                if (hearts.Any(row => row.Length != 6))
                    throw new InvalidOperationException("Schedule must show six hearts per ability.");
                var abilities = new LovePlusPlayerAbilityState(session.ScenarioState);
                foreach (var value in new[] { 0, 30, 41, 42, 128, 176, 186, 180, 252, 255 })
                {
                    for (var index = 0; index < 4; index++) abilities.Set(index, value);
                    typeof(LovePlusDemoBootstrap).GetMethod("RefreshStoryAbilityMeters", flags).Invoke(bootstrap, new object[] { null });
                    var expected = value >= 252 ? 1f : (value % 42) / 42f;
                    for (var index = 0; index < 4; index++)
                    {
                        if (Math.Abs(current[index].rectTransform.anchorMax.x - expected) > .00001f)
                            throw new InvalidOperationException($"Schedule bar {value} must show progress within the current heart.");
                        for (var heart = 0; heart < 6; heart++)
                        {
                            var color = heart < Math.Min(6, value / 42)
                                ? new Color32(231, 107, 99, 255) : new Color32(137, 140, 141, 255);
                            if (!((Color32)hearts[index][heart].color).Equals(color))
                                throw new InvalidOperationException($"Schedule heart mismatch for {value}.");
                        }
                    }
                }
                typeof(LovePlusDemoBootstrap).GetField("storyModeContent", flags)
                    .SetValue(bootstrap, LovePlusStoryModeDemoContent.Create());
                var schedule = new LovePlusDaySchedule(0, 0, 0,
                    Enumerable.Range(0, 4).Select(slot => new LovePlusScheduleSlot(slot,
                        new[] { new LovePlusScheduleCandidate(LovePlusScheduleCandidateSource.Normal,
                            new LovePlusScheduleAction(0x03)) })));
                // Original 0x6d20bc output for four study actions: sequential
                // growth, copied ability flags, no RNG/settlement modifiers.
                foreach (var row in new[] { new[] { 128, 0, 148 }, new[] { 0, 0, 70 },
                    new[] { 128, 1, 152 }, new[] { 128, 2, 156 } })
                {
                    for (var index = 0; index < 4; index++) abilities.Set(index, row[0]);
                    LovePlusOriginalAbilityEffectResolver.SetAbilityGrowthFlag(session.ScenarioState, 1, 0, (row[1] & 1) != 0);
                    LovePlusOriginalAbilityEffectResolver.SetAbilityGrowthFlag(session.ScenarioState, 1, 1, (row[1] & 2) != 0);
                    var before = Newtonsoft.Json.JsonConvert.SerializeObject(session.ScenarioState.CaptureSnapshot());
                    var deltas = (int[])typeof(LovePlusDemoBootstrap).GetMethod("EstimateDisplayedStoryAbilityDeltas", flags)
                        .Invoke(bootstrap, new object[] { schedule });
                    if (!deltas.SequenceEqual(new[] { Math.Max(0, row[0] - 16) - row[0], row[2] - row[0], 0, 0 }))
                        throw new InvalidOperationException($"Native four-slot preview mismatch: current={row[0]}, flags={row[1]}, knowledge delta={deltas[1]}.");
                    typeof(LovePlusDemoBootstrap).GetMethod("RefreshStoryAbilityMeters", flags).Invoke(bootstrap, new object[] { schedule });
                    if (!projected[1].gameObject.activeSelf || Math.Abs(projected[1].rectTransform.anchorMax.x -
                        (row[2] / 42 > row[0] / 42 ? 1f : (row[2] % 42) / 42f)) > .00001f)
                        throw new InvalidOperationException("A preview crossing a heart boundary must fill the current segment, not show a loss.");
                    if (row[0] == 128 && (!decrease[0].gameObject.activeSelf ||
                        Math.Abs(decrease[0].rectTransform.anchorMin.x) > .00001f ||
                        Math.Abs(decrease[0].rectTransform.anchorMax.x - 2f / 42f) > .00001f))
                        throw new InvalidOperationException("A decrease crossing a heart boundary must drain the current segment.");
                    if (before != Newtonsoft.Json.JsonConvert.SerializeObject(session.ScenarioState.CaptureSnapshot()))
                        throw new InvalidOperationException("Viewing a schedule must not mutate live abilities, flags, or random state.");
                }
                session.StoryMode.SetProfile(new LovePlusPlayerProfile(
                    "测试", "主人公", "てすと", "しゅじんこう", 7, 22));
                for (var index = 0; index < 4; index++)
                {
                    abilities.Set(index, 0);
                    for (var flag = 0; flag < 2; flag++)
                        LovePlusOriginalAbilityEffectResolver.SetAbilityGrowthFlag(session.ScenarioState, index, flag, false);
                }
                var outings = new LovePlusDaySchedule(0, 0, 0,
                    Enumerable.Range(0, 4).Select(slot => new LovePlusScheduleSlot(slot,
                        new[] { new LovePlusScheduleCandidate(LovePlusScheduleCandidateSource.Normal,
                            new LovePlusScheduleAction(2, 32, 3)) })));
                foreach (var slot in outings.Slots) slot.Commit(0);
                var outingBefore = Newtonsoft.Json.JsonConvert.SerializeObject(session.ScenarioState.CaptureSnapshot());
                var outingDeltas = (int[])typeof(LovePlusDemoBootstrap).GetMethod("EstimateDisplayedStoryAbilityDeltas", flags)
                    .Invoke(bootstrap, new object[] { outings });
                // Original seed for birthday 7/22, day zero gives [0,1,5,8].
                if (!outingDeltas.SequenceEqual(new[] { 20, 20, 0, 0 }))
                    throw new InvalidOperationException("Friend outing preview must use birthday/day slot draws, not the location PRAM.");
                if (outingBefore != Newtonsoft.Json.JsonConvert.SerializeObject(session.ScenarioState.CaptureSnapshot()))
                    throw new InvalidOperationException("Outing preview must not consume the live random stream.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                if (heartMaterial != null) UnityEngine.Object.DestroyImmediate(heartMaterial);
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
        }

        [MenuItem("LovePlus/Verify Early Game Ability Display")]
        public static void RunFromCommandLine()
        {
            var root = new GameObject("Early Game Ability Regression");
            try
            {
                var presenter = root.AddComponent<LovePlusNormalActionResultPresenter>();
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var hearts = (Image[,])typeof(LovePlusNormalActionResultPresenter)
                    .GetField("meterHearts", flags).GetValue(presenter);
                for (var ability = 0; ability < 4; ability++)
                {
                    for (var heart = 0; heart < 6; heart++)
                    {
                        var child = new GameObject("Heart", typeof(RectTransform), typeof(Image));
                        child.transform.SetParent(root.transform);
                        hearts[ability, heart] = child.GetComponent<Image>();
                    }
                }
                var update = typeof(LovePlusNormalActionResultPresenter).GetMethod("SetMeterHearts", flags);
                // Native Scd_Status thresholds, including every edge and the top interval.
                foreach (var value in new[] { 0, 41, 42, 83, 84, 125, 126, 128, 167, 168, 209, 210, 251, 252, 255 })
                {
                    update.Invoke(presenter, new object[] { 0, (float)value });
                    for (var heart = 0; heart < 6; heart++)
                    {
                        var expected = heart < Math.Min(6, value / 42)
                            ? new Color32(231, 107, 99, 255) : new Color32(137, 140, 141, 255);
                        if (!((Color32)hearts[0, heart].color).Equals(expected))
                            throw new InvalidOperationException($"Ability {value} has the wrong color for heart {heart}.");
                    }
                }
                VerifyScheduleMeters();
                LovePlusCommunicationsUiSmokeTest.RunFromCommandLine();
                Debug.Log("LOVEPLUS_EARLY_GAME_ABILITY_OK");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
