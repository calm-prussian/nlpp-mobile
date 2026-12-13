using System;

namespace LovePlus.Scenario
{
    /// <summary>Original p010 relationship queries and the Process301 ending request.</summary>
    public sealed class LovePlusFriendEndingContext
    {
        private readonly LovePlusProgressionState progression;
        private readonly bool processPresent, hasFlagOwner;

        public LovePlusFriendEndingContext(LovePlusProgressionState progression,
            bool processPresent = true, bool hasFlagOwner = true)
        {
            this.progression = progression;
            this.processPresent = processPresent;
            this.hasFlagOwner = hasFlagOwner;
        }

        private bool HasRecord(uint girl) => processPresent && progression != null && girl < 3;
        private bool UsesLoverRecord(uint girl) => progression?.LoverMode.IsActive == true &&
            progression.LoverMode.GirlId == girl;

        public uint ReadTokimeki(uint girl) => !HasRecord(girl) || UsesLoverRecord(girl) ? 0u :
            unchecked((uint)(short)progression.Relationship(girl).Tokimeki);

        public uint ReadFeeling(uint girl) => !HasRecord(girl) ? 0u : unchecked((uint)(short)
            (UsesLoverRecord(girl) ? progression.LoverMode.Feeling.Value : progression.Relationship(girl).Feeling));

        public uint ReadRoute(uint girl, ScenarioGameState state)
        {
            if (!HasRecord(girl) || UsesLoverRecord(girl)) return 3;
            //8076b0+1c ->2530fc/253118; Lover8077ac+1c ->726aa0 returns3.
            return hasFlagOwner ? (uint)LovePlusFriendModeNativeRules.ResolveQuestResultRoute(girl, state) : 0u;
        }

        public void Configure(NativeCommandRegistry commands, bool bindRetrospectEnding = false)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var native in new uint[] { 293, 294 })
                commands.Register(native, c => LovePlusFriendStateCommands.TryExecuteBound(c, out var result)
                    ? result
                    : LovePlusFriendStateCommands.Execute(c,
                        LovePlusFriendStateProcessOwners.ForProgression(progression, c.GameState,
                            c.Runtime.LoverScriptProcess?.Replay ?? 0, processPresent, hasFlagOwner)), replace: true);
            commands.Register(88, c => ScenarioCommandResult.Completed(c.Arguments.Count == 0 ? 0u :
                ReadFeeling(c.RequireLastArgument())), replace: true);
            if (!bindRetrospectEnding) return;
            if (processPresent && progression?.IsRetrospectActive != true)
                throw new InvalidOperationException("Retrospect301 requires its actual alternate owner.");
            ConfigureEnding(commands);
        }

        public void ConfigureEnding(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            if (processPresent && progression == null)
                throw new InvalidOperationException("Ending301 requires its actual progression owner.");
            commands.Register(301, c =>
            {
                //3f5650 ->3e94bc writes Process+302 in ordinary Friend and
                //Retrospect alike. Home consumes it only after the real VM END;
                //301 itself must not complete Friend or initialize Lover.
                if (processPresent)
                {
                    var rawGirl = c.Arguments.Count == 0 ? uint.MaxValue : c.RequireLastArgument();
                    progression.FriendMode.RequestEnding(rawGirl);
                    //3e94bc ordinary Friend confession (retrospect == 0 && girl < 3):
                    //  1) 3e53c4(Player+3c, Process+278)
                    //  2) 25b164(BitFlags): copy 0x01000020/0x02000020/0x03000020 -> 0x01000035/0x02000034/0x03000034
                    //  3) Statistics+74 = Statistics+24
                    //  4) 25c9d0(U8Flags, 0x040001f3, Statistics+24 % 3)
                    if (!progression.IsRetrospectActive && rawGirl < 3 && c.GameState != null)
                    {
                        if (c.Runtime.CallingNameVoice != null &&
                            c.Runtime.CallingNameVoice.ProcessKind < 5 &&
                            LovePlusLoverPlayerNameSession.TryReadPronunciation(c.GameState, 0, out _))
                        {
                            LovePlusLoverPlayerNameSession.SetNativeCurrentKind(
                                c.GameState, c.Runtime.CallingNameVoice.ProcessKind);
                        }
                        if (hasFlagOwner)
                        {
                            c.GameState.WriteBitFlag(0x01000035u, c.GameState.ReadBitFlag(0x01000020u));
                            c.GameState.WriteBitFlag(0x02000034u, c.GameState.ReadBitFlag(0x02000020u));
                            c.GameState.WriteBitFlag(0x03000034u, c.GameState.ReadBitFlag(0x03000020u));
                        }
                        var progressDay = new LovePlusProgressDayCounterState(c.GameState).ReadForFriend(progression);
                        if (progressDay.HasValue)
                        {
                            c.GameState.WriteNativeValue(LovePlusLoverStatisticsState.FriendCompletedDayKey, progressDay.Value);
                            if (hasFlagOwner)
                                c.GameState.WriteU8Flag(0x040001f3u, (byte)(progressDay.Value % 3u));
                        }
                    }
                }
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
        }
    }
}
