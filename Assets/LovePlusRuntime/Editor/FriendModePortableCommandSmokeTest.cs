using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Demo;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendModePortableCommandSmokeTest
    {
        [MenuItem("LovePlus/Verify Friend Mode Portable Commands")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog(
                "LovePlus",
                "Friend Mode portable commands passed.",
                "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_FRIEND_MODE_PORTABLE_COMMANDS_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunCommandTalkOriginalFromCommandLine()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(
                Path.Combine(repository, "build", "LovePlusContent", "v1"), false);
            Require(scan.Status == LovePlusContentScanStatus.Available, "command-talk content scan");
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, 0x1003a6000a000000ul);
            Require(loaded.Entry.id == "script/p934", "original p011 command-talk wrapper route");
            using (var player = new LovePlusScenarioPlayerSession(loaded))
            {
                var state = new ScenarioGameState();
                var commands = player.CreateCommandRegistry();
                var runtime = new ScenarioRuntime(state, commands,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, player.Presentation),
                    loaded.Scripts);
                var heroineCalls = 0;
                uint selectedGirl = 99;
                runtime.ScriptCallStarted += (_, __) => heroineCalls++;
                runtime.NativeCommandExecuted += (context, result) =>
                {
                    if (context.Operation.function_id == 305) selectedGirl = result.ReturnValue;
                };
                var status = runtime.Start(loaded.ScenarioObject);
                var resumes = 0;
                while (status == ScenarioRuntimeStatus.Suspended && resumes++ < 32)
                    status = runtime.Resume(runtime.PendingTicket, 0);
                Require(status == ScenarioRuntimeStatus.Completed, "p934 completed: " + runtime.Error);
                Require(selectedGirl == 3 && heroineCalls == 0 && state.ReadGlobal(43) == 0,
                    "empty command-talk token must not call t934/k934/a934 or mutate encounter state");
            }
            Debug.Log("LOVEPLUS_COMMAND_TALK_EMPTY_ORIGINAL_OK");
        }

        public static void RunCommandTalkDynamicRoutesFromCommandLine()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(
                Path.Combine(repository, "build", "LovePlusContent", "v1"), false);
            Require(scan.Status == LovePlusContentScanStatus.Available, "dynamic command-talk content scan");
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var contract = JObject.Parse(File.ReadAllText(Path.Combine(repository,
                "docs/learning/friend-command-talk-routes-v1.json")));
            var verified = 0;
            foreach (var result in (JArray)contract["results"])
            {
                var text = (string)result["token"];
                var token = Convert.ToUInt64(text.Substring(2), 16);
                var target = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, token);
                Require(target.Entry.script + ".sbin2" == (string)result["route"]["container"] &&
                        target.ScenarioObject.index == (int)result["route"]["object_index"],
                    "external catalog must match actual SBN2 route evidence: " + text);
                var wrapper = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, 0x1003a6000a000000ul);
                using (var player = new LovePlusScenarioPlayerSession(wrapper))
                {
                    var commands = player.CreateCommandRegistry();
                    // Controlled query output tests the real 305 -> heroine934
                    // -> 306 -> dynamic object -> return chain. NOT a test of
                    // native304's eligibility or natural scheduling.
                    commands.Register(304, context =>
                    {
                        context.Runtime.CommandTalkScriptToken = token;
                        return ScenarioCommandResult.Completed();
                    }, replace: true);
                    var runtime = new ScenarioRuntime(new ScenarioGameState(), commands,
                        new SceneDataPresentationDispatchHandler(wrapper.Presentations, player.Presentation),
                        wrapper.Scripts);
                    var dynamicCalls = 0;
                    runtime.ScriptCallStarted += (operation, _) =>
                    {
                        if (string.Equals(operation.token_hex, text, StringComparison.OrdinalIgnoreCase))
                            dynamicCalls++;
                    };
                    var status = runtime.Start(wrapper.ScenarioObject);
                    var resumes = 0;
                    while (status == ScenarioRuntimeStatus.Suspended && resumes++ < 1024)
                    {
                        var ticket = runtime.PendingTicket;
                        status = runtime.Resume(ticket, ticket.Kind == ScenarioTicketKind.Choice
                            ? ticket.EncodeChoiceIndex(0) : 0);
                    }
                    Require(status == ScenarioRuntimeStatus.Completed && dynamicCalls == 1 &&
                            runtime.TokenCallDepth == 0,
                        "original command-talk route did not call/return exactly once: " + text + " " + runtime.Error);
                    verified++;
                }
            }
            Require(verified == (int)contract["totals"]["resolved_dynamic_routes"], "dynamic route count");
            Debug.Log("LOVEPLUS_COMMAND_TALK_DYNAMIC_ROUTES_OK: " + verified);
        }

        public static void RunCommandTalkQueryFromCommandLine()
        {
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            TestCommandTalkQueryEdges(database);
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var contract = JObject.Parse(File.ReadAllText(Path.Combine(repository,
                "docs/learning/friend-command-talk-routes-v1.json")));
            foreach (var row in (JArray)contract["predicates"])
                Require(LovePlusFriendConditionContext.SupportsSelector((short)(int)row["selector"]),
                    "unsupported command-talk selector: " + row);
            var scan = LovePlusExternalContentScanner.Scan(
                Path.Combine(repository, "build", "LovePlusContent", "v1"), false);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var flags = new[] { 0x94000002u, 0x8b000002u, 0x81000002u };
            var resolver = new LovePlusFriendScheduleEventResolver(database);
            var verified = 0;
            for (var girl = 0; girl < 3; girl++)
            {
                var progression = new LovePlusProgressionState(day: 20);
                progression.Relationship((uint)girl).SetFriendship(160);
                progression.Relationship((uint)girl).SetNativeCandidateScores(100, 0);
                var state = new ScenarioGameState();
                state.WriteBitFlag(flags[girl], 1);
                // Fixture inputs come from the original COND rows, never the
                // official guide. Production still evaluates these predicates.
                foreach (var row in ((JArray)contract["predicates"]).Where(row =>
                    (int)row["selector"] == new[] { 18, 22, 26 }[girl]))
                    state.WriteBitFlag((uint)row["argument"], (uint)row["auxiliary_argument"]);
                Require(resolver.CreateCommandTalkSearch(progression, state, 1, 2, 7,
                    new[] { 2, 2, 2, 2 })() == 0, "grade below original root threshold must not match");
                ulong selected = 0;
                for (byte action = 0; action < 0x23 && selected == 0; action++)
                {
                    var search = resolver.CreateCommandTalkSearch(progression, state, 1, 2,
                        action, new[] { 3, 3, 3, 3 });
                    // Execute the real original p934, without overriding 304.
                    var wrapper = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, 0x1003a6000a000000ul);
                    using (var player = new LovePlusScenarioPlayerSession(wrapper))
                    {
                        var commands = player.CreateCommandRegistry();
                        LovePlusFriendModePortableCommands.Register(commands, progression,
                            _ => { }, (_, __) => { }, _ => { }, _ => { });
                        var runtime = new ScenarioRuntime(state, commands,
                            new SceneDataPresentationDispatchHandler(wrapper.Presentations, player.Presentation),
                            wrapper.Scripts) { CommandTalkSearch = search };
                        var dynamicCalls = 0;
                        runtime.ScriptCallStarted += (operation, _) =>
                        {
                            if (operation.token_hex == "0x" + runtime.CommandTalkScriptToken.ToString("x16"))
                                dynamicCalls++;
                        };
                        var status = runtime.Start(wrapper.ScenarioObject);
                        var resumes = 0;
                        while (status == ScenarioRuntimeStatus.Suspended && resumes++ < 1024)
                            status = runtime.Resume(runtime.PendingTicket,
                                runtime.PendingTicket.Kind == ScenarioTicketKind.Choice
                                    ? runtime.PendingTicket.EncodeChoiceIndex(0) : 0);
                        Require(status == ScenarioRuntimeStatus.Completed, "query wrapper: " + runtime.Error);
                        selected = runtime.CommandTalkScriptToken;
                        Require(dynamicCalls == (selected == 0 ? 0 : 1), "natural query call/return count");
                        if (selected != 0)
                        {
                            Require(LovePlusFriendModeNativeRules.CommandTalkGirl(selected) == girl,
                                "query selected an unmet heroine");
                            Debug.Log($"LOVEPLUS_COMMAND_TALK_QUERY_ROUTE: girl={girl} action={action} token=0x{selected:x16}");
                        }
                    }
                }
                Require(selected != 0, "no original command-talk route for girl " + girl);
                verified++;
                state.WriteBitFlag(flags[girl], 0);
                Require(resolver.CreateCommandTalkSearch(progression, state, 1, 2, 7,
                        new[] { 3, 3, 3, 3 })() == 0, "unmet heroine remains selectable");
            }
            Debug.Log("LOVEPLUS_COMMAND_TALK_QUERY_OK: girls=" + verified);
        }

        private static void TestCommandTalkQueryEdges(LovePlusFriendConditionDatabase database)
        {
            var state = new ScenarioGameState();
            var progression = new LovePlusProgressionState();
            var abilities = new LovePlusPlayerAbilityState(state);
            foreach (var flag in new[] { 0x94000002u, 0x8b000002u, 0x81000002u })
                state.WriteBitFlag(flag, 1);
            foreach (var values in new[] { new[] { 10, 20, 30, 40 }, new[] { 200, 20, 30, 40 } })
            {
                for (var i = 0; i < 4; i++) abilities.Set(i, values[i]);
                Require(LovePlusFriendCommandTalkResolver.RankGirls(state, abilities)
                    .SequenceEqual(new[] { 2, 1, 0 }), "original signed ability ranking");
            }
            abilities.Set(0, 10);
            for (var i = 0; i < 3; i++) state.PushEncounterLog(2);
            Require(LovePlusFriendCommandTalkResolver.RankGirls(state, abilities)
                .SequenceEqual(new[] { 1, 0, 2 }), "repeat suppresses score, not eligibility");
            var selectable = database.Results.First(result => result.NativeFlag == 0);
            // Current STAT has no nonzero nativeFlag. Synthetic SINF boundary
            // fixture exercises the conversion independently of today's corpus.
            var other = (LovePlusFriendConditionResult)Activator.CreateInstance(
                typeof(LovePlusFriendConditionResult),
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, new object[] { (ushort)1, 0x1400170028040001ul, 0u, (short)0, (byte)0, (byte)2 }, null);
            var randomBefore = state.CaptureSnapshot().random_state_words;
            Require(LovePlusFriendCommandTalkResolver.PickResult(new[] { other, selectable }, state) ==
                    selectable.Token && randomBefore.SequenceEqual(state.CaptureSnapshot().random_state_words),
                "single selectable result must not consume RNG");
            for (uint weather = 0; weather < 4; weather++)
            {
                state.NativeWeather.weather = weather;
                var context = new LovePlusFriendConditionContext(progression, state, abilities,
                    1, 0, 7, -1, new[] { 3, 3, 3, 3 });
                foreach (var predicate in database.Predicates.Where(p =>
                    new short[] { 55, 77, 78, 79, 187, 188 }.Contains(p.Selector)))
                {
                    var expected = predicate.Argument == 0;
                    if (predicate.Selector == 55)
                    {
                        expected = predicate.Argument == 4 ? weather <= 1 :
                            predicate.Argument == 5 ? weather == 2 || weather == 3 :
                            weather == predicate.Argument;
                        expected ^= predicate.Operand != 0;
                    }
                    else if (predicate.Selector == 187) expected ^= predicate.Operand == 1;
                    Require(context.Evaluate(predicate) == expected,
                        "original callback selector " + predicate.Selector + " weather " + weather);
                }
            }
        }

        internal static void RunAll()
        {
            commandsState = new ScenarioGameState();
            var progression = new LovePlusProgressionState();
            Require(progression.Relationship(0).CharacterType == 3 &&
                    progression.Relationship(1).CharacterType == 3 &&
                    progression.Relationship(2).CharacterType == 2,
                "new heroine records use code.bin's initial character type table");
            var commands = LovePlusNativeCommands.CreateDefault(null);
            LovePlusFriendModePortableCommands.Register(
                commands,
                progression,
                _ => { },
                (girl, command) => Require(girl < LovePlusProgressionState.GirlCount,
                    command + " validates the heroine selector"),
                _ => { },
                _ => { });

            foreach (var functionId in new uint[]
                     { 83, 84, 85, 87, 90, 91, 92, 295, 296, 297, 298, 299, 300, 301 })
            {
                Require(
                    commands.GetImplementationStatus(functionId) ==
                    (functionId == 301 || LovePlusRelationshipParameterCommands.Ids.Contains(functionId)
                        ? NativeCommandImplementationStatus.Verified : NativeCommandImplementationStatus.Portable),
                    "portable registration for function " + functionId);
            }

            var isolatedCommands = LovePlusNativeCommands.CreateDefault(null);
            ScenarioRuntime searchedRuntime = null;
            ExecuteWithInitialization(isolatedCommands, 304, runtime =>
            {
                searchedRuntime = runtime;
                runtime.CommandTalkScriptToken = 0x1400170028040000ul;
            });
            Require(searchedRuntime.CommandTalkScriptToken == 0,
                "native 304 must clear stale selection when its query has no context");
            Require(Execute(isolatedCommands, 305) == 3u,
                "native 305 returns no heroine (3), not Manaka, without a command-talk token");
            for (var bank = 0; bank < 256; bank++)
            {
                var token = ((ulong)bank << 56) | 0x0000170028040000ul;
                var expected = bank == 0x14 ? 0u : bank == 0x0b ? 1u : bank == 1 ? 2u : 3u;
                Require(ExecuteWithInitialization(isolatedCommands, 305,
                        runtime => runtime.CommandTalkScriptToken = token) == expected,
                    "native 305 token bank " + bank);
            }
            Require(Execute(isolatedCommands, 305) == 3u,
                "command-talk token belongs to ScriptProcess, not persisted ScenarioGameState");
            Execute(commands, 100, 1u);
            Execute(commands, 101, 2u);
            Require(progression.FriendMode.MailCallbacks.Value10 == 10 &&
                    progression.FriendMode.MailCallbacks.Value1C == 7,
                "native 100/101 use original selector table and the shared mail callback owner");
            Execute(commands, 100, 10u);
            Execute(commands, 101, 255u);
            Require(progression.FriendMode.MailCallbacks.Value10 == 0 &&
                    progression.FriendMode.MailCallbacks.Value1C == 7,
                "negative selector effect clamps; invalid u8 selector is a no-op");
            Execute(commands, 81, 2u, 0x02000002u);
            Require(Execute(commands, 664, 0x02000002u) == 1,
                "script 81 delta/flag push order stores an independent Friend deadline");
            Execute(isolatedCommands, 1181, 0x02000002u);
            Require(Execute(commands, 664, 0x02000002u) == 1,
                "original native 1181 argc > 1 guard preserves one-argument no-op");
            Execute(isolatedCommands, 1181, 0u, 0x02000002u);
            Require(Execute(commands, 664, 0x02000002u) == 0,
                "native time clear with valid arity clears its own bank");
            ExecuteWithInitialization(isolatedCommands, 81, vm =>
                LovePlusSharedFlagCommands.Bind(vm, LovePlusSharedFlagProcessOwners.ForProgression(vm, progression, 1, 0, null)),
                3u, 0x02000002u);
            Require(Execute(commands, 664, 0x02000002u) == 1,
                "default registry also consumes script delta/flag order");
            Require(Execute(isolatedCommands, 91, 2u) == 1u &&
                    Execute(isolatedCommands, 85, 2u) == 0u,
                "Missing Process preserves native91 arity and native85 zero, without guessed personality.");
            Require(Execute(isolatedCommands, 87, 8u, 2u) == 2u && commandsState.ReadNativeValue(
                        unchecked(0xA5000000u + 87u * 65537u + 2u)) == 0u,
                "Missing Process native87 preserves arity without writing a compatibility Feeling key.");

            Execute(commands, 84, 7u, 1u);
            Execute(commands, 84, unchecked((uint)-2), 1u);
            Require(progression.Relationship(1).Friendship == 0,
                "Native84 cannot write Friend points when the retained Lover record is absent.");
            Require(Execute(commands, 83, 1u) == 0u,
                "Native83 has no Lover grade in normal Friend mode.");
            progression.Relationship(1).SetFriendship(250);
            Require(Execute(commands, 83, 1u) == 0u,
                "Friend friendship points must not impersonate the independent Lover experience owner.");
            progression.Relationship(1).SetFriendship(0);
            Require(LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(0, 63) == 0 &&
                    LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(0, 64) == 1 &&
                    LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(0, 204) == 4 &&
                    LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(1, 80) == 1 &&
                    LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(2, 48) == 1 &&
                    LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(3, 236) == 4 &&
                    LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(-1, 255) == 0,
                "native 85 applies the code.bin character-type Feeling thresholds");
            var boundedFeeling = new LovePlusProgressionState().Relationship(0);
            Require(boundedFeeling.Feeling == 128,
                "original heroine record starts with raw Feeling 128");
            boundedFeeling.AddFeeling(1000);
            Require(boundedFeeling.Feeling == 255,
                "original heroine record clamps Feeling at 255");
            boundedFeeling.AddFeeling(-1000);
            Require(boundedFeeling.Feeling == 81,
                "original heroine record clamps Feeling at 81");
            var legacySave = LovePlusSaveCodec.Capture(
                progression, new ScenarioGameState(), 0);
            var legacyRelation = legacySave.progression.relationships.Single(value =>
                value.girl_selector == 1u);
            legacyRelation.schema = 2;
            legacyRelation.feeling = 45;
            Require(LovePlusSaveCodec.Restore(legacySave)
                    .Progression.Relationship(1).Feeling == 173,
                "pre-bounded-scalar saves migrate accumulated Feeling deltas from 128");
            //The legacy restore above is an independent owner. Supply the
            //live173 threshold input explicitly to this bound command fixture.
            progression.Relationship(1).AddFeeling(173 - progression.Relationship(1).Feeling);
            progression.Relationship(1).SetCharacterType(1);
            Require(Execute(commands, 85, 1u) == 2u,
                "raw Feeling 173 must map through the type-1 thresholds");
            progression.Relationship(1).AddFeeling(15);
            Require(Execute(commands, 85, 1u) == 3u,
                "native 85 moves one level at the type-1 threshold of 188");
            progression.Relationship(1).AddFeeling(-15);

            Execute(commands, 295, unchecked((uint)-3), 1u);
            Require(progression.Relationship(1).Tokimeki == 0,
                "negative signed32 increment is rejected before narrowing");
            commandsState.WriteBitFlag(0x8B000017u, 1);
            Execute(commands, 295, 0x0001000Au, 1u);
            Require(progression.Relationship(1).Tokimeki == 10,
                "addTokimekiPoint truncates its delta to signed 16-bit");
            progression.FriendMode.MailCallbacks.Add10(192);
            progression.FriendMode.MailCallbacks.Add1C(192);
            progression.FriendMode.MailCallbacks.TryAdvancePersonality();
            Execute(commands, 296, 1u, 2u);
            Require(progression.Relationship(1).Tokimeki == 20,
                "choice table reads actual PlayerType0");
            progression.OpeningProfile.SetFirstPersonStyle(1);
            Execute(commands, 296, 1u, 2u);
            Require(progression.Relationship(1).Tokimeki == 30,
                "changing self-address does not change PlayerType selection");

            commandsState.WriteBitFlag(0x8B000012u, 1);
            Execute(commands, 297, 0u, 1u);
            Require(
                progression.Relationship(1).CharacterTypePoints.SequenceEqual(
                    new[] { 2, 0, 0, 0 }),
                "character-type flag doubles the original point increment");

            Execute(commands, 298, 1u);
            Execute(commands, 298, 1u);
            Require(
                progression.Relationship(1).EncounterCount == 2 &&
                progression.Relationship(1).Tokimeki == 35,
                "consecutive encounter count maps to native +2 then +3 deltas");
            Execute(commands, 298, 0u);
            Require(
                progression.Relationship(0).EncounterCount == 1 &&
                progression.Relationship(1).EncounterCount == 0,
                "encounter with another heroine resets the previous streak");

            progression.Relationship(1).AddCharacterTypePoint(1, 5);
            Require(Execute(commands, 299, 1u) == 1u,
                "wanted character type uses the native greater-than-four threshold");
            Execute(commands, 300, 1u, 1u);
            Require(
                progression.Relationship(1).CharacterType == 1 &&
                progression.Relationship(1).CharacterTypeChangeState == 4 &&
                Execute(commands, 91, 1u) == 1u,
                "character-type mutation is visible to getCharaType");
            Execute(commands, 600, 1u);
            Require(progression.Relationship(1).CharacterTypeChangeState == 5,
                "character-type step command advances native state 4 to 5");

            var manaka = progression.Relationship(0);
            manaka.AddCharacterTypePoint(2, 5);
            Execute(commands, 303, 0u);
            Require(manaka.CharacterTypeChangeState == 1,
                "character-type start command enters state 1 for a non-natural target");
            Require(
                LovePlusFriendModeNativeRules.ConditionRelationshipMode(0u, 3) == 0 &&
                LovePlusFriendModeNativeRules.ConditionRelationshipMode(0u, 2) == 1 &&
                LovePlusFriendModeNativeRules.ConditionRelationshipMode(0u, 0) == 2 &&
                LovePlusFriendModeNativeRules.ConditionRelationshipMode(1u, 3) == 0 &&
                LovePlusFriendModeNativeRules.ConditionRelationshipMode(1u, 1) == 1 &&
                LovePlusFriendModeNativeRules.ConditionRelationshipMode(1u, 0) == 2 &&
                LovePlusFriendModeNativeRules.ConditionRelationshipMode(2u, 2) == 0 &&
                LovePlusFriendModeNativeRules.ConditionRelationshipMode(2u, 1) == 1 &&
                LovePlusFriendModeNativeRules.ConditionRelationshipMode(2u, 0) == 2,
                "condition selectors 59..61 project CharacterType exactly as code.bin");
            Require(
                Execute(commands, 92, 0u) == 1u &&
                Execute(commands, 92, 1u) == 2u &&
                Execute(commands, 92, 2u) == 1u &&
                LovePlusFriendModeNativeRules.NaturalCharacterType(2u) == 2,
                "getScriptNumberByCharaType follows code.bin 0x007b943f");

            Require(Execute(commands, 90) == uint.MaxValue,
                "Friend Mode reports no lover before its completion boundary");
            Execute(commands, 300, uint.MaxValue, 0u);
            Require(manaka.CharacterType == LovePlusFriendModeNativeRules.NaturalCharacterType(0),
                "native 300 invalid uint selector must choose natural type, not throw overflow");
            Require(
                !LovePlusFriendModeNativeRules.IsNoConfessionEndingDay(99) &&
                LovePlusFriendModeNativeRules.IsNoConfessionEndingDay(100) &&
                LovePlusFriendModeNativeRules.NoConfessionEndingEvent().Token ==
                    0x10000a0000000000ul,
                "day-limit projection and subtype-0x22 p010 route follow code.bin");
            Execute(commands, 301, 1u);
            Require(
                progression.FriendMode.IsEnding && !progression.FriendMode.IsCompleted &&
                progression.FriendMode.RawGameOverValue == 1u &&
                progression.FriendMode.LoverGirlId == -1 &&
                Execute(commands, 90) == uint.MaxValue,
                "friendModeSetGameOver requests ending without prematurely completing its owner");
            progression.FriendMode.Complete(1);
            Require(Execute(commands, 90) == uint.MaxValue,
                "A Friend ending marker does not create the actual mode2/e4=0 Relationship queried by90.");

            Execute(commands, 576, 120u);
            Execute(commands, 749, 4u);
            Require(LovePlusFriendQuestState.ReadQuestPoints(commandsState) == 4,
                "native 749 shares the result-mail quest point scalar");
            Execute(commands, 749, unchecked((uint)-5));
            Require(LovePlusFriendQuestState.ReadQuestPoints(commandsState) == 0,
                "native 749 signed decrement clamps at zero");
            Require(
                LovePlusFriendQuestState.IsActive(commandsState, 120),
                "questStart did not activate the shared Friend Mode quest record");
            Require(Execute(commands, 615, 120u) == 0u,
                "questStart must not count as a ToDo action (code.bin request 0x73)");
            Execute(commands, 599, 120u);
            Require(Execute(commands, 615, 120u) == 1u,
                "questAddCount must increment the ToDo count (code.bin request 0x78)");
            Execute(commands, 599, 2u, 120u);
            Require(Execute(commands, 615, 120u) == 3u,
                "questAddCount uses the earlier VM argument as an optional increment");
            Execute(commands, 599, 0xfffdu, 120u);
            Require(Execute(commands, 615, 120u) == 0u,
                "questAddCount stores a wrapping 16-bit count in the original owner");
            commandsState.WriteNativeValue(
                LovePlusFriendQuestState.ActionCountKey(120), 0x10002u);
            Require(Execute(commands, 615, 120u) == 2u &&
                    LovePlusFriendQuestState.ReadActionCount(commandsState, 120) == 2,
                "questGetCount must zero-extend owner+0x02, not return stale high bits");
            Execute(commands, 578, 120u);
            Require(
                LovePlusFriendQuestState.IsFailed(commandsState, 120),
                "questFail did not preserve the original failed quest state");
            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                new LovePlusEventState(
                    2,
                    0x20,
                    0x1403cb04b0000005ul,
                    0,
                    0,
                    "friend-condition:part:120:9157"),
                commandsState);
            Require(
                LovePlusFriendQuestState.IsFailed(commandsState, 120),
                "schedule completion overwrote a questFail script transition");

            Execute(commands, 576, 121u);
            Execute(commands, 598, 121u);
            Require(
                LovePlusFriendQuestState.IsCancelled(commandsState, 121) &&
                LovePlusFriendQuestState.IsActive(commandsState, 121),
                "questCancel must set cancellation without clearing the active bit");
            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                new LovePlusEventState(
                    2,
                    0x20,
                    0x1403cb04ba000005ul,
                    0,
                    0,
                    "friend-condition:part:121:9158"),
                commandsState);
            Require(
                LovePlusFriendQuestState.IsCancelled(commandsState, 121) &&
                LovePlusFriendQuestState.IsActive(commandsState, 121),
                "schedule completion overwrote a questCancel script transition");

            Execute(commands, 576, 122u);
            Execute(commands, 577, 122u);
            Require(
                LovePlusFriendQuestState.IsFinished(commandsState, 122),
                "questFinish did not preserve the original finished quest state");
        }

        private static ScenarioGameState commandsState;

        private static uint Execute(
            NativeCommandRegistry commands,
            uint functionId,
            params uint[] arguments)
            => ExecuteWithInitialization(commands, functionId, null, arguments);

        private static uint ExecuteWithInitialization(
            NativeCommandRegistry commands,
            uint functionId,
            Action<ScenarioRuntime> initialize,
            params uint[] arguments)
        {
            if (commandsState == null)
            {
                commandsState = new ScenarioGameState();
            }
            var runtime = new ScenarioRuntime(commandsState, commands);
            runtime.ExecutionStarted += (_, __, ___) => initialize?.Invoke(runtime);
            var status = runtime.Start(new ScenarioObjectIr
            {
                index = 0,
                local_storage_size = 0,
                entry_points = new[]
                {
                    new ScenarioEntryPoint
                    {
                        index = 0,
                        selector = 0,
                        target = "L_0",
                        code_offset = 0
                    }
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_0",
                        offset = 0,
                        operations = new[]
                        {
                            new ScenarioOperation
                            {
                                op = "call_native",
                                function_id = functionId,
                                function = "friend-mode-smoke",
                                argument_count = arguments.Length,
                                arguments = arguments.Select((value, index) =>
                                    new ScenarioArgument
                                    {
                                        push_index = index,
                                        value = new ScenarioExpression
                                        {
                                            kind = "constant",
                                            value = new JValue((long)value)
                                        }
                                    }).ToArray(),
                                source_offsets = new[] { 4 }
                            }
                        },
                        state_out = new ScenarioBlockState
                        {
                            accumulator = new ScenarioExpression
                            {
                                kind = "operation_result",
                                operation = "call_native",
                                source_offset = 4
                            },
                            condition_flag = new ScenarioExpression
                            {
                                kind = "constant",
                                value = new JValue(0L)
                            }
                        },
                        terminator = new ScenarioTerminator { op = "end_stream" }
                    }
                }
            });
            Require(status == ScenarioRuntimeStatus.Completed,
                $"function {functionId} completed: {runtime.Error}");
            return runtime.ReturnValue;
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Friend Mode portable command smoke failed: " + label);
            }
        }
    }
}
