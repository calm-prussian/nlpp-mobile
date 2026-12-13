using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class StoryDemoM10SmokeTest
    {
        private static readonly int[] RouteObjects = { 0, 1, 4, 5, 12 };

        [MenuItem("LovePlus/Verify Story Demo M10")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Story Demo M10 passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_STORY_DEMO_M10_OK");
        }

        private static void RunAll()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scenarioRoot = Path.Combine(repository, "resource", "scripts", "runtime", "story_m10");
            var indexPath = Path.Combine(repository, "resource", "scripts", "scene_data_script_chinese_visible",
                "scene_data_index_v1.json");
            var packPath = Path.Combine(repository, "resource", "scripts", "scene_data_script_chinese_visible",
                "loveplus_scene_data_v1.pack");
            var progression = new LovePlusProgressionState();
            progression.OpeningProfile.SetCharacter(0);
            var gameState = new ScenarioGameState();
            // t001 is sampled here outside the full native story prologue. Seed the
            // original Manaka stage-18 flag so the recovered Friend Mode affection
            // cap (250) matches the point in the route that this smoke exercises.
            gameState.WriteBitFlag(0x94000015u, 1u);
            var totalDialogue = 0;
            var totalChoices = 0;
            var totalVoices = 0;

            using (var reader = new SceneDataPackReader(File.ReadAllText(indexPath), packPath))
            {
                var scene = reader.ReadScene("lp2:NLP_01:t001");
                foreach (var objectIndex in RouteObjects)
                {
                    var path = Path.Combine(scenarioRoot,
                        $"NLP_01_t001_object{objectIndex}.scenario.json");
                    Require(File.Exists(path), "route IR exists for object " + objectIndex);
                    var document = ScenarioIrDocument.FromJson(File.ReadAllText(path));
                    var sink = new RecordingSink();
                    var catalog = new SceneDataPresentationCatalog();
                    catalog.Add(document, scene);
                    var commands = LovePlusNativeCommands.CreateDefault(
                        sink, null, null, null, null, null, null, null, catalog);
                    var visible = false;
                    var committedFashionGirls = new List<uint>();
                    LovePlusFriendModePortableCommands.Register(
                        commands,
                        progression,
                        value => visible = value,
                        (girl, command) => Require(girl == 0, command + " targets Manaka"),
                        selector => sink.FaceWindowSelectors.Add(selector),
                        _ => { },
                        commitFashion: committedFashionGirls.Add);
                    foreach (var portableId in new uint[]
                    {
                        1, 33, 34, 295, 296, 297, 583
                    })
                    {
                        Require(commands.GetImplementationStatus(portableId) ==
                                NativeCommandImplementationStatus.Portable,
                            "portable status for " + portableId);
                    }
                    foreach (var verifiedId in new uint[] { 69, 70, 302 })
                    {
                        Require(commands.GetImplementationStatus(verifiedId) ==
                                NativeCommandImplementationStatus.Verified,
                            "verified status for " + verifiedId);
                    }
                    Require(commands.GetImplementationStatus(66) ==
                            NativeCommandImplementationStatus.Verified &&
                            commands.GetImplementationStatus(67) ==
                            NativeCommandImplementationStatus.Verified,
                        "verified status for background fades");

                    var runtime = new ScenarioRuntime(
                        gameState,
                        commands,
                        new SceneDataPresentationDispatchHandler(catalog, sink));
                    var status = runtime.Start(document.RequireObject(objectIndex), 0, null, 500000);
                    var resumes = 0;
                    while (status == ScenarioRuntimeStatus.Suspended && resumes++ < 5000)
                    {
                        var ticket = runtime.PendingTicket;
                        var value = ticket.Kind == ScenarioTicketKind.Choice
                            ? ticket.EncodeChoiceIndex(0)
                            : 0u;
                        status = runtime.Resume(ticket, value, 500000);
                    }
                    Require(status == ScenarioRuntimeStatus.Completed,
                        $"object {objectIndex} completed: {runtime.Error}");
                    Require(resumes < 5000, "object " + objectIndex + " suspension budget");
                    totalDialogue += sink.Dialogues.Count;
                    totalChoices += sink.ChoiceGroups.Count;
                    totalVoices += sink.Voices.Count;
                    Require(!visible || sink.Motions.Count > 0,
                        "visible character has an applied motion in object " + objectIndex);
                    Require(
                        !visible || committedFashionGirls.Contains(0),
                        "on committed the pending fashion state in object " + objectIndex);
                }

                var voiceIds = new HashSet<uint>();
                foreach (var objectIndex in RouteObjects)
                {
                    foreach (var record in scene.RequireObject(objectIndex).records ??
                             Array.Empty<SceneDataRecord>())
                    {
                        foreach (var value in record?.values ?? Array.Empty<SceneDataValue>())
                        {
                            if (value?.voice == null) continue;
                            var voiceId = checked((uint)value.voice.voice_id);
                            voiceIds.Add(voiceId);
                            Require(File.Exists(Path.Combine(repository, "resource", value.voice.wav)),
                                "source voice exists " + voiceId);
                        }
                    }
                }
                Require(voiceIds.Count > 40, "friend route voice closure");
            }

            Debug.Log(
                $"LOVEPLUS_STORY_DEMO_M10_COUNTS: dialogue={totalDialogue}, " +
                $"choices={totalChoices}, voices={totalVoices}");
            Require(totalDialogue >= 110,
                "selected branch reached representative dialogue count: " + totalDialogue);
            Require(totalChoices == 1, "single three-way choice reached");
            Require(totalVoices > 40, "voice cues reached");
            Require(progression.Relationship(0).Tokimeki >= 40,
                "portable original relationship updates applied");
            Require(gameState.SnapshotEncounterLog().Any(value => value == 0),
                "encounter log persisted across route events");
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException("Story Demo M10 smoke failed: " + label);
            }
        }

        private sealed class RecordingSink : IScenarioPresentationSink, IScenarioVoiceSequenceSink
        {
            public List<uint> Voices { get; } = new List<uint>();
            public List<uint> Motions { get; } = new List<uint>();
            public List<SceneDialogueLine> Dialogues { get; } = new List<SceneDialogueLine>();
            public List<IReadOnlyList<SceneChoiceCandidate>> ChoiceGroups { get; } =
                new List<IReadOnlyList<SceneChoiceCandidate>>();
            public List<uint> FaceWindowSelectors { get; } = new List<uint>();

            public void PlayVoice(uint voiceId) => Voices.Add(voiceId);
            public void PlayMotion(uint motionSelector, bool queued) => Motions.Add(motionSelector);
            public void SetFace(uint faceSelector, bool queued) { }
            public void SetBackground(uint backgroundSelector) { }
            public void ShowDialogue(SceneDialogueLine line) => Dialogues.Add(line);
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) =>
                ChoiceGroups.Add(choices);
            public void PlayVoiceSequence(IReadOnlyList<SceneVoiceCue> cues) =>
                Voices.AddRange(cues.Select(value => value.VoiceId));
            public void StopVoiceSequence() { }
        }
    }
}
