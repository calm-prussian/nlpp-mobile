using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace LovePlus.Scenario
{
    public sealed class LovePlusDialogueProfile
    {
        public LovePlusDialogueProfile(
            string playerFamilyName,
            string playerGivenName,
            string playerCalledName,
            string playerNewCalledName,
            string firstPersonPronoun,
            string partnerCalledName,
            string manakaCalledName,
            string neneCalledName,
            string rinkoCalledName)
        {
            PlayerFamilyName = RequireValue(playerFamilyName, nameof(playerFamilyName));
            PlayerGivenName = RequireValue(playerGivenName, nameof(playerGivenName));
            PlayerCalledName = RequireValue(playerCalledName, nameof(playerCalledName));
            PlayerNewCalledName = RequireValue(playerNewCalledName, nameof(playerNewCalledName));
            FirstPersonPronoun = RequireValue(firstPersonPronoun, nameof(firstPersonPronoun));
            PartnerCalledName = RequireValue(partnerCalledName, nameof(partnerCalledName));
            ManakaCalledName = RequireValue(manakaCalledName, nameof(manakaCalledName));
            NeneCalledName = RequireValue(neneCalledName, nameof(neneCalledName));
            RinkoCalledName = RequireValue(rinkoCalledName, nameof(rinkoCalledName));
        }

        public string PlayerFamilyName { get; }
        public string PlayerGivenName { get; }
        public string PlayerCalledName { get; }
        public string PlayerNewCalledName { get; }
        public string FirstPersonPronoun { get; }
        public string PartnerCalledName { get; }
        public string ManakaCalledName { get; }
        public string NeneCalledName { get; }
        public string RinkoCalledName { get; }

        public static LovePlusDialogueProfile CreateDemo(string firstPersonPronoun = "俺") =>
            new LovePlusDialogueProfile(
                "Richard", "Richard", "Richard", "Richard", firstPersonPronoun,
                "愛花", "愛花", "寧々", "凛子");

        private static string RequireValue(string value, string name)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException(
                    "Dialogue profile values must be non-empty.",
                    name);
            }
            return value;
        }
    }

    public sealed class LovePlusResolvedDialogueText
    {
        internal LovePlusResolvedDialogueText(string text, string[] unresolvedTokens)
        {
            Text = text;
            UnresolvedTokens = unresolvedTokens;
        }

        public string Text { get; }
        public IReadOnlyList<string> UnresolvedTokens { get; }
        public bool IsFullyResolved => UnresolvedTokens.Count == 0;
    }

    /// <summary>
    /// Resolves the eight profile-owned DBIN2 markers and the two corpus-wide
    /// glyph markers. Scoped game-state markers are supplied by their actual owners.
    /// </summary>
    public sealed partial class LovePlusDialogueTextResolver
    {
        private const string LocalizedPauseMarker =
            "　　　　　　　・\n　　　　　　　・\n　　　　　　　・";
        public const string CenteredPauseMarker = "・\n・\n・";
        private static readonly Regex TokenPattern = new Regex(
            "▲([^▲]*)▲|●|○{8}", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private readonly LovePlusDialogueProfile profile;

        public LovePlusDialogueTextResolver(LovePlusDialogueProfile profile)
        {
            this.profile = profile ?? throw new ArgumentNullException(nameof(profile));
        }

        public string PlayerDisplayName => string.Equals(
                profile.PlayerFamilyName,
                profile.PlayerGivenName,
                StringComparison.Ordinal)
            ? profile.PlayerGivenName
            : profile.PlayerFamilyName + " " + profile.PlayerGivenName;

        public LovePlusResolvedDialogueText Resolve(string source, bool richText = true)
        {
            source ??= string.Empty;
            // Keep the three authored rows of the localized p900 pause.
            // The portrait dialogue renderer centers the block independently of glyph widths.
            if (string.Equals(
                    source.Replace("\r\n", "\n"),
                    LocalizedPauseMarker,
                    StringComparison.Ordinal))
            {
                source = CenteredPauseMarker;
            }
            if (string.Equals(
                    profile.PlayerFamilyName,
                    profile.PlayerGivenName,
                    StringComparison.Ordinal))
            {
                // The recovered text often places Japanese family/given-name
                // markers next to each other. A temporary single Western demo
                // name must not render as "Richard Richard".
                source = Regex.Replace(
                    source,
                    "▲苗字▲[\\s　]*▲名前▲",
                    "▲名前▲",
                    RegexOptions.CultureInvariant);
            }
            var substitutions = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["苗字"] = profile.PlayerFamilyName,
                ["名前"] = profile.PlayerGivenName,
                ["主人公＊"] = profile.PlayerCalledName,
                ["新主人公"] = profile.PlayerNewCalledName,
                ["彼女＊＊"] = profile.PartnerCalledName,
                ["高嶺＊＊"] = profile.ManakaCalledName,
                ["姉ヶ崎＊"] = profile.NeneCalledName,
                ["小早川＊"] = profile.RinkoCalledName,
            };
            var unresolved = new HashSet<string>(StringComparer.Ordinal);
            var nativeSlots = NativeSlotOrder;
            if (nativeSlots != null)
            {
                var ordered = ResolveNativeSlotOrder(source, nativeSlots, substitutions, unresolved);
                return new LovePlusResolvedDialogueText(
                    RenderDisplayText(ordered, richText),
                    unresolved.OrderBy(value => value, StringComparer.Ordinal).ToArray());
            }
            var safeSource = richText ? EscapeRichText(source) : source;
            var resolved = TokenPattern.Replace(safeSource, match =>
            {
                if (!match.Groups[1].Success)
                {
                    var known = TryResolveDynamicLiteral(match.Value, out var literal);
                    if (!known && match.Value == "●") { literal = profile.FirstPersonPronoun; known = true; }
                    if (!known && match.Value == "○○○○○○○○") { literal = profile.PlayerFamilyName; known = true; }
                    if (!known || literal == null) { unresolved.Add(match.Value); return match.Value; }
                    // Original 6f1f08 skips nodes with value length 0. The
                    // known empty observation still shadows older bindings.
                    if (literal.Length == 0) return match.Value;
                    return richText ? EscapeRichText(literal) : literal;
                }
                var token = match.Groups[1].Value;
                if ((!TryResolveDynamicToken(token, out var replacement) &&
                    !substitutions.TryGetValue(token, out replacement)) || replacement == null)
                {
                    unresolved.Add(token);
                    return match.Value;
                }
                if (replacement.Length == 0) return match.Value;
                return richText ? EscapeRichText(replacement) : replacement;
            });
            resolved = resolved.Replace(
                "▼",
                richText ? "<color=#FF6B8A>♥</color>" : "♥");
            return new LovePlusResolvedDialogueText(
                resolved,
                unresolved.OrderBy(value => value, StringComparer.Ordinal).ToArray());
        }

        private static string EscapeRichText(string value) =>
            value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

        private static string RenderDisplayText(string value, bool richText) =>
            (richText ? EscapeRichText(value) : value).Replace(
                "▼", richText ? "<color=#FF6B8A>♥</color>" : "♥");
    }
}
