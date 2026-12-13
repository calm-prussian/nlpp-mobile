using System;

namespace LovePlus.Scenario
{
    /// <summary>Standalone L+ settings from shared owner+30. Only the implemented
    /// SE/environment option is exposed; microphone and keyword features remain separate.</summary>
    public sealed class LovePlusLplusSettings
    {
        public const uint FlagsKey = LovePlusLplusHomeSession.KnownStateKey + 8;
        public const uint KnownKey = LovePlusLplusHomeSession.KnownStateKey + 9;
        public const uint TouchHintsVersionKey = LovePlusLplusHomeSession.KnownStateKey + 10;
        //User-requested mobile non-voice UI default. Keep the original native
        //constructor intact and preserve later explicit keyword-display choices.
        public static void EnableTouchHintsForFirstPortableUse(ScenarioGameState state)
        {
            if (state.ReadNativeValue(TouchHintsVersionKey) != 0) return;
            state.LplusShared.ObserveBits(0x30, 0x1000000, 0);
            state.WriteNativeValue(TouchHintsVersionKey, 1);
        }
        public const uint EffectsDisabledMask = 0x200000;
        private readonly ScenarioGameState state;
        public LovePlusLplusSettings(ScenarioGameState state)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
            InitializePortable(state);
        }
        public static void InitializePortable(ScenarioGameState state)
        {
            if (state.ReadNativeValue(KnownKey) != 0) return;
            //1faa00's fresh owner clears the option bits. Older portable builds
            //had no L+ settings, so first entry creates their default enabled option.
            state.WriteNativeValue(FlagsKey, 0); state.WriteNativeValue(KnownKey, 1);
        }
        public bool EffectsEnabled
        {
            get
            {
                if (state.LplusShared != null)
                {
                    try { return state.LplusShared.ReadBits(0x30, EffectsDisabledMask) == 0; }
                    catch (NotSupportedException) { } //Preserve the known old option until the explicit upgrade.
                }
                return (state.ReadNativeValue(FlagsKey) & EffectsDisabledMask) == 0;
            }
        }
        public void SetEffectsEnabled(bool enabled)
        {
            //1f2340 UI state4 confirm: unchecked=false sets the disable bit.
            var flags = state.ReadNativeValue(FlagsKey);
            state.WriteNativeValue(FlagsKey, enabled ? flags & ~EffectsDisabledMask : flags | EffectsDisabledMask);
            state.LplusShared?.ObserveBits(0x30, EffectsDisabledMask, enabled ? 0u : EffectsDisabledMask);
        }
    }
}
