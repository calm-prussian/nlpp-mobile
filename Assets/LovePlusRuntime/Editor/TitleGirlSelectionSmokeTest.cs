using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class TitleGirlSelectionSmokeTest
    {
        public static void RunAll()
        {
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            var native = LovePlusTitleNativeDocument.Load();
            for (var girl = 0; girl < 3; girl++)
            {
                var pools = new List<HashSet<ulong>>();
                foreach (var score in new[] { 0, 100, 200 })
                {
                    var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(
                        Path.GetFullPath("build/title-selection-test")), "fixture");
                    session.Progression.OpeningProfile.SetCharacter(girl);
                    session.Progression.Relationship((uint)girl).SetNativeCandidateScores(score, 0);
                    var selected = new HashSet<ulong>();
                    for (var attempt = 0; attempt < 30; attempt++)
                    {
                        var selection = new LovePlusTitleGirlSelection(session, girl, new DateTime(2026, 9, 29), database);
                        Require(selection.FriendMode && !selection.UsedFallback && selection.CandidateCount > 1,
                            "Original Friend boot query must produce multiple candidates.");
                        selected.Add(selection.Token);
                    }
                    Require(selected.Count > 1, "A heroine's greeting was pinned to one token.");
                    pools.Add(selected);
                }
                Require(!pools[0].SetEquals(pools[1]) && !pools[1].SetEquals(pools[2]),
                    "Different progression scores must use different original greeting pools.");
            }
            var calendarSession = new LovePlusPersistentSession(new LovePlusJsonSaveStore(
                Path.GetFullPath("build/title-selection-test")), "calendar");
            LovePlusFriendConditionPredicate Predicate(short selector, uint argument) =>
                database.Predicates.First(p => p.Selector == selector && p.Argument == argument && p.Operand == 0);
            foreach (var pair in new[] { (2, 14, 57u), (3, 14, 61u), (10, 5, 0u), (8, 17, 1u), (4, 20, 2u) })
            {
                var date = new DateTime(2026, pair.Item1, pair.Item2);
                Require(new LovePlusTitleConditionContext(calendarSession, date).Evaluate(Predicate(40, pair.Item3)),
                    "Original event date was not recognized.");
                Require(!new LovePlusTitleConditionContext(calendarSession, date.AddDays(1)).Evaluate(Predicate(40, pair.Item3)),
                    "Original event date leaked into the following day.");
            }
            for (var month = 1; month <= 12; month++)
            {
                var context = new LovePlusTitleConditionContext(calendarSession, new DateTime(2026, month, 1));
                Require(context.Evaluate(Predicate(34, (uint)(month % 12 / 3))), "Title season uses the device date.");
            }
            calendarSession.Progression.FriendMode.Complete(1);
            var elapsedPredicate = database.Predicates.First(p => p.Selector == 117 && p.Argument == 4 && p.Operand == 2);
            var anniversary = new DateTime(2026, 9, 20);
            foreach (var days in new[] { -1, 0, 3, 4, 5 })
            {
                var context = new LovePlusTitleConditionContext(calendarSession, anniversary.AddDays(days))
                { Anniversary = anniversary };
                Require(context.Evaluate(elapsedPredicate) == (days >= 4),
                    "Title relationship age must use elapsed device days, not the Friend day counter.");
            }
            var lover = new LovePlusTitleGirlSelection(calendarSession, 1, new DateTime(2026, 2, 14), database);
            Require(!lover.FriendMode, "Lover progress did not switch descriptor tables.");
            var allowed = native.descriptors.Single(d => d.story_axis == 1 && d.mode == "lover").queries
                .SelectMany(database.AllPossibleResults).Select(r => r.Token).Append(native.Fallback(1));
            Require(allowed.Contains(lover.Token), "Lover selection escaped its native table.");
            Debug.Log("LOVEPLUS_TITLE_GIRL_SELECTION_OK: score pools, random choices, calendar and mode dispatch");
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
