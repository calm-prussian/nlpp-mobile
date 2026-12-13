using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusDialogueTextResolver
    {
        private string ResolveNativeSlotOrder(string source, IReadOnlyList<string> slots,
            IReadOnlyDictionary<string, string> substitutions, ISet<string> unresolved)
        {
            // Only scopes bound to the actual TRB0200 table take this path.
            // The observed bank has the initial43..0 record order: writing an
            // existing value does not move its node. Native node reconstruction
            // and byte capacities remain separate from this Unicode adapter.
            var native = new HashSet<string>(slots, StringComparer.Ordinal);
            var result = TokenPattern.Replace(source, match =>
            {
                if (native.Contains(match.Value)) return match.Value;
                return TryReadMarker(match.Value, substitutions, out var value) && !string.IsNullOrEmpty(value)
                    ? value : match.Value;
            });
            for (var slot = slots.Count - 1; slot >= 0; slot--)
            {
                var token = slots[slot];
                if (TryReadMarker(token, substitutions, out var value) && !string.IsNullOrEmpty(value))
                    result = result.Replace(token, value);
            }
            // This scan classifies residual markers; it must not replace them
            // again. A known marker inserted after its node's turn stays literal,
            // a known empty stays known, and an unknown still masks Profile.
            foreach (Match match in TokenPattern.Matches(result))
                if (!TryReadMarker(match.Value, substitutions, out var value) || value == null)
                    unresolved.Add(match.Groups[1].Success ? match.Groups[1].Value : match.Value);
            return result;
        }

        private bool TryReadMarker(string marker, IReadOnlyDictionary<string, string> substitutions, out string value)
        {
            if (marker.Length >= 3 && marker[0] == '▲' && marker[marker.Length - 1] == '▲')
            {
                var token = marker.Substring(1, marker.Length - 2);
                return TryResolveDynamicToken(token, out value) || substitutions.TryGetValue(token, out value);
            }
            if (TryResolveDynamicLiteral(marker, out value)) return true;
            if (marker == "●") { value = profile.FirstPersonPronoun; return true; }
            if (marker == "○○○○○○○○") { value = profile.PlayerFamilyName; return true; }
            value = null;
            return false;
        }
    }
}
