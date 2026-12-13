using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// A DreamSequence uses mode zero, unlike MemoryGallery. Its writes run in
    /// a private default-state container; this object never receives a live save.
    /// </summary>
    public static class LovePlusDreamGalleryReplayContext
    {
        //3a0090 resets its own Player/NameCode. Copy effective kind and only
        //codes0..3, leaving code4 at the real constructor zero. Native104 in
        //the dream must not change the sleeping player's name record.
        public static ScenarioGameState CreateNameState(ScenarioGameState source = null)
        {
            var result = new ScenarioGameState();
            LovePlusLoverPlayerNameSession.InitializeNativeConstructor(result);
            var codes = new ushort[] { 0xb77, 0x1d6, 0x2ee, 0x3be };
            if (source != null)
            {
                if (!LovePlusLoverPlayerNameSession.TryReadEffectiveKind(source, out var kind))
                    throw new NotSupportedException("Sleeping NameCode kind is unknown.");
                LovePlusLoverPlayerNameSession.SetNativeCurrentKind(result, kind);
                for (var index = 0; index < codes.Length; index++)
                    if (!LovePlusLoverPlayerNameSession.TryReadPronunciation(source, index, out codes[index]))
                        throw new NotSupportedException("Sleeping NameCode pronunciation is unknown.");
            }
            for (uint index = 0; index < codes.Length; index++) result.WriteNativeValue(0x4c510181 + index, codes[index]);
            return result;
        }

        public static ScenarioGameState CreateState(LovePlusDreamGalleryEntry entry)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            var state = new ScenarioGameState();
            // A fresh replay-relative clock lets ending time flags execute in
            // this private container. Never borrow the live story calendar.
            LovePlusFriendTimeFlags.SetClock(state, 0, 0);
            LovePlusLoverPlayerNameSession.WriteFirstPerson(state, 0);
            state.WriteNativeValue(LovePlusEventGalleryReplayContext.ReplayQueryKey, 0);
            state.WriteNativeValue(LovePlusEventGalleryReplayContext.LoverGirlKey, checked((uint)entry.Girl));
            return state;
        }

        public static void ConfigureCommands(NativeCommandRegistry commands, LovePlusDreamSession session)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            if (session == null) throw new ArgumentNullException(nameof(session));
            commands.Register(3, _ => ScenarioCommandResult.Completed(0), replace: true);
            if (session.Token == LovePlusDreamSession.ManakaWeddingToken &&
                commands.TryGetHandler(5, out var waitTime))
            {
                commands.Register(5, context =>
                {
                    // Only the requested wedding opening uses the shorter mobile duration.
                    if (context.Runtime.CurrentScenarioObject?.route?.Key == LovePlusDreamSession.ManakaWeddingToken &&
                        context.Arguments.Count != 0 && context.RequireLastArgument() == 8000 &&
                        Array.IndexOf(context.Operation.source_offsets ?? Array.Empty<int>(), 0x013a) >= 0)
                        context.WaitTimeMillisecondsOverride = 4000;
                    return waitTime(context);
                }, commands.GetImplementationStatus(5), replace: true);
            }
            for (uint id = 439; id <= 473; id++)
            {
                var command = id;
                commands.Register(command, context => session.Execute(context), replace: true);
            }
        }
    }
}
