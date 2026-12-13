using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverCookingInitializationSmokeTest
    {
        private const string OriginalHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private const uint SkillFirst = 0x04000137;
        private static readonly DateTime CodaTime = new DateTime(2026, 10, 15, 13, 14, 15);
        private static int checks, originalDirectCases, originalCodaCases, hostCases, saves;

        public static void RunFromCommandLine()
        {
            Run();
            Debug.Log("LOVEPLUS_LOVER_COOKING_INITIALIZATION_OK");
        }

        public static void Run()
        {
            checks = originalDirectCases = originalCodaCases = hostCases = saves = 0;
            var root = Directory.GetCurrentDirectory();
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root,
                "tools/data/lover_cooking_initialization_native.json")));
            Need((string)proof["code_sha256"] == OriginalHash, "Unverified cooking initialization evidence.");
            DirectOriginalCases(proof);
            IndependentBanks(proof);
            OrdinaryCodaCases(proof);
            SpecialEndingCases(proof);
            OldSaveAndHomeCases(proof);
            CancelCheckpointCases(proof, root);
            var output = Path.Combine(root, "build/food-progression-command-completion-20261115");
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "cooking-initialization-unity-smoke.json"),
                JsonConvert.SerializeObject(new
                {
                    code_sha256 = OriginalHash, original_direct_components_consumed = originalDirectCases,
                    original_coda_components_consumed = originalCodaCases,
                    unity_host_components = hostCases, unity_save_roundtrips = saves, assertions = checks,
                    scope = "Unity state/SaveCodec and public CompleteScheduledEvent/abort/checkpoint fixtures; " +
                        "controlled acceptance flags, not a natural gameplay, UI or device run. " +
                        "Original ARM 19/3/8 evidence is consumed, not rerun by this smoke."
                }, Formatting.Indented));
        }

        private static void DirectOriginalCases(JObject proof)
        {
            var last = new Dictionary<uint, ScenarioGameState>();
            foreach (var row in proof["direct_cases"])
            {
                var girl = (uint)row["girl"];
                var repeated = row["initial_pattern"].Type == JTokenType.String;
                var state = repeated ? last[girl] : FullBankState(proof, row["initial_pattern"]);
                var expected = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                foreach (var delta in row["delta"])
                    if ((string)delta["kind"] == "bit") expected.WriteBitFlag((uint)delta["flag"], (uint)delta["after"]);
                    else expected.WriteU8Flag((uint)delta["flag"], (uint)delta["after"]);
                Need(LovePlusLoverCookingInitialization.ApplyAcceptedCoda(state, state, girl) == (girl < 3),
                    "Initializer valid/full-u32 girl boundary differs from original263be8.");
                Need(StateJson(state) == StateJson(expected),
                    "Original263be8 full-bank delta, preexisting bits, unrelated bytes or RNG differs: " + row["girl"] + "/" + row["initial_pattern"]);
                Need(ReadSkills(state).SequenceEqual(row["skills"].Values<uint>()), "Original five absolute skill values differ.");
                last[girl] = state;
                originalDirectCases++;
            }
            Need(originalDirectCases == 19, "Cooking evidence lost a direct preservation/boundary case.");
            foreach (var state in last.Where(pair => pair.Key < 3).Select(pair => pair.Value))
            {
                var snapshot = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                Need(StateJson(snapshot) == StateJson(state), "Initialized food banks changed on snapshot restoration.");
                // Original native U8 writer clears this unrelated byte; normalize
                // it explicitly instead of attributing that behavior to263be8.
                state.WriteU8Flag(0x04000820, 0);
                var restored = RoundTrip(new LovePlusProgressionState(), state, null);
                Need(StateJson(restored.ScenarioState) == StateJson(state), "Initialized full banks changed in the portable SaveCodec.");
            }
        }

        private static ScenarioGameState FullBankState(JObject proof, JToken pattern)
        {
            var state = new ScenarioGameState();
            var varying = pattern.Type == JTokenType.Null;
            var fixedByte = varying ? 0 : (int)pattern;
            var bankIndex = 0;
            foreach (var bank in proof["bit_banks"])
            {
                var first = (uint)bank[0]; var count = (int)bank[1];
                for (var index = 0; index < count; index++)
                {
                    var value = varying ? ((index / 8 * 37 + bankIndex * 19 + 0xa5) & 255) : fixedByte;
                    state.WriteBitFlag(first + (uint)index, (uint)((value >> (index % 8)) & 1));
                }
                bankIndex++;
            }
            bankIndex = 0;
            foreach (var bank in proof["u8_banks"])
            {
                var first = (uint)bank[0]; var count = (int)bank[1];
                for (var index = 0; index < count; index++)
                    state.WriteU8Flag(first + (uint)index,
                        (uint)(varying ? ((index * 37 + bankIndex * 19 + 17) & 255) : fixedByte));
                bankIndex++;
            }
            state.WriteNativeValue(0xabcf1234, 0x87654321);
            state.PushEncounterLog(2);
            return state;
        }

        private static void IndependentBanks(JObject proof)
        {
            for (var girl = 0u; girl < 3; girl++)
            {
                var bits = FullBankState(proof, JValue.CreateNull());
                var bytes = ScenarioGameState.FromSnapshot(bits.CaptureSnapshot());
                var expectedBits = ScenarioGameState.FromSnapshot(bits.CaptureSnapshot());
                var expectedBytes = ScenarioGameState.FromSnapshot(bytes.CaptureSnapshot());
                foreach (var flag in proof["initial"][(int)girl]["recipe_flags"].Values<uint>())
                    expectedBits.WriteBitFlag(flag, 1);
                var skill = proof["initial"][(int)girl]["skill_values"].Values<uint>().ToArray();
                for (var axis = 0; axis < 5; axis++) expectedBytes.WriteU8Flag(SkillFirst + (uint)axis, skill[axis]);
                Need(LovePlusLoverCookingInitialization.ApplyAcceptedCoda(bits, bytes, girl), "Separate Bit/U8 owners were rejected.");
                Need(StateJson(bits) == StateJson(expectedBits) && StateJson(bytes) == StateJson(expectedBytes),
                    "Cooking initialization mixed the actual Bit and U8 owners.");
                var before = StateJson(bits);
                Need(!LovePlusLoverCookingInitialization.ApplyAcceptedCoda(bits, null, girl) &&
                    !LovePlusLoverCookingInitialization.ApplyAcceptedCoda(null, bits, girl) &&
                    before == StateJson(bits), "Missing actual bank partially initialized cooking.");
            }
        }

        private static void OrdinaryCodaCases(JObject proof)
        {
            foreach (var row in proof["coda"]["cases"])
            {
                var accepted = (bool)row["accepted"];
                var girl = (int)row["girl"];
                var progression = EndingProgression(girl);
                var state = SparseFoodState(proof);
                SetCodaInput(state, proof, row);
                var before = FoodJson(state, proof);
                // HeroineIndex deliberately differs: the real acceptance flags
                // choose the initializer girl, not the pending event display.
                var story = Boundary(false, girl < 0 ? 0 : (girl + 1) % 3);
                var host = Host(progression, state, story);
                host.CurrentNativeTime = () => CodaTime;
                host.CompleteScheduledEvent();
                Need(ReadSkills(state).SequenceEqual(row["skills"].Values<uint>()),
                    "Public ordinary coda did not reproduce original accepted/refused skills.");
                if (accepted)
                {
                    Need(progression.ProfileGirl == (uint)girl && progression.ProfileConfessionDate == CodaTime,
                        "Cooking coda used the displayed girl or a different profile clock.");
                    AssertInitialRecipes(state, proof, girl);
                    var loaded = RoundTrip(progression, state, story);
                    Need(FoodJson(loaded.ScenarioState, proof) == FoodJson(state, proof), "Accepted-coda food state was not saved.");
                }
                else
                {
                    Need(FoodJson(state, proof) == before && !progression.ProfileConfessionDate.HasValue,
                        "Refused/absent ordinary coda fabricated food or profile history.");
                }
                originalCodaCases++;
                hostCases++;
            }
            Need(originalCodaCases == 8, "Cooking coda evidence lost a controlled case.");
        }

        private static void SpecialEndingCases(JObject proof)
        {
            for (var girl = 0; girl < 3; girl++)
            {
                var progression = EndingProgression(girl);
                var state = SparseFoodState(proof);
                state.WriteBitFlag((uint)proof["coda"]["accepted_flags"][girl * 3], 1);
                var before = FoodJson(state, proof);
                var host = Host(progression, state, Boundary(true, girl));
                host.CurrentNativeTime = () => CodaTime;
                host.CompleteScheduledEvent();
                Need(FoodJson(state, proof) == before && !progression.ProfileConfessionDate.HasValue,
                    "Special Type2/Subtype22 ending incorrectly ran ordinary cooking initialization.");
                hostCases++;
            }
        }

        private static void OldSaveAndHomeCases(JObject proof)
        {
            for (var girl = 0; girl < 3; girl++)
            foreach (var explicitZero in new[] { false, true })
            {
                var progression = EndingProgression(girl);
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                var state = new ScenarioGameState();
                if (explicitZero)
                {
                    for (var axis = 0u; axis < 5; axis++) state.WriteU8Flag(SkillFirst + axis, 0);
                    foreach (var flag in RecipeFlags(proof)) state.WriteBitFlag(flag, 0);
                }
                // A leftover accepted mail flag must not turn loading/Home into
                // replaying the ordinary accepted event's one-time side effects.
                state.WriteBitFlag((uint)proof["coda"]["accepted_flags"][girl * 3], 1);
                var story = Planning(); story.CompleteFriendMode();
                var before = FoodJson(state, proof);
                var loaded = RoundTrip(progression, state, story);
                Need(FoodJson(loaded.ScenarioState, proof) == before, "Old-save restoration backfilled cooking history.");
                var host = Host(loaded.Progression, loaded.ScenarioState, loaded.StoryMode);
                host.InitializeLoverHome(observedTime: CodaTime);
                host.EnterLoverHome();
                Need(FoodJson(loaded.ScenarioState, proof) == before, "Home entry inferred cooking defaults from missing/zero fields.");
                for (var axis = 0u; axis < 5; axis++)
                    Need(loaded.ScenarioState.TryReadU8Flag(SkillFirst + axis, out _) == explicitZero,
                        "Old unknown and explicitly zero cooking skills were conflated.");
                hostCases++;
            }
        }

        private static void CancelCheckpointCases(JObject proof, string root)
        {
            for (var girl = 0; girl < 3; girl++)
            {
                var directory = Path.Combine(root, "build/food-progression-command-completion-20261115",
                    "cooking-cancel-" + Guid.NewGuid().ToString("N"));
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory),
                    localNowProvider: () => CodaTime);
                // Narrow fixture setup of existing roots; production completion,
                // abort, checkpoint save/restore and rollback remain public APIs.
                SetRoot(persistent, "Progression", new LovePlusProgressionState());
                SetRoot(persistent, "ScenarioState", SparseFoodState(proof));
                SetRoot(persistent, "StoryMode", Boundary(false, girl));
                var before = FoodJson(persistent.ScenarioState, proof);
                persistent.BeginScheduledEventCheckpoint();
                persistent.ScenarioState.WriteBitFlag((uint)proof["coda"]["accepted_flags"][girl * 3], 1);
                persistent.Progression.FriendMode.RequestEnding((uint)girl);
                persistent.Progression.FriendMode.Complete(girl);
                var host = Host(persistent.Progression, persistent.ScenarioState, persistent.StoryMode);
                host.AbortScheduledEvent("Controlled cancellation before ordinary coda");
                var pending = persistent.Save(DateTimeOffset.UnixEpoch);
                var pendingRead = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(pending)));
                Need(FoodJson(pendingRead.ScenarioState, proof) == before &&
                    !pendingRead.Progression.ProfileConfessionDate.HasValue,
                    "Cancelled pending checkpoint published food initialization or profile history.");
                var disk = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), localNowProvider: () => CodaTime);
                Need(disk.TryLoad() && disk.HasScheduledEventCheckpoint &&
                    FoodJson(disk.ScenarioState, proof) == before && !disk.Progression.ProfileConfessionDate.HasValue,
                    "Real checkpoint disk reload published a cancelled acceptance.");
                Need(persistent.RollbackScheduledEventCheckpoint() && !persistent.HasScheduledEventCheckpoint,
                    "Cancelled scheduled-script checkpoint could not roll back.");
                Need(FoodJson(persistent.ScenarioState, proof) == before &&
                    !persistent.Progression.ProfileConfessionDate.HasValue &&
                    !persistent.Progression.LoverMode.HasNativeRecord,
                    "Cancellation retained accepted-coda or relationship side effects.");
                hostCases++;
            }
        }

        private static ScenarioGameState SparseFoodState(JObject proof)
        {
            var state = new ScenarioGameState();
            foreach (var flag in RecipeFlags(proof)) state.WriteBitFlag(flag, 0);
            state.WriteBitFlag(0x04000050, 1); //unlisted old recipe remains owned
            for (var axis = 0u; axis < 5; axis++) state.WriteU8Flag(SkillFirst + axis, 77);
            foreach (var flag in new uint[] { SkillFirst - 1, SkillFirst + 5, 0x0400020a, 0x0400022f, 0x04000230 })
                state.WriteU8Flag(flag, 23);
            return state;
        }

        private static void SetCodaInput(ScenarioGameState state, JObject proof, JToken row)
        {
            if (row["accepted_flag"].Type == JTokenType.Null) return;
            var flag = (uint)row["accepted_flag"];
            state.WriteBitFlag(flag, 1);
            if ((bool)row["refusal"])
            {
                var index = Array.IndexOf(proof["coda"]["accepted_flags"].Values<uint>().ToArray(), flag);
                state.WriteBitFlag((uint)proof["coda"]["refusal_flags"][index / 3], 1);
            }
        }

        private static void AssertInitialRecipes(ScenarioGameState state, JObject proof, int girl)
        {
            var expected = new HashSet<uint>(proof["initial"][girl]["recipe_flags"].Values<uint>());
            foreach (var flag in RecipeFlags(proof))
                Need(state.ReadBitFlag(flag) == (expected.Contains(flag) ? 1u : 0u), "Ordinary coda recipe selection differs from263be8.");
            Need(state.ReadBitFlag(0x04000050) == 1, "Ordinary coda cleared an existing unlisted recipe.");
        }

        private static IEnumerable<uint> RecipeFlags(JObject proof) =>
            proof["initial"].SelectMany(row => row["recipe_flags"].Values<uint>()).Distinct();
        private static uint[] ReadSkills(ScenarioGameState state) =>
            Enumerable.Range(0, 5).Select(axis => state.ReadU8Flag(SkillFirst + (uint)axis)).ToArray();
        private static string StateJson(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
        private static string FoodJson(ScenarioGameState state, JObject proof)
        {
            var keys = new HashSet<uint>(RecipeFlags(proof)) { 0x04000050 };
            var bytes = new HashSet<uint>(Enumerable.Range(0, 5).Select(axis => SkillFirst + (uint)axis))
                { SkillFirst - 1, SkillFirst + 5, 0x0400020a, 0x0400022f, 0x04000230 };
            return JsonConvert.SerializeObject(new
            {
                bits = state.SnapshotBitFlags().Where(pair => keys.Contains(pair.Key)).OrderBy(pair => pair.Key),
                u8 = state.SnapshotU8Flags().Where(pair => bytes.Contains(pair.Key)).OrderBy(pair => pair.Key)
            });
        }

        private static LovePlusLoadedSave RoundTrip(LovePlusProgressionState progression, ScenarioGameState state,
            LovePlusStoryModeState story)
        {
            var json = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch, story));
            var output = Path.Combine(Directory.GetCurrentDirectory(), "build/food-progression-command-completion-20261115");
            Directory.CreateDirectory(output);
            var file = Path.Combine(output, "cooking-save-roundtrip.json");
            File.WriteAllText(file, json);
            saves++;
            return LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(file)));
        }
        private static LovePlusProgressionState EndingProgression(int girl)
        {
            var progression = new LovePlusProgressionState();
            progression.FriendMode.RequestEnding(girl < 0 ? uint.MaxValue : (uint)girl);
            progression.FriendMode.Complete(girl);
            return progression;
        }
        private static LovePlusStoryModeState Planning()
        {
            var story = new LovePlusStoryModeState(); story.BeginOpening(); story.CompleteOpening(); return story;
        }
        private static LovePlusStoryModeState Boundary(bool special, int girl)
        {
            var story = Planning();
            story.BeginDayBoundaryEvent(new LovePlusEventState((byte)(special ? 2 : 3),
                (byte)(special ? 0x22 : 0), 0x10000a0000000000ul, girl));
            return story;
        }
        private static LovePlusStoryModeSession Host(LovePlusProgressionState progression, ScenarioGameState state,
            LovePlusStoryModeState story) => new LovePlusStoryModeSession(progression, state, story,
                LovePlusStoryModeDemoContent.Create(), originalEvents: null);
        private static void SetRoot(LovePlusPersistentSession session, string name, object value)
        {
            var property = typeof(LovePlusPersistentSession).GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
            if (property?.SetMethod == null) throw new MissingMemberException("Persistent fixture root " + name);
            property.SetValue(session, value);
        }
        private static void Need(bool value, string message)
        {
            checks++;
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
