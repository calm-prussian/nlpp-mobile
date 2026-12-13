using System;
namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateTalkSession
    {
        //40db08/40e05c cycle each twenty-line history only after all bits are set.
        //This precedes condition collection in3f1aa4/3f2b7c.
        public static void ResetCompletedHomeHistory(ScenarioGameState state, bool playerHome, uint girl)
        {
            LovePlusLoverRoomEventCommands.ResetCompletedHistory(state, playerHome, girl);
        }
        public ulong ResolveHomeTalk(bool playerHome, uint girl, Func<LovePlusFriendConditionPredicate, bool> evaluate)
        {
            if (date.IsReplay) throw new NotSupportedException("Home conversation replay requires the original typed archive token cursor.");
            return LovePlusLoverRoomEventCommands.SelectToken(state, playerHome ? 802u : 803u, girl);
        }
        private void ConfigureHomeTalk(NativeCommandRegistry commands, LovePlusLoverCallingConditionContext conditions)
        {
            foreach (var native in new uint[] { 802, 803 })
                commands.Register(native, context =>
                {
                    var process = context.Runtime.LoverDateStageContext?.Process ?? date.LiveProcess ?? context.Runtime.LoverScriptProcess ??
                        throw new InvalidOperationException("Date home talk requires its actual ScriptProcess binding.");
                    //Share the original raw ScriptProcess history and same-VM
                    //call path with ordinary scenes, not Date's eight-event bank.
                    return LovePlusLoverRoomEventCommands.Execute(context, process);
                }, replace: true);
        }
    }
}
