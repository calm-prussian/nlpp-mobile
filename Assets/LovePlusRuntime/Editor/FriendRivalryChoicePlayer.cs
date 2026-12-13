using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Content;
using LovePlus.Demo;

namespace LovePlus.Scenario.Editor
{
    // An offline test player, not a source of production rules. Explore actual
    // script tickets on independent complete saves, then submit only choices.
    internal sealed class FriendRivalryChoicePlayer
    {
        private sealed class NextChoice : Exception
        {
            internal readonly int Count;
            internal NextChoice(int count) { Count = count; }
        }

        private readonly LovePlusContentScanResult scan;
        private readonly LovePlusScenarioPlayerCatalogDocument catalog;
        private readonly int[] girls;
        private readonly int preferredCharacterType;
        private readonly int[] personalityGirls;
        private readonly bool preferPersonalityFirst;
        private string expectedSave;
        private ulong expectedToken;
        internal readonly List<object> Plans = new List<object>();
        internal int VerifiedPlans { get; private set; }

        internal FriendRivalryChoicePlayer(LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog, int openingGirl, int rivalGirl,
            int preferredCharacterType = -1, int personalityGirl = -1, bool preferPersonalityFirst = false)
        {
            this.scan = scan;
            this.catalog = catalog;
            girls = new[] { openingGirl, rivalGirl };
            if (preferredCharacterType < -1 || preferredCharacterType >= 4)
                throw new ArgumentOutOfRangeException(nameof(preferredCharacterType));
            this.preferredCharacterType = preferredCharacterType;
            if (personalityGirl < -1 || personalityGirl > 2 ||
                (preferPersonalityFirst && (personalityGirl < 0 || preferredCharacterType < 0)))
                throw new ArgumentOutOfRangeException(nameof(personalityGirl));
            personalityGirls = personalityGirl < 0 ? girls : new[] { personalityGirl };
            this.preferPersonalityFirst = preferPersonalityFirst;
        }

        internal Func<int, int, int> Plan(LovePlusEventState ev, LovePlusProgressionState progression,
            ScenarioGameState state, LovePlusStoryModeState story)
        {
            if (expectedSave != null) throw new InvalidOperationException("Previous choice plan was not verified");
            var before = Save(progression, state, story);
            var prefixes = new Queue<int[]>();
            prefixes.Enqueue(Array.Empty<int>());
            var outcomes = new List<(int[] Choices, string Save, int Total, int Minimum, int Feeling,
                int PreferredPoints, int PreferredType)>();
            var attempts = 0;
            while (prefixes.Count != 0)
            {
                if (++attempts > 512) throw new InvalidOperationException("Dialogue search budget exhausted; not an unreachable event");
                var prefix = prefixes.Dequeue();
                var copy = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(before));
                var session = new LovePlusStoryModeSession(copy.Progression, copy.ScenarioState,
                    copy.StoryMode, LovePlusStoryModeDemoContent.Create(),
                    new LovePlusFriendScheduleEventResolver(LovePlusFriendConditionDatabase.LoadFromResources()));
                var used = 0;
                try
                {
                    FriendModeHeadlessReplaySmokeTest.RunRoute(ev.Token, copy.ScenarioState, copy.Progression,
                        scan, catalog, progression.Calendar.Day, progression.Calendar.DayPart,
                        (choice, count) =>
                        {
                            if (choice == prefix.Length) throw new NextChoice(count);
                            used++;
                            return prefix[choice];
                        }, session.CreateCommandTalkSearch());
                    if (used != prefix.Length) throw new InvalidOperationException("Unused dialogue prefix");
                }
                catch (NextChoice next)
                {
                    for (var index = 0; index < next.Count; index++)
                        prefixes.Enqueue(prefix.Concat(new[] { index }).ToArray());
                    continue;
                }
                var scores = girls.Select(girl => copy.Progression.Relationship((uint)girl).NativeCandidateScore).ToArray();
                var feeling = girls.Sum(girl => (int)copy.Progression.Relationship((uint)girl).Feeling);
                var points = preferredCharacterType < 0 ? 0 : personalityGirls.Sum(girl =>
                    copy.Progression.Relationship((uint)girl).CharacterTypePoints[preferredCharacterType]);
                var matchingTypes = preferredCharacterType < 0 ? 0 : personalityGirls.Count(girl =>
                    copy.Progression.Relationship((uint)girl).CharacterType == preferredCharacterType);
                outcomes.Add((prefix, Save(copy.Progression, copy.ScenarioState, copy.StoryMode),
                    scores.Sum(), scores.Min(), feeling, points, matchingTypes));
            }
            if (before != Save(progression, state, story))
                throw new InvalidOperationException("Dialogue search changed live save or RNG");
            // Test objective only: strengthen the pair, then its weaker member.
            // No thresholds, successful answer indices or effects are injected.
            // Optional legal dialogue preference for a bounded test, never a
            // runtime type assignment. With the default -1 both keys are zero.
            // A targeted test player may prioritize one girl's personality inputs.
            // This changes only legal dialogue selection; default policy is unchanged.
            var ordered = preferPersonalityFirst
                ? outcomes.OrderByDescending(row => row.PreferredPoints).ThenByDescending(row => row.PreferredType)
                    .ThenByDescending(row => row.Total)
                : outcomes.OrderByDescending(row => row.Total).ThenByDescending(row => row.PreferredPoints)
                    .ThenByDescending(row => row.PreferredType);
            var best = ordered
                .ThenByDescending(row => row.Minimum)
                .ThenByDescending(row => row.Feeling).First();
            expectedSave = best.Save;
            expectedToken = ev.Token;
            Plans.Add(new
            {
                day = progression.Calendar.Day, slot = progression.Calendar.DayPart,
                token = "0x" + ev.Token.ToString("x16"), attempts,
                branches = outcomes.Select(row => new { choices = row.Choices, total = row.Total,
                    minimum = row.Minimum, feeling = row.Feeling,
                    preferred_points = row.PreferredPoints, preferred_type_matches = row.PreferredType }).ToArray(),
                selected = best.Choices, live_save_unchanged = true
            });
            return (choice, count) => choice < best.Choices.Length ? best.Choices[choice] :
                throw new InvalidOperationException("Live dialogue diverged from explored choice tree");
        }

        internal void Verify(LovePlusEventState ev, LovePlusProgressionState progression,
            ScenarioGameState state, LovePlusStoryModeState story, string boundary)
        {
            if (expectedSave == null || !boundary.EndsWith("-script", StringComparison.Ordinal)) return;
            if (ev == null || ev.Token != expectedToken || expectedSave != Save(progression, state, story))
                throw new InvalidOperationException("Live script differs from full isolated dialogue result");
            expectedSave = null;
            VerifiedPlans++;
        }

        internal void RequireAllVerified()
        {
            if (expectedSave != null || VerifiedPlans != Plans.Count)
                throw new InvalidOperationException("Incomplete live dialogue plan verification");
        }

        private static string Save(LovePlusProgressionState progression, ScenarioGameState state,
            LovePlusStoryModeState story) => LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                progression, state, 1, DateTimeOffset.UnixEpoch, storyMode: story));
    }
}
