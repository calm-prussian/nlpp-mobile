using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Original Title calendar components and real persisted
    ///Profile/Confession input adapters. No player files or device clock changes.</summary>
    public static class TitleFeb29ConditionSmokeTest
    {
        private sealed class Document
        {
            public string schema, codeSha256;
            public NativePoint[] events;
            public NativeRow[] cases;
        }
        private sealed class NativePoint
        { public int year, query; public int[] parts; public long nativeMilliseconds; }
        private sealed class NativeRow
        { public string date; public short selector, operand; public uint argument, auxiliary; public int result; }
        private static readonly ConstructorInfo PredicateConstructor = typeof(LovePlusFriendConditionPredicate)
            .GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null,
                new[] { typeof(ushort), typeof(short), typeof(short), typeof(uint), typeof(uint) }, null);

        private static LovePlusFriendConditionPredicate Predicate(short selector, uint arg, uint aux, short op) =>
            (LovePlusFriendConditionPredicate)PredicateConstructor.Invoke(new object[] { (ushort)0, selector, op, arg, aux });

        public static void RunRelatedFromCommandLine()
        {
            RunFromCommandLine();
            TitleGirlSelectionSmokeTest.RunAll();
            TitleNativeFlowSmokeTest.RunAll();
            TitleLoverCoordinateSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_TITLE_FEB29_RELATED_OK suites=4");
        }

        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var golden = JsonConvert.DeserializeObject<Document>(File.ReadAllText(Path.Combine(root, "tools/data/title_feb29_native.json")));
            Require(golden?.schema == "loveplus-title-feb29-native-boundary-v1" && golden.events?.Length == 14 &&
                golden.cases?.Length == 280 && PredicateConstructor != null, "Invalid original Title leap-date golden.");
            using (var stream = File.OpenRead(Path.Combine(root, "extracted/partition0/exefs/code.bin")))
            using (var hash = SHA256.Create())
                Require(BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() == golden.codeSha256,
                    "Original code.bin does not match the Title native input.");
            var folder = Path.Combine(Path.GetTempPath(), "loveplus-title-leap-" + Guid.NewGuid().ToString("N"));
            var observed = new List<object>();
            var scalarChecks = 0; var ownerChecks = 0; var fullSelections = 0;
            try
            {
                for (var girl = 0; girl < 3; girl++)
                for (var raw = 0; raw < 4; raw++)
                {
                    if (!LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)girl, raw)) continue;
                    var session = CreateFixture(Path.Combine(folder, "both-" + girl + "-" + raw), girl, raw, 2, 29, new DateTime(2024, 2, 29));
                    var before = Fingerprint(session);
                    Require(session.StoryMode.Profile.BirthMonth == 2 && session.StoryMode.Profile.BirthDay == 29 &&
                        session.Progression.ProfileConfessionDate == new DateTime(2024, 2, 29),
                        "Real persisted Profile/ConfessionDate were not bound.");
                    foreach (var row in golden.cases)
                    {
                        var now = DateTime.ParseExact(row.date, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddHours(18).AddMinutes(37);
                        var context = new LovePlusTitleConditionContext(session, now);
                        Require(context.Anniversary == session.Progression.ProfileConfessionDate,
                            "Title adapter replaced the persisted relationship date.");
                        var actual = context.Evaluate(Predicate(row.selector, row.argument, row.auxiliary, row.operand));
                        Require(actual == (row.result != 0), "Original Title predicate differs: girl=" + girl + " raw=" + raw +
                            " date=" + row.date + " selector=" + row.selector + " arg=" + row.argument);
                        scalarChecks++;
                    }
                    foreach (var point in golden.events)
                    {
                        var now = new DateTime(point.parts[0], point.parts[1], point.parts[2]);
                        Require(now.Year == point.year && new LovePlusTitleConditionContext(session, now)
                            .Evaluate(Predicate(40, point.query == 74 ? 3u : 4u, 0, 0)),
                            "Title adapter did not match the actual native target-year date.");
                        ownerChecks++;
                    }
                    Require(before == Fingerprint(session), "Scalar Title conditions mutated Profile/state/RNG.");
                    session.Save(); Require(session.TryLoad() && before == Fingerprint(session),
                        "Title scalar checks or save/readback changed persisted owners.");
                    observed.Add(new { girl, raw, scalarCases = golden.cases.Length, nativeYearPoints = golden.events.Length,
                        restoredProfile = new { session.StoryMode.Profile.BirthMonth, session.StoryMode.Profile.BirthDay },
                        restoredAnniversary = session.Progression.ProfileConfessionDate });

                    //Different Profile initial fixtures separate the birthday and
                    //anniversary pools. No selected token, result or bit injected.
                    foreach (var birthday in new[] { true, false })
                    {
                        var sample = CreateFixture(Path.Combine(folder, "selection-" + girl + "-" + raw + "-" + birthday),
                            girl, raw, birthday ? 2 : 1, birthday ? 29 : 1,
                            birthday ? new DateTime(2024, 1, 1) : new DateTime(2024, 2, 29));
                        var branch = LovePlusFriendModeNativeRules.ConditionRelationshipMode((uint)girl, raw);
                        foreach (var point in golden.events.Where(value => value.query == 74 &&
                            (value.year == 2027 || value.year == 2028 || value.year == 2100)))
                        {
                            var now = new DateTime(point.parts[0], point.parts[1], point.parts[2]);
                            var selected = new LovePlusTitleGirlSelection(sample, girl, now);
                            var expected = new[] { 0x14UL, 0x0bUL, 0x01UL }[girl] << 56 | 113UL << 40 |
                                (birthday ? 3UL : 9UL) << 24 | (ulong)(branch + 1) << 16;
                            Require(!selected.FriendMode && !selected.UsedFallback && selected.Token == expected,
                                "Full original Title044/113 selected a different leap-date root: girl=" + girl + " raw=" + raw +
                                " birthday=" + birthday + " year=" + now.Year + " token=" + selected.Token.ToString("x16"));
                            fullSelections++;
                        }
                    }
                }
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
            var output = Path.Combine(root, "build/lover-title-feb29-20261102/result.json");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            File.WriteAllText(output, JsonConvert.SerializeObject(new
            {
                schema = "loveplus-title-feb29-csharp-result-v1", passed = true,
                golden.codeSha256, scalarChecks, ownerChecks, fullSelections, observed,
                scope = "Nine legal personalities; original280 date-predicate rows and14 target-year points; actual persisted Profile/ConfessionDate binding and54 complete044/113 selections. Initial postconfession owners explicitly created by QA, not natural acquisition or Title VM/appearance/device playback."
            }, Formatting.Indented));
            Debug.Log("LOVEPLUS_TITLE_FEB29_OK nativeRows=280 nativePoints=14 scalar=" + scalarChecks +
                " owner=" + ownerChecks + " fullSelections=" + fullSelections + " legalPersonalities=9 " + output);
        }

        private static LovePlusPersistentSession CreateFixture(string folder, int girl, int raw, int birthMonth, int birthDay, DateTime anchor)
        {
            var store = new LovePlusJsonSaveStore(folder);
            var sample = new LovePlusPersistentSession(store);
            sample.StartNewGame(new LovePlusPlayerProfile("A", "B", "あ", "い", birthMonth, birthDay), anchor.AddHours(18));
            sample.StoryMode.BeginOpening(); sample.StoryMode.CompleteOpening();
            sample.Progression.OpeningProfile.SetCharacter(girl);
            sample.Progression.Relationship((uint)girl).SetCharacterType(raw);
            sample.Progression.FriendMode.Complete(girl);
            sample.Progression.LoverMode.CompleteConfession(girl, sample.Progression.Relationship((uint)girl), sample.Progression.Calendar.OriginalDate);
            sample.StoryMode.CompleteFriendMode();
            var fixture = LovePlusSaveCodec.Capture(sample.Progression, sample.ScenarioState, 1, DateTimeOffset.UnixEpoch, sample.StoryMode);
            //Declared initial Profile+38 date, not a birthday result/seen flag.
            fixture.progression.profile_confession_date = anchor.ToString("O");
            store.Save(sample.SlotName, fixture);
            Require(sample.TryLoad(), "Isolated Title fixture did not restore.");
            return sample;
        }
        private static string Fingerprint(LovePlusPersistentSession sample) =>
            JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(sample.Progression, sample.ScenarioState,
                1, DateTimeOffset.UnixEpoch, sample.StoryMode));
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
