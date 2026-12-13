using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class StorySchedulePresentationSmokeTest
    {
        [MenuItem("LovePlus/Verify Story Schedule Presentation")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog(
                "LovePlus", "Story schedule presentation passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_STORY_SCHEDULE_PRESENTATION_OK");
        }

        private static void RunAll()
        {
            var expected = new Dictionary<byte, int>
            {
                [0x02] = 14,
                [0x03] = 9,
                [0x04] = 10,
                [0x05] = 11,
                [0x06] = 12,
                [0x07] = 1,
                [0x08] = 2,
                [0x09] = 3,
                [0x0a] = 4,
                [0x0b] = 5,
                [0x0c] = 6,
                [0x0d] = 7,
                [0x0e] = 8,
                [0x13] = 20,
                [0x1f] = 32,
                [0x20] = 33,
                [0x21] = 34
            };
            foreach (var pair in expected)
            {
                var candidate = new LovePlusScheduleCandidate(
                    LovePlusScheduleCandidateSource.Normal,
                    new LovePlusScheduleAction(pair.Key));
                Require(
                    LovePlusStoryScheduleIconPlayer.IconIdFor(candidate) == pair.Value,
                    $"category 0x{pair.Key:x2} icon mapping");
            }

            var eventCandidate = new LovePlusScheduleCandidate(
                LovePlusScheduleCandidateSource.PartQuest,
                new LovePlusScheduleAction(0x23),
                new LovePlusEventState(
                    type: 2,
                    subtype: 0x20,
                    token: 1,
                    heroineIndex: 0,
                    metadataIndex: 0,
                    stableEventId: "fixture:schedule-icon"));
            Require(
                LovePlusStoryScheduleIconPlayer.IconIdFor(eventCandidate) == 36,
                "part quest category 0x23 skips transparent icon 35 and uses icon 36");
            Require(
                LovePlusStoryScheduleIconPlayer.EventFaceResourceFor(eventCandidate) ==
                    "Scd_TimeLine_FaceIcon_M" &&
                LovePlusStoryScheduleIconPlayer.EventFaceResourceFor(
                    EventCandidateForCategory(0x24, 0)) == "Scd_TimeLine_FaceIcon_R" &&
                LovePlusStoryScheduleIconPlayer.EventFaceResourceFor(
                    EventCandidateForCategory(0x25, 0)) == "Scd_TimeLine_FaceIcon_N" &&
                LovePlusStoryScheduleIconPlayer.EventFaceResourceFor(
                    EventCandidateForCategory(0x22, 0)) == null,
                "Part-quest categories do not apply the original none/M/R/N marker override.");
            Require(
                LovePlusStoryScheduleIconPlayer.EventFaceResourceFor(
                    EventCandidateForGirl(1)) == "Scd_TimeLine_FaceIcon_R" &&
                LovePlusStoryScheduleIconPlayer.EventFaceResourceFor(
                    EventCandidateForGirl(2)) == "Scd_TimeLine_FaceIcon_N" &&
                LovePlusStoryScheduleIconPlayer.EventFaceResourceFor(
                    EventCandidateForGirl(-1)) == "Scd_TimeLine_FaceIcon_Q",
                "Non-part schedule markers do not map heroine and question states.");
            foreach (var faceResource in new[]
                     {
                         "Scd_TimeLine_FaceIcon_M", "Scd_TimeLine_FaceIcon_R",
                         "Scd_TimeLine_FaceIcon_N", "Scd_TimeLine_FaceIcon_Q"
                     })
            {
                var face = LovePlus.Content.LovePlusResources.Load<Sprite>(
                    "LovePlusDemo/UI/Schedule/" + faceResource);
                Require(
                    face != null && face.texture.width == 22 && face.texture.height == 24,
                    faceResource + " is not the original 22x24 event marker");
            }
            Require(
                LovePlusStoryScheduleIconPlayer.IconIdFor(
                    new LovePlusScheduleCandidate(
                        LovePlusScheduleCandidateSource.Normal,
                        new LovePlusScheduleAction(0x02, variant: 2))) == 14,
                "category 0x02 variant override follows the original resolver");
            var progression = new LovePlusProgressionState();
            progression.OpeningProfile.SetCharacter(1);
            var selectionState = new ScenarioGameState();
            selectionState.WriteBitFlag(0x8B000000u, 1);
            Require(
                LovePlusNormalActionResultPresenter.HeroineIndexForAction(
                    "original-0c", progression, selectionState) == 1 &&
                LovePlusNormalActionResultPresenter.HeroineIndexForAction(
                    "original-0d", progression, selectionState) == 1 &&
                LovePlusNormalActionResultPresenter.HeroineIndexForAction(
                    "original-0e", progression, selectionState) == 1 &&
                LovePlusNormalActionResultPresenter.HeroineIndexForAction(
                    "original-07", progression, selectionState) == 1 &&
                LovePlusNormalActionResultPresenter.HeroineIndexForAction(
                    "original-0b", progression, selectionState) == 1,
                "ordinary actions exclude heroines whose original encounter flags are absent");
            selectionState.WriteBitFlag(0x81000000u, 1);
            progression.Relationship(2).AddFeeling(1);
            Require(
                LovePlusNormalActionResultPresenter.HeroineIndexForAction(
                    "original-07", progression, selectionState) == 2,
                "equal +0x5c scores use heroine Feeling +0x48 as the native tie-break");
            progression.Relationship(2).SetNativeCandidateScores(3, 0);
            Require(
                LovePlusNormalActionResultPresenter.HeroineIndexForAction(
                    "original-07", progression, selectionState) == 2,
                "SD selection uses the separately persisted native +0x5c score");

            var expectedBackgrounds = new Dictionary<string, int>
            {
                ["original-03"] = 489,
                ["original-07"] = 142,
                ["original-0b"] = 158,
                ["original-0c"] = 151,
                ["original-0d"] = 145,
                ["original-0e"] = 9,
                ["original-13"] = 142,
                ["original-20"] = 174,
                ["original-21"] = 142
            };
            foreach (var pair in expectedBackgrounds)
            {
                Require(
                    LovePlusNormalActionResultPresenter.BackgroundSelectorForAction(
                        pair.Key) == pair.Value,
                    $"{pair.Key} uses original background selector {pair.Value}");
            }

            var evaluationTextures = new[]
            {
                "Eva05.png", "Eva04.png", "Eva03.png", "Eva02.png", "Eva01.png"
            };
            var evaluationAudio = new uint[]
            {
                0x0100031f, 0x01000337, 0x0100031c, 0x0100031c, 0x0100031e
            };
            for (var grade = 0; grade < LovePlusScheduleSlot.UnresolvedGrade; grade++)
            {
                Require(
                    LovePlusNormalActionResultPresenter.EvaluationTextureForGrade(grade) ==
                    evaluationTextures[grade],
                    $"grade {grade} evaluation texture");
                Require(
                    LovePlusNormalActionResultPresenter.EvaluationAudioForGrade(grade) ==
                    evaluationAudio[grade],
                    $"grade {grade} evaluation audio");
            }
            Require(
                LovePlus.Content.LovePlusResources.Load<Shader>(
                    "LovePlusDemo/Shaders/SdFaceComposite") != null,
                "the SD face-composite shader is packaged as a runtime Resource");
            Require(
                LovePlus.Content.LovePlusResources.Load<Shader>(
                    "LovePlusDemo/Shaders/CharacterUnlit") != null,
                "the original-style unlit character shader is packaged");

            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var backgroundDatabase = LovePlusBackgroundDocument.FromJson(
                File.ReadAllText(Path.Combine(
                    repository,
                    "resource",
                    "animations",
                    "runtime",
                    "unity_backgrounds_v1.json")));
            foreach (var selector in expectedBackgrounds.Values.Distinct())
            {
                foreach (var season in new[] { 0x01u, 0x02u, 0x04u, 0x08u })
                {
                    Require(
                        backgroundDatabase.TryResolve(
                            checked((uint)selector),
                            0u,
                            season | 0x10u,
                            new LovePlusBackgroundRuntimeState(roomStyle: 0),
                            out var resolution) &&
                        resolution?.Resource?.status == "static_jpeg",
                        $"result background selector {selector} resolves for season 0x{season:x2}");
                    var resourcePath = resolution.Resource.unity_resource_path;
                    const string prefix = "LovePlusDemo/Backgrounds/Recovered/";
                    Require(
                        resourcePath.StartsWith(prefix, StringComparison.Ordinal),
                        $"result background selector {selector} has a Unity resource path");
                    var staged = Path.Combine(
                        Application.dataPath,
                        "Resources",
                        resourcePath +
                        Path.GetExtension(resolution.Resource.asset));
                    Require(
                        File.Exists(staged),
                        $"result background selector {selector} staged {staged}");
                }
            }
            var reactionObjects = new[] { 170, 165, 155, 155, 160 };
            var reactionActions = new[]
            {
                ("original-0c", "t", 0x14008e00u),
                ("original-0d", "k", 0x0b008e00u),
                ("original-0e", "a", 0x01008e00u)
            };
            foreach (var action in reactionActions)
            {
                for (var grade = 0; grade < LovePlusScheduleSlot.UnresolvedGrade; grade++)
                {
                    var route = LovePlusStoryScheduleReactionCatalog.Resolve(
                        action.Item1, grade);
                    Require(
                        route != null &&
                        route.ScriptPrefix == action.Item2 &&
                        route.ObjectIndex == reactionObjects[grade] &&
                        (uint)(route.OriginalToken >> 32) == action.Item3,
                        $"{action.Item1} grade {grade} legacy packaged reaction fixture");
                    var scene =
                        LovePlusStoryScheduleReactionCatalog.CreateSceneDefinition(route);
                    Require(
                        scene.SceneId == route.SceneId &&
                        scene.ObjectIndex == route.ObjectIndex &&
                        scene.ScenarioIrFile == route.ScenarioIrFile &&
                        !scene.IncludedInStoryRoute &&
                        !scene.VisibleInSceneSelect,
                        $"{route.SceneKey} stays hidden as a legacy inspection fixture");
                    var scenarioPath = Path.Combine(
                        repository,
                        "resource",
                        "scripts",
                        "runtime",
                        "story_reactions",
                        route.ScenarioIrFile);
                    Require(File.Exists(scenarioPath), $"{route.ScenarioIrFile} exists");
                }
            }
            Require(
                LovePlusStoryScheduleReactionCatalog.All.Count == 12 &&
                LovePlusStoryScheduleReactionCatalog.Resolve("original-03", 4) == null,
                "legacy fixture catalog changed; these are not production selection rules");

            var animationDirectory = Path.Combine(
                repository,
                "resource",
                "ui",
                "animations",
                "partition0",
                "romfs",
                "Image",
                "Package_04172",
                "CmdJudge",
                "anim");
            var textureDirectory = Path.Combine(
                repository,
                "resource",
                "textures",
                "converted",
                "partition0",
                "romfs",
                "Image",
                "Package_04172",
                "CmdJudge",
                "timg");

            foreach (var iconId in expected.Values.Append(36).Distinct())
            {
                var animationPath = Path.Combine(
                    animationDirectory,
                    $"Pts_Action_Ico_{iconId:00}_Tag_Act00.bclan.json");
                Require(File.Exists(animationPath), $"icon {iconId:00} BCLAN exists");
                var document = JObject.Parse(File.ReadAllText(animationPath));
                var textures = document
                    .SelectToken("sections.pai1.textures")?
                    .Values<string>()
                    .ToArray() ?? Array.Empty<string>();
                Require(textures.Length > 0, $"icon {iconId:00} has texture frames");
                foreach (var texture in textures)
                {
                    var texturePath = Path.Combine(
                        textureDirectory,
                        Path.GetFileNameWithoutExtension(texture) + ".png");
                    Require(File.Exists(texturePath),
                        $"icon {iconId:00} texture {texture}");
                    var bytes = File.ReadAllBytes(texturePath);
                    Require(
                        bytes.Length >= 24 &&
                        ReadBigEndianInt32(bytes, 16) == 64 &&
                        ReadBigEndianInt32(bytes, 20) == 64,
                        $"icon {iconId:00} texture {texture} is a visible 64x64 frame");
                }
            }

            var evaluationSources = new[]
            {
                ("Package_05669", "Textures__AcInfo_03_Eva05.png"),
                ("Package_05666", "Textures__AcInfo_03_Eva04.png"),
                ("Package_05663", "Textures__AcInfo_03_Eva03.png"),
                ("Package_05660", "Textures__AcInfo_03_Eva02.png"),
                ("Package_05657", "Textures__AcInfo_03_Eva01.png")
            };
            foreach (var source in evaluationSources)
            {
                var path = Path.Combine(
                    repository,
                    "extracted",
                    "partition0",
                    "romfs",
                    "Image",
                    source.Item1,
                    source.Item2);
                var bytes = File.ReadAllBytes(path);
                Require(
                    bytes.Length >= 24 &&
                    ReadBigEndianInt32(bytes, 16) == 128 &&
                    ReadBigEndianInt32(bytes, 20) == 128,
                    $"{source.Item2} is a visible 128x128 result texture");
            }

            foreach (var effect in new[]
                     {
                         "sd_01.png", "sd_02.png", "sd_03.png", "sd_05.png",
                         "sd_06.png", "sd_07.png", "sd_08.png", "sd_ase.png",
                         "sd_heart.png", "sd_kira.png"
                     })
            {
                var path = Path.Combine(textureDirectory, effect);
                var bytes = File.ReadAllBytes(path);
                Require(
                    bytes.Length >= 24 &&
                    ReadBigEndianInt32(bytes, 16) > 0 &&
                    ReadBigEndianInt32(bytes, 20) > 0,
                    $"{effect} is a visible original CmdJudge effect texture");
            }
            foreach (var animation in new[]
                     {
                         "Pts_happy_Tag_Act00.bclan.json",
                         "Pts_bad_Tag_Act00.bclan.json",
                         "Pts_ase_Tag_Act00.bclan.json"
                     })
            {
                var document = JObject.Parse(File.ReadAllText(Path.Combine(
                    animationDirectory, animation)));
                Require(
                    document.SelectToken("sections.pat1.end_frame")?.Value<int>() > 0,
                    $"{animation} preserves its original non-empty timeline");
            }

            var nativeRoot = Path.Combine(repository, "resource/models/story-results/native");
            var nativeResults = LovePlusSdResultDocument.FromJson(
                File.ReadAllText(Path.Combine(nativeRoot, "sd_result_contract.json")));
            foreach (var model in nativeResults.models)
            {
                var path = Path.Combine(nativeRoot, model.model);
                Require(
                    File.Exists(path) && new FileInfo(path).Length > 200000,
                    $"{model.model} contains the external animated SD model");
            }
            foreach (var faceBase in nativeResults.results.SelectMany(row => row.faces)
                .Select(face => face.baseTexture).Distinct())
            {
                var path = Path.Combine(nativeRoot, faceBase);
                Require(
                    File.Exists(path) && new FileInfo(path).Length > 1000,
                    $"{faceBase} preserves the SD skin base layer");
            }
        }

        private static LovePlusScheduleCandidate EventCandidateForGirl(int heroineIndex) =>
            new LovePlusScheduleCandidate(
                LovePlusScheduleCandidateSource.SpecialDayFriend,
                new LovePlusScheduleAction(0x1c),
                new LovePlusEventState(
                    type: 2,
                    subtype: 0x07,
                    token: heroineIndex >= 0
                        ? new[] { 0x1400010000040000ul, 0x0b00010000040000ul, 0x0100010000040000ul }[heroineIndex]
                        : 0x10000000d3000000ul,
                    heroineIndex: heroineIndex,
                    metadataIndex: -1,
                    stableEventId: "fixture:schedule-face:" + heroineIndex,
                    schedulePreviewMarker: heroineIndex < 0 ? 3 : (int?)null));

        private static LovePlusScheduleCandidate EventCandidateForCategory(
            byte category,
            int heroineIndex) =>
            new LovePlusScheduleCandidate(
                LovePlusScheduleCandidateSource.PartQuest,
                new LovePlusScheduleAction(category),
                new LovePlusEventState(
                    type: 2,
                    subtype: 0x20,
                    token: 1,
                    heroineIndex: heroineIndex,
                    metadataIndex: category - 0x23,
                    stableEventId: "fixture:schedule-face-category:" + category));

        private static int ReadBigEndianInt32(byte[] bytes, int offset) =>
            bytes[offset] << 24 |
            bytes[offset + 1] << 16 |
            bytes[offset + 2] << 8 |
            bytes[offset + 3];

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Story schedule presentation smoke failed: " + label);
            }
        }
    }
}
