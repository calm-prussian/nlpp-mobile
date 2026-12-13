using System;
using System.IO;
using LovePlus.Demo;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverBirthdayAnniversaryEntrySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var folder = Path.Combine(Path.GetTempPath(), "lover-special-days-" + Guid.NewGuid().ToString("N"));
            var checks = 0;
            try
            {
                foreach (var annual in new[] { false, true })
                for (var girl = 0; girl < 3; girl++)
                for (var raw = 0; raw < 4; raw++)
                {
                    if (!LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)girl, raw)) continue;
                    for (var variant = 0; variant < 3; variant++)
                    {
                        var year = 2026 + variant;
                        var native = LovePlusTitleNativeDocument.Load().Date(year, girl).days[0];
                        var date = annual ? variant == 0 ? new DateTime(2026, 10, 30) :
                            new DateTime(year, 2, DateTime.IsLeapYear(year) ? 29 : 28) :
                            new DateTime(year, native / 100, native % 100);
                        var anchor = annual ? variant == 0 ? date.AddYears(-1) : new DateTime(2024, 2, 29) : date.AddDays(-7);
                        var store = new LovePlusJsonSaveStore(Path.Combine(folder, annual + "-" + girl + "-" + raw + "-" + year));
                        var live = new LovePlusPersistentSession(store);
                        live.StartNewGame(new LovePlusPlayerProfile("A", "B", "あ", "い", 1, 1), date.AddHours(18));
                        live.StoryMode.BeginOpening(); live.StoryMode.CompleteOpening();
                        live.Progression.Relationship((uint)girl).SetCharacterType(raw);
                        live.Progression.FriendMode.Complete(girl);
                        live.Progression.LoverMode.CompleteConfession(girl, live.Progression.Relationship((uint)girl), live.Progression.Calendar.OriginalDate);
                        live.StoryMode.CompleteFriendMode();
                        var host = new LovePlusStoryModeSession(live.Progression, live.ScenarioState, live.StoryMode, LovePlusStoryModeDemoContent.Create());
                        host.InitializeLoverHome(observedTime: date.AddHours(18));
                        live.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(live.ScenarioState);
                        var fixture = LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState, 1, DateTimeOffset.UnixEpoch, live.StoryMode);
                        fixture.progression.profile_confession_date = anchor.ToString("O");
                        store.Save(live.SlotName, fixture);
                        if (!live.TryLoad()) throw new InvalidOperationException("Special-day qualification fixture did not restore.");
                        var branch = LovePlusFriendModeNativeRules.ConditionRelationshipMode((uint)girl, raw);
                        var expected = new[] { 0x14UL, 0x0bUL, 0x01UL }[girl] << 56 |
                            (annual ? 37UL : 971UL) << 40 | (annual ? 0x140UL : 0x118UL) << 24 | (ulong)(branch + 1) << 16 | 1;
                        foreach (var delta in new[] { -1, 0, 1 })
                        foreach (var hour in new[] { 14, 15, 18, 23 })
                        foreach (var completed in new[] { false, true })
                        {
                            var now = date.AddDays(delta).AddHours(hour);
                            var state = ScenarioGameState.FromSnapshot(live.ScenarioState.CaptureSnapshot());
                            //Explicit predicate inputs; a real script writes the completion bit in graphics.
                            state.WriteBitFlag((annual ? 0x01000017u : 0x01000016u) + (uint)girl * 0x01000000u, completed ? 1u : 0u);
                            var calendar = new LovePlusLoverCalendar(live.StoryMode.Profile, live.Progression.ProfileConfessionDate, girl);
                            var weather = LovePlusLoverWeatherResolver.TryApply(state, now, calendar.ForcedSunny(now));
                            var input = new LovePlusLoverDreamProgressionInput(live.Progression, now,
                                bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                                scenarioState: state, playerProfile: live.StoryMode.Profile, weatherAvailable: weather,
                                currentDay: live.StoryMode.LoverCurrentDay, calendarEnabled: true)
                            { IsFriendContext = false, IgnoreFixedStudySessionCapacity = true, NativeClockTime = now,
                                StorageTaskPresent = true, StorageTaskError = 0 };
                            var chosen = LovePlusLoverHomeInterruptResolver.Resolve(state, now, 0x38, 0,
                                LovePlusLoverSleepEventResolver.LoadFromResources(), new LovePlusLoverDreamConditionContext(state, input).Evaluate,
                                n => (int)state.NextRandom((uint)n));
                            var shouldSelect = delta == 0 && hour >= 15 && !completed;
                            if ((chosen?.Token == expected) != shouldSelect)
                                throw new InvalidOperationException("Original special-day selection differs: annual=" + annual + " girl=" + girl +
                                    " raw=" + raw + " now=" + now + " completed=" + completed + " token=" + chosen?.Token.ToString("x16"));
                            checks++;
                        }
                    }
                }
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
            Debug.Log("LOVEPLUS_BIRTHDAY_ANNUAL_ENTRY_OK checks=" + checks + " legal-personalities=9 years=2026/2027/2028 leap-anchor=2024-02-29 full-original-refine/STAT day/hour/completion boundaries; explicit component qualifiers");
        }
    }
}
