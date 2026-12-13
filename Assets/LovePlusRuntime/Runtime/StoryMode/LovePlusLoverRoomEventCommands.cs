using System;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Original802/803: clear an exhausted room-talk group, collect its
    /// original STAT query, prefer unseen results and call the selected script
    /// in the current VM. The ScriptProcess owns replay, not the active girl.</summary>
    public static partial class LovePlusLoverRoomEventCommands
    {
        public static void ResetCompletedHistory(ScenarioGameState state, bool playerHome, uint girl)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (girl >= 3) return;
            var index = (playerHome ? 0 : 3) + (int)girl;
            if (RoomFlags[index].All(flag => state.ReadBitFlag(flag) != 0))
                foreach (var flag in RoomFlags[index]) state.WriteBitFlag(flag, 0);
        }

        public static ulong SelectToken(ScenarioGameState state, uint command, uint girl,
            LovePlusFriendConditionDatabase database = null)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (command != 802 && command != 803) throw new ArgumentOutOfRangeException(nameof(command));
            if (girl >= 3) return 0;
            database = database ?? LovePlusFriendConditionDatabase.LoadFromResources();
            var index = (command == 802 ? 0 : 3) + (int)girl;
            var query = RoomQueries[index];
            if (!database.ContainsQuery(query)) throw new InvalidOperationException("Missing original room event query: " + query);
            ResetCompletedHistory(state, command == 802, girl);
            var hash = LovePlusFriendConditionDatabase.NameHash(query);
            var candidates = LovePlusLoverDateEventResolver.MergeQualifiedQueries(new[] { hash }, _ =>
                database.Evaluate(hash, predicate => predicate.Selector == 0 ? true :
                    throw new NotSupportedException("Unrecovered original room predicate: " + predicate.Selector),
                    LovePlusFriendConditionDatabase.OriginalResultCount, state.ReadBitFlag));
            return LovePlusLoverDateEventResolver.Pick(candidates, bound => (int)state.NextRandom((uint)bound))?.Token ?? 0;
        }

        public static ScenarioCommandResult Execute(NativeCommandContext context,
            LovePlusLoverScriptProcessState process, LovePlusFriendConditionDatabase database = null)
        {
            var count = (uint)context.Arguments.Count;
            if (count == 0 || process == null) return ScenarioCommandResult.Completed(count);
            var weather = context.GameState.NativeWeather;
            ulong token = 0;
            if (process.Replay == 1)
            {
                var reader = process.ArchiveReplayReader;
                if (reader != null && reader.RecordEnabled != 0 && reader.NextEvent())
                    token = reader.ReadEvent().token;
            }
            else
            {
                token = SelectToken(context.GameState, checked((uint)context.Operation.function_id), context.RequireLastArgument(), database);
                if (weather.enabled && weather.history != null && weather.history.AllocateNext() != ushort.MaxValue)
                    weather.history.WriteScriptToken(token);
            }
            return token == 0 ? ScenarioCommandResult.Completed(count) : ScenarioCommandResult.CallingScript(token, count);
        }
    }
}
