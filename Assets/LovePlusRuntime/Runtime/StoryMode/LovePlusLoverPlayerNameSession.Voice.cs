using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverPlayerNameSession
    {
        private ushort RequireVoiceCode(int kind)
        {
            if (state.ReadNativeValue(Known) != 1 || kind < 0 || kind > 4 ||
                !state.TryReadNativeValue(Codes + (uint)kind, out var code))
                throw new NotSupportedException("Saved calling-name pronunciation is unavailable.");
            return unchecked((ushort)code);
        }

        // Other scene hosts do not inherit DateHost's proven absent+c8.
        public uint? ResolveNativeVoice(uint selector) => ResolveNativeVoice(selector, null);

        // Normal DateHost sets process+e4=0 and does not attach+c8.
        public uint? ResolveNativeDateVoice(uint selector) => ResolveNativeVoice(selector, _ =>
        {
            setText?.Invoke(30, LovePlusNativeNameVoice.MissingIntroductionText);
            return null;
        });

        private uint? ResolveNativeVoice(uint selector, Func<int, ushort?> introduction) => LovePlusNativeNameVoice.Resolve(selector,
            girl =>
            {
                var kind = 0;
                if (girl == lover.GirlId && !TryReadCurrent(state, out kind, out _))
                    throw new NotSupportedException("Current calling-name kind is unavailable.");
                var code = RequireVoiceCode(kind);
                if (text != null)
                    setText?.Invoke(4, text.ResolvePlayerCallingName(profile.FamilyName, profile.GivenName,
                        profile.FamilyNameReading, profile.GivenNameReading, girl, kind, code));
                return code;
            },
            () =>
            {
                if (!IsCreated) return null; //Actual process+178 is absent.
                var entry = entries[0];
                var code = unchecked((uint)entry.Kind) < 2 ? RequireVoiceCode(entry.Kind) : unchecked((ushort)entry.Code);
                Select(1); //Original3a5400 refreshes slot5 without committing.
                return code;
            }, introduction);
    }
}
