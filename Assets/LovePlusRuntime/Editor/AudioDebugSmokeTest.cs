using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class AudioDebugSmokeTest
    {
        [MenuItem("LovePlus/Verify Audio Debugger M5")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Audio Debugger M5 passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_AUDIO_DEBUGGER_M5_OK");
        }

        private static void RunAll()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var contentRoot = Path.Combine(repository, "build", "LovePlusContentM5", "v1");
            var scan = LovePlusExternalContentScanner.Scan(contentRoot, false);
            Require(scan.Status == LovePlusContentScanStatus.Available, "M5 content scan");
            Require(scan.Packages.Count == 13 && scan.Files.Count == 5070,
                "M5 package/file counts");
            Require(scan.FindPackage(LovePlusAudioContentLibrary.SequencesPackageId).Files.Count == 3365 &&
                    scan.FindPackage(LovePlusAudioContentLibrary.StreamsPackageId).Files.Count == 509 &&
                    scan.FindPackage(LovePlusAudioContentLibrary.VoicesPackageId).Files.Count == 12,
                "portable audio package counts");
            Require(LovePlusAudioContentLibrary.TryCreate(scan, out var library, out var error),
                "audio library: " + error);
            Require(library.Document.entries.Length == 1774 &&
                    library.VoiceCatalog.entries.Length == 12 && library.Items.Count == 1786,
                "catalog item counts");
            Require(library.Items.Count(item =>
                        item.ResourceStatus == LovePlusAudioResourceStatus.Available) == 1750 &&
                    library.Items.Count(item =>
                        item.ResourceStatus == LovePlusAudioResourceStatus.Unavailable) == 36,
                "resource status counts");

            var expectedBgm = new[]
            {
                (16777710u, "BGM_004", 15.867937, 81.323537),
                (16777711u, "BGM_005", 0.786576, 75.506939),
                (16777717u, "BGM_012", 8.751020, 90.000544),
                (16777723u, "BGM_018", 4.211519, 120.000726),
            };
            foreach (var expected in expectedBgm)
            {
                Require(library.Document.TryGet(expected.Item1, out var entry) &&
                        entry.name == expected.Item2 && entry.semantic_family == "background_music" &&
                        entry.layers.Length == 1 && entry.layers[0].assets.Length == 2 &&
                        Near(entry.layers[0].assets[0].duration_seconds, expected.Item3) &&
                        Near(entry.layers[0].assets[1].duration_seconds, expected.Item4),
                    expected.Item2 + " identity and intro/loop");
                foreach (var asset in entry.layers[0].assets)
                {
                    var inspection = library.Inspect(asset);
                    Require(inspection.Status == LovePlusAudioResourceStatus.Available &&
                            File.Exists(inspection.FullPath), expected.Item2 + " external assets");
                    using (var stream = File.OpenRead(inspection.FullPath))
                    {
                        Require(stream.ReadByte() == 'O' && stream.ReadByte() == 'g' &&
                                stream.ReadByte() == 'g' && stream.ReadByte() == 'S',
                            expected.Item2 + " OGG header");
                    }
                }
            }

            Require(library.Document.TryGet(16778052u, out var door) &&
                    door.name == "SAR_SE_DOOR_CHIME" &&
                    door.layers.Single().assets.Single().role == "one_shot",
                "door sound identity");
            Require(library.Document.TryGet(16778310u, out var environment) &&
                    environment.name == "SAR_BG_OUTDOOR_1" &&
                    environment.semantic_family == "environment" &&
                    environment.layers.Single().assets.Any(asset => asset.role == "loop"),
                "environment identity");

            var random = library.Items.First(item =>
                item.Entry != null && item.Entry.UsesPortableRandomSampleScheduler);
            Require(random.ResourceStatus == LovePlusAudioResourceStatus.Available &&
                    random.Entry.variants.Length == 4 &&
                    library.PlaybackLayersFor(random, 5, out var selected).Length > 0 && selected == 1,
                "portable random scheduler debug preview");

            var voice = library.Items.Single(item => item.Voice?.voice_id == 5202u);
            var voiceFile = library.ResolveVoiceFile(voice.Voice);
            Require(voice.ResourceStatus == LovePlusAudioResourceStatus.Available &&
                    voice.Voice.scene_id == "lp2:script:t000" &&
                    LovePlusAudioContentLibrary.ContentPathFor(voice.Voice) ==
                        "audio/voice/t000/voice_005202.wav" &&
                    voiceFile.ExpectedSha256 == voice.Voice.sha256 && File.Exists(voiceFile.FullPath),
                "scene voice closure binding");
            using (var stream = File.OpenRead(voiceFile.FullPath))
            {
                Require(stream.ReadByte() == 'R' && stream.ReadByte() == 'I' &&
                        stream.ReadByte() == 'F' && stream.ReadByte() == 'F',
                    "scene voice WAV header");
            }

            Require(
                LovePlusAudioContentLibrary.StatusForFileStatus(
                    LovePlusContentFileStatus.Missing) == LovePlusAudioResourceStatus.Missing &&
                LovePlusAudioContentLibrary.StatusForFileStatus(
                    LovePlusContentFileStatus.SizeMismatch) == LovePlusAudioResourceStatus.Corrupt &&
                LovePlusAudioContentLibrary.StatusForFileStatus(
                    LovePlusContentFileStatus.HashMismatch) == LovePlusAudioResourceStatus.Corrupt,
                "missing/corrupt resource classification");

            var playerObject = new GameObject("M5 Playback Lifecycle Smoke");
            try
            {
                var player = playerObject.AddComponent<LovePlusAudioDebugPlayback>();
                player.Initialize(library);
                player.SetVolume(0.25f);
                player.SetLoop(false);
                var unavailable = library.Items.Where(item =>
                    item.ResourceStatus == LovePlusAudioResourceStatus.Unavailable).Take(10).ToArray();
                foreach (var item in unavailable)
                {
                    player.Play(item);
                }
                player.Stop("smoke_boundary");
                Require(player.State == LovePlusAudioDebugPlaybackState.Idle &&
                        player.ActiveSourceCount == 0 && player.Generation >= 12 &&
                        player.Logs.Count(log => log.event_name == "unavailable") == 10 &&
                        player.Logs.Last().event_name == "stopped",
                    "rapid unavailable switching and boundary cleanup");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(playerObject);
            }
        }

        private static bool Near(double left, double right) => Math.Abs(left - right) < 0.00001;

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException("Audio Debugger M5 smoke failed: " + label);
            }
        }
    }
}
