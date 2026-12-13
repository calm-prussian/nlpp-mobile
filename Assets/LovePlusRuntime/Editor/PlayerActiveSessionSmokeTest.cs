using System;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class PlayerActiveSessionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Check(false); Check(true);
            Debug.Log("LOVEPLUS_ACTIVE_SESSION_OK independent native100 axis and explicit Active cost/cancel/conflict/commit");
        }

        private static void Check(bool conflict)
        {
            var progression = new LovePlusProgressionState();
            progression.FriendMode.MailCallbacks.Add10(128);
            var session = new LovePlusPlayerActiveSession(progression);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            session.Configure(commands);
            var state = new ScenarioGameState();
            var runtime = new ScenarioRuntime(state, commands);
            LovePlusRelationshipParameterCommands.Configure(commands, new LovePlusRelationshipParameterCommands.Inputs
            { PlayerState = state, PlayerAxes = progression.FriendMode.MailCallbacks }, 100);
            Reject(() => session.Commit(runtime));
            var first = progression.FriendMode.MailCallbacks.Value10;
            Require(runtime.Start(Script(10)) == ScenarioRuntimeStatus.Completed, runtime.Error?.ToString());
            Require(progression.FriendMode.MailCallbacks.Value10 == first - 10 &&
                progression.PlayerActive.Current == 30 && session.State.Current == 30,
                "native100 must modify the Player personality axis without changing Active.");
            Require(runtime.Start(Script(-7)) == ScenarioRuntimeStatus.Completed, runtime.Error?.ToString());
            Require(progression.FriendMode.MailCallbacks.Value10 == first - 10 && session.State.Current == 30,
                "Invalid low-byte personality selector must not spend Active.");
            //Actual interaction costs mutate the balance owner explicitly.
            session.State.Add(-7);
            Require(progression.PlayerActive.Current == 30 && session.State.Current == 23,
                "An actual Active cost must remain private before publication.");
            if (conflict)
            {
                progression.PlayerActive.Add(-1);
                Reject(() => session.Commit(runtime));
                Require(progression.PlayerActive.Current == 29, "Conflict overwrote live Active");
            }
            else
            {
                session.Commit(runtime);
                Require(progression.PlayerActive.Current == 23, "Completed script did not publish");
                Reject(() => session.Commit(runtime));
            }
        }

        private static ScenarioObjectIr Script(int amount) => new ScenarioObjectIr
        {
            entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
            blocks = new[] { new ScenarioBasicBlock
            {
                label = "main",
                operations = new[] { new ScenarioOperation
                {
                    op = "call_native", function_id = 100, argument_count = 1,
                    source_offsets = new[] { 0, 1 },
                    arguments = new[] { new ScenarioArgument
                    { push_index = 0, value = new ScenarioExpression { kind = "constant", value = unchecked((uint)amount) } } }
                } },
                state_out = new ScenarioBlockState
                { accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                  condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "constant", value = 0 } }
            } }
        };

        private static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("Invalid Active commit was accepted");
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
