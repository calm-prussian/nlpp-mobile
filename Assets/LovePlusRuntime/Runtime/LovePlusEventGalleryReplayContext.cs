using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// GalleryEventViewSequence's isolated default-state path. The port omits
    /// Gallery Options, so there is no heroine-to-save-slot association to load.
    /// </summary>
    public static class LovePlusEventGalleryReplayContext
    {
        public const uint ReplayQueryKey = 0x5245504Cu;
        public const uint LoverGirlKey = 0x4749524Cu;
        // 43e050 initializes the private player +30 when no save is associated.
        public const int UnassociatedRoomStyle = 0;
        // Direct mode != 0 returns in 3f55cc; 93 delegates to 3f1978,
        // which has the same guard. Mode-1-only guards are NOT in this set.
        private static readonly uint[] SuppressedStateWrites =
        {
            73, 75, 76, 80, 81, 84, 87, 89, 93, 94, 95, 97,
            100, 101, 102, 103, 119, 120, 124, 1081
        };

        //43df84..43e034 replaces hour with12, retaining minute/second/millis.
        //The cleared byte+6 is the raw weekday, not minute+8. DateTime derives
        //weekday from Y/M/D; that byte does not participate in the shuffle seed.
        public static DateTime CaptureClock(DateTime current) => DateTime.SpecifyKind(
            current.AddHours(12 - current.Hour), DateTimeKind.Unspecified);

        public static void ConfigureScriptInputs(ScenarioRuntime runtime,
            LovePlusPlayerProfile profile, DateTime capturedClock)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            var clock = CaptureClock(capturedClock);
            runtime.BindScriptInputs(clock, profile);
        }

        public static ScenarioGameState CreateState(LovePlusEventGalleryEntry entry,
            LovePlusSharedBandSettingsSnapshot commonBand = null)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            var state = new ScenarioGameState();
            LovePlusLoverPlayerNameSession.InitializeNativeConstructor(state);
            state.WriteU8Flag(LovePlusLoverScriptTextCommands.BandFlag, 0);
            state.RestoreSharedBandSettings(commonBand);
            //Actual unassociated selector>=3 resets both Memory and MiniDrama
            //to these four codes. A known-empty associated slot is different.
            var codes = new uint[] { 0xb77, 0x1d6, 0x2ee, 0x3be };
            for (uint index = 0; index < codes.Length; index++) state.WriteNativeValue(0x4c510181 + index, codes[index]);
            // Native query 3 returns boolean true for original playback modes
            // 1 and 2. This query value is not the original mode byte itself.
            state.WriteNativeValue(ReplayQueryKey, 1);
            state.WriteNativeValue(LoverGirlKey,
                entry.ReplayFriendMode ? uint.MaxValue : checked((uint)entry.Girl));
            for (uint girl = 0; girl < 3; girl++)
            {
                var type = girl == entry.Girl && entry.ReplayPersonality >= 0
                    ? entry.ReplayPersonality
                    : LovePlusFriendModeNativeRules.NaturalCharacterType(girl);
                state.WriteNativeValue(CharacterTypeKey(girl), checked((uint)type));
            }
            return state;
        }

        public static void InitializeText(ScenarioGameState state, LovePlusEventGalleryEntry entry,
            LovePlusLoverDateTextScope scope, LovePlusFriendMailTextCatalog text, DateTime capturedClock,
            LovePlusPlayerProfile profile = null)
        {
            if (state == null || entry == null || scope == null || text == null) throw new ArgumentNullException();
            var family = profile?.FamilyName ?? text.Resolve(0x718a, 2);
            var given = profile?.GivenName ?? text.Resolve(0x718a, 3);
            LovePlusLoverScriptNameText.InitializeProfileText(state, family, given, true, true,
                text, scope.SetNativeSlot, scope.SetNativeSlotUnavailable);
            if (LovePlusLoverPlayerNameSession.TryReadPronunciation(state, 0, out var code))
                scope.SetNativeSlot(4, text.ResolvePlayerCallingName(family, given, profile?.FamilyNameReading ?? text.Resolve(0x718a, 4),
                    profile?.GivenNameReading ?? text.Resolve(0x718a, 5), 0, 0, code));
            else scope.SetNativeSlotUnavailable(4);
            scope.SetNativeSlotUnavailable(5);
            if (entry.ReplayFriendMode) scope.SetNativeSlotUnavailable(9);
            for (var girl = 0; girl < 3; girl++)
            {
                var name = text.Resolve((ushort)(0x202 + girl), 0);
                scope.SetNativeSlot(6 + girl, name);
                if (!entry.ReplayFriendMode && entry.Girl == girl) scope.SetNativeSlot(9, name);
            }
            var clock = LovePlusLoverDateStageRules.Clock.FromDateTime(CaptureClock(capturedClock));
            clock.weekday = 0; //43df84 clears the expanded raw weekday byte.
            scope.SetStageClock(clock);
        }

        /// <summary>
        /// Apply after host command registration, so opening/progression
        /// overrides cannot bind gallery reads to the live story session.
        /// </summary>
        public static void ConfigureCommands(NativeCommandRegistry registry, LovePlusEventGalleryEntry entry)
        {
            if (registry == null) throw new ArgumentNullException(nameof(registry));
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            registry.Register(3, context => ScenarioCommandResult.Completed(1), replace: true);
            registry.Register(90, context => ScenarioCommandResult.Completed(
                entry.ReplayFriendMode ? uint.MaxValue : checked((uint)entry.Girl)), replace: true);
            registry.Register(91, context => ScenarioCommandResult.Completed(
                ReadCharacterType(context.GameState, context.RequireLastArgument())), replace: true);
            registry.Register(92, context =>
            {
                var girl = context.RequireLastArgument();
                if (girl >= 3) return ScenarioCommandResult.Completed();
                return ScenarioCommandResult.Completed(checked((uint)
                    LovePlusFriendModeNativeRules.ScriptNumberForCharacterType(girl,
                        checked((int)ReadCharacterType(context.GameState, girl)))));
            }, replace: true);
            ConfigureReplayStateGates(registry);
            // 43f20c initializes Context+68 to null, and 3f46d8
            // copies it into Process+b4. Native1180 returns arity there.
            registry.Register(1180, context => ScenarioCommandResult.Completed((uint)context.Arguments.Count), replace: true);
        }

        internal static void ConfigureReplayStateGates(NativeCommandRegistry registry)
        {
            if (registry == null) throw new ArgumentNullException(nameof(registry));
            // Original 3f55cc: mode != 0 suppresses bit write 76 and byte
            // addition 80. Byte SET 78 only suppresses mode 1 and remains
            // enabled in gallery mode 2. Reads 77 and 79 remain enabled too.
            foreach (var function in SuppressedStateWrites)
                registry.Register(function, context =>
                    function is 76 or 80 or 81 or 1181
                        ? LovePlusSharedFlagCommands.Execute(context)
                        : ScenarioCommandResult.Completed(), replace: true);
            registry.Register(102, context => ScenarioCommandResult.Completed((uint)context.Arguments.Count), replace: true);
            // 3f8c48 skips the Statistics write for any nonzero Process replay.
            registry.Register(1046, context => ScenarioCommandResult.Completed((uint)context.Arguments.Count), replace: true);
            // 3f55cc native783 initializes QuizProcess before its mode-gated
            // statistics writer. Replay retains questions/attempts but no count.
            registry.Register(783, context =>
            {
                return LovePlusQuizCommands.Execute(context);
            }, replace: true);
        }

        public static uint CharacterTypeKey(uint girl) => unchecked(0xA5000000u + 91u * 65537u + girl);

        private static uint ReadCharacterType(ScenarioGameState state, uint girl)
        {
            if (girl >= 3) return 0;
            return state.ReadNativeValue(CharacterTypeKey(girl), checked((uint)
                LovePlusFriendModeNativeRules.NaturalCharacterType(girl)));
        }
    }
}
