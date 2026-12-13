using System;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>Actual Bootstrap input binder with controlled private Player,
    /// Lover wallet and captured clock owners. No renderer/UI is constructed;
    /// full monthly notice/rollback is covered by the existing allowance run.</summary>
    public static class LovePlusTextQueryOwnersHostSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int checks;
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = 0;
            var root = new GameObject("native-text-query-bootstrap-owners"); root.SetActive(false);
            try
            {
                var host = root.AddComponent<LovePlusDemoBootstrap>();
                var driver = root.AddComponent<ScenarioRuntimeDriver>();
                var presentation = root.AddComponent<UnityScenarioPresentationSink>();
                Set(host, "scenarioPresentation", presentation);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vmState = new ScenarioGameState();
                var actualPlayer = new ScenarioGameState();
                for (var axis = 0; axis < 4; axis++)
                {
                    new LovePlusPlayerAbilityState(vmState).Set(axis, 0);
                    new LovePlusPlayerAbilityState(actualPlayer).Set(axis, 255);
                }
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var lover = progression.LoverMode;
                lover.Wallet.balance = 12345;
                driver.Initialize(vmState, commands);
                var runtime = driver.Runtime;
                runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                var clock = new DateTime(2026, 1, 1, 11, 0, 0);
                var profile = new LovePlusPlayerProfile("姓", "名", "せい", "めい", 4, 14);
                runtime.BindScriptInputs(clock, profile);
                Set(host, "scenarioDriver", driver);
                Set(host, "activeScenarioState", vmState);
                var mode = typeof(LovePlusDemoBootstrap).GetField("activePlayMode", Private);
                mode.SetValue(host, Enum.Parse(mode.FieldType, "LoverDate"));
                LovePlusRelationshipParameterCommands.Bind(runtime, new LovePlusRelationshipParameterCommands.Inputs
                { PlayerState = actualPlayer, Lover = lover });
                var calendar = new LovePlusLoverCalendar(profile, new DateTime(2012, 4, 9), 0);
                byte weekday = 4;
                var captured = new LovePlusReviewedStateQueryCommands.Inputs
                {
                    CalendarMode = 0, Clock = () => clock, Weekday = () => weekday, Calendar = calendar
                };
                var validations = 0;
                Invoke(host, "ConfigureTextQueryOwners", runtime, lover, captured, (Action)(() => validations++));
                Need(Call(runtime, 962) == 24 && new LovePlusPlayerAbilityState(vmState).TotalGrade == 0,
                    "Bootstrap read VM/live ability axes instead of the actual bound private Player.");
                Need(Call(runtime, 1067) == 11, "Bootstrap hour did not use the actual captured Process byte.");
                runtime.ScriptClockHour = 255;
                Need(Call(runtime, 1067) == uint.MaxValue, "Bootstrap lost the signed Process hour boundary.");
                Need(Call(runtime, 958) == 0, "Mode0 must use raw weekday rather than the January holiday calendar.");
                weekday = 6;
                Need(Call(runtime, 958) == 1, "Mode0 must preserve its raw Saturday -> Sunday fallback.");
                weekday = 4; captured.CalendarMode = 1;
                Need(Call(runtime, 958) == 1, "Mode1 lost the actual captured January2 school holiday.");
                //Choose a real Today exam window from its actual table, not a
                //hardcoded synthetic exam predicate or replacement callback.
                clock = new DateTime(2026, 1, 1);
                while (!calendar.IsExamSoon(clock) && clock.Year == 2026) clock = clock.AddDays(1);
                Need(clock.Year == 2026 && Call(runtime, 1069) == 1,
                    "Bootstrap did not bind the actual Today exam window.");
                captured.CalendarMode = 0;
                Need(Call(runtime, 1069) == 0, "Mode0 wrongly borrowed the present Today exam owner.");

                Need(Call(runtime, 1038, 0) == 1, "Bootstrap money preparation lost native argc.");
                var text = LovePlusProcessRichTextCommands.ForProcess(runtime);
                Need(text.AmountReady && text.BalanceReady && text.Amount == string.Empty && text.Balance == "12345",
                    "Bootstrap money buffers did not use ready empty zero and the actual Lover wallet.");
                LovePlusProcessRichTextCommands.ConsumePending(runtime, out var amount, out var balance);
                Need(amount == string.Empty && balance == "12345" && !text.AmountReady && !text.BalanceReady,
                    "The monthly popup consumer did not consume both ready arguments.");
                LovePlusProcessRichTextCommands.ConsumePending(runtime, out amount, out balance);
                Need(amount == null && balance == null, "Consumed popup text was made available twice.");
                lover.Wallet.balance = 54321;
                Need(Call(runtime, 1038, 1000000) == 1 && text.Amount == "999999" && text.Balance == "54321",
                    "Bootstrap cached the old wallet value or missed the original numeric cap.");
                Need(Call(runtime, 1067) == uint.MaxValue && !text.AmountReady && !text.BalanceReady && text.Amount == "999999",
                    "The next actual root did not clear ready flags while retaining original buffer bytes.");
                Call(runtime, 1038, 9);
                Invoke(host, "RetireSceneScriptTextCommands");
                Need(!text.AmountReady && !text.BalanceReady && text.Amount == string.Empty && text.Balance == string.Empty,
                    "Actual scene text retirement retained stale money buffers.");
                Need(lover.Wallet.balance == 54321 && validations > 0,
                    "Queries changed the wallet or bypassed the supplied actual-owner guard.");
                Need((int)Invoke(host, "ResolveItemNameGirl", runtime) == 0,
                    "Default pledge variant did not use the actual mode2 relationship girl.");
                LovePlusRelationshipParameterCommands.TryGetBoundInputs(runtime, out var relationship);
                relationship.ContextMode = 1;
                Need((int)Invoke(host, "ResolveItemNameGirl", runtime) == -1,
                    "Default pledge variant borrowed a girl despite the Process e4 gate.");
                relationship.ContextMode = 0; relationship.RelationshipPresent = false;
                Need((int)Invoke(host, "ResolveItemNameGirl", runtime) == -1,
                    "Default pledge variant borrowed an absent relationship.");
                relationship.RelationshipPresent = true; lover.SuspendForFriendReplay();
                Need((int)Invoke(host, "ResolveItemNameGirl", runtime) == -1,
                    "Mode3 retained partner must not supply the default pledge variant.");
                Set(host, "scenarioDriver", null);
                Set(host, "activeScenarioState", null);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            return "LOVEPLUS_TEXT_QUERY_OWNERS_HOST_PASS checks=" + checks +
                " actual-Bootstrap-binder/private-Player/signed-hour/raw-weekday/Today-mode/private-wallet/1038-ready-consume/root-clear/scene-retire; UI=existing-Allowance-run device=0";
        }

        private static uint Call(ScenarioRuntime runtime, int native, params uint[] args) =>
            LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(native, args));
        private static void Set(object owner, string name, object value) => owner.GetType().GetField(name, Private).SetValue(owner, value);
        private static object Invoke(object owner, string name, params object[] args) => owner.GetType().GetMethod(name, Private | BindingFlags.Static).Invoke(owner, args);
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
