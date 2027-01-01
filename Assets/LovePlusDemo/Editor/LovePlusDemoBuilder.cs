using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Demo;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Yarn.Compiler;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDemoBuilder
    {
        private const string ScenePath = "Assets/LovePlusDemo/Scenes/LovePlusDemo.unity";
        private const string YarnProjectPath = "Assets/LovePlusContent/LovePlusDemo/Yarn/Demo.yarnproject";
        private const string ScenarioStreamingDirectory = "resource/streaming/LovePlusDemo/Scenario";
        private const string ScenarioVoiceDirectory = "Assets/LovePlusContent/LovePlusDemo/Audio";
        private const string CharacterDirectory = "Assets/LovePlusContent/LovePlusDemo/Characters";
        private const string FaceLayerDirectory =
            "Assets/LovePlusContent/LovePlusDemo/Characters/FaceLayers";
        private const string MaterialLayerDirectory =
            "Assets/LovePlusContent/LovePlusDemo/Characters/MaterialLayers";
        private const string RuntimeDataDirectory = "Assets/LovePlusContent/LovePlusDemo/Runtime";
        private const string PortableAudioDirectory = "resource/streaming/LovePlusAudio";
        private const string EventSpriteDirectory =
            "resource/streaming/LovePlusDemo/EventSprites";
        private const string EventBackgroundSpriteDirectory =
            "Assets/LovePlusContent/LovePlusDemo/EventBackgroundSprites";
        private const string BackgroundDirectory =
            "Assets/LovePlusContent/LovePlusDemo/Backgrounds/Recovered";
        private const string ScenarioHudClockInfoDirectory =
            "Assets/LovePlusContent/LovePlusDemo/UI/ScenarioHud/ClockInfo";
        private const string ScenarioHudTalkWindowDirectory =
            "Assets/LovePlusContent/LovePlusDemo/UI/ScenarioHud/TalkWindow";
        private const string MyroomUiDirectory =
            "Assets/LovePlusContent/LovePlusDemo/UI/Myroom";
        private const string TodoUiDirectory =
            "Assets/LovePlusContent/LovePlusDemo/UI/Todo";
        private const string SysPopupUiDirectory =
            "Assets/LovePlusContent/LovePlusDemo/UI/SysPopup";
        private const string ScheduleUiDirectory =
            "Assets/LovePlusContent/LovePlusDemo/UI/Schedule";
        private const string TitleUiDirectory =
            "Assets/LovePlusContent/LovePlusDemo/UI/Title";
        private const string OptionUiDirectory =
            "Assets/LovePlusContent/LovePlusDemo/UI/Option";
        private const string FileSelectUiDirectory =
            "Assets/LovePlusContent/LovePlusDemo/UI/FileSelect";
        private const string FileSelectAudioDirectory =
            "Assets/LovePlusContent/LovePlusDemo/Audio/FileSelect";
        private const string MyroomAudioDirectory =
            "Assets/LovePlusContent/LovePlusDemo/Audio/Myroom";
        private const string TitleAudioDirectory =
            "Assets/LovePlusContent/LovePlusDemo/Audio/Title";
        private const string StartupUiDirectory =
            "Assets/Resources/LovePlusDemo/UI/Startup";
        private const string AppIconPath =
            "Assets/LovePlusDemo/Art/NewLovePlusAppIcon.png";
        private const string AndroidDevelopmentOutput =
            "Builds/Android/LovePlusDemo-dev.apk";
        private const string AndroidReleaseCandidateOutput =
            "Builds/Android/LovePlusDemo-rc.apk";
        private static readonly (string SceneId, int[] ObjectIndices)[] DemoSceneClosure =
        {
            ("lp2:script:p000", new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 }),
            ("lp2:script:t000", new[] { 0, 1, 2, 3 }),
            ("lp2:script:k000", new[] { 0, 1, 2, 3 }),
            ("lp2:script:a000", new[] { 0, 1, 2, 3 }),
            ("lp2:script:p800", new[] { 0 }),
            ("lp2:script:p900", new[] { 0 }),
            ("lp2:script:p050", new[] { 0, 1, 2 }),
            ("lp2:NLP_01:t001", new[] { 0, 1, 4, 5, 12 })
        };
        private static readonly List<string> StagedOpeningVoiceAssets = new List<string>();

        [MenuItem("LovePlus/Demo/Rebuild Playable Demo")]
        public static void BuildAll()
        {
            LovePlusSdResultContractSmokeTest.RunFromCommandLine();
            ValidateStoryModeContentForBuild(allowProvisional: true);
            EnsureYarnProject();
            EnsureOriginalScenarioAssets();
            EnsurePresentationAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ValidateOpeningMotionImports();
            ValidateOpeningVoiceImports();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("LovePlus Demo Bootstrap");
            root.AddComponent<LovePlusDemoBootstrap>();

            EditorSceneManager.MarkSceneDirty(scene);
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);

            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            ApplyPlayerSettings();
            AssetDatabase.SaveAssets();

            Debug.Log("LOVEPLUS_DEMO_BUILD_COMPLETE: Open Assets/LovePlusDemo/Scenes/LovePlusDemo.unity and press Play.");
        }

        public static void BuildMacPreview()
        {
            BuildAll();
            EnsurePortableAudioAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var outputPath = Path.GetFullPath("Builds/LovePlusDemo.app");
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = outputPath,
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.Development
            });

            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new System.InvalidOperationException($"LovePlus Mac preview failed: {report.summary.result}");
            }

            Debug.Log($"LOVEPLUS_MAC_PREVIEW_BUILD_COMPLETE: {outputPath}");
        }

        [MenuItem("LovePlus/Demo/Build Android Development APK")]
        public static void BuildAndroidDevelopment()
        {
            BuildAndroid(
                AndroidDevelopmentOutput,
                BuildOptions.Development | BuildOptions.AllowDebugging,
                allowProvisionalStoryMode: true);
        }

        public static void BuildAndroidDevelopmentFromCommandLine() =>
            BuildAndroidDevelopment();

        public static void ApplyBrandingFromCommandLine()
        {
            ApplyPlayerSettings();
            AssetDatabase.SaveAssets();
        }

        public static void EnsureOptionAssetsFromCommandLine()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            EnsureOptionAssets(repository);
            EnsureMyroomUiAssets(repository);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.SaveAssets();
        }

        // Resource-only releases keep the already staged demo closure intact;
        // the external content specification owns its separate no-NLP policy.
        public static void BuildAndroidDevelopmentExistingAssetsFromCommandLine()
        {
            LovePlusSdResultContractSmokeTest.RunFromCommandLine();
            ApplyPlayerSettings();
            ApplyAndroidDevelopmentSettings();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            BuildAndroidPlayer(
                AndroidDevelopmentOutput,
                BuildOptions.Development | BuildOptions.AllowDebugging);
        }

        [MenuItem("LovePlus/Demo/Build Android Loading Validation APK")]
        public static void BuildAndroidLoadingValidationFromCommandLine()
        {
            LovePlusSdResultContractSmokeTest.RunFromCommandLine();
            ApplyPlayerSettings();
            ApplyAndroidDevelopmentSettings();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            BuildAndroidPlayer("Builds/Android/LovePlusDemo-loading-validation.apk",
                BuildOptions.Development | BuildOptions.AllowDebugging);
        }

        // Keep development logging/profiling and the instruction-debug UI,
        // but do not compile managed breakpoint instrumentation into a tester APK.
        // The existing script-debuggable build command remains available above.
        public static void BuildAndroidPresentationTestFromCommandLine()
        {
            LovePlusSdResultContractSmokeTest.RunFromCommandLine();
            LovePlusPresentationLogPolicySmokeTest.RunFromCommandLine();
            ApplyPlayerSettings();
            ApplyAndroidDevelopmentSettings();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            WithPresentationLogPolicy(() => BuildAndroidPlayer(
                "Builds/Android/LovePlusDemo-presentation-test.apk", BuildOptions.Development));
        }

        // A real non-Development player for release-visibility acceptance.
        // This does not claim that all original-game release requirements pass,
        // and does not rebuild or replace the user's staged resource closure.
        [MenuItem("LovePlus/Demo/Build Android Non-Development Validation APK")]
        public static void BuildAndroidNonDevelopmentValidationFromCommandLine()
        {
            LovePlusSdResultContractSmokeTest.RunFromCommandLine();
            LovePlusPresentationLogPolicySmokeTest.RunFromCommandLine();
            ApplyPlayerSettings();
            ApplyAndroidDevelopmentSettings();
            PlayerSettings.SetIl2CppCompilerConfiguration(BuildTargetGroup.Android, Il2CppCompilerConfiguration.Release);
            PlayerSettings.SetIl2CppCodeGeneration(UnityEditor.Build.NamedBuildTarget.Android,
                UnityEditor.Build.Il2CppCodeGeneration.OptimizeSpeed);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            WithPresentationLogPolicy(() => BuildAndroidPlayer(
                "Builds/Android/LovePlusDemo-nondevelopment-validation.apk", BuildOptions.None));
        }

        internal static void WithPresentationLogPolicy(System.Action build)
        {
            // Device profiling: collecting a managed stack for each routine
            // assembly/material log stalls first publication. Keep every log
            // message and all warning/error/exception stacks. Restore editor
            // settings even after a failed build; script-debug builds are unchanged.
            var previous = PlayerSettings.GetStackTraceLogType(LogType.Log);
            try
            {
                PlayerSettings.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
                build();
            }
            finally
            {
                PlayerSettings.SetStackTraceLogType(LogType.Log, previous);
            }
        }

        [MenuItem("LovePlus/Demo/Build Android Release Candidate APK")]
        public static void BuildAndroidReleaseCandidate()
        {
            BuildAndroid(
                AndroidReleaseCandidateOutput,
                BuildOptions.Development |
                BuildOptions.AllowDebugging |
                BuildOptions.CleanBuildCache,
                allowProvisionalStoryMode: false);
        }

        public static void BuildAndroidReleaseCandidateFromCommandLine() =>
            BuildAndroidReleaseCandidate();

        [MenuItem("LovePlus/Demo/Build iOS Development Xcode Project")]
        public static void BuildIosDevelopment()
        {
            // Use the same external-content layout as the Android release.
            var previous = System.Environment.GetEnvironmentVariable("LOVEPLUS_RELEASE_DEVELOPMENT");
            try
            {
                System.Environment.SetEnvironmentVariable("LOVEPLUS_RELEASE_DEVELOPMENT", "1");
                LovePlusOfflineBuilder.BuildIosPlayerFromCommandLine();
            }
            finally { System.Environment.SetEnvironmentVariable("LOVEPLUS_RELEASE_DEVELOPMENT", previous); }
        }

        public static void InspectCharacter()
        {
            const string characterPath = "Assets/LovePlusContent/LovePlusDemo/Characters/manaka_complete_animated.glb";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(characterPath);
            if (prefab == null)
            {
                throw new System.InvalidOperationException("Manaka GLB did not import as a GameObject.");
            }

            var instance = Object.Instantiate(prefab);
            var renderers = instance.GetComponentsInChildren<Renderer>(true);
            Debug.Log($"LOVEPLUS_CHARACTER_INSPECTION: renderers={renderers.Length}");
            foreach (var renderer in renderers)
            {
                Debug.Log($"LOVEPLUS_CHARACTER_RENDERER: {renderer.name}, enabled={renderer.enabled}, bounds={renderer.bounds}");
            }
            Object.DestroyImmediate(instance);
        }

        private static void EnsureYarnProject()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(YarnProjectPath));

            var project = new Project
            {
                SourceFilePatterns = new[] { "*.yarn" },
                ExcludeFilePatterns = new[] { "**/*~/*" },
                BaseLanguage = "ja-JP"
            };

            project.SaveToFile(YarnProjectPath);
            AssetDatabase.ImportAsset(YarnProjectPath, ImportAssetOptions.ForceSynchronousImport);
        }

        private static void EnsureOriginalScenarioAssets()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            EnsureLoverQuizAssets(repository);
            Directory.CreateDirectory(ScenarioStreamingDirectory);
            Directory.CreateDirectory(ScenarioVoiceDirectory);

            var sceneDataIndexPath = Path.Combine(
                repository, "resource", "scripts", "scene_data_script_chinese_visible",
                "scene_data_index_v1.json");
            var sceneDataPackPath = Path.Combine(
                repository, "resource", "scripts", "scene_data_script_chinese_visible",
                "loveplus_scene_data_v1.pack");
            CopyRequiredAsset(
                sceneDataIndexPath,
                Path.Combine(ScenarioStreamingDirectory, "scene_data_index_v1.json"));
            CopyRequiredAsset(
                sceneDataPackPath,
                Path.Combine(ScenarioStreamingDirectory, "loveplus_scene_data_v1.pack"));
            CopyRequiredAsset(
                Path.Combine(repository, "resource", "scripts", "events", "scenarios",
                    "script_t028_object11.annotated.scenario.json"),
                Path.Combine(ScenarioStreamingDirectory, "script_t028_object11.scenario.json"));
            CopyRequiredAsset(
                Path.Combine(repository, "resource", "scripts", "events", "scenarios",
                    "script_t800_object1.annotated.scenario.json"),
                Path.Combine(ScenarioStreamingDirectory, "script_t800_object1.scenario.json"));
            CopyRequiredAsset(
                Path.Combine(repository, "resource", "scripts", "events", "scenarios",
                    "NLP_01_t117_object10.annotated.scenario.json"),
                Path.Combine(ScenarioStreamingDirectory, "NLP_01_t117_object10.scenario.json"));
            foreach (var openingScript in new[]
                     {
                         "p000", "t000", "k000", "a000", "p050", "p800", "p900"
                     })
            {
                CopyRequiredAsset(
                    Path.Combine(repository, "resource", "scripts", "events", "scenarios",
                        $"script_{openingScript}.annotated.scenario.json"),
                    Path.Combine(
                        ScenarioStreamingDirectory,
                        $"script_{openingScript}.scenario.json"));
            }
            foreach (var objectIndex in new[] { 0, 1, 4, 5, 12 })
            {
                CopyRequiredAsset(
                    Path.Combine(repository, "resource", "scripts", "runtime", "story_m10",
                        $"NLP_01_t001_object{objectIndex}.scenario.json"),
                    Path.Combine(ScenarioStreamingDirectory,
                        $"NLP_01_t001_object{objectIndex}.scenario.json"));
            }
            PruneScenarioIrStaging();
            var openingVoiceCount = CopyDemoScenarioVoices(
                repository, sceneDataIndexPath, sceneDataPackPath);
            CopyRequiredAsset(
                Path.Combine(repository, "resource", "audio", "voice", "wav", "066000-066999",
                    "voice_066456.wav"),
                Path.Combine(ScenarioVoiceDirectory, "voice_066456.wav"));

            var dialogueVoices = new[]
            {
                ("007000-007999", "007752"),
                ("008000-008999", "008731"),
                ("008000-008999", "008732"),
                ("008000-008999", "008733"),
                ("008000-008999", "008734"),
                ("008000-008999", "008735"),
                ("008000-008999", "008736"),
                ("008000-008999", "008737"),
                ("008000-008999", "008738"),
                ("084000-084999", "084863"),
            };
            foreach (var (directory, voiceId) in dialogueVoices)
            {
                CopyRequiredAsset(
                    Path.Combine(repository, "resource", "audio", "voice", "wav", directory,
                        $"voice_{voiceId}.wav"),
                    Path.Combine(ScenarioVoiceDirectory, $"voice_{voiceId}.wav"));
            }
            PruneScenarioVoiceStaging(
                new[] { "066456" }.Concat(dialogueVoices.Select(value => value.Item2)));

            Debug.Log(
                "LOVEPLUS_ORIGINAL_SCENARIO_ASSETS_READY: p000/t000 opening + " +
                "p050 contact exchange + five t001 friend-route events + t028/t117 regressions; " +
                $"routeVoices={openingVoiceCount}, ten unique t028 voice clips");
        }

        private static void EnsureLoverQuizAssets(string repository)
        {
            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = Application.platform == RuntimePlatform.OSXEditor ? "/usr/bin/python3" : "python3",
                Arguments = "-m tools.LovePlusLoverQuizCatalog",
                WorkingDirectory = repository,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (var process = System.Diagnostics.Process.Start(startInfo))
            {
                if (process == null)
                    throw new System.InvalidOperationException("Could not stage original Lover quiz resources.");
                var output = process.StandardOutput.ReadToEnd();
                var error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0)
                    throw new System.InvalidOperationException("Original Lover quiz staging failed: " + output + error);
                Debug.Log("LOVEPLUS_LOVER_QUIZ_ASSETS_READY: " + output.Trim());
            }
        }

        private static int CopyDemoScenarioVoices(
            string repository,
            string sceneDataIndexPath,
            string sceneDataPackPath)
        {
            StagedOpeningVoiceAssets.Clear();
            var voices = new SortedDictionary<uint, string>();
            using (var reader = new LovePlus.Scenario.SceneDataPackReader(
                       File.ReadAllText(sceneDataIndexPath), sceneDataPackPath))
            {
                foreach (var (sceneId, objectIndices) in DemoSceneClosure)
                {
                    var scene = reader.ReadScene(sceneId);
                    foreach (var objectIndex in objectIndices)
                    {
                        var sceneObject = scene.RequireObject(objectIndex);
                        foreach (var record in sceneObject.records ??
                                 System.Array.Empty<LovePlus.Scenario.SceneDataRecord>())
                        {
                            foreach (var value in record?.values ??
                                     System.Array.Empty<LovePlus.Scenario.SceneDataValue>())
                            {
                                if (value?.voice == null)
                                {
                                    continue;
                                }
                                var voiceId = checked((uint)value.voice.voice_id);
                                var relativePath = value.voice.wav?.Replace('/', Path.DirectorySeparatorChar);
                                var expectedFileName = $"voice_{voiceId:D6}.wav";
                                if (voiceId == 0 || string.IsNullOrWhiteSpace(relativePath) ||
                                    !value.voice.wav.StartsWith(
                                        "audio/voice/wav/", System.StringComparison.Ordinal) ||
                                    value.voice.wav.Contains("..") ||
                                    Path.GetFileName(relativePath) != expectedFileName)
                                {
                                    throw new System.FormatException(
                                        $"SceneData {sceneObject.id} has an invalid voice path for {voiceId}.");
                                }
                                if (voices.TryGetValue(voiceId, out var existing) &&
                                    existing != relativePath)
                                {
                                    throw new System.FormatException(
                                        $"SceneData voice {voiceId} resolves to both {existing} and {relativePath}.");
                                }
                                voices[voiceId] = relativePath;
                            }
                        }
                    }
                }
            }

            foreach (var voice in voices)
            {
                var destination = Path.Combine(
                    ScenarioVoiceDirectory, $"voice_{voice.Key:D6}.wav").Replace('\\', '/');
                CopyRequiredAsset(
                    Path.Combine(repository, "resource", voice.Value),
                    destination);
                StagedOpeningVoiceAssets.Add(destination);
            }
            Debug.Log(
                $"LOVEPLUS_DEMO_ROUTE_VOICES_READY: scenes={DemoSceneClosure.Length}, " +
                $"objects={DemoSceneClosure.Sum(item => item.ObjectIndices.Length)}, " +
                $"voices={voices.Count}");
            return voices.Count;
        }

        private static void PruneScenarioIrStaging()
        {
            var expected = DemoScenarioIrPaths()
                .Select(Path.GetFullPath)
                .ToHashSet(System.StringComparer.Ordinal);
            var removed = 0;
            foreach (var staged in Directory.GetFiles(
                         ScenarioStreamingDirectory, "*.scenario.json", SearchOption.TopDirectoryOnly))
            {
                if (expected.Contains(Path.GetFullPath(staged)))
                {
                    continue;
                }
                DeleteGeneratedAsset(staged);
                removed++;
            }
            Debug.Log(
                $"LOVEPLUS_SCENARIO_IR_CLOSURE_READY: files={expected.Count}, staleRemoved={removed}");
        }

        private static void PruneScenarioVoiceStaging(IEnumerable<string> extraVoiceIds)
        {
            var expected = StagedOpeningVoiceAssets
                .Select(Path.GetFullPath)
                .ToHashSet(System.StringComparer.Ordinal);
            foreach (var voiceId in extraVoiceIds)
            {
                expected.Add(Path.GetFullPath(Path.Combine(
                    ScenarioVoiceDirectory, $"voice_{voiceId}.wav")));
            }
            var removed = 0;
            foreach (var staged in Directory.GetFiles(
                         ScenarioVoiceDirectory, "voice_*.wav", SearchOption.TopDirectoryOnly))
            {
                if (expected.Contains(Path.GetFullPath(staged)))
                {
                    continue;
                }
                DeleteGeneratedAsset(staged);
                removed++;
            }
            Debug.Log(
                $"LOVEPLUS_SCENARIO_VOICE_CLOSURE_READY: files={expected.Count}, staleRemoved={removed}");
        }

        private static void ValidateOpeningVoiceImports()
        {
            if (StagedOpeningVoiceAssets.Count == 0)
            {
                throw new System.InvalidOperationException(
                    "The p000 opening closure did not stage any voice assets.");
            }
            foreach (var assetPath in StagedOpeningVoiceAssets)
            {
                if (AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath) == null)
                {
                    throw new System.InvalidOperationException(
                        $"The p000 opening voice did not import as an AudioClip: {assetPath}");
                }
            }
            Debug.Log(
                $"LOVEPLUS_P000_VOICE_IMPORTS_VALIDATED: voices={StagedOpeningVoiceAssets.Count}");
        }

        private static void EnsurePresentationAssets()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            Directory.CreateDirectory(CharacterDirectory);
            Directory.CreateDirectory(FaceLayerDirectory);
            Directory.CreateDirectory(MaterialLayerDirectory);
            Directory.CreateDirectory(RuntimeDataDirectory);
            Directory.CreateDirectory(BackgroundDirectory);
            EnsureFriendMailAssets(repository);
            EnsureScenarioHudUiAssets(repository);
            EnsureTitleAssets(repository);
            EnsureOptionAssets(repository);
            EnsureFileSelectAssets(repository);
            DeleteGeneratedAsset(Path.Combine(
                RuntimeDataDirectory, "unity_presentation_v1.json"));
            DeleteGeneratedAsset(Path.Combine(
                RuntimeDataDirectory, "unity_presentation_v2.json"));

            CopyRequiredAsset(
                Path.Combine(repository, "resource", "models", "characters", "manaka",
                    "manaka_t028_presentation_animated.glb"),
                Path.Combine(CharacterDirectory, "manaka_presentation_animated.glb"));
            CopyRequiredAsset(
                Path.Combine(repository, "resource", "models", "characters", "manaka",
                    "manaka_opening_presentation_animated.glb"),
                Path.Combine(CharacterDirectory, "manaka_opening_presentation_animated.glb"));
            CopyRequiredAsset(
                Path.Combine(repository, "resource", "models", "characters", "rinko",
                    "rinko_opening_presentation_animated.glb"),
                Path.Combine(CharacterDirectory, "rinko_opening_presentation_animated.glb"));
            CopyRequiredAsset(
                Path.Combine(repository, "resource", "models", "characters", "nene",
                    "nene_opening_presentation_animated.glb"),
                Path.Combine(CharacterDirectory, "nene_opening_presentation_animated.glb"));
            foreach (var character in new[] { "manaka", "rinko", "nene" })
            {
                CopyRequiredAsset(
                    Path.Combine(repository, "build", "LovePlusTitle", "v1", character,
                        $"{character}_title_presentation_animated.glb"),
                    Path.Combine(CharacterDirectory,
                        $"{character}_title_presentation_animated.glb"));
            }
            foreach (var face in new[]
                     {
                         new { Prefix = "m", Package = "00236" },
                         new { Prefix = "n", Package = "00896" },
                         new { Prefix = "r", Package = "01511" }
                     })
            {
                foreach (var layer in new[] { "face_02", "eye_uru", "eye_light" })
                {
                    CopyRequiredAsset(
                        Path.Combine(repository, "resource", "models", "source_packages",
                            $"Package_{face.Package}",
                            $"Textures__{face.Prefix}_{layer}.png"),
                        Path.Combine(
                            FaceLayerDirectory,
                            $"{face.Prefix}_{layer}.png"));
                }
            }
            foreach (var hair in new[]
                     {
                         new { Package = "00239", Texture = "m_00_000" },
                         new { Package = "00243", Texture = "m_00_004" },
                         new { Package = "00246", Texture = "m_00_007" },
                         new { Package = "00252", Texture = "m_00_013" },
                         new { Package = "00899", Texture = "n_00_000" },
                         new { Package = "00903", Texture = "n_00_004" },
                         new { Package = "00924", Texture = "nene_hairA" },
                         new { Package = "00931", Texture = "n_00_110" },
                         new { Package = "00937", Texture = "n_00_116" },
                         new { Package = "01515", Texture = "r_00_000" },
                         new { Package = "01518", Texture = "r_00_003" },
                         new { Package = "01563", Texture = "r_00_200" },
                         new { Package = "01563", Texture = "r_backhead" },
                         new { Package = "01570", Texture = "r_00_212" },
                         new { Package = "01574", Texture = "r_00_216" }
                     })
            {
                var textureName = hair.Texture == "nene_hairA"
                    ? "Textures__nene_hairA_sp.png"
                    : $"Textures__{hair.Texture}_spe.png";
                CopyRequiredAsset(
                    Path.Combine(repository, "resource", "models", "source_packages",
                        $"Package_{hair.Package}", textureName),
                    Path.Combine(MaterialLayerDirectory, textureName));
            }
            foreach (var legacy in new[]
                     {
                         "manaka_baseline_animated.glb",
                         "rinko_baseline_animated.glb",
                         "nene_baseline_animated.glb"
                     })
            {
                DeleteGeneratedAsset(Path.Combine(CharacterDirectory, legacy));
                DeleteGeneratedAsset(Path.Combine(CharacterDirectory, legacy + ".meta"));
            }
            var runtimeDestination = Path.Combine(
                RuntimeDataDirectory, "unity_presentation_v3.json");
            CopyRequiredAsset(
                Path.Combine(repository, "resource", "animations", "runtime",
                    "unity_presentation_v3.json"),
                runtimeDestination);
            CopyRequiredAsset(
                Path.Combine(repository, "resource", "animations", "runtime",
                    "opening_motion_pack_v1.json"),
                Path.Combine(RuntimeDataDirectory, "opening_motion_pack_v1.json"));
            DeleteGeneratedAsset(Path.Combine(
                RuntimeDataDirectory, "title_girl_pack_v1.json"));
            DeleteGeneratedAsset(Path.Combine(
                RuntimeDataDirectory, "title_girl_pack_v1.json.meta"));
            CopyRequiredAsset(
                Path.Combine(repository, "build", "LovePlusTitle", "v1",
                    "title_presentation_pack_v1.json"),
                Path.Combine(RuntimeDataDirectory, "title_presentation_pack_v1.json"));
            var cameraDestination = Path.Combine(
                RuntimeDataDirectory, "unity_camera_presets_v1.json");
            CopyRequiredAsset(
                Path.Combine(repository, "resource", "animations", "runtime",
                    "unity_camera_presets_v1.json"),
                cameraDestination);
            var backgroundDestination = Path.Combine(
                RuntimeDataDirectory, "unity_backgrounds_v1.json");
            CopyRequiredAsset(
                Path.Combine(repository, "resource", "animations", "runtime",
                    "unity_backgrounds_v1.json"),
                backgroundDestination);
            var fashionSource = Path.Combine(
                repository, "resource", "models", "runtime",
                "unity_fashion_v1.json");
            var removedFashionResources = RemoveStagedFashionResources();
            var audioDestination = Path.Combine(
                RuntimeDataDirectory, "unity_audio_v1.json");
            CopyRequiredAsset(
                Path.Combine(repository, "resource", "audio", "unity_audio_v1.json"),
                audioDestination);
            var eventSpriteDestination = Path.Combine(
                RuntimeDataDirectory, "unity_event_sprites_v1.json");
            CopyRequiredAsset(
                Path.Combine(repository, "resource", "event_sprites",
                    "unity_event_sprites_v1.json"),
                eventSpriteDestination);

            var presentation = LovePlus.Scenario.LovePlusPresentationDocument.FromJson(
                File.ReadAllText(runtimeDestination));
            var cameras = LovePlus.Scenario.LovePlusCameraPresetDocument.FromJson(
                File.ReadAllText(cameraDestination));
            var backgrounds = LovePlus.Scenario.LovePlusBackgroundDocument.FromJson(
                File.ReadAllText(backgroundDestination));
            var fashion = LovePlus.Scenario.LovePlusFashionDocument.FromJson(
                File.ReadAllText(fashionSource));
            var audio = LovePlus.Scenario.LovePlusAudioDocument.FromJson(
                File.ReadAllText(audioDestination));
            var eventSprites = LovePlus.Scenario.LovePlusEventSpriteDocument.FromJson(
                File.ReadAllText(eventSpriteDestination));
            var stagedEventSprites = StageEventSpriteAssets(repository, eventSprites);
            var stagedEventBackgroundSprites =
                StageEventBackgroundSpriteAssets(repository);
            var copiedBackgrounds = new HashSet<string>();
            var copiedBackgroundFiles = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (var name in FriendModeHomeRoomBackgroundNames())
            {
                copiedBackgroundFiles.Add(Path.GetFullPath(Path.Combine(
                    BackgroundDirectory,
                    "Package_00000",
                    name)));
            }
            foreach (var request in CollectScenarioBackgroundRequests())
            {
                foreach (var season in new[] { 0x01u, 0x02u, 0x04u, 0x08u })
                {
                    foreach (var time in new[] { 0x10u, 0x20u, 0x40u })
                    {
                        foreach (var roomStyle in new[] { 0, 1, 2 })
                        {
                            foreach (var state in new[] { -1, 0, 1, 2, 3 })
                            {
                                if (!backgrounds.TryResolve(
                                        request.Selector,
                                        request.OptionMask,
                                        season | time,
                                        new LovePlus.Scenario.LovePlusBackgroundRuntimeState(
                                            roomStyle, state, state, state),
                                        out var resolution) ||
                                    resolution?.Resource == null)
                                {
                                    continue;
                                }
                                StageBackgroundResource(
                                    repository,
                                    resolution.Resource,
                                    copiedBackgrounds,
                                    copiedBackgroundFiles);
                            }
                        }
                    }
                }
            }
            var staleBackgrounds = 0;
            if (Directory.Exists(BackgroundDirectory))
            {
                foreach (var staged in Directory.GetFiles(
                             BackgroundDirectory, "*.jpg", SearchOption.AllDirectories))
                {
                    if (copiedBackgroundFiles.Contains(Path.GetFullPath(staged)))
                    {
                        continue;
                    }
                    DeleteGeneratedAsset(staged);
                    staleBackgrounds++;
                }
            }
            Debug.Log(
                $"LOVEPLUS_PRESENTATION_ASSETS_READY: motions={presentation.motion_selectors.Length}, " +
                $"faces={presentation.face_presets.Length}, cameras={cameras.entries.Length}, " +
                $"backgrounds={backgrounds.selection_rows.Length}, " +
                $"backgroundImages={copiedBackgrounds.Count}, staleBackgrounds={staleBackgrounds}, " +
                $"eventSprites={stagedEventSprites}, " +
                $"eventBackgroundSprites={stagedEventBackgroundSprites}, " +
                $"fashionSelectors={fashion.resources.Length}, " +
                $"audioSelectors={audio.entries.Length}, " +
                $"models=three opening motion packs+manaka presentation+" +
                $"external-only Fashion (removedEmbedded={removedFashionResources})");
        }

        private static void EnsureFriendMailAssets(string repository)
        {
            var destination = Path.Combine(RuntimeDataDirectory, "Mail");
            Directory.CreateDirectory(destination);
            foreach (var name in new[] { "maildic_m", "maildic_r", "maildic_n", "worddic_m", "worddic_r", "worddic_n" })
            {
                CopyRequiredAsset(
                    Path.Combine(
                        repository,
                        "extracted", "patch", "GeneratedMail",
                        name + ".mdc"),
                    Path.Combine(destination, name + ".bytes"));
            }
            // Extract using LovePlusChineseMailDictionary, then compile with
            // LovePlusGeneratedMailNative --stage --dictionary-root extracted/patch/GeneratedMail.
            // Original ARM and the supplied Chinese CIA's six MDC resources.
            CopyRequiredAsset(Path.Combine(repository, "extracted", "code-bin", "generated_mail.json"),
                Path.Combine(destination, "generated_mail.bytes"));
            CopyRequiredAsset(Path.Combine(repository, "extracted", "code-bin", "mail_name_rules.json"),
                Path.Combine(destination, "mail_name_rules.bytes"));
            foreach (var name in new[] { "condition", "sendinfo" })
            {
                CopyRequiredAsset(
                    Path.Combine(
                        repository,
                        "extracted", "partition0", "romfs", "Image", "Package_00092",
                        name + ".mlp"),
                    Path.Combine(destination, name + ".bytes"));
            }
            CopyRequiredAsset(
                Path.Combine(
                    repository,
                    "extracted", "patch", "SystemData", "TextResource",
                    "textresource_jpn.trb"),
                Path.Combine(destination, "textresource_jpn.bytes"));
            CopyRequiredAsset(
                Path.Combine(
                    repository,
                    "extracted", "patch", "SystemData", "TextResource",
                    "textresource_config.trb"),
                Path.Combine(destination, "textresource_config.bytes"));
            CopyRequiredAsset(
                Path.Combine(
                    repository,
                    "extracted", "patch", "SystemData", "TextResource",
                    "textresource_jpn.trb.xlsx"),
                Path.Combine(destination, "textresource_localized.bytes"));
            var profileDestination = Path.Combine(RuntimeDataDirectory, "Profile");
            Directory.CreateDirectory(profileDestination);
            CopyRequiredAsset(
                Path.Combine(
                    repository, "extracted", "partition0", "romfs", "SystemData",
                    "TextResource", "textresource_index_jpn.trb"),
                Path.Combine(profileDestination, "textresource_index_jpn.bytes"));
            CopyRequiredAsset(
                Path.Combine(
                    repository, "extracted", "partition0", "romfs", "SystemData",
                    "TextResource", "textresource_resident_jpn.trb"),
                Path.Combine(profileDestination, "textresource_resident_jpn.bytes"));
            EnsureFriendConditionDatabase(repository);
        }

        private static void EnsureFriendConditionDatabase(string repository)
        {
            const long sourceOffset = 0x289ad000;
            const int byteLength =
                LovePlusFriendConditionDatabase.OriginalByteLength;
            var source = Path.Combine(
                repository, "extracted", "partition0", "romfs", "img.bin");
            if (!File.Exists(source))
            {
                throw new FileNotFoundException(
                    "Original img.bin is required to stage Friend Mode conditions.", source);
            }
            var destinationDirectory = Path.Combine(RuntimeDataDirectory, "FriendMode");
            var destination = Path.Combine(destinationDirectory, "condition_database.bytes");
            Directory.CreateDirectory(destinationDirectory);
            var bytes = new byte[byteLength];
            using (var stream = File.OpenRead(source))
            {
                if (stream.Length < sourceOffset + byteLength)
                {
                    throw new InvalidDataException(
                        "Original img.bin is truncated before logical resource 5379.");
                }
                stream.Position = sourceOffset;
                var read = 0;
                while (read < bytes.Length)
                {
                    var count = stream.Read(bytes, read, bytes.Length - read);
                    if (count <= 0)
                    {
                        throw new EndOfStreamException(
                            "Original img.bin resource 5379 ended unexpectedly.");
                    }
                    read += count;
                }
            }
            string digest;
            using (var sha256 = SHA256.Create())
            {
                digest = string.Concat(sha256.ComputeHash(bytes)
                    .Select(value => value.ToString("x2")));
            }
            if (!string.Equals(
                    digest,
                    LovePlusFriendConditionDatabase.OriginalSha256,
                    System.StringComparison.Ordinal))
            {
                throw new InvalidDataException(
                    "Original img.bin resource 5379 has an unsupported revision: " + digest);
            }
            // Parse as well as hash-lock so a damaged generated asset is rejected
            // at the exact chunk/reference contract before Unity imports it.
            LovePlusFriendConditionDatabase.Parse(bytes);
            File.WriteAllBytes(destination, bytes);
        }

        private static int RemoveStagedFashionResources()
        {
            var keep = new HashSet<string>(
                new[]
                {
                    "manaka_dialogue_animated.glb",
                    "manaka_presentation_animated.glb",
                    "manaka_opening_presentation_animated.glb",
                    "rinko_opening_presentation_animated.glb",
                    "nene_opening_presentation_animated.glb",
                    "manaka_title_presentation_animated.glb",
                    "rinko_title_presentation_animated.glb",
                    "nene_title_presentation_animated.glb"
                },
                System.StringComparer.Ordinal);
            var removed = 0;
            if (Directory.Exists(CharacterDirectory))
            {
                foreach (var path in Directory.GetFiles(
                             CharacterDirectory,
                             "*.glb",
                             SearchOption.TopDirectoryOnly))
                {
                    if (keep.Contains(Path.GetFileName(path)))
                    {
                        continue;
                    }
                    DeleteGeneratedAsset(path);
                    DeleteGeneratedAsset(path + ".meta");
                    removed++;
                }
            }
            var animationDirectory = Path.Combine(
                "Assets", "Resources", "LovePlusDemo", "Animations");
            if (Directory.Exists(animationDirectory))
            {
                foreach (var path in Directory.GetFiles(
                             animationDirectory,
                             "m_hand*.bytes",
                             SearchOption.TopDirectoryOnly))
                {
                    DeleteGeneratedAsset(path);
                    DeleteGeneratedAsset(path + ".meta");
                    removed++;
                }
            }
            foreach (var path in new[]
                     {
                         Path.Combine(
                             RuntimeDataDirectory,
                             "unity_fashion_v1.json"),
                         Path.Combine(
                             "Assets", "Resources", "LovePlusDemo", "Content",
                             "models", "runtime", "unity_fashion_v1.json")
                     })
            {
                if (File.Exists(path))
                {
                    removed++;
                }
                DeleteGeneratedAsset(path);
                DeleteGeneratedAsset(path + ".meta");
            }
            return removed;
        }

        private static int StageEventSpriteAssets(
            string repository,
            LovePlus.Scenario.LovePlusEventSpriteDocument eventSprites)
        {
            var expected = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (var row in eventSprites.rows)
            {
                var package = $"Package_{row.physical_package:00000}";
                var source = Path.Combine(
                    repository,
                    "resource",
                    "textures",
                    "converted",
                    "partition0",
                    "romfs",
                    "Image",
                    package,
                    row.asset);
                var destination = Path.Combine(
                    EventSpriteDirectory,
                    package,
                    row.asset);
                if (!expected.Add(Path.GetFullPath(destination)))
                {
                    continue;
                }
                CopyRequiredAsset(source, destination);
            }

            var removed = 0;
            if (Directory.Exists(EventSpriteDirectory))
            {
                foreach (var staged in Directory.GetFiles(
                             EventSpriteDirectory,
                             "*.png",
                             SearchOption.AllDirectories))
                {
                    if (expected.Contains(Path.GetFullPath(staged)))
                    {
                        continue;
                    }
                    DeleteGeneratedAsset(staged);
                    removed++;
                }
            }
            var stagedCount = Directory.Exists(EventSpriteDirectory)
                ? Directory.GetFiles(
                    EventSpriteDirectory,
                    "*.png",
                    SearchOption.AllDirectories).Length
                : 0;
            if (stagedCount != eventSprites.unique_static_png_count ||
                stagedCount != expected.Count)
            {
                throw new System.InvalidOperationException(
                    "Event sprite staging is not an exact native-table projection: " +
                    $"expected={expected.Count}, staged={stagedCount}, " +
                    $"contract={eventSprites.unique_static_png_count}.");
            }
            Debug.Log(
                $"LOVEPLUS_EVENT_SPRITE_ASSETS_READY: files={stagedCount}, " +
                $"staleRemoved={removed}");
            return stagedCount;
        }

        private static int StageEventBackgroundSpriteAssets(string repository)
        {
            const string package = "Package_05357";
            var sourceDirectory = Path.Combine(
                repository,
                "resource",
                "textures",
                "converted",
                "partition0",
                "romfs",
                "Image",
                package);
            var expected = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (var entry in LovePlusEventBackgroundSpriteData.Entries)
            {
                var asset = entry.Asset + ".png";
                var destination = Path.Combine(
                    EventBackgroundSpriteDirectory,
                    asset);
                expected.Add(Path.GetFullPath(destination));
                CopyRequiredAsset(
                    Path.Combine(sourceDirectory, asset),
                    destination);
            }

            var removed = 0;
            if (Directory.Exists(EventBackgroundSpriteDirectory))
            {
                foreach (var staged in Directory.GetFiles(
                             EventBackgroundSpriteDirectory,
                             "*.png",
                             SearchOption.AllDirectories))
                {
                    if (expected.Contains(Path.GetFullPath(staged)))
                    {
                        continue;
                    }
                    DeleteGeneratedAsset(staged);
                    removed++;
                }
            }

            var stagedCount = Directory.Exists(EventBackgroundSpriteDirectory)
                ? Directory.GetFiles(
                    EventBackgroundSpriteDirectory,
                    "*.png",
                    SearchOption.AllDirectories).Length
                : 0;
            if (stagedCount != expected.Count)
            {
                throw new System.InvalidOperationException(
                    "Event background sprite staging does not match the " +
                    $"native table: expected={expected.Count}, staged={stagedCount}.");
            }
            Debug.Log(
                "LOVEPLUS_EVENT_BACKGROUND_SPRITE_ASSETS_READY: " +
                $"files={stagedCount}, staleRemoved={removed}, source={package}");
            return stagedCount;
        }

        private static void EnsureFashionVisualClosure()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var tool = Path.Combine(
                repository, "tools", "LovePlusFashionClosureBuild.py");
            if (!File.Exists(tool))
            {
                throw new FileNotFoundException(
                    "The LovePlus fashion visual closure builder is missing.", tool);
            }

            var python = Application.platform == RuntimePlatform.OSXEditor &&
                File.Exists("/usr/bin/python3")
                ? "/usr/bin/python3"
                : "python3";
            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = python,
                Arguments = $"\"{tool}\" build",
                WorkingDirectory = repository,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (var process = System.Diagnostics.Process.Start(startInfo))
            {
                if (process == null)
                {
                    throw new System.InvalidOperationException(
                        "Could not start the LovePlus fashion visual closure builder.");
                }
                var output = process.StandardOutput.ReadToEnd();
                var error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    throw new System.InvalidOperationException(
                        $"LovePlus fashion visual closure build failed ({process.ExitCode}).\n" +
                        $"{output}\n{error}");
                }
                Debug.Log(
                    "LOVEPLUS_FASHION_VISUAL_CLOSURE_READY: " +
                    output.Trim().Replace("\n", " | "));
            }
        }

        private static int StageFashionVisualAssets(
            string repository,
            LovePlus.Scenario.LovePlusFashionDocument fashion)
        {
            var copied = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (var variant in fashion.demo_variants)
            {
                StageFashionVisualAsset(
                    repository, variant.character_axis,
                    variant.unity_resource_path, copied);
                if (!string.IsNullOrWhiteSpace(variant.accessory_resource_path))
                {
                    StageFashionVisualAsset(
                        repository, variant.character_axis,
                        variant.accessory_resource_path, copied);
                }
            }
            foreach (var variant in fashion.hair_visual_variants)
            {
                StageFashionVisualAsset(
                    repository,
                    variant.character_axis,
                    variant.unity_resource_path,
                    copied);
            }
            foreach (var variant in fashion.item_visual_variants.Where(value =>
                         value.portable_visual_status == "ready"))
            {
                StageFashionVisualAsset(
                    repository,
                    variant.character_axis,
                    variant.unity_resource_path,
                    copied);
            }
            foreach (var poseResourcePath in fashion.item_visual_variants
                         .Where(value =>
                             value.portable_visual_status == "ready" &&
                             !string.IsNullOrWhiteSpace(
                                 value.portable_pose_resource_path))
                         .Select(value => value.portable_pose_resource_path)
                         .Distinct(System.StringComparer.Ordinal))
            {
                const string animationPrefix =
                    "LovePlusDemo/Animations/m_hand";
                if (!poseResourcePath.StartsWith(
                        animationPrefix,
                        System.StringComparison.Ordinal) ||
                    poseResourcePath.Length != animationPrefix.Length + 3 ||
                    !int.TryParse(
                        poseResourcePath.Substring(animationPrefix.Length),
                        out var handIndex))
                {
                    throw new System.FormatException(
                        $"Unexpected portable item pose: {poseResourcePath}");
                }
                CopyRequiredAsset(
                    Path.Combine(
                        repository,
                        "resource",
                        "animations",
                        "source_clips",
                        "Package_03557",
                        $"m_hand{handIndex:000}.mot"),
                    Path.Combine(
                        "Assets",
                        "Resources",
                        "LovePlusDemo",
                        "Animations",
                        $"m_hand{handIndex:000}.bytes"));
            }
            return copied.Count;
        }

        private static void StageFashionVisualAsset(
            string repository,
            int characterAxis,
            string unityResourcePath,
            ISet<string> copied)
        {
            const string prefix = "LovePlusDemo/Characters/";
            if (string.IsNullOrWhiteSpace(unityResourcePath) ||
                !unityResourcePath.StartsWith(prefix, System.StringComparison.Ordinal) ||
                unityResourcePath.Contains(".."))
            {
                throw new System.FormatException(
                    $"Unexpected LovePlus fashion resource path: {unityResourcePath}");
            }
            if (!copied.Add(unityResourcePath))
            {
                return;
            }
            var character = LovePlus.Scenario.LovePlusCharacterAxes
                .CharacterNameFromPresentationAxis(characterAxis);
            var relative = unityResourcePath.Substring(prefix.Length) + ".glb";
            CopyRequiredAsset(
                Path.Combine(
                    repository, "resource", "models", "characters",
                    character, relative),
                Path.Combine("Assets", "Resources", prefix, relative));
        }

        private static void EnsureTitleAssets(string repository)
        {
            Directory.CreateDirectory(TitleUiDirectory);
            Directory.CreateDirectory(TitleAudioDirectory);
            Directory.CreateDirectory(StartupUiDirectory);
            DeleteGeneratedAsset(Path.Combine(
                TitleAudioDirectory, "BGM_001_intro.ogg"));
            DeleteGeneratedAsset(Path.Combine(
                TitleAudioDirectory, "BGM_001_loop.ogg"));
            foreach (var startup in new[]
                     {
                         new { Package = 89, File = "KONAMI_CI_240X400.png" },
                         new { Package = 89, File = "ProductionLogo_240X320.png" },
                         new { Package = 5645, File = "loadingicon_00.png" }
                     })
            {
                CopyRequiredAsset(
                    Path.Combine(
                        LocalizedImageDirectory(repository, startup.Package),
                        startup.File),
                    Path.Combine(StartupUiDirectory, startup.File));
            }
            var titleTextureDirectory = LocalizedImageDirectory(
                repository, 5251, "Title", "timg");
            foreach (var source in Directory.GetFiles(
                         titleTextureDirectory, "*.png", SearchOption.TopDirectoryOnly))
            {
                CopyRequiredAsset(
                    source,
                    Path.Combine(TitleUiDirectory, Path.GetFileName(source)));
            }

            var commonTitleBackgroundDirectory = LocalizedImageDirectory(
                repository, 5531, "Title_BG", "timg");
            var commonTitleBackgroundDestination = Path.Combine(
                TitleUiDirectory, "Backgrounds", "Common");
            Directory.CreateDirectory(commonTitleBackgroundDestination);
            foreach (var source in Directory.GetFiles(
                         commonTitleBackgroundDirectory, "*.png",
                         SearchOption.TopDirectoryOnly))
            {
                CopyRequiredAsset(
                    source,
                    Path.Combine(
                        commonTitleBackgroundDestination,
                        Path.GetFileName(source)));
            }

            var backgroundPackages = new[]
            {
                new { Variant = 0, Package = 5518 },
                new { Variant = 2, Package = 5520 },
                new { Variant = 5, Package = 5523 },
                new { Variant = 7, Package = 5525 },
                new { Variant = 9, Package = 5527 },
                new { Variant = 10, Package = 5528 },
                new { Variant = 11, Package = 5529 },
                new { Variant = 12, Package = 5530 }
            };
            foreach (var background in backgroundPackages)
            {
                var sourceDirectory = LocalizedImageDirectory(
                    repository,
                    background.Package,
                    $"Title_BG{background.Variant:00}",
                    "timg");
                var destinationDirectory = Path.Combine(
                    TitleUiDirectory, "Backgrounds", $"BG{background.Variant:00}");
                Directory.CreateDirectory(destinationDirectory);
                foreach (var source in Directory.GetFiles(
                             sourceDirectory, "*.png", SearchOption.TopDirectoryOnly))
                {
                    CopyRequiredAsset(
                        source,
                        Path.Combine(destinationDirectory, Path.GetFileName(source)));
                }
            }

            var streamDirectory = Path.Combine(
                repository, "resource", "audio", "portable", "streams");
            foreach (var audio in new[]
                     {
                         new
                         {
                             Source = "STRM_BGM_NLPP_001.intro.ogg",
                             Destination = "STRM_BGM_NLPP_001_intro.ogg"
                         },
                         new
                         {
                             Source = "STRM_BGM_NLPP_001.loop.ogg",
                             Destination = "STRM_BGM_NLPP_001_loop.ogg"
                         }
                     })
            {
                CopyRequiredAsset(
                    Path.Combine(streamDirectory, audio.Source),
                    Path.Combine(TitleAudioDirectory, audio.Destination));
            }

            var sequenceDirectory = Path.Combine(
                repository, "resource", "audio", "portable", "sequences", "LP2_CTR");
            foreach (var audio in new[]
                     {
                         new
                         {
                             Source = "0791_SAR_SE_SYS_M_KETTEI_layer00.ogg",
                             Destination = "SAR_SE_SYS_M_KETTEI.ogg"
                         },
                         new
                         {
                             Source = "0793_SAR_SE_SYS_CURSOL_layer00.ogg",
                             Destination = "SAR_SE_SYS_CURSOL.ogg"
                         },
                         new
                         {
                             Source = "0795_SAR_SE_SYS_CANCEL_layer00.ogg",
                             Destination = "SAR_SE_SYS_CANCEL.ogg"
                         }
                     })
            {
                CopyRequiredAsset(
                    Path.Combine(sequenceDirectory, audio.Source),
                    Path.Combine(TitleAudioDirectory, audio.Destination));
            }
            Debug.Log(
                "LOVEPLUS_TITLE_LOCALIZED_ASSETS_READY: title=Package_05251, " +
                "backgrounds=2/5/7/9/10/11/12, " +
                "audio=STRM_BGM_NLPP_001+system SE, " +
                "TitleGirl=Package_03631..03633");
        }

        private static void EnsureOptionAssets(string repository)
        {
            Directory.CreateDirectory(OptionUiDirectory);
            var sourceDirectory = Path.Combine(
                repository, "resource", "textures", "converted", "partition0",
                "romfs", "Image", "Package_05237", "Option", "timg");
            var required = new[]
            {
                "ItemArrow01_L.png",
                "Opt_Btn_base.png",
                "Opt_HelpBtn_A_A.png",
                "Opt_HelpBtn_A_B.png",
                "Opt_HelpBtn_B_A.png",
                "Opt_HelpBtn_B_B.png",
                "Opt_Knob.png",
                "Opt_Knob_EF.png",
                "Opt_MesDisp_0.png",
                "Opt_MesDisp_1.png",
                "Opt_MesDisp_2.png",
                "Opt_MesDisp_3.png",
                "Opt_MesDisp_4.png",
                "Opt_MesDisp_5.png",
                "Opt_MesDisp_6.png",
                "Opt_MesDisp_7.png",
                "Opt_MesDisp_8.png",
                "Opt_Num_L1.png",
                "Opt_Num_L2.png",
                "Opt_Num_L3.png",
                "Opt_Num_L4.png",
                "Opt_Num_S1.png",
                "Opt_Num_S2.png",
                "Opt_Num_S3.png",
                "Opt_Num_S4.png",
                "Opt_Scn_BG.png",
                "Opt_Slit_00.png",
                "Opt_Slit_01.png",
                "Opt_Slit_02.png",
                "Opt_TxtItem_Help.png",
                "Opt_TxtItem_Message.png",
                "Opt_confMIC_bar_00.png",
                "Opt_confMIC_bar_02.png",
                "Opt_txtItem_BGM.png",
                "Opt_txtItem_MIC.png",
                "Opt_txtItem_SE.png",
                "Opt_txtItem_VOICE.png"
            };
            foreach (var file in required)
            {
                CopyRequiredAsset(
                    Path.Combine(sourceDirectory, file),
                    Path.Combine(OptionUiDirectory, file));
            }
            Debug.Log(
                "LOVEPLUS_OPTION_ORIGINAL_ASSETS_READY: " +
                "code.bin Lyt_Opt_Scene@0x002d3180 + " +
                "Lyt_Opt_Sound@0x002d3cb0, package=05237, " +
                $"textures={required.Length}");
        }

        private static void EnsureFileSelectAssets(string repository)
        {
            Directory.CreateDirectory(FileSelectUiDirectory);
            Directory.CreateDirectory(FileSelectAudioDirectory);
            var sourceDirectory = Path.Combine(
                repository, "resource", "textures", "converted", "partition0",
                "romfs", "Image", "Package_05142", "FileSelect", "timg");
            var required = new[]
            {
                "D_Select_icon02.png",
                "D_Select_icon03.png",
                "D_Select_icon04.png",
                "D_Select_Chr00.png",
                "D_Select_Chr01.png",
                "D_Select_Chr02.png",
                "D_Select_Chr03.png",
                "D_Select_Chr04.png",
                "D_Select_Chr05.png",
                "D_Select_face_plate00.png",
                "D_Select_face_name00.png",
                "D_Select_face_name01.png",
                "D_Select_face_name02.png",
                "D_Select_face_txt00.png",
                "D_Select_face_txt01.png",
                "D_Select_big_data01.png",
                "D_Select_big_data02.png",
                "D_Select_big_data03.png",
                "D_Select_big_data_t01.png",
                "D_Select_big_data_t02.png",
                "D_Select_big_data_t03.png",
                "D_Select_face_mark.png",
                "D_Select_face_mark01.png",
                "D_Select_arrow_a.png",
                "D_Select_txt01.png"
            };
            foreach (var file in required)
            {
                CopyRequiredAsset(
                    Path.Combine(sourceDirectory, file),
                    Path.Combine(FileSelectUiDirectory, file));
            }
            var sequenceDirectory = Path.Combine(
                repository, "resource", "audio", "portable", "sequences", "LP2_CTR");
            foreach (var audio in new[]
                     {
                         new
                         {
                             Source = "0791_SAR_SE_SYS_M_KETTEI_layer00.ogg",
                             Destination = "SAR_SE_SYS_M_KETTEI.ogg"
                         },
                         new
                         {
                             Source = "0792_SAR_SE_SYS_M_SELECT_layer00.ogg",
                             Destination = "SAR_SE_SYS_M_SELECT.ogg"
                         },
                         new
                         {
                             Source = "0795_SAR_SE_SYS_CANCEL_layer00.ogg",
                             Destination = "SAR_SE_SYS_CANCEL.ogg"
                         }
                     })
            {
                CopyRequiredAsset(
                    Path.Combine(sequenceDirectory, audio.Source),
                    Path.Combine(FileSelectAudioDirectory, audio.Destination));
            }
            Debug.Log(
                "LOVEPLUS_FILE_SELECT_ORIGINAL_ASSETS_READY: " +
                "package=Package_05142, cards=01/02/03+labels+cross-marks, " +
                "arrow=a, prompt=txt01, " +
                "audio=0x01000317/0x01000318/0x0100031B");
        }

        private static void EnsureScenarioHudUiAssets(string repository)
        {
            var clockInfoSource = Path.Combine(
                repository, "resource", "textures", "converted", "partition0",
                "romfs", "Image", "Package_05380", "ClockInfo", "timg");
            var talkWindowSource = Path.Combine(
                repository, "resource", "textures", "converted", "partition0",
                "romfs", "Image", "Package_05355");
            var clockInfoAssets = new[]
            {
                "common_BG_top320_00",
                "common_BG_top320_01",
                "common_BG_top320_02",
                "common_BG_top320_03",
                "common_BG_top320_04",
                "main_left_topflame",
                "main_left_underflame",
                "main_left_anime_plus00",
                "main_left_anime_plus01",
                "main_left_anime_plus02",
                "main_left_anime_plus03",
                "main_left_anime_under_plus00",
                "main_left_anime_under_plus01",
                "main_left_anime_under_plus02",
                "main_left_anime_under_plus03",
                "main_left_anime_under_plus04",
                "main_left_seazon_spring",
                "main_left_seazon_summer",
                "main_left_seazon_autumn",
                "main_left_seazon_winter",
                "main_left_tex_haru",
                "main_left_tex_natu",
                "main_left_tex_aki",
                "main_left_tex_fuyu",
                "main_left_tex_0",
                "main_left_tex_1",
                "main_left_tex_2",
                "main_left_tex_3",
                "main_left_tex_4",
                "main_left_tex_5",
                "main_left_tex_6",
                "main_left_tex_7",
                "main_left_tex_8",
                "main_left_tex_9",
                "main_left_tex_nannichime",
                "main_left_tex_week_mon",
                "main_left_tex_week_tue",
                "main_left_tex_week_wed",
                "main_left_tex_week_thu",
                "main_left_tex_week_fri",
                "main_left_tex_week_sat",
                "main_left_tex_week_sun",
                "main_left_friend",
                "main_left_real",
                "main_left_marutuki_mounth",
                "main_left_tex_month1",
                "main_left_tex_month2",
                "main_left_tex_month3",
                "main_left_tex_month4",
                "main_left_tex_month5",
                "main_left_tex_month6",
                "main_left_tex_month7",
                "main_left_tex_month8",
                "main_left_tex_month9",
                "main_left_tex_month10",
                "main_left_tex_month11",
                "main_left_tex_month12",

                "main_left_icon_type",
                "main_left_icon_type00",
                "main_left_icon_type01",
                "main_left_icon_type02",
                "main_left_icon_type03",
                "main_left_icon_type04",
                "main_left_icon_feeling",
                "main_left_icon_manaka_feel00",
                "main_left_icon_manaka_feel01",
                "main_left_icon_manaka_feel02",
                "main_left_icon_rinko_feel00",
                "main_left_icon_rinko_feel01",
                "main_left_icon_rinko_feel02",
                "main_left_icon_nene_feel00",
                "main_left_icon_nene_feel01",
                "main_left_icon_nene_feel02"
            };
            var talkWindowAssets = new[]
            {
                "dat_talkwin_base_00",
                "dat_talkwin_base_01",
                "dat_talkwin_base02",
                "dat_talkwin_base02_01",
                "dat_talkwin_base02_02",
                "dat_talkwin_n_pl_01",
                "dat_talkwin_autoplay_icon",
                "dat_talkwin_autoplay_off",
                "dat_talkwin_autoplay_off_t",
                "dat_talkwin_autoplay_on",
                "dat_talkwin_autoplay_on_t",
                "dat_talkwin_show",
                "dat_talkwin_show_on",
                "dat_talkwin_next_off",
                "dat_talkwin_next_on"
            };

            foreach (var asset in clockInfoAssets)
            {
                CopyRequiredAsset(
                    Path.Combine(clockInfoSource, asset + ".png"),
                    Path.Combine(ScenarioHudClockInfoDirectory, asset + ".png"));
            }
            foreach (var asset in talkWindowAssets)
            {
                CopyRequiredAsset(
                    Path.Combine(talkWindowSource, asset + ".png"),
                    Path.Combine(ScenarioHudTalkWindowDirectory, asset + ".png"));
            }
            Debug.Log(
                $"LOVEPLUS_SCENARIO_HUD_UI_READY: clockInfo={clockInfoAssets.Length}, " +
                $"talkWindow={talkWindowAssets.Length}");
            EnsureMyroomUiAssets(repository);
        }

        private static void EnsureMyroomUiAssets(string repository)
        {
            var myroomSource = Path.Combine(
                repository, "resource", "textures", "converted", "partition0",
                "romfs", "Image", "Package_05360", "Myroom", "timg");
            var myroomAssets = new[]
            {
                "main_flame_RGBA4",
                "main_flame01_RGBA4",
                "main_flame02_RGBA4",
                "common_flame_RGBA4",
                "common_flameON_RGBA4",
                "common_BG_top_RGBA4",
                "common_BG_top240_00",
                "common_BG_top240_01",
                "common_BG_top240_02",
                "common_BG_top240_03",
                "common_BG_top240_04",
                "common_modoru_RGBA4",
                "main_icon_scdule_RGBA4_NEW",
                "main_icon_mail_RGBA4_NEW",
                "main_icon_tel_RGBA4_NEW",
                "main_icon_tel_muve_RGBA4_NEW",
                "common_icon_sleep",
                "common_icon_date",
                "common_icon_trip",
                "main_tex_detoniiku_RGBA4_NEW",
                "main_tex_ryokouiku_RGBA4_NEW",
                "main_icon_sleep_on_RGBA4",
                "main_icon_plus_RGBA4_NEW",
                "main_tex_yotei_RGBA4_NEW",
                "main_tex_mail_RGBA4_NEW",
                "main_tex_tel_RGBA4_NEW",
                "main_tex_sleep_RGBA4_NEW",
                "common_icon_calender_RGBA4",
                "common_icon_web_RGBA4",
                "common_icon_map_RGBA4",
                "common_icon_MYdata_RGBA4",
                "common_icon_option_RGBA4",
                "common_icon_game_RGBA4",
                "common_icon_album_RGBA4",
                "common_icon_save_RGBA4",
                "common_icon_new_RGBA4"
            };
            foreach (var asset in myroomAssets)
            {
                CopyRequiredAsset(
                    Path.Combine(myroomSource, asset + ".png"),
                    Path.Combine(MyroomUiDirectory, asset + ".png"));
            }

            // Home action/status layers are separate original assets. Keep these
            // copies in the same external UI import flow as the other Myroom art.
            foreach (var asset in new[] { "main_icon_love_RGBA4", "main_icon_special_maru_1RGBA4" })
                CopyRequiredAsset(Path.Combine(myroomSource, asset + ".png"),
                    Path.Combine(MyroomUiDirectory, asset + ".png"));
            var homeActionSource = Path.Combine(repository, "resource", "textures", "converted",
                "partition0", "romfs", "Image", "Package_04172", "CmdJudge", "timg");
            foreach (var asset in new[] { "AcInfo_01_Plate01", "AcInfo_01_Plate_b", "Scd_Acticon_L_38_00", "Scd_Acticon_L_02_00" })
                CopyRequiredAsset(Path.Combine(homeActionSource, asset + ".png"),
                    Path.Combine("Assets/LovePlusContent/LovePlusDemo/UI/HomeAction", asset + ".png"));

            // Generic NW4C UI callbacks used by Myroom call selector
            // 0x0100031A (SAR_SE_SYS_KETTEI), not FileSelect's M_KETTEI.
            CopyRequiredAsset(
                Path.Combine(
                    repository, "resource", "audio", "portable", "sequences", "LP2_CTR",
                    "0794_SAR_SE_SYS_KETTEI_layer00.ogg"),
                Path.Combine(MyroomAudioDirectory, "SAR_SE_SYS_KETTEI.ogg"));

            // The 自宅 screen composes the complete original selector-489 room
            // JPEG space (three styles x four seasons x four time indices).
            var roomBackgroundSource = Path.Combine(
                repository, "resource", "backgrounds", "source_jpeg", "Package_00000");
            var roomBackgroundTarget = Path.Combine(BackgroundDirectory, "Package_00000");
            var roomBackgrounds = 0;
            foreach (var name in FriendModeHomeRoomBackgroundNames())
            {
                CopyRequiredAsset(
                    Path.Combine(roomBackgroundSource, name),
                    Path.Combine(roomBackgroundTarget, name));
                roomBackgrounds++;
            }
            Debug.Log(
                $"LOVEPLUS_MYROOM_UI_READY: textures={myroomAssets.Length}, " +
                "audio=0x0100031A, " +
                $"roomBackgrounds={roomBackgrounds}");
            EnsureRoomSubpageUiAssets(repository);
            EnsureTodoUiAssets(repository);
            EnsureSysPopupUiAssets(repository);
            EnsureScheduleUiAssets(repository);
        }

        private static void EnsureRoomSubpageUiAssets(string repository)
        {
            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = Application.platform == RuntimePlatform.OSXEditor ? "/usr/bin/python3" : "python3",
                Arguments = "-m tools.LovePlusRoomSubpageAssets",
                WorkingDirectory = repository,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (var process = System.Diagnostics.Process.Start(startInfo))
            {
                if (process == null) throw new System.InvalidOperationException("Could not stage room subpage resources.");
                var output = process.StandardOutput.ReadToEnd();
                var error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0)
                    throw new System.InvalidOperationException("Room subpage staging failed: " + output + error);
                Debug.Log("LOVEPLUS_ROOM_SUBPAGE_ASSETS_READY: " + output.Trim());
            }
        }

        private static void EnsureTodoUiAssets(string repository)
        {
            // MenuQuestTop/List/History/Info live in Package_05243 in the
            // partition0 conversion. My Data's page titles are owned by the
            // separate MyroomHeader package, just as code.bin's UI owner does.
            var questSource = Path.Combine(
                repository, "resource", "textures", "converted", "partition0",
                "romfs", "Image", "Package_05243", "Quest", "timg");
            var headerSource = Path.Combine(
                repository, "resource", "textures", "converted", "partition0",
                "romfs", "Image", "Package_05549", "MyroomHeader", "timg");
            var questAssets = new[]
            {
                "Quest_Btn01_base",
                "Quest_Btn01_On",
                "Quest_Btn01_Line",
                "Quest_Btn02_base",
                "Quest_Btn02_On",
                "Quest_Btn02_line",
                "Quest_Face_01",
                "Quest_Face_02",
                "Quest_Face_03",
                "Quest_Icon_00",
                "Quest_Icon_01",
                "Quest_Icon_02",
                "Quest_Icon_03",
                "Quest_TitPanel",
                "Quest_TitPanel_02",
                "Quest_Win01a",
                "Quest_Win01b"
            };
            foreach (var asset in questAssets)
            {
                CopyRequiredAsset(
                    Path.Combine(questSource, asset + ".png"),
                    Path.Combine(TodoUiDirectory, asset + ".png"));
            }
            // Stage original Lyt_Scd_Result dotted heart icons (Heat01 locked gray, Heat02 unlocked pink).
            var scdStatusSource = Path.Combine(
                repository, "resource", "textures", "converted", "partition0",
                "romfs", "Image", "Package_05245", "ScdStatus", "timg");
            CopyRequiredAsset(
                Path.Combine(scdStatusSource, "Scd_Result_Icon_Heat01.png"),
                Path.Combine(TodoUiDirectory, "Scd_Result_Icon_Heat01.png"));
            CopyRequiredAsset(
                Path.Combine(scdStatusSource, "Scd_Result_Icon_Heat02.png"),
                Path.Combine(TodoUiDirectory, "Scd_Result_Icon_Heat02.png"));
            // Keep legacy neutral heart for backward compatibility with older scenes/tests.
            CopyRequiredAsset(
                Path.Combine(repository, "resource", "textures", "converted", "partition0",
                    "romfs", "Image", "Package_04136", "HeartOff.png"),
                Path.Combine(TodoUiDirectory, "Achievement_Heart.png"));
            var headerAssets = new[]
            {
                "mydata_toptex_RGBA4",
                "mydata_toptex_01",
                "mydata_toptex_02",
                "mydata_toptex_03",
                "mydata_toptex_04"
            };
            foreach (var asset in headerAssets)
            {
                CopyRequiredAsset(
                    Path.Combine(headerSource, asset + ".png"),
                    Path.Combine(TodoUiDirectory, asset + ".png"));
            }
            CopyRequiredAsset(
                Path.Combine(
                    repository, "tools", "assets", "todo", "common_icon_new_HD.png"),
                Path.Combine(TodoUiDirectory, "common_icon_new_HD.png"));
            for (var index = 1; index <= 3; index++)
            {
                var asset = $"Quest_Face_0{index}_soft.png";
                CopyRequiredAsset(
                    Path.Combine(repository, "tools", "assets", "todo", asset),
                    Path.Combine(TodoUiDirectory, asset));
            }
            Debug.Log(
                $"LOVEPLUS_TODO_UI_READY: questTextures={questAssets.Length}, " +
                $"headerTextures={headerAssets.Length}, hdNew=1, softenedFaces=3");
        }

        private static void EnsureSysPopupUiAssets(string repository)
        {
            // code.bin references these C_Com_Win assets through the shared
            // SysPopup package; they are the exact window and button artwork
            // visible in Myroom's save confirmation sequence.
            var source = Path.Combine(
                repository, "resource", "textures", "converted", "partition0",
                "romfs", "Image", "Package_05249", "SysPopup", "timg");
            var assets = new[]
            {
                "C_Com_Win01",
                "C_Com_Win_Btn_No_Off",
                "C_Com_Win_Btn_No_Press",
                "C_Com_Win_Btn_Yes_Off",
                "C_Com_Win_Btn_Yes_Press",
                "C_Com_Win01_Obj01"
            };
            foreach (var asset in assets)
            {
                CopyRequiredAsset(
                    Path.Combine(source, asset + ".png"),
                    Path.Combine(SysPopupUiDirectory, asset + ".png"));
            }
            Debug.Log($"LOVEPLUS_SYS_POPUP_UI_READY: textures={assets.Length}");
        }

        private static IEnumerable<string> FriendModeHomeRoomBackgroundNames()
        {
            for (var style = 0; style <= 2; style++)
            {
                for (var variant = 0; variant <= 3; variant++)
                {
                    for (var time = 0; time <= 3; time++)
                    {
                        yield return $"bg_{style:0000}_{variant}{time}.jpg";
                    }
                }
            }
        }

        /// <summary>
        /// The 日程 screen merges the original two 3DS screens: ScdStatus for the
        /// ability meters and Schedule for the four time-slot selectors.
        /// </summary>
        private static void EnsureScheduleUiAssets(string repository)
        {
            var timelineSource = Path.Combine(
                repository, "resource", "textures", "converted", "partition0",
                "romfs", "Image", "Package_05246", "Schedule", "timg");
            var statusSource = Path.Combine(
                repository, "resource", "textures", "converted", "partition0",
                "romfs", "Image", "Package_05245", "ScdStatus", "timg");
            var timelineAssets = new[]
            {
                "Scd_TimeLine_Morning",
                "Scd_TimeLine_DayTime",
                "Scd_TimeLine_Evening",
                "Scd_TimeLine_Night",
                "ItemArrow01_L",
                "Scd_TimeLine_FaceIcon_M",
                "Scd_TimeLine_FaceIcon_N",
                "Scd_TimeLine_FaceIcon_Q",
                "Scd_TimeLine_FaceIcon_R",
                "Scd_TimeLine_Btn01_Obj01"
            };
            var statusAssets = new[]
            {
                "Scd_Status_Tit_M",
                "Scd_Status_Tit_K",
                "Scd_Status_Tit_S",
                "Scd_Status_Tit_C",
                "Scd_Status_Gage",
                "Scd_Status_Up",
                "Scd_Status_Down",
                "Scd_Status_Arrow_U",
                "Scd_Status_Arrow_D",
                "Scd_Status_Win01",
                "Scd_Status_Win02",
                "Scd_Status_Heart_Mv",
                "Scd_Status_Heart_Kw",
                "Scd_Status_Heart_Sn",
                "Scd_Status_Heart_Cm",
                "Scd_black_00"
            };
            // The ability meters use the boyfriend-schedule status plate and the
            // spot-select ability icons and UP/DOWN markers.
            var kareshiSource = Path.Combine(
                repository, "resource", "textures", "converted", "partition0",
                "romfs", "Image", "Package_05244", "ScdKareshi", "timg");
            var spotSource = Path.Combine(
                repository, "resource", "textures", "converted", "partition0",
                "romfs", "Image", "Package_04065", "map_layout", "timg");
            var providedStatusIconSource = spotSource;
            var headerSource = Path.Combine(
                repository, "resource", "textures", "converted", "partition0",
                "romfs", "Image", "Package_05549", "MyroomHeader", "timg");
            var confirmFooterSource = Path.Combine(
                repository, "resource", "textures", "converted", "partition0",
                "romfs", "Image", "Package_05197", "Mail", "timg");
            LovePlusMailUiAssets.StageOriginal();
            LovePlusGalleryUiAssets.StageOriginal();
            // 2ada08 and the original 6x4 popup map selector i to emoji_(i+1).
            for (var emoji = 1; emoji <= LovePlus.Scenario.LovePlusFriendMailCallbackState.EmojiCount; emoji++)
                CopyRequiredAsset(Path.Combine(confirmFooterSource, $"emoji_{emoji:00}.png"),
                    $"Assets/LovePlusContent/LovePlusDemo/UI/Mail/emoji_{emoji:00}.png");
            var rewriteSource = Path.Combine(repository, "extracted", "rewrite");
            // The status plate converts without an alpha channel: the original
            // keys its background on black, so staging has to restore that.
            CopyBlackKeyedAsset(
                Path.Combine(kareshiSource, "Scd_Kareshi_StatusWin.png"),
                Path.Combine(ScheduleUiDirectory, "Scd_Kareshi_StatusWin.png"));
            var spotAssets = new[]
            {
                "B_M_Spot_Sel_Status_Up",
                "B_M_Spot_Sel_Status_Down",
                "B_M_Spot_Sel_Status_Arrow_U",
                "B_M_Spot_Sel_Status_Arrow_D"
            };
            var providedStatusIconAssets = new[]
            {
                "B_M_Spot_Sel_Status_Mv",
                "B_M_Spot_Sel_Status_Kw",
                "B_M_Spot_Sel_Status_Sn",
                "B_M_Spot_Sel_Status_Cm"
            };
            var headerAssets = new[]
            {
                "common_BG_top_RGBA4",
                "common_BG_top240_00",
                "common_BG_top240_01",
                "common_BG_top240_02",
                "common_BG_top240_03",
                "common_BG_top240_04",
                "common_icon_scdule_RGBA4_NEW",
                "scd_toptex_RBGA4"
            };
            foreach (var (source, assets) in new[]
                     {
                         (timelineSource, timelineAssets),
                         (statusSource, statusAssets),
                         (spotSource, spotAssets),
                         (headerSource, headerAssets)
                     })
            {
                foreach (var asset in assets)
                {
                    CopyRequiredAsset(
                        Path.Combine(source, asset + ".png"),
                        Path.Combine(ScheduleUiDirectory, asset + ".png"));
                }
            }
            foreach (var asset in providedStatusIconAssets)
            {
                CopyRequiredAsset(
                    Path.Combine(providedStatusIconSource, asset + ".png"),
                    Path.Combine(ScheduleUiDirectory, asset + ".png"));
            }
            CopyRequiredAsset(
                Path.Combine(confirmFooterSource, "C_Com_icon_Confirm.png"),
                Path.Combine(ScheduleUiDirectory, "C_Com_icon_Confirm.png"));
            var abilityIconAssets = new[]
            {
                ("exercise-gray", "Ability_Exercise_Gray"),
                ("knowledge-gray", "Ability_Knowledge_Gray"),
                ("sensitivity-gray", "Ability_Sensitivity_Gray"),
                ("charm-gray", "Ability_Charm_Gray"),
                ("Codex 图像 2026年8月27日 20_49_18", "Ability_Exercise_Color"),
                ("Codex 图像 2026年8月27日 20_47_01", "Ability_Knowledge_Color"),
                ("Codex 图像 2026年8月27日 20_48_06", "Ability_Sensitivity_Color"),
                ("Codex 图像 2026年8月27日 20_47_45", "Ability_Charm_Color")
            };
            foreach (var (sourceName, targetName) in abilityIconAssets)
            {
                CopyRequiredAsset(
                    Path.Combine(rewriteSource, sourceName + ".png"),
                    Path.Combine(ScheduleUiDirectory, targetName + ".png"));
            }
            Debug.Log(
                "LOVEPLUS_SCHEDULE_UI_READY: " +
                $"timeline={timelineAssets.Length}, status={statusAssets.Length}, " +
                $"spot={spotAssets.Length}, header={headerAssets.Length}, " +
                $"providedStatusIcons={providedStatusIconAssets.Length}, " +
                $"abilityIcons={abilityIconAssets.Length}, " +
                "footerTabs=2, kareshiStatusPlate=black-keyed");
        }

        /// <summary>
        /// Copies a converted texture whose background survived as opaque black
        /// and restores the alpha the original keyed on that black.
        /// </summary>
        private static void CopyBlackKeyedAsset(string source, string destination)
        {
            if (!File.Exists(source))
            {
                throw new FileNotFoundException(
                    $"Required LovePlus asset is missing: {source}", source);
            }
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!texture.LoadImage(File.ReadAllBytes(source), false))
            {
                throw new System.InvalidOperationException(
                    $"LovePlus asset cannot be decoded: {source}");
            }
            var pixels = texture.GetPixels32();
            for (var index = 0; index < pixels.Length; index++)
            {
                var pixel = pixels[index];
                if (Mathf.Max(pixel.r, Mathf.Max(pixel.g, pixel.b)) < 24)
                {
                    pixel.a = 0;
                    pixels[index] = pixel;
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.WriteAllBytes(destination, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
        }

        private static void ValidateOpeningMotionImports()
        {
            var contractPath = Path.Combine(
                RuntimeDataDirectory, "opening_motion_pack_v1.json");
            var contract = JObject.Parse(File.ReadAllText(contractPath));
            if ((string)contract["schema"] != "loveplus-opening-motion-pack-v1" ||
                (int?)contract["unresolved_selector_count"] != 0 ||
                (bool?)contract["all_required_clips_packaged"] != true)
            {
                throw new System.FormatException(
                    "Opening motion pack does not describe a complete resolved closure.");
            }

            var importedCounts = new Dictionary<string, int>();
            foreach (var character in contract["characters"] ??
                     throw new System.FormatException("Opening motion pack has no characters."))
            {
                var name = (string)character["character"];
                var expectedCount = (int?)character["output"]?["assembled_clip_count"] ?? -1;
                var required = character["required_clips"]
                    ?.Select(value => (string)value["name"])
                    .ToHashSet(System.StringComparer.Ordinal) ??
                    throw new System.FormatException(
                        $"Opening motion pack has no required clips for {name}.");
                var resourcePath =
                    $"LovePlusDemo/Characters/{name}_opening_presentation_animated";
                var clips = LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(resourcePath);
                var imported = clips.Select(value => value.name)
                    .ToHashSet(System.StringComparer.Ordinal);
                var missing = required.Where(value => !imported.Contains(value)).ToArray();
                if (clips.Length != expectedCount || imported.Count != expectedCount ||
                    missing.Length != 0)
                {
                    throw new System.InvalidOperationException(
                        $"Opening motion import mismatch for {name}: expected={expectedCount}, " +
                        $"actual={clips.Length}, distinct={imported.Count}, " +
                        $"missing=[{string.Join(",", missing)}].");
                }
                importedCounts.Add(name, clips.Length);
            }

            Debug.Log(
                "LOVEPLUS_OPENING_MOTION_IMPORTS_VALIDATED: " +
                string.Join(",", importedCounts.Select(value => $"{value.Key}={value.Value}")));
        }

        private static void ValidateFashionVisualImports()
        {
            var fashion = LovePlus.Scenario.LovePlusFashionDocument.FromJson(File.ReadAllText(
                Path.Combine(RuntimeDataDirectory, "unity_fashion_v1.json")));
            var openingContract = JObject.Parse(File.ReadAllText(
                Path.Combine(RuntimeDataDirectory, "opening_motion_pack_v1.json")));
            var requiredClipsByAxis = openingContract["characters"]
                ?.ToDictionary(
                    value => (int)value["character_axis"],
                    value => value["required_clips"]
                        ?.Select(clip => (string)clip["name"])
                        .ToHashSet(System.StringComparer.Ordinal) ??
                        throw new System.FormatException(
                            "Opening motion closure has no required clips.")) ??
                throw new System.FormatException(
                    "Opening motion closure has no characters.");
            var requests = CollectScenarioFashionRequests();
            foreach (var request in requests)
            {
                if (!fashion.TryResolveCloth(
                        request.CharacterAxis,
                        request.Selector,
                        request.Variant,
                        out var resolved) ||
                    resolved.DemoVariant == null)
                {
                    throw new System.InvalidOperationException(
                        $"Scenario fashion visual is unresolved: axis={request.CharacterAxis}, " +
                        $"selector={request.Selector}, variant={request.Variant}.");
                }
                var fashionPrefab = LovePlus.Content.LovePlusResources.Load<GameObject>(
                    resolved.DemoVariant.unity_resource_path);
                var imported = LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(
                        resolved.DemoVariant.unity_resource_path)
                    .Select(value => value.name)
                    .ToHashSet(System.StringComparer.Ordinal);
                var missing = requiredClipsByAxis[request.CharacterAxis]
                    .Where(value => !imported.Contains(value))
                    .ToArray();
                if (fashionPrefab == null || missing.Length != 0)
                {
                    throw new System.InvalidOperationException(
                        $"Scenario fashion visual import is incomplete: " +
                        $"axis={request.CharacterAxis}, selector={request.Selector}, " +
                        $"character={fashionPrefab != null}, " +
                        $"missing=[{string.Join(",", missing)}].");
                }
            }
            if (!fashion.TryResolveCloth(0, 78, 0, out var manakaUniform) ||
                manakaUniform.Record.linked_leg_selector != 678 ||
                manakaUniform.DemoVariant == null ||
                !manakaUniform.DemoVariant.replacement_roles.SequenceEqual(
                    new[] { "body", "lower_05", "lower_06" }) ||
                !manakaUniform.DemoVariant.external_component_ids.SequenceEqual(
                    new[]
                    {
                        "Package_00314/m_01_001",
                        "Package_00720/m_04_001_05",
                        "Package_00720/m_04_001_06"
                    }) ||
                !manakaUniform.DemoVariant.unity_resource_path.EndsWith(
                    "manaka_selector_078_animated",
                    System.StringComparison.Ordinal))
            {
                throw new System.FormatException(
                    "Manaka selector 78 uniform binding is missing.");
            }

            var manakaUniformCharacter = LovePlus.Content.LovePlusResources.Load<GameObject>(
                manakaUniform.DemoVariant.unity_resource_path);
            const string manakaOpeningResource =
                "LovePlusDemo/Characters/manaka_opening_presentation_animated";
            var manakaOpeningClips = LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(
                manakaOpeningResource);
            var manakaOpeningClipNames = manakaOpeningClips.Select(value => value.name)
                .ToHashSet(System.StringComparer.Ordinal);
            var manakaUniformRoles = manakaUniformCharacter == null
                ? new HashSet<string>(System.StringComparer.Ordinal)
                : manakaUniformCharacter.GetComponentsInChildren<Renderer>(true)
                    .Select(renderer => renderer.name.Split(new[] { "::" }, 2,
                        System.StringSplitOptions.None)[0])
                    .ToHashSet(System.StringComparer.Ordinal);
            if (manakaUniformCharacter == null ||
                !new[] { "body", "lower_05", "lower_06" }
                    .All(manakaUniformRoles.Contains) ||
                !manakaOpeningClipNames.Contains("m_00030_40") ||
                !manakaOpeningClipNames.Contains("m_00030_43"))
            {
                throw new System.InvalidOperationException(
                    $"Manaka selector 78 body-slot fallback is incomplete: " +
                    $"character={manakaUniformCharacter != null}, " +
                    $"roles=[{string.Join(",", manakaUniformRoles)}], " +
                    $"baseClips={manakaOpeningClips.Length}.");
            }

            if (!fashion.TryResolveCloth(1, 252, 0, out var resolution) ||
                resolution.Record.linked_leg_selector != 887 ||
                resolution.DemoVariant == null ||
                !resolution.DemoVariant.required_item_selectors.SequenceEqual(
                    new[] { 8 }) ||
                !resolution.DemoVariant.external_component_ids.SequenceEqual(
                    new[]
                    {
                        "Package_00985/n_01_010",
                        "Package_01404/n_04_029_06",
                        "Package_02309/n_i_head_005_00"
                    }) ||
                !resolution.DemoVariant.unity_resource_path.EndsWith(
                    "nene_a000_dixies_animated",
                    System.StringComparison.Ordinal) ||
                !resolution.DemoVariant.accessory_resource_path.EndsWith(
                    "nene_a000_dixies_cap",
                    System.StringComparison.Ordinal) ||
                resolution.DemoVariant.accessory_host_bone_slot != 64)
            {
                throw new System.FormatException(
                    "Nene selector 252 code.bin binding is missing.");
            }

            if (!fashion.TryResolveCloth(2, 160, 0, out var rinkoNonSummer) ||
                rinkoNonSummer.Record.linked_leg_selector != 783 ||
                rinkoNonSummer.DemoVariant == null ||
                !rinkoNonSummer.DemoVariant.replacement_roles.SequenceEqual(
                    new[] { "body", "lower_05", "lower_06" }) ||
                !rinkoNonSummer.DemoVariant.external_component_ids.SequenceEqual(
                    new[]
                    {
                        "Package_01585/r_01_000",
                        "Package_01990/r_04_001_05",
                        "Package_01990/r_04_001_06"
                    }) ||
                !rinkoNonSummer.DemoVariant.unity_resource_path.EndsWith(
                    "rinko_selector_160_animated",
                    System.StringComparison.Ordinal) ||
                !fashion.TryResolveCloth(2, 161, 0, out var rinkoSummer) ||
                rinkoSummer.Record.linked_leg_selector != 783 ||
                rinkoSummer.DemoVariant == null ||
                !rinkoSummer.DemoVariant.replacement_roles.SequenceEqual(
                    new[] { "body", "lower_05", "lower_06" }) ||
                !rinkoSummer.DemoVariant.external_component_ids.SequenceEqual(
                    new[]
                    {
                        "Package_01586/r_01_001",
                        "Package_01990/r_04_001_05",
                        "Package_01990/r_04_001_06"
                    }) ||
                !rinkoSummer.DemoVariant.unity_resource_path.EndsWith(
                    "rinko_selector_161_animated",
                    System.StringComparison.Ordinal) ||
                rinkoNonSummer.DemoVariant.required_mp3_equip != -1 ||
                rinkoSummer.DemoVariant.required_mp3_equip != -1 ||
                !string.IsNullOrEmpty(
                    rinkoNonSummer.DemoVariant.accessory_resource_path) ||
                !string.IsNullOrEmpty(rinkoSummer.DemoVariant.accessory_resource_path) ||
                rinkoNonSummer.DemoVariant.accessory_host_bone_slot != -1 ||
                rinkoSummer.DemoVariant.accessory_host_bone_slot != -1)
            {
                throw new System.FormatException(
                    "Rinko k000 seasonal body/lower bindings are missing.");
            }

            var rinkoNonSummerCharacter = LovePlus.Content.LovePlusResources.Load<GameObject>(
                rinkoNonSummer.DemoVariant.unity_resource_path);
            var rinkoSummerCharacter = LovePlus.Content.LovePlusResources.Load<GameObject>(
                rinkoSummer.DemoVariant.unity_resource_path);
            var rinkoUniforms = new[]
            {
                (Label: "non-summer", Character: rinkoNonSummerCharacter,
                    Variant: rinkoNonSummer.DemoVariant),
                (Label: "summer", Character: rinkoSummerCharacter,
                    Variant: rinkoSummer.DemoVariant)
            };
            foreach (var uniform in rinkoUniforms)
            {
                var roles = uniform.Character == null
                ? new HashSet<string>(System.StringComparer.Ordinal)
                : uniform.Character.GetComponentsInChildren<Renderer>(true)
                    .Select(renderer =>
                    {
                        var separator = renderer.name.IndexOf(
                            "::", System.StringComparison.Ordinal);
                        return separator <= 0
                            ? renderer.name
                            : renderer.name.Substring(0, separator);
                    })
                    .ToHashSet(System.StringComparer.Ordinal);
                var uniformClips = LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(
                    uniform.Variant.unity_resource_path);
                if (uniform.Character == null ||
                    uniformClips.Length != 72 ||
                    !roles.Contains("body") ||
                    !roles.Contains("lower_06"))
                {
                    throw new System.InvalidOperationException(
                        $"Rinko k000 {uniform.Label} slot donor is incomplete: " +
                        $"character={uniform.Character != null}, " +
                        $"clips={uniformClips.Length}, " +
                        $"roles=[{string.Join(",", roles.OrderBy(value => value))}].");
                }
            }
            if (!fashion.TryResolveItemVisual(1, 389, out var rinkoMp3) ||
                rinkoMp3.physical_package != 2429 ||
                rinkoMp3.model_base != "i_obj_031_00" ||
                LovePlus.Content.LovePlusResources.Load<GameObject>(rinkoMp3.unity_resource_path) == null)
            {
                throw new System.InvalidOperationException(
                    "Rinko MP3 item 389 code.bin visual is incomplete.");
            }

            var character = LovePlus.Content.LovePlusResources.Load<GameObject>(
                resolution.DemoVariant.unity_resource_path);
            if (!fashion.TryResolveItemVisual(2, 8, out var neneItem8))
            {
                throw new System.InvalidOperationException(
                    "Nene item 8 code.bin visual is unresolved.");
            }
            var accessory = LovePlus.Content.LovePlusResources.Load<GameObject>(
                neneItem8.unity_resource_path);
            var clips = LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(
                resolution.DemoVariant.unity_resource_path);
            var clipNames = clips.Select(value => value.name)
                .ToHashSet(System.StringComparer.Ordinal);
            var neneFaceClipCount = clipNames.Count(value =>
                value.StartsWith("n__brow__", System.StringComparison.Ordinal) ||
                value.StartsWith("n__eye__", System.StringComparison.Ordinal) ||
                value.StartsWith("n__mouth__", System.StringComparison.Ordinal));
            if (character == null || accessory == null || clips.Length != 89 ||
                neneFaceClipCount != 49 ||
                !clipNames.Contains("n__brow__n_brow_00") ||
                !clipNames.Contains("n__eye__n_eye_00") ||
                !clipNames.Contains("n__mouth__n_mouth_a0") ||
                !character.GetComponentsInChildren<Transform>(true)
                    .Any(value => value.name == "bone_64") ||
                accessory.GetComponentsInChildren<Renderer>(true).Length == 0)
            {
                throw new System.InvalidOperationException(
                    $"Nene selector 252/item 8 imported visual is incomplete: " +
                    $"character={character != null}, accessory={accessory != null}, " +
                    $"clips={clips.Length}, faceClips={neneFaceClipCount}.");
            }
            var requiredFaceLayers = new[]
            {
                "m_face_02", "m_eye_uru", "m_eye_light",
                "n_face_02", "n_eye_uru", "n_eye_light",
                "r_face_02", "r_eye_uru", "r_eye_light"
            };
            var missingFaceLayers = requiredFaceLayers.Where(value =>
                LovePlus.Content.LovePlusResources.Load<Texture2D>(
                    $"LovePlusDemo/Characters/FaceLayers/{value}") == null).ToArray();
            if (missingFaceLayers.Length != 0)
            {
                throw new System.InvalidOperationException(
                    "Recovered face material layers are missing: " +
                    string.Join(",", missingFaceLayers));
            }
            var requiredHairLayers = new[]
            {
                "Textures__m_00_000_spe",
                "Textures__m_00_004_spe",
                "Textures__m_00_007_spe",
                "Textures__m_00_013_spe",
                "Textures__n_00_000_spe",
                "Textures__n_00_004_spe",
                "Textures__nene_hairA_sp",
                "Textures__n_00_110_spe",
                "Textures__n_00_116_spe",
                "Textures__r_00_000_spe",
                "Textures__r_00_003_spe",
                "Textures__r_00_200_spe",
                "Textures__r_backhead_spe",
                "Textures__r_00_212_spe",
                "Textures__r_00_216_spe"
            };
            var missingHairLayers = requiredHairLayers.Where(value =>
                LovePlus.Content.LovePlusResources.Load<Texture2D>(
                    $"LovePlusDemo/Characters/MaterialLayers/{value}") == null).ToArray();
            if (missingHairLayers.Length != 0)
            {
                throw new System.InvalidOperationException(
                    "Recovered hair specular layers are missing: " +
                    string.Join(",", missingHairLayers));
            }
            foreach (var hairVariant in fashion.hair_visual_variants)
            {
                var hairPrefab = LovePlus.Content.LovePlusResources.Load<GameObject>(
                    hairVariant.unity_resource_path);
                if (hairPrefab == null ||
                    !hairPrefab.GetComponentsInChildren<Renderer>(true).Any(value =>
                        value.name.StartsWith("hair::", System.StringComparison.Ordinal)))
                {
                    throw new System.InvalidOperationException(
                        "Portable Fashion hair import is missing or has no hair slot: " +
                        hairVariant.unity_resource_path);
                }
            }
            Debug.Log(
                $"LOVEPLUS_NENE_DIXIES_IMPORTS_VALIDATED: clips={clips.Length}, " +
                $"faceClips={neneFaceClipCount}, " +
                $"item={resolution.DemoVariant.required_item_selectors[0]}, " +
                $"host=bone_{resolution.DemoVariant.accessory_host_bone_slot}");
            Debug.Log(
                "LOVEPLUS_RINKO_K000_SEASON_IMPORTS_VALIDATED: " +
                $"script160={rinkoNonSummer.DemoVariant.unity_resource_path}, " +
                $"script161={rinkoSummer.DemoVariant.unity_resource_path}, " +
                "slots=body+lower_body+neck_accessory, " +
                "baseHair=r_00_200 preserved, summerVisibleLeg=779");
            Debug.Log(
                $"LOVEPLUS_FACE_LAYER_TEXTURES_VALIDATED: textures={requiredFaceLayers.Length}");
            Debug.Log(
                $"LOVEPLUS_HAIR_LAYER_TEXTURES_VALIDATED: textures={requiredHairLayers.Length}");
            Debug.Log(
                "LOVEPLUS_FASHION_HAIR_IMPORTS_VALIDATED: " +
                $"variants={fashion.hair_visual_variants.Length}");
            Debug.Log(
                $"LOVEPLUS_FASHION_SCENARIO_CLOSURE_VALIDATED: " +
                $"requests={requests.Count}, variants={fashion.demo_variants.Length}");
        }

        private static HashSet<(int CharacterAxis, uint Selector, uint Variant)>
            CollectScenarioFashionRequests()
        {
            var requests =
                new HashSet<(int CharacterAxis, uint Selector, uint Variant)>();
            foreach (var operation in ScenarioOperations())
            {
                if (operation.Value<int?>("function_id") != 36)
                {
                    continue;
                }
                var arguments = operation["arguments"] as JArray ??
                    throw new System.FormatException(
                        "fashionSetCloth operation has no arguments array.");
                if (arguments.Count != 2 && arguments.Count != 3)
                {
                    throw new System.FormatException(
                        $"fashionSetCloth operation has arity {arguments.Count}.");
                }
                var variant = arguments.Count == 3
                    ? RequireConstantArgument(arguments[0], "fashionSetCloth")
                    : 0u;
                var selector = RequireConstantArgument(
                    arguments[arguments.Count - 2], "fashionSetCloth");
                var storyGirl = RequireConstantArgument(
                    arguments[arguments.Count - 1], "fashionSetCloth");
                var characterAxis = LovePlus.Scenario.LovePlusCharacterAxes
                    .PresentationAxisFromStoryGirl(storyGirl);
                requests.Add((characterAxis, selector, variant));
            }
            return requests;
        }

        private static void EnsurePortableAudioAssets()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var audio = LovePlus.Scenario.LovePlusAudioDocument.FromJson(File.ReadAllText(
                Path.Combine(repository, "resource", "audio", "unity_audio_v1.json")));
            const string prefix = "resource/audio/portable/";
            var copied = new HashSet<string>();
            var selectors = CollectScenarioAudioSelectors();
            var externalBgmSelectors = new HashSet<uint>();
            foreach (var selector in selectors)
            {
                if (!audio.TryGet(selector, out var entry))
                {
                    throw new System.InvalidOperationException(
                        $"Scenario audio selector is missing from the runtime contract: 0x{selector:x8}");
                }
                if (string.Equals(
                        entry.semantic_family,
                        "background_music",
                        System.StringComparison.Ordinal))
                {
                    externalBgmSelectors.Add(selector);
                    continue;
                }
                var layers = entry.layers.Concat(
                    entry.variants.SelectMany(variant => variant.layers));
                foreach (var layer in layers)
                {
                    foreach (var asset in layer.assets)
                    {
                        if (!asset.path.StartsWith(prefix, System.StringComparison.Ordinal))
                        {
                            throw new System.FormatException(
                                $"Unexpected portable audio path: {asset.path}");
                        }
                        var relative = asset.path.Substring(prefix.Length);
                        if (!copied.Add(relative))
                        {
                            continue;
                        }
                        CopyRequiredAsset(
                            Path.Combine(repository, asset.path),
                            Path.Combine(PortableAudioDirectory, relative));
                    }
                }
            }

            var removed = 0;
            if (Directory.Exists(PortableAudioDirectory))
            {
                foreach (var staged in Directory.GetFiles(
                             PortableAudioDirectory, "*.ogg", SearchOption.AllDirectories))
                {
                    var relative = staged.Substring(PortableAudioDirectory.Length)
                        .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                        .Replace(Path.DirectorySeparatorChar, '/');
                    if (copied.Contains(relative))
                    {
                        continue;
                    }

                    DeleteGeneratedAsset(staged);
                    DeleteGeneratedAsset(staged + ".meta");
                    removed++;
                }
            }

            var stagedCount = Directory.Exists(PortableAudioDirectory)
                ? Directory.GetFiles(
                    PortableAudioDirectory, "*.ogg", SearchOption.AllDirectories).Length
                : 0;
            if (stagedCount != copied.Count)
            {
                throw new System.InvalidOperationException(
                    $"Portable audio staging is not an exact manifest projection: " +
                    $"expected={copied.Count}, actual={stagedCount}.");
            }
            ValidateBackgroundMusicExternalOnly(audio, copied, prefix);
            ValidateHomeBgmExternalOnly(audio, copied, prefix);
            Debug.Log(
                $"LOVEPLUS_PORTABLE_AUDIO_READY: selectors={selectors.Count}, " +
                $"externalBgmSelectors={externalBgmSelectors.Count}, " +
                $"packagedAssets={copied.Count}, staleRemoved={removed}");
        }

        private static void ValidateBackgroundMusicExternalOnly(
            LovePlus.Scenario.LovePlusAudioDocument audio,
            HashSet<string> stagedRelativePaths,
            string portablePrefix)
        {
            var selectorCount = 0;
            var assetCount = 0;
            foreach (var entry in audio.entries.Where(value =>
                         string.Equals(
                             value.semantic_family,
                             "background_music",
                             System.StringComparison.Ordinal)))
            {
                selectorCount++;
                var assets = entry.layers
                    .Concat(entry.variants.SelectMany(variant => variant.layers))
                    .SelectMany(layer => layer.assets);
                foreach (var asset in assets)
                {
                    if (!asset.path.StartsWith(
                            portablePrefix,
                            System.StringComparison.Ordinal))
                    {
                        throw new System.FormatException(
                            $"Unexpected BGM path: {asset.path}");
                    }

                    var relative = asset.path.Substring(portablePrefix.Length);
                    if (stagedRelativePaths.Contains(relative))
                    {
                        throw new System.InvalidOperationException(
                            $"BGM must remain external-only and cannot be staged in the APK: " +
                            $"{relative}");
                    }
                    assetCount++;
                }
            }

            Debug.Log(
                "LOVEPLUS_BGM_EXTERNAL_ONLY: " +
                $"selectors={selectorCount}, assets={assetCount}");
        }

        private static void ValidateHomeBgmExternalOnly(
            LovePlus.Scenario.LovePlusAudioDocument audio,
            HashSet<string> stagedRelativePaths,
            string portablePrefix)
        {
            var homeSelectors = LovePlus.Scenario.LovePlusFriendModeHomeBgmResolver.RequiredSelectors
                .Concat(LovePlus.Scenario.LovePlusLoverHomeBgmResolver.RequiredSelectors)
                .Distinct()
                .ToArray();
            var homeAssetCount = 0;
            foreach (var selector in homeSelectors)
            {
                if (!audio.TryGet(selector, out var entry))
                {
                    throw new System.InvalidOperationException(
                        $"Home BGM selector is missing from the runtime contract: " +
                        $"0x{selector:x8}");
                }

                var assets = entry.layers
                    .Concat(entry.variants.SelectMany(variant => variant.layers))
                    .SelectMany(layer => layer.assets);
                foreach (var asset in assets)
                {
                    if (!asset.path.StartsWith(
                            portablePrefix,
                            System.StringComparison.Ordinal))
                    {
                        throw new System.FormatException(
                            $"Unexpected Home BGM path: {asset.path}");
                    }

                    var relative = asset.path.Substring(portablePrefix.Length);
                    if (stagedRelativePaths.Contains(relative))
                    {
                        throw new System.InvalidOperationException(
                            $"Home BGM must remain external-only and cannot be staged in the APK: " +
                            $"{relative}");
                    }
                    homeAssetCount++;
                }
            }

            Debug.Log(
                "LOVEPLUS_HOME_BGM_EXTERNAL_ONLY: " +
                $"selectors={homeSelectors.Length}, " +
                $"assets={homeAssetCount}");
        }

        private static IReadOnlyList<string> DemoScenarioIrPaths()
        {
            return LovePlusDemoStoryFlow.Default.Scenes
                .SelectMany(scene => new[] { scene.ScenarioIrFile }.Concat(
                    scene.Dependencies.Select(dependency => dependency.ScenarioIrFile)))
                .Concat(LovePlusStoryModeDemoContent.CreateRouteCatalog().Routes
                    .Select(route => route.ScenarioIrFile))
                .Distinct(System.StringComparer.Ordinal)
                .OrderBy(value => value, System.StringComparer.Ordinal)
                .Select(value => Path.Combine(ScenarioStreamingDirectory, value))
                .ToArray();
        }

        private static HashSet<uint> CollectScenarioAudioSelectors()
        {
            var selectors = new HashSet<uint>();
            foreach (var operation in ScenarioOperations())
            {
                var functionId = operation.Value<int?>("function_id");
                if (functionId != 9 && functionId != 10 && functionId != 11)
                {
                    continue;
                }
                selectors.Add(RequireLastConstantArgument(operation));
            }
            selectors.Remove(0);
            return selectors;
        }

        private static HashSet<(uint Selector, uint OptionMask)> CollectScenarioBackgroundRequests()
        {
            var requests = new HashSet<(uint Selector, uint OptionMask)>
            {
                (9u, 0u),
                (55u, 0u),
                (142u, 0u),
                (145u, 0u),
                (151u, 0u),
                (158u, 0u),
                (174u, 0u),
                (175u, 0u),
                (489u, 0u)
            };
            foreach (var operation in ScenarioOperations())
            {
                if (operation.Value<int?>("function_id") != 55)
                {
                    continue;
                }
                var arguments = operation["arguments"] as JArray ??
                    throw new System.FormatException("setBackGround operation has no arguments array.");
                var selector = RequireLastConstantArgument(operation);
                var optionMask = 0u;
                for (var index = 0; index + 1 < arguments.Count; index++)
                {
                    optionMask |= RequireConstantArgument(arguments[index], "setBackGround");
                }
                requests.Add((selector, optionMask));
            }
            return requests;
        }

        private static IEnumerable<JObject> ScenarioOperations()
        {
            foreach (var path in DemoScenarioIrPaths())
            {
                if (!File.Exists(path))
                {
                    throw new FileNotFoundException("Demo Scenario IR closure is incomplete.", path);
                }
                var document = JObject.Parse(File.ReadAllText(path));
                foreach (var operation in document["objects"]
                    ?.SelectMany(value => value["blocks"] ?? new JArray())
                    .SelectMany(value => value["operations"] ?? new JArray())
                    .OfType<JObject>() ?? Enumerable.Empty<JObject>())
                {
                    yield return operation;
                }
            }
        }

        private static uint RequireLastConstantArgument(JObject operation)
        {
            var arguments = operation["arguments"] as JArray;
            if (arguments == null || arguments.Count == 0)
            {
                throw new System.FormatException(
                    $"Scenario operation {operation.Value<string>("function")} has no constant selector argument.");
            }
            return RequireConstantArgument(
                arguments[arguments.Count - 1], operation.Value<string>("function"));
        }

        private static uint RequireConstantArgument(JToken argument, string function)
        {
            var value = argument?["value"];
            if (value?.Value<string>("kind") != "constant" || value["value"] == null)
            {
                throw new System.FormatException(
                    $"Scenario {function} argument is dynamic; the RC asset closure must be explicit.");
            }
            return checked((uint)value.Value<long>("value"));
        }

        private static void StageBackgroundResource(
            string repository,
            LovePlus.Scenario.LovePlusBackgroundResourceData resource,
            ISet<string> copiedResources,
            ISet<string> copiedFiles)
        {
            if (resource.status != "static_jpeg" ||
                string.IsNullOrWhiteSpace(resource.unity_resource_path) ||
                string.IsNullOrWhiteSpace(resource.asset) ||
                !copiedResources.Add(resource.unity_resource_path))
            {
                return;
            }
            const string prefix = "LovePlusDemo/Backgrounds/Recovered/";
            if (!resource.unity_resource_path.StartsWith(prefix, System.StringComparison.Ordinal))
            {
                throw new System.FormatException(
                    $"Unexpected LovePlus background resource path: {resource.unity_resource_path}");
            }
            var relative = resource.unity_resource_path.Substring(prefix.Length) +
                Path.GetExtension(resource.asset);
            var destination = Path.Combine(BackgroundDirectory, relative);
            CopyRequiredAsset(
                Path.Combine(repository, "resource", "backgrounds", "source_jpeg", relative),
                destination);
            copiedFiles.Add(Path.GetFullPath(destination));
        }

        private static void EnsureRandomAudioRuntimeAssets()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var contractSource = Path.Combine(
                repository, "resource", "audio", "random_audio_runtime_contract_v1.json");
            var document = LovePlus.Scenario.LovePlusRandomAudioRuntimeDocument.FromJson(
                File.ReadAllText(contractSource));
            var contractDestination = Path.Combine(
                PortableAudioDirectory, "random_source", "random_audio_runtime_contract_v1.json");
            CopyRequiredAsset(contractSource, contractDestination);
            foreach (var soundfont in document.soundfonts)
            {
                CopyRequiredAsset(
                    Path.Combine(repository, soundfont.source),
                    Path.Combine(PortableAudioDirectory, soundfont.runtime_path));
            }
            Debug.Log(
                $"LOVEPLUS_RANDOM_AUDIO_RUNTIME_READY: rows={document.rows.Length}, " +
                $"sequences={document.sequences.Length}, soundfonts={document.soundfonts.Length}");
        }

        public static LovePlusStoryModeContentAuditResult ValidateStoryModeContentForBuild(
            bool allowProvisional)
        {
            var content = LovePlusStoryModeDemoContent.Create();
            var routes = LovePlusStoryModeDemoContent.CreateRouteCatalog();
            var audit = LovePlusStoryModeContentAudit.Run(
                content,
                routes,
                LovePlusStoryModeOriginalEvidence.Current);
            foreach (var route in routes.Routes)
            {
                LovePlusDemoStoryFlow.Default.RequireScenarioRoute(
                    route.SceneId,
                    route.ObjectIndex,
                    route.ScenarioIrFile);
            }
            if (!audit.DevelopmentReady)
            {
                throw new System.InvalidOperationException(
                    "Story Mode development content audit failed:\n" +
                    string.Join("\n", audit.DevelopmentErrors.Select(value => value.ToString())));
            }
            if (!allowProvisional &&
                !LovePlusOriginalCalendarDateSeed.IsVerified)
            {
                throw new System.InvalidOperationException(
                    "Story Mode release content audit failed: the original new-game " +
                    $"calendar seed {LovePlusOriginalCalendarDateSeed.Id} is provisional.");
            }
            if (!allowProvisional && !audit.ReleaseReady)
            {
                throw new System.InvalidOperationException(
                    "Story Mode release content audit failed:\n" +
                    string.Join("\n", audit.ReleaseBlockers.Select(value => value.ToString())));
            }
            Debug.Log(
                "LOVEPLUS_STORY_MODE_CONTENT_AUDIT: " +
                $"developmentReady={audit.DevelopmentReady}, " +
                $"releaseReady={audit.ReleaseReady}, " +
                $"releaseBlockers={audit.ReleaseBlockers.Count}, " +
                $"allowProvisional={allowProvisional}");
            return audit;
        }

        private static void BuildAndroid(
            string relativeOutputPath,
            BuildOptions options,
            bool allowProvisionalStoryMode)
        {
            ValidateStoryModeContentForBuild(allowProvisionalStoryMode);
            BuildAll();
            EnsurePortableAudioAssets();
            EnsureRandomAudioRuntimeAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ApplyAndroidDevelopmentSettings();

            BuildAndroidPlayer(relativeOutputPath, options);
        }

        private static void BuildAndroidPlayer(
            string relativeOutputPath,
            BuildOptions options)
        {
            if (LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Characters/NativeMotions") == null)
                throw new System.InvalidOperationException(
                    "Embedded native MOT archive is missing. Run python3 -m tools.LovePlusEmbeddedMotions before building.");
            var nativeMaterials = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Characters/NativeMaterials");
            if (nativeMaterials == null)
                throw new System.InvalidOperationException(
                    "Embedded native material archive is missing. Run python3 -m tools.LovePlusEmbeddedMaterials before building.");
            var nativeMaterialDocument = Newtonsoft.Json.Linq.JObject.Parse(nativeMaterials.text);
            LovePlus.Models.LovePlusEmbeddedNativeMaterials.VerifyHash(
                LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMaterialState").bytes,
                (string)nativeMaterialDocument["material_contract_sha256"]);
            foreach (var source in ((Newtonsoft.Json.Linq.JObject)nativeMaterialDocument["identities"]).Properties())
                LovePlus.Models.LovePlusEmbeddedNativeMaterials.VerifyHash(
                    File.ReadAllBytes("Assets/LovePlusContent/" + source.Name + ".glb"), (string)source.Value["sha256"]);
            var outputPath = Path.GetFullPath(relativeOutputPath);
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = outputPath,
                target = BuildTarget.Android,
                options = options
            });
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new System.InvalidOperationException(
                    $"LovePlus Android build failed: {report.summary.result}");
            }
            Debug.Log(
                $"LOVEPLUS_ANDROID_BUILD_COMPLETE: path={outputPath}, " +
                $"bytes={new FileInfo(outputPath).Length}, reportTotalBytes={report.summary.totalSize}");
        }

        private static string LocalizedImageDirectory(
            string repository,
            int originalPackageId,
            params string[] relativeParts)
        {
            int? patchPackageId;
            if (originalPackageId <= 90)
            {
                patchPackageId = originalPackageId;
            }
            else if (originalPackageId == 91 || originalPackageId == 4064)
            {
                patchPackageId = null;
            }
            else if (originalPackageId <= 4063)
            {
                patchPackageId = originalPackageId - 1;
            }
            else
            {
                patchPackageId = originalPackageId - 2;
            }

            if (patchPackageId.HasValue)
            {
                var localizedParts = new List<string>
                {
                    repository,
                    "extracted",
                    "patch",
                    "Image",
                    $"Package_{patchPackageId.Value:00000}"
                };
                localizedParts.AddRange(relativeParts);
                var localized = Path.Combine(localizedParts.ToArray());
                if (Directory.Exists(localized))
                {
                    return localized;
                }
            }

            var originalParts = new List<string>
            {
                repository,
                "extracted",
                "partition0",
                "romfs",
                "Image",
                $"Package_{originalPackageId:00000}"
            };
            originalParts.AddRange(relativeParts);
            return Path.Combine(originalParts.ToArray());
        }

        private static void CopyRequiredAsset(string source, string destination)
        {
            if (!File.Exists(source))
            {
                throw new FileNotFoundException($"Required LovePlus demo source asset is missing: {source}", source);
            }

            var destinationDirectory = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(destinationDirectory))
            {
                Directory.CreateDirectory(destinationDirectory);
            }

            if (!File.Exists(destination) ||
                new FileInfo(destination).Length != new FileInfo(source).Length ||
                File.GetLastWriteTimeUtc(destination) < File.GetLastWriteTimeUtc(source))
            {
                File.Copy(source, destination, true);
            }
        }

        private static void DeleteGeneratedAsset(string path)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
            if (File.Exists(path + ".meta"))
            {
                File.Delete(path + ".meta");
            }
        }

        internal static bool ApplyPlayerSettings()
        {
            var dirty = false;
            void Set<T>(T current, T target, System.Action<T> apply)
            {
                if (!EqualityComparer<T>.Default.Equals(current, target))
                {
                    apply(target);
                    dirty = true;
                }
            }

            Set(PlayerSettings.productName, "NLPP", v => PlayerSettings.productName = v);
            Set(PlayerSettings.companyName, "LovePlus Fan Port Prototype", v => PlayerSettings.companyName = v);
            Set(PlayerSettings.defaultInterfaceOrientation, UIOrientation.Portrait, v => PlayerSettings.defaultInterfaceOrientation = v);
            Set(PlayerSettings.SplashScreen.show, false, v => PlayerSettings.SplashScreen.show = v);
            Set(PlayerSettings.SplashScreen.showUnityLogo, false, v => PlayerSettings.SplashScreen.showUnityLogo = v);
            Set(PlayerSettings.SplashScreen.backgroundColor, Color.white, v => PlayerSettings.SplashScreen.backgroundColor = v);
            Set(PlayerSettings.SplashScreen.unityLogoStyle, PlayerSettings.SplashScreen.UnityLogoStyle.DarkOnLight,
                v => PlayerSettings.SplashScreen.unityLogoStyle = v);
            Set(PlayerSettings.allowedAutorotateToPortrait, true, v => PlayerSettings.allowedAutorotateToPortrait = v);
            Set(PlayerSettings.allowedAutorotateToPortraitUpsideDown, false, v => PlayerSettings.allowedAutorotateToPortraitUpsideDown = v);
            Set(PlayerSettings.allowedAutorotateToLandscapeLeft, false, v => PlayerSettings.allowedAutorotateToLandscapeLeft = v);
            Set(PlayerSettings.allowedAutorotateToLandscapeRight, false, v => PlayerSettings.allowedAutorotateToLandscapeRight = v);
            Set(PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android), "dev.yseternal.loveplus",
                v => PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, v));
            Set(PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.iOS), "dev.yseternal.loveplus",
                v => PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.iOS, v));
            var appIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIconPath);
            if (appIcon == null)
            {
                throw new FileNotFoundException(
                    $"Required application icon is missing: {AppIconPath}");
            }
            var androidIcons = PlayerSettings.GetIconsForTargetGroup(BuildTargetGroup.Android);
            if (androidIcons == null || androidIcons.Length != 1 || androidIcons[0] != appIcon)
            {
                PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Android, new[] { appIcon });
                dirty = true;
            }
            var iosIcons = PlayerSettings.GetIconsForTargetGroup(BuildTargetGroup.iOS);
            if (iosIcons == null || iosIcons.Length != 1 || iosIcons[0] != appIcon)
            {
                PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.iOS, new[] { appIcon });
                dirty = true;
            }
            Set(PlayerSettings.Android.minSdkVersion, AndroidSdkVersions.AndroidApiLevel26, v => PlayerSettings.Android.minSdkVersion = v);
            Set(PlayerSettings.iOS.targetOSVersionString, "13.0", v => PlayerSettings.iOS.targetOSVersionString = v);
            Set(PlayerSettings.defaultScreenWidth, 360, v => PlayerSettings.defaultScreenWidth = v);
            Set(PlayerSettings.defaultScreenHeight, 640, v => PlayerSettings.defaultScreenHeight = v);
            Set(PlayerSettings.resizableWindow, false, v => PlayerSettings.resizableWindow = v);
            Set(PlayerSettings.runInBackground, false, v => PlayerSettings.runInBackground = v);
            Set(PlayerSettings.gpuSkinning, true, v => PlayerSettings.gpuSkinning = v);
            return dirty;
        }

        internal static void ApplyAndroidDevelopmentSettings()
        {
            var dirty = false;
            if (PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android) != ScriptingImplementation.IL2CPP)
            {
                PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
                dirty = true;
            }
            if (PlayerSettings.Android.targetArchitectures != AndroidArchitecture.ARM64)
            {
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                dirty = true;
            }
            if (PlayerSettings.Android.minSdkVersion != AndroidSdkVersions.AndroidApiLevel26)
            {
                PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
                dirty = true;
            }
            if (PlayerSettings.Android.targetSdkVersion != AndroidSdkVersions.AndroidApiLevelAuto)
            {
                PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
                dirty = true;
            }
            if (PlayerSettings.Android.optimizedFramePacing)
            {
                PlayerSettings.Android.optimizedFramePacing = false;
                dirty = true;
            }
            if (!PlayerSettings.stripEngineCode)
            {
                PlayerSettings.stripEngineCode = true;
                dirty = true;
            }
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            if (dirty)
            {
                AssetDatabase.SaveAssets();
            }
        }

        internal static void ApplyIosDevelopmentSettings()
        {
            PlayerSettings.SetScriptingBackend(
                BuildTargetGroup.iOS,
                ScriptingImplementation.IL2CPP);
            PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
            PlayerSettings.iOS.targetOSVersionString = "13.0";
            PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
            PlayerSettings.iOS.appleEnableAutomaticSigning = true;
            if (string.IsNullOrWhiteSpace(PlayerSettings.iOS.cameraUsageDescription))
                PlayerSettings.iOS.cameraUsageDescription = "需要使用相机以支持随时约会实景背景与二维码名片扫描。";
            if (string.IsNullOrWhiteSpace(PlayerSettings.iOS.microphoneUsageDescription))
                PlayerSettings.iOS.microphoneUsageDescription = "需要使用麦克风以支持吹气互动与本地离线语音识别（音频仅在本地设备处理，不会上传）。";
            var projectSettingsAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (projectSettingsAssets != null && projectSettingsAssets.Length > 0 && projectSettingsAssets[0] != null)
            {
                using var serializedProjectSettings = new SerializedObject(projectSettingsAssets[0]);
                var proMotionProp = serializedProjectSettings.FindProperty("appleEnableProMotion");
                if (proMotionProp != null && proMotionProp.intValue != 1)
                {
                    proMotionProp.intValue = 1;
                    serializedProjectSettings.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.iOS, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.iOS, new[] { UnityEngine.Rendering.GraphicsDeviceType.Metal });
            PlayerSettings.stripEngineCode = true;
            AssetDatabase.SaveAssets();
        }
    }
}
