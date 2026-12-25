using System;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class StoryModeOriginalActionSmokeTest
    {
        [MenuItem("LovePlus/Verify Story Mode Original Actions M6")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Story Mode original actions M6 passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_STORY_MODE_ORIGINAL_ACTION_M6_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        // Generate first with tools.LovePlusFriendAbilityNativeParity. The
        // fixture is test-only and deliberately never staged as game data.
        public static void RunNativeParityFromCommandLine()
        {
            try
            {
                RunAll();
                var path = Path.Combine(Application.dataPath, "..", "build",
                    "friend-ability-native-parity.json");
                var outingContract = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                    "..", "resource", "scripts", "runtime", "story_action_contract_v1.json")));
                var outingRows = (JArray)outingContract["category_02_tuple_producer"]["resolved_rows"];
                Require(outingRows.Count == 22, "complete original outing tuple domain");
                foreach (var row in outingRows)
                {
                    var action = new LovePlusScheduleAction(2, (ushort)row["variant"], (ushort)row["extra"]);
                    var definition = LovePlusCategory02ActionResolver.DefinitionFor(action);
                    var effect = row["effect"];
                    var baseValues = ((JArray)effect["packed_ability_parameters"])
                        .Select(value => LovePlusOriginalAbilityEffectResolver.DecodeFriendModeParameter((int)value));
                    Require(definition.AbilityDeltasForGrade(2).SequenceEqual(baseValues) &&
                        definition.ActionPoint == (int)effect["action_point"] &&
                        definition.FatiguePoint == (int)effect["fatigue_point"],
                        $"original outing table {action.Variant}/{action.Extra} feeds production definition");
                }
                var fixture = JsonUtility.FromJson<NativeFixture>(File.ReadAllText(path));
                Require(fixture.schema == "friend-ability-native-parity-v1" &&
                    fixture.code_sha256 == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                    "native fixture identity");
                Require(fixture.growth.Length == 256 * 21 * 4 &&
                    fixture.estimates.Length == 102 * 5 * 3 * 9 &&
                    fixture.actions.Length == 16 * 5 * 6, "complete native matrix");
                var state = new ScenarioGameState();
                var abilities = new LovePlusPlayerAbilityState(state);
                foreach (var row in fixture.growth)
                {
                    abilities.Set(0, row.current);
                    LovePlusOriginalAbilityEffectResolver.SetAbilityGrowthFlag(state, 0, 0, (row.flags & 1) != 0);
                    LovePlusOriginalAbilityEffectResolver.SetAbilityGrowthFlag(state, 0, 1, (row.flags & 2) != 0);
                    var delta = LovePlusOriginalAbilityEffectResolver.ApplyEffect(abilities, state, 0, row.effect);
                    Require(abilities.Get(0) == row.expected && delta == row.expected - row.current,
                        $"ARM growth current={row.current} effect={row.effect} flags={row.flags}: " +
                        $"Unity={abilities.Get(0)} ARM={row.expected}");
                }
                state = new ScenarioGameState();
                abilities = new LovePlusPlayerAbilityState(state);
                foreach (var row in fixture.estimates)
                {
                    var action = new LovePlusScheduleAction((byte)row.category, (ushort)row.variant, 0);
                    LovePlusOriginalAbilityEffectResolver.SetModifierCount(state, row.modifier, row.count);
                    for (var ability = 0; ability < 4; ability++)
                    {
                        abilities.Set(ability, row.current);
                        var effect = LovePlusOriginalAbilityEffectResolver.ResolveDelta(
                            row.effect, row.grade, ability, action, state);
                        LovePlusOriginalAbilityEffectResolver.ApplyEffect(abilities, state, ability, effect);
                        Require(abilities.Get(ability) == row.expected[ability],
                            $"ARM Estimate modifier={row.modifier} count={row.count} grade={row.grade} " +
                            $"effect={row.effect} category={row.category} variant={row.variant} ability={ability}: " +
                            $"Unity={abilities.Get(ability)} ARM={row.expected[ability]}");
                    }
                    LovePlusOriginalAbilityEffectResolver.SetModifierCount(state, row.modifier, 0);
                }
                var content = LovePlusStoryModeDemoContent.Create();
                var resolver = new LovePlusNormalActionResolver(content);
                foreach (var row in fixture.actions)
                {
                    var action = new LovePlusScheduleAction((byte)row.category);
                    abilities.InitializeOriginalDefaults();
                    LovePlusOriginalAbilityEffectResolver.SetModifierCount(state, row.modifier, 1);
                    // Use the public preparation path; search deterministic
                    // RNG inputs rather than bypassing the result's state API.
                    var pending = resolver.Resolve(action, state);
                    for (var attempt = 0; pending.Grade != row.grade && attempt < 2000; attempt++)
                        pending = resolver.Resolve(action, state);
                    Require(pending.Grade == row.grade, "original grade fixture is reachable");
                    var result = resolver.ApplyResolved(action, state, pending);
                    Require(result.ResultingAbilities.SequenceEqual(row.expected) &&
                        result.AbilityDeltas.SequenceEqual(row.expected.Select(value => value - 128)),
                        $"ARM production action category={row.category} grade={row.grade} modifier={row.modifier}: " +
                        $"Unity={string.Join(",", result.ResultingAbilities)} ARM={string.Join(",", row.expected)}");
                    LovePlusOriginalAbilityEffectResolver.SetModifierCount(state, row.modifier, 0);
                }
                Debug.Log($"LOVEPLUS_FRIEND_ABILITY_NATIVE_PARITY_OK growth={fixture.growth.Length} " +
                    $"estimates={fixture.estimates.Length} abilityComparisons={fixture.estimates.Length * 4} " +
                    $"productionActions={fixture.actions.Length}");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        [Serializable]
        private sealed class NativeFixture
        {
            public string schema;
            public string code_sha256;
            public GrowthCase[] growth;
            public EstimateCase[] estimates;
            public EstimateCase[] actions;
        }

        [Serializable]
        private sealed class GrowthCase
        {
            public int current, effect, flags, expected;
        }

        [Serializable]
        private sealed class EstimateCase
        {
            public int current, effect, grade, modifier, count, category, variant;
            public int[] expected;
        }

        private static void TestOutingVisitSettlement(LovePlusScheduleContent content)
        {
            // Native 36530c also marks a visit for the PRAM bounds miss.
            // Friend ability effects use the separate seeded slot index.
            // This key is portable storage, not an original flag ID or counter.
            const uint recordKey = 0xa5f60117u; // index 23 / spot 103
            var state = new ScenarioGameState();
            LovePlusSharedMapState.InitializeNewPlayer(state);
            var action = new LovePlusScheduleAction(2, 21, 4);
            var resolver = new LovePlusNormalActionResolver(content);
            var pending = resolver.Resolve(action, state);
            Require(state.ReadNativeValue(recordKey) == LovePlusFriendSpotHistoryTable.InitialRecords[23],
                "preparing an outing must preserve its initialized visit record");
            var initial = LovePlusFriendSpotHistoryTable.InitialRecords[23];
            var settled = resolver.ApplyResolved(action, state, pending, outingEffectIndex: 0);
            Require(state.ReadNativeValue(recordKey, initial) == (initial | 2u),
                "native 36530c: outing must persist its visit bit at Estimate");
            var saved = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var restored = ScenarioGameState.FromSnapshot(
                JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(saved));
            Require(restored.ReadNativeValue(recordKey) == (initial | 2u),
                "visit record survives JSON save/restore");
            resolver.ApplyResolved(action, restored, settled);
            Require(JsonConvert.SerializeObject(restored.CaptureSnapshot()) == saved,
                "already settled result cannot write twice after restore");

            var variants = LovePlusFriendSpotHistoryTable.OutingVariants;
            for (var i = 0; i < variants.Length; i++)
            {
                var extraCount = variants[i] == 21 ? 5 : variants[i] == 32 ? 4 : variants[i] == 40 ? 8 : 1;
                for (ushort extra = 0; extra < extraCount; extra++)
                {
                    state = new ScenarioGameState();
                    var index = LovePlusFriendSpotHistoryTable.OutingIndices[i];
                    var key = 0xa5f60100u + (uint)index;
                    // Nonzero upper bytes must survive the single visit-bit write.
                    state.WriteNativeValue(key, 0xabcd81u);
                    action = new LovePlusScheduleAction(2, variants[i], extra);
                    pending = resolver.Resolve(action, state);
                    Require(LovePlusFriendSpotHistory.ReadRecord(state, index) == 0xabcd81u,
                        "outing preparation preserves all three history bytes");
                    resolver.ApplyResolved(action, state, pending, outingEffectIndex: 0);
                    Require(LovePlusFriendSpotHistory.ReadRecord(state, index) == 0xabcd83u,
                        $"outing {variants[i]}/{extra} changes only visit bit");
                }
            }

            state = new ScenarioGameState();
            LovePlusSharedMapState.InitializeNewPlayer(state);
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            for (var i = 0; i < LovePlusFriendSpotHistoryTable.InitialRecords.Length; i++)
                Require(LovePlusFriendSpotHistory.ReadRecord(state, i) ==
                    LovePlusFriendSpotHistoryTable.InitialRecords[i], "original new-game map defaults");
            Require(!LovePlusFriendSpotHistory.ReadFlag(state, 103, 1),
                "a real new game has no prior visit");
            Require(JsonConvert.SerializeObject(state.CaptureSnapshot()) == before,
                "history queries neither mutate saves nor consume RNG");
            state.WriteNativeValue(recordKey, 0xabcd83u);
            foreach (var bit in new uint[] { 0, 1, 7, 256, 257 })
                Require(LovePlusFriendSpotHistory.ReadFlag(state, 103, bit), "ARM low-byte shift set bit");
            foreach (var bit in new uint[] { 2, 8, 31, 32, 255, uint.MaxValue })
                Require(!LovePlusFriendSpotHistory.ReadFlag(state, 103, bit), "ARM shift unset bit");
            Require(!LovePlusFriendSpotHistory.ReadFlag(state, 10000, 1) &&
                !LovePlusFriendSpotHistory.ReadFlag(state, uint.MaxValue, 1), "invalid spot is false");
            state.WriteNativeValue(0xa5f6016fu, 2u);
            Require(LovePlusFriendSpotHistory.ReadFlag(state, 700, 1) &&
                LovePlusFriendSpotHistory.ReadFlag(state, 1000, 1), "original index aliases retained");
            resolver.ResolveAndApply(new LovePlusScheduleAction(7), state);
            Require(LovePlusFriendSpotHistory.ReadRecord(state, 23) == 0xabcd83u &&
                LovePlusFriendSpotHistory.ReadRecord(state, 111) == 2u,
                "ordinary class does not change spot records");
        }

        internal static void RunAll()
        {
            var content = LovePlusStoryModeDemoContent.Create();
            Require(content.NormalActions.Count == 17, "original category count");
            Require(content.NormalActions.All(value =>
                    value.Status == LovePlusStoryContentStatus.Verified),
                "all action.btbl category definitions are mechanically verified");
            Require(
                content.NormalActions.Single(value => value.Action.Category == 0x02)
                    .DisplayName == "外出" &&
                content.NormalActions.Single(value => value.Action.Category == 0x03)
                    .DisplayName == "预习复习" &&
                // Original TextResource 0x0500[0x05] is 打扮 (Scd_Acticon_L_11 grooming mirror).
                content.NormalActions.Single(value => value.Action.Category == 0x05)
                    .DisplayName == "打扮" &&
                content.NormalActions.Single(value => value.Action.Category == 0x06)
                    .DisplayName == "兴趣" &&
                content.NormalActions.Single(value => value.Action.Category == 0x07)
                    .DisplayName == "理科课程" &&
                content.NormalActions.Single(value => value.Action.Category == 0x08)
                    .DisplayName == "文科课程" &&
                content.NormalActions.Single(value => value.Action.Category == 0x21)
                    .DisplayName == "特别日程",
                "localized accessibility labels retain the original icon semantics");

            TestCategory02TupleProducer(content);
            TestOutingVisitSettlement(content);

            var progression = new LovePlusProgressionState();
            // Constructor argument is global slot count, not an RNG seed.
            // Retain the original default RNG without allocating gigabytes.
            var state = new ScenarioGameState();
            var builder = new LovePlusScheduleCandidateBuilder(content);
            var dayZero = builder.Build(progression, state, 0, 1);
            Require(NormalCategories(dayZero, 0).SequenceEqual(
                    new byte[] { 3, 4, 5, 12, 2 }),
                "day kind 0 slot 0 order");
            Require(NormalCategories(dayZero, 3).SequenceEqual(
                    new byte[] { 3, 4, 5, 6, 2 }),
                "day kind 0 slot 3 order");
            var daySeven = builder.Build(progression, state, 7, 2);
            Require(NormalCategories(daySeven, 0).SequenceEqual(new byte[] { 0x20 }) &&
                    NormalCategories(daySeven, 2).SequenceEqual(new byte[] { 0x20, 0x02 }),
                "day kind 7 special rows");
            var dayTen = builder.Build(progression, state, 10, 3);
            Require(NormalCategories(dayTen, 0).SequenceEqual(new byte[] { 0x13, 0x02 }),
                "day kind 10 row");

            var schoolAction = content.NormalActions.Single(value => value.Action.Category == 0x07);
            Require(schoolAction.GradeWeights.SequenceEqual(new[] { 5, 20, 50, 20, 5 }) &&
                    schoolAction.ActionPoint == 2 && schoolAction.FatiguePoint == 1,
                "neutral grade and point tables");
            var abilities = new LovePlusPlayerAbilityState(state);
            for (var selector = 0; selector < LovePlusPlayerAbilityState.AbilityCount; selector++)
            {
                abilities.Set(selector, LovePlusPlayerAbilityState.OriginalInitialValue);
            }
            var result = new LovePlusNormalActionResolver(content).ResolveAndApply(
                new LovePlusScheduleAction(0x07), state);
            var expectedDeltas = new[]
            {
                new[] { -4, 1, 0, 1 },
                new[] { -4, 2, 0, 1 },
                new[] { -4, 3, 0, 2 },
                new[] { -4, 3, 0, 2 },
                new[] { -4, 4, 0, 3 }
            };
            Require(result.AbilityDeltas.SequenceEqual(expectedDeltas[result.Grade]),
                "packed Friend parameters, grade, effect range and growth curve apply in order");
            Require(state.ReadNativeValue(LovePlusNativeStateKeys.StoryActionPoint) == 2 &&
                    state.ReadNativeValue(LovePlusNativeStateKeys.StoryFatiguePoint) == 1,
                "action and fatigue points share persisted ScenarioGameState");

            var category02 = new LovePlusScheduleAction(0x02, 7, 0);
            LovePlusOriginalAbilityEffectResolver.SetModifierCount(state, 0, 1);
            Require(
                LovePlusOriginalAbilityEffectResolver.DecodeFriendModeParameter(-776) == -4 &&
                LovePlusOriginalAbilityEffectResolver.DecodeFriendModeParameter(3880) == 15 &&
                LovePlusOriginalAbilityEffectResolver.ResolveDelta(
                    -24, 4, 0, category02, state) == -12 &&
                LovePlusOriginalAbilityEffectResolver.ResolveDelta(
                    120, 2, 2, category02, state) == 180,
                "Friend PRAM decoding and native modifier directions preserve the effect range");
            LovePlusOriginalAbilityEffectResolver.SetModifierCount(state, 96, 1);
            Require(
                LovePlusOriginalAbilityEffectResolver.ResolveModifierFactor(
                    state, 0, category02, true) == 1f &&
                LovePlusOriginalAbilityEffectResolver.ResolveModifierFactor(
                    state, 0, new LovePlusScheduleAction(0x02, 28, 0), true) == 2f,
                "native modifier 96 keeps its category-02 variant filter");
        }

        private static void TestCategory02TupleProducer(LovePlusScheduleContent content)
        {
            var state = new ScenarioGameState();
            var seen = new System.Collections.Generic.HashSet<ushort>();
            for (var index = 0; index < 2048; index++)
            {
                var action = LovePlusCategory02ActionResolver.Resolve(state);
                seen.Add(action.Variant);
                var expectedExtraCount = action.Variant == 21
                    ? 5
                    : action.Variant == 32
                        ? 4
                        : action.Variant == 40
                            ? 8
                            : 1;
                Require(action.Category == 0x02 && action.Extra < expectedExtraCount,
                    "category 0x02 tuple stays inside the native producer domain");
                LovePlusCategory02ActionResolver.DefinitionFor(action);
            }
            Require(seen.SetEquals(new ushort[] { 7, 11, 21, 22, 23, 32, 39, 40 }),
                "category 0x02 reaches all eight native variants");

            var variant32 = LovePlusCategory02ActionResolver.DefinitionFor(
                new LovePlusScheduleAction(0x02, 32, 3));
            Require(variant32.DisplayName == "外出" &&
                    variant32.ActionPoint == 3 && variant32.FatiguePoint == 2 &&
                    variant32.AbilityDeltasForGrade(2).SequenceEqual(
                        new[] { 15, 0, -4, 0 }),
                "category 0x02 variant 32 reads the exact action.btbl record");
            var tableMiss = LovePlusCategory02ActionResolver.DefinitionFor(
                new LovePlusScheduleAction(0x02, 21, 4));
            Require(tableMiss.ActionPoint == 0 && tableMiss.FatiguePoint == 0 &&
                    tableMiss.AbilityDeltasForGrade(2).All(value => value == 0),
                "native variant 21 extra 4 preserves the action.btbl bounds-miss path");

            var progression = new LovePlusProgressionState();
            var story = new LovePlusStoryModeState(new LovePlusPlayerProfile(
                "测试", "主人公", "てすと", "しゅじんこう", 7, 22));
            var session = new LovePlusStoryModeSession(
                progression, state, story, content, null);
            session.BeginOpening();
            var schedule = session.CompleteOpeningAndBuildSchedule(0);
            for (var slot = 0; slot < LovePlusCalendarState.OriginalDayPartCount; slot++)
            {
                var category02 = schedule.Slots[slot].Candidates.ToList().FindIndex(value =>
                    value.Source == LovePlusScheduleCandidateSource.Normal &&
                    value.Action.Category == 0x02);
                session.CommitCandidate(slot, category02);
                Require(schedule.Slots[slot].CommittedCandidate.Action.Variant != 0,
                    "category 0x02 tuple resolves at schedule commit time");
            }
            new LovePlusPlayerAbilityState(state).InitializeNewGame();
            session.ConfirmSchedule();
            var expectedAxes = new[] { 0, 1, 1, 0 }; // ARM birthday7/22 day0 draws [0,1,5,8].
            var gradeEffects = new[] { 5, 7, 10, 12, 15 };
            for (var slot = 0; slot < 4; slot++)
            {
                var execution = session.ExecuteNextSlot();
                Require(execution.NormalResult != null, "outing remains a normal result");
                var settled = session.SettleNormalResult();
                var expected = new int[4];
                expected[expectedAxes[slot]] = gradeEffects[settled.Grade];
                Require(settled.AbilityDeltas.SequenceEqual(expected),
                    $"Friend outing slot {slot} uses the seeded axis in actual session settlement");
                var savedState = JsonConvert.SerializeObject(state.CaptureSnapshot());
                session.SettleNormalResult();
                Require(savedState == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                    "reopening an already settled outing does not apply effects twice");
                session.AcknowledgeNormalResult();
            }
        }

        private static byte[] NormalCategories(LovePlusDaySchedule schedule, int slot) =>
            schedule.Slots[slot].Candidates
                .Where(value => value.Source == LovePlusScheduleCandidateSource.Normal)
                .Select(value => value.Action.Category)
                .ToArray();

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Story Mode original action M6 smoke failed: " + label);
            }
        }
    }
}
