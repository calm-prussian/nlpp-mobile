using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Content;
using LovePlus.Demo;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Replay the real p000 choices and verify their native owner writes survive saving.</summary>
    public static class FriendOpeningProfileReplaySmokeTest
    {
        public static void RunFromCommandLine()
        {
            VerifyOpeningContracts();
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            // p000 object 5 maps the three displayed room choices to 1, 0, 2;
            // the two first-person choices call setPlayer1st with 0, 1.
            var roomByChoice = new[] { 1, 0, 2 };
            for (var roomChoice = 0; roomChoice < 3; roomChoice++)
            for (var firstPersonChoice = 0; firstPersonChoice < 2; firstPersonChoice++)
            {
                var progression = new LovePlusProgressionState(originalDate:
                    LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(new DateTime(2026, 4, 6)));
                progression.OpeningProfile.SetCharacter(roomChoice);
                var state = new ScenarioGameState();
                Require(progression.OpeningProfile.RoomStyle == -1 && progression.OpeningProfile.FirstPersonStyle == -1,
                    "fixture must start with unanswered original choices");
                var writes = new Dictionary<long, uint>();
                var choices = 0;
                FriendModeHeadlessReplaySmokeTest.RunRoute(0x1000000000000000ul, state, progression,
                    scan, catalog, 0, 0, openingGirl: roomChoice,
                    choiceSelector: (ordinal, count) =>
                    {
                        choices++;
                        if (ordinal == 0)
                        {
                            Require(count == 3, "first opening prompt must contain three room choices");
                            return roomChoice;
                        }
                        if (ordinal == 1)
                        {
                            Require(count == 2, "second opening prompt must contain two first-person choices");
                            return firstPersonChoice;
                        }
                        return 0;
                    },
                    observeRuntime: runtime => runtime.NativeCommandExecuted += (context, result) =>
                    {
                        if (context.Operation.function_id != 102 && context.Operation.function_id != 103) return;
                        var value = context.RequireLastArgument();
                        writes[context.Operation.function_id] = value;
                        var persistedValue = context.Operation.function_id == 103
                            ? progression.OpeningProfile.RoomStyle : progression.OpeningProfile.FirstPersonStyle;
                        Require(persistedValue == value, "native opening command did not update its owner immediately");
                        if (context.Operation.function_id == 102)
                            Require(LovePlusLoverPlayerNameSession.TryReadFirstPerson(state, out var actual) && actual == value,
                                "Real p000102 did not write canonical NameCodeRecord24.");
                        else Require(result.ReturnValue == 1, "Real p000103 lost its original argc.");
                    });
                Require(choices >= 2 && writes.Count == 2, "original opening did not execute both profile setters");
                Require(progression.OpeningProfile.RoomStyle == roomByChoice[roomChoice] &&
                    progression.OpeningProfile.FirstPersonStyle == firstPersonChoice,
                    "original choice branch changed its profile mapping");
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                    LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.Parse("2026-10-22T00:00:00Z")))));
                Require(restored.Progression.OpeningProfile.RoomStyle == roomByChoice[roomChoice] &&
                    restored.Progression.OpeningProfile.FirstPersonStyle == firstPersonChoice,
                    "save/reload lost script-authored opening owner values");
                Require(LovePlusLoverPlayerNameSession.TryReadFirstPerson(restored.ScenarioState, out var savedStyle) &&
                    savedStyle == firstPersonChoice, "Canonical first-person byte was lost on disk codec restoration.");
            }
            Debug.Log("LOVEPLUS_FRIEND_OPENING_PROFILE_REPLAY_OK cases=6 room_styles=3 first_person_styles=2");
        }

        private static void VerifyOpeningContracts()
        {
            var progression = new LovePlusProgressionState();
            var state = new ScenarioGameState();
            var oracle = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(state, commands);
            var profile = progression.OpeningProfile;
            byte replay = 0;
            commands.Register(103, c => profile.WriteNativeRoomStyle(c, replay), replace: true);
            uint Run(int id, params uint[] args) => LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(id, args));
            Require(Run(103) == 0 && profile.NativeRoomStyle == null, "No-argument room choice wrote a value.");
            Require(Run(103, 1, uint.MaxValue) == 2 && profile.NativeRoomStyle == uint.MaxValue && profile.RoomStyle == -1,
                "Room style narrowed its original word or incorrectly mapped another background.");
            replay = 1;
            Require(Run(103, 2) == 1 && profile.NativeRoomStyle == uint.MaxValue, "Replay rewrote the opening room.");
            Require(Run(292, 7, 11) == oracle.NextRandom(3) && Run(292) == oracle.NextRandom(3),
                "Natural opening fallback must consume one shared draw per invocation.");
            progression.LoverMode.CompleteConfession(2, progression.Relationship(2), progression.Calendar.OriginalDate);
            Require(LovePlusOpeningProfileState.SelectOpeningCharacter(state, progression.LoverMode) == 2 &&
                Run(292) == oracle.NextRandom(3), "A real relationship caused an unintended draw.");
            Debug.Log("LOVEPLUS_OPENING_ROOM_AND_GIRL_COMMANDS_OK");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
