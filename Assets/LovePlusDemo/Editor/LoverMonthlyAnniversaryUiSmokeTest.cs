using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;

namespace LovePlus.Demo.Editor
{
    /// <summary>Read-only proof attached to the existing natural date UI driver.
    /// Only the initial saved confession date changes; original script conditions,
    /// gift selection, interaction inputs and complete return all run normally.</summary>
    public static class LoverMonthlyAnniversaryUiSmokeTest
    {
        private static readonly HashSet<ScenarioRuntime> observed = new HashSet<ScenarioRuntime>();
        private static readonly List<object> commands = new List<object>();
        private static readonly List<object> pathQueries = new List<object>();
        private static readonly List<object> preparedStages = new List<object>();
        private static bool enabled, exactDate, selected, received, statusSet, dialogueCaptured, reloaded;
        private static uint selectedItem, receiptDate;
        public static object Report => new { enabled, exactDate, selected, received, statusSet,
            selectedItem, receiptDate, dialogueCaptured, reloaded, commands, preparedStages, pathQueries };

        public static void RunFromCommandLine()
        {
            Environment.SetEnvironmentVariable("LOVEPLUS_NATURAL_DATE_MONTHLY", "1");
            LovePlusNaturalDateUiSmokeTest.RunFromCommandLine();
        }
        public static void Reset()
        {
            enabled = Environment.GetEnvironmentVariable("LOVEPLUS_NATURAL_DATE_MONTHLY") == "1";
            observed.Clear(); commands.Clear(); exactDate = selected = received = statusSet = dialogueCaptured = reloaded = false;
            pathQueries.Clear(); preparedStages.Clear();
            selectedItem = receiptDate = 0;
        }
        public static DateTime ConfessionDate(DateTime execution)
        {
            if (!enabled) return execution.Date.AddDays(-7);
            var date = execution.Date.AddMonths(-1);
            Need(LovePlusLoverMonthlyAnniversary.Evaluate(execution, date, true, false) == 1,
                "Initial anniversary fixture is not an exact original monthly anniversary.");
            return date;
        }
        public static void Observe(ScenarioRuntime runtime, LovePlusLoverDateSession session, int phase, Action<string> capture)
        {
            if (!enabled || runtime == null || phase != 4) return;
            if (observed.Add(runtime))
            {
                preparedStages.Add(new
                {
                    stage = session.Date.Stage, feeling = session.Progression.LoverMode.Feeling,
                    grades = session.Preparation.AbilitySelected ? session.Preparation.SelectedGrades : null,
                    biorhythm = session.Preparation.Biorhythm,
                    skills = session.Preparation.Power?.Skills.ToArray(), effects = session.Preparation.Power?.Effects
                });
                runtime.NativeCommandExecuted += (context, result) =>
                {
                    var id = context.Operation.function_id;
                    if (id == 85 || id == 87 || id == 89 || id == 133 || id == 152 || id == 586 ||
                        id == 804 || id == 820 || id == 838 || id == 857)
                        pathQueries.Add(new { id, arguments = context.Arguments.ToArray(), result = result.ReturnValue,
                            stage = session.Date.Stage, feeling = session.Progression.LoverMode.Feeling,
                            skills = session.Preparation.Power?.Skills.ToArray() });
                    if (id == 399)
                    {
                        commands.Add(new { id, result = result.ReturnValue });
                        if (result.ReturnValue == 1) exactDate = true;
                    }
                    else if (id == 1009 && context.Arguments.Count >= 2 && context.RequireArgument(context.Arguments.Count - 2) == 4)
                    {
                        var registry = (NativeCommandRegistry)typeof(ScenarioRuntime).GetField("commands", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(runtime);
                        Need(registry.GetImplementationStatus(1009) == NativeCommandImplementationStatus.Verified,
                            "Monthly return gift used a cached portable result.");
                        Need(exactDate && result.ReturnValue < 60, "Monthly event selected no actual category3 gift.");
                        selected = true; selectedItem = result.ReturnValue;
                        commands.Add(new { id, arguments = context.Arguments, result = result.ReturnValue });
                    }
                    else if (id == 352 && selected)
                    {
                        Need(context.Arguments.Count >= 2 && context.RequireArgument(context.Arguments.Count - 2) == selectedItem,
                            "The original monthly scene received a different gift.");
                        Need(context.RequireLastArgument() == (uint)session.Progression.LoverMode.GirlId,
                            "Monthly receipt did not use the actual girl argument.");
                        received = true;
                        receiptDate = new LovePlusLoverReceivedGiftState(context.GameState).ReadReceipt((int)selectedItem);
                        commands.Add(new { id, arguments = context.Arguments, result = result.ReturnValue });
                    }
                    else if (id == 894 && received && context.Arguments.Count >= 3 && context.RequireArgument(context.Arguments.Count - 3) == 20)
                    {
                        Need(context.RequireArgument(context.Arguments.Count - 2) == selectedItem && context.RequireLastArgument() == 3,
                            "Monthly status20 did not address the received category3 gift.");
                        statusSet = true;
                    }
                };
            }
            if (received && runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue && !dialogueCaptured)
            {
                capture("monthly-anniversary-received-gift");
                dialogueCaptured = true;
            }
        }
        public static void VerifyReturned(ScenarioGameState state, LovePlusLoverModeState lover)
        {
            if (!enabled) return;
            Need(exactDate && selected && received && statusSet && dialogueCaptured,
                "The natural date never completed the original monthly anniversary exchange and visible dialogue.");
            Need(state.ReadBitFlag(0x0400063a) == 1, "Original monthly-completion flag is missing after save/reload.");
            var owner = new LovePlusLoverReceivedGiftState(state);
            Need(lover.Inventory.ReadDateAccessoryOwnership((int)selectedItem) && owner.ReadStatus((int)selectedItem) == 20 &&
                owner.ReadReceipt((int)selectedItem) == receiptDate && receiptDate != 0,
                "Actual monthly gift ownership/status/date did not survive complete-return disk reload.");
            reloaded = true;
        }
        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
