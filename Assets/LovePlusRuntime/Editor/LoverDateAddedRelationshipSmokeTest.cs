using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateAddedRelationshipSmokeTest
    {
        private const string CodeHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";

        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_DATE_ADDED_RELATIONSHIP_OK checks=" +
            RunChecks(Path.GetFullPath(Path.Combine(Application.dataPath, ".."))));

        public static int RunChecks(string root, string originalReviewRoot = null)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_spot_taste_native.json")));
            Need((string)proof["code_sha256"] == CodeHash, "Original spot-preference source changed.");
            var progression = Friends();
            var date = new LovePlusLoverDateScriptState();
            var context = new LovePlusLoverDateRelationshipContext(Lover(0, 0), date, 0, progression.Relationship);
            var commands = new NativeCommandRegistry();
            context.Configure(commands);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            var owners = new LovePlusLoverModeState[3, 4];
            for (var girl = 0; girl < 3; girl++)
                for (var character = 0; character < 4; character++) owners[girl, character] = Lover(girl, character);
            var checks = 0;
            foreach (var row in proof["preferences"])
            {
                var girl = (uint)row["girl"];
                context.BindSpotRelationship(new LovePlusLoverDateRelationshipContext.SpotRelationshipInputs
                {
                    ContextPresent = true, Relationship = () => owners[girl, (int)row["character"]],
                    Friends = progression.Relationship
                });
                Need(Execute(runtime, Call(175, unchecked((uint)(int)row["spot"]), girl)) ==
                    ((uint)row["result"] == 0 ? 0u : 1u), "Original175 boolean preference differs: " + row);
                checks++;
            }
            checks += VerifyObservedPointers(context, runtime, progression);
            if (originalReviewRoot != null)
                checks += VerifyOriginalReview(Path.IsPathRooted(originalReviewRoot) ? originalReviewRoot :
                    Path.Combine(root, originalReviewRoot), context, runtime, date, progression);
            return checks;
        }

        private static int VerifyObservedPointers(LovePlusLoverDateRelationshipContext context,
            ScenarioRuntime runtime, LovePlusProgressionState friends)
        {
            var input = new LovePlusLoverDateRelationshipContext.SpotRelationshipInputs();
            context.BindSpotRelationship(input);
            Reject(() => context.LikesSpot(0, 9999), "Unknown Context was treated as original NULL.");
            Need(!context.LikesSpot(3, 9999), "Invalid girl read an unused unknown Context.");
            input.ContextPresent = false;
            context.BindSpotRelationship(input);
            Need(Execute(runtime, Call(175, 203, 0)) == 0 && Execute(runtime, Call(175, 9999, 0)) == 1,
                "Observed NULL Context did not use original personality0.");
            input.ContextPresent = true;
            context.BindSpotRelationship(input);
            Reject(() => context.LikesSpot(0, 9999), "Unknown Relationship was treated as original NULL.");
            input.Relationship = () => null;
            context.BindSpotRelationship(input);
            Need(Execute(runtime, Call(175, 203, 0)) == 0 && Execute(runtime, Call(175, 9999, 0)) == 1,
                "Observed NULL Relationship did not use original personality0.");

            //The global Relationship still has Friend rows before a retained
            //Lover exists. HasNativeRecord=false does not mean a NULL owner.
            var ordinary = new LovePlusLoverModeState();
            input.Relationship = () => ordinary;
            context.BindSpotRelationship(input);
            Reject(() => context.LikesSpot(0, 203), "Unknown Friend record was treated as original NULL.");
            input.Friends = _ => null;
            context.BindSpotRelationship(input);
            Need(Execute(runtime, Call(175, 203, 0)) == 0, "Observed NULL Friend record did not use personality0.");
            input.Friends = friends.Relationship;
            context.BindSpotRelationship(input);
            Need(Execute(runtime, Call(175, 203, 0)) == 1, "Present Friend owner was mistaken for missing Relationship.");
            var retained = Lover(0, 0);
            input.Relationship = () => retained;
            context.BindSpotRelationship(input);
            Need(Execute(runtime, Call(175, 203, 0)) == 0, "Mode2 did not select the matching Lover.");
            retained.SuspendForFriendReplay();
            Need(Execute(runtime, Call(175, 203, 0)) == 1, "Mode3 did not select the matching Friend.");
            var unknown = Lover(0, 0).CaptureSnapshot(); unknown.shared.character_type = null;
            var unknownLover = LovePlusLoverModeState.FromSnapshot(unknown);
            input.Relationship = () => unknownLover;
            context.BindSpotRelationship(input);
            Reject(() => context.LikesSpot(0, 9999), "Unknown Lover personality was invented.");
            Need(Execute(runtime, Call(175)) == 0 && Execute(runtime, Call(175, 203)) == 0 &&
                Execute(runtime, Call(175, 99, 203, 0)) == 0 && Execute(runtime, Call(175, 203, uint.MaxValue)) == 0,
                "Wrong arity or full-word invalid girl read an unused unknown personality.");
            return 12;
        }

        private static int VerifyOriginalReview(string proofRoot, LovePlusLoverDateRelationshipContext context,
            ScenarioRuntime runtime, LovePlusLoverDateScriptState date, LovePlusProgressionState progression)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(proofRoot, "abi-taste.json")));
            Need((string)proof["code_sha256"] == CodeHash, "Original175 review source changed.");
            var absent = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
            var owners = new LovePlusLoverModeState[4, 2];
            for (var active = 0; active < 2; active++)
            {
                //Managed pre-Lover mode0 and the original's ordinary mode1
                //both take268d84's non-mode2 Friend branch.
                owners[1, active] = new LovePlusLoverModeState();
                owners[2, active] = Lover(active, 0);
                owners[3, active] = Lover(active, 0);
                owners[3, active].SuspendForFriendReplay();
            }
            var beforeDate = JsonConvert.SerializeObject(date.CaptureSnapshot());
            var beforeFriends = FriendFingerprint(progression);
            var checks = 0;
            foreach (var row in proof["taste"])
            {
                var owner = owners[(int)row["mode"], (int)row["active"]];
                context.BindSpotRelationship(new LovePlusLoverDateRelationshipContext.SpotRelationshipInputs
                {
                    ContextPresent = (bool)row["context"],
                    Relationship = () => (bool)row["relationship"] ? owner : null,
                    Friends = progression.Relationship
                });
                var target = (bool)row["date"] ? runtime : absent;
                target.LoverScriptProcess = (bool)row["process"] ? new LovePlusLoverScriptProcessState((byte)row["replay"]) : null;
                Need(Execute(target, Call(175, unchecked((uint)(int)row["spot"]), (uint)row["girl"])) == (uint)row["result"],
                    "Original175 Date/Context/Relationship/Process/mode/replay differs: " + row);
                checks++;
            }
            context.BindSpotRelationship(new LovePlusLoverDateRelationshipContext.SpotRelationshipInputs { ContextPresent = false });
            foreach (var row in proof["bounds"].Where(row => (int)row["native"] == 175))
            {
                var target = (bool)row["date"] ? runtime : absent;
                target.LoverScriptProcess = (bool)row["process"] ? new LovePlusLoverScriptProcessState((byte)row["replay"]) : null;
                Need(Execute(target, Call(175, row["args"].Values<uint>().ToArray())) == (uint)row["result"],
                    "Original175 arity/signed16/full-word girl differs: " + row);
                checks++;
            }
            Need(beforeDate == JsonConvert.SerializeObject(date.CaptureSnapshot()) &&
                beforeFriends == FriendFingerprint(progression), "Native175 changed Date or Friend state.");
            return checks + 1;
        }

        private static string FriendFingerprint(LovePlusProgressionState progression) =>
            JsonConvert.SerializeObject(Enumerable.Range(0, 3).Select(girl => progression.Relationship((uint)girl)).ToArray());

        private static LovePlusProgressionState Friends()
        {
            var progression = new LovePlusProgressionState();
            for (uint girl = 0; girl < 3; girl++) progression.Relationship(girl).SetCharacterType((int)girl + 1);
            return progression;
        }

        private static LovePlusLoverModeState Lover(int girl, int character)
        {
            var progression = new LovePlusProgressionState();
            progression.Relationship((uint)girl).SetCharacterType(character);
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            return progression.LoverMode;
        }

        private static void Reject(Action action, string message)
        {
            try { action(); }
            catch (NotSupportedException) { return; }
            throw new InvalidOperationException(message);
        }

        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
