using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    /// <summary>
    /// Chooses between the small bundled demo graph and the complete original
    /// script bank. Native route tokens are not globally unique event IDs: the
    /// original condition database can legitimately return a token also used
    /// by a curated demo event, so both token and stable host identity must
    /// match before the bundled route is allowed to capture the event.
    /// </summary>
    public static class LovePlusScheduledScenarioRoutePolicy
    {
        public static bool ShouldUsePackagedRoute(
            LovePlusStoryScenarioRoute route,
            LovePlusEventState eventState) =>
            route != null && eventState != null &&
            route.Token == eventState.Token &&
            string.Equals(
                route.StableEventId,
                eventState.StableEventId,
                StringComparison.Ordinal);
    }

    /// <summary>
    /// Defines the presentation state supplied by the Friend Mode event host
    /// before a dynamically selected script starts executing.
    /// </summary>
    public static class LovePlusScheduledScenarioPresentationPolicy
    {
        public static bool InitialCharacterVisible(ScenarioObjectIr scenarioObject)
        {
            if (scenarioObject == null)
            {
                throw new ArgumentNullException(nameof(scenarioObject));
            }
            // Original entries begin behind the event fade. A script's on(33)
            // command is the sole authority that publishes a character model.
            return false;
        }
    }

    public sealed class LovePlusDemoScenarioDependency
    {
        public LovePlusDemoScenarioDependency(string sceneId, string scenarioIrFile)
        {
            if (string.IsNullOrWhiteSpace(sceneId) || string.IsNullOrWhiteSpace(scenarioIrFile))
            {
                throw new ArgumentException("Scenario dependency metadata is incomplete.");
            }
            SceneId = sceneId;
            ScenarioIrFile = scenarioIrFile;
        }

        public string SceneId { get; }
        public string ScenarioIrFile { get; }
    }

    public sealed class LovePlusDemoSceneDefinition
    {
        public LovePlusDemoSceneDefinition(
            string key,
            string storyEventId,
            string sceneId,
            int objectIndex,
            string scenarioIrFile,
            string caption,
            string shortTitle,
            bool presentsChoice,
            bool startsWithCharacter = true,
            bool showChoiceDebugResult = false,
            bool includedInStoryRoute = true,
            bool visibleInSceneSelect = true,
            int openingCharacter = -1,
            bool usesOpeningSeasonObject = false,
            int requiredStoryCharacter = -1,
            IReadOnlyList<LovePlusDemoScenarioDependency> dependencies = null)
        {
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(storyEventId) ||
                string.IsNullOrWhiteSpace(sceneId) || string.IsNullOrWhiteSpace(scenarioIrFile) ||
                string.IsNullOrWhiteSpace(caption) || string.IsNullOrWhiteSpace(shortTitle))
            {
                throw new ArgumentException("Demo scene metadata is incomplete.");
            }
            if (objectIndex < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(objectIndex));
            }
            if (openingCharacter < -1 || openingCharacter > 2)
            {
                throw new ArgumentOutOfRangeException(nameof(openingCharacter));
            }
            if (requiredStoryCharacter < -1 || requiredStoryCharacter > 2)
            {
                throw new ArgumentOutOfRangeException(nameof(requiredStoryCharacter));
            }

            Key = key;
            StoryEventId = storyEventId;
            SceneId = sceneId;
            ObjectIndex = objectIndex;
            ScenarioIrFile = scenarioIrFile;
            Caption = caption;
            ShortTitle = shortTitle;
            PresentsChoice = presentsChoice;
            StartsWithCharacter = startsWithCharacter;
            ShowChoiceDebugResult = showChoiceDebugResult;
            IncludedInStoryRoute = includedInStoryRoute;
            VisibleInSceneSelect = visibleInSceneSelect;
            OpeningCharacter = openingCharacter;
            UsesOpeningSeasonObject = usesOpeningSeasonObject;
            RequiredStoryCharacter = requiredStoryCharacter;
            Dependencies = (dependencies ?? Array.Empty<LovePlusDemoScenarioDependency>()).ToArray();
            if (Dependencies.Any(value => value == null) ||
                Dependencies.Select(value => value.SceneId)
                    .Distinct(StringComparer.Ordinal).Count() != Dependencies.Count ||
                Dependencies.Select(value => value.ScenarioIrFile)
                    .Distinct(StringComparer.Ordinal).Count() != Dependencies.Count)
            {
                throw new ArgumentException("Scenario dependencies are null or repeat an identity.");
            }
        }

        public string Key { get; }
        public string StoryEventId { get; }
        public string SceneId { get; }
        public int ObjectIndex { get; }
        public string ScenarioIrFile { get; }
        public string Caption { get; }
        public string ShortTitle { get; }
        public bool PresentsChoice { get; }
        public bool StartsWithCharacter { get; }
        public bool ShowChoiceDebugResult { get; }
        public bool IncludedInStoryRoute { get; }
        public bool VisibleInSceneSelect { get; }
        public int OpeningCharacter { get; }
        public bool UsesOpeningSeasonObject { get; }
        public int RequiredStoryCharacter { get; }
        public IReadOnlyList<LovePlusDemoScenarioDependency> Dependencies { get; }
    }

    /// <summary>
    /// A deliberately small portable route over the original scenes that are already
    /// executable by this demo. The ordering is a demo presentation order, not a claim
    /// about the original game's event scheduler or chronology.
    /// </summary>
    public sealed class LovePlusDemoStoryFlow
    {

        private static readonly LovePlusDemoStoryFlow defaultFlow =
            new LovePlusDemoStoryFlow(new[]
            {
                new LovePlusDemoSceneDefinition(
                    "p000",
                    "demo-story:00:p000-opening",
                    "lp2:script:p000",
                    0,
                    "script_p000.scenario.json",
                    "开场　p000　来到十羽野市",
                    "00　故事开场",
                    presentsChoice: true,
                    startsWithCharacter: false,
                    dependencies: new[]
                    {
                        new LovePlusDemoScenarioDependency(
                            "lp2:script:t000", "script_t000.scenario.json"),
                        new LovePlusDemoScenarioDependency(
                            "lp2:script:k000", "script_k000.scenario.json"),
                        new LovePlusDemoScenarioDependency(
                            "lp2:script:a000", "script_a000.scenario.json"),
                        new LovePlusDemoScenarioDependency(
                            "lp2:script:p800", "script_p800.scenario.json"),
                        new LovePlusDemoScenarioDependency(
                            "lp2:script:p900", "script_p900.scenario.json")
                    }),
                new LovePlusDemoSceneDefinition(
                    "t000",
                    "demo-story:01:t000-manaka-introduction",
                    "lp2:script:t000",
                    0,
                    "script_t000.scenario.json",
                    "角色介绍　t000　高岭爱花",
                    "01　高岭爱花介绍",
                    presentsChoice: false,
                    startsWithCharacter: false,
                    includedInStoryRoute: true,
                    openingCharacter: 0,
                    usesOpeningSeasonObject: true,
                    requiredStoryCharacter: 0,
                    dependencies: new[]
                    {
                        new LovePlusDemoScenarioDependency(
                            "lp2:script:p800", "script_p800.scenario.json"),
                        new LovePlusDemoScenarioDependency(
                            "lp2:script:p900", "script_p900.scenario.json")
                    }),
                new LovePlusDemoSceneDefinition(
                    "t001-o00",
                    "demo-story:02:t001-object00-tennis-match",
                    "lp2:NLP_01:t001",
                    0,
                    "NLP_01_t001_object0.scenario.json",
                    "爱花友情路线　t001/object0　女子网球练习赛",
                    "02　女子网球练习赛",
                    presentsChoice: false,
                    visibleInSceneSelect: false,
                    openingCharacter: 0,
                    requiredStoryCharacter: 0),
                new LovePlusDemoSceneDefinition(
                    "t001-o01",
                    "demo-story:03:t001-object01-club-burger",
                    "lp2:NLP_01:t001",
                    1,
                    "NLP_01_t001_object1.scenario.json",
                    "爱花友情路线　t001/object1　部活后的汉堡店聚会",
                    "03　部活聚会",
                    presentsChoice: false,
                    visibleInSceneSelect: false,
                    openingCharacter: 0,
                    requiredStoryCharacter: 0),
                new LovePlusDemoSceneDefinition(
                    "t001-o04",
                    "demo-story:04:t001-object04-restaurant-talk",
                    "lp2:NLP_01:t001",
                    4,
                    "NLP_01_t001_object4.scenario.json",
                    "爱花友情路线　t001/object4　汉堡店里的第一次长谈",
                    "04　汉堡店交流",
                    presentsChoice: true,
                    visibleInSceneSelect: false,
                    openingCharacter: 0,
                    requiredStoryCharacter: 0),
                new LovePlusDemoSceneDefinition(
                    "t001-o05",
                    "demo-story:05:t001-object05-doubles-notice",
                    "lp2:NLP_01:t001",
                    5,
                    "NLP_01_t001_object5.scenario.json",
                    "爱花友情路线　t001/object5　混合双打报名通知",
                    "05　混双报名",
                    presentsChoice: false,
                    visibleInSceneSelect: false,
                    openingCharacter: 0,
                    requiredStoryCharacter: 0),
                new LovePlusDemoSceneDefinition(
                    "t001-o12",
                    "demo-story:06:t001-object12-doubles-day",
                    "lp2:NLP_01:t001",
                    12,
                    "NLP_01_t001_object12.scenario.json",
                    "爱花友情路线　t001/object12　混合双打比赛日",
                    "06　混双比赛日",
                    presentsChoice: false,
                    visibleInSceneSelect: false,
                    openingCharacter: 0,
                    requiredStoryCharacter: 0),
                new LovePlusDemoSceneDefinition(
                    "p050-o00",
                    LovePlusStoryModeDemoContent.ManakaContactExchangeEventId,
                    "lp2:script:p050",
                    0,
                    "script_p050.scenario.json",
                    "朋友模式　p050/object0　与高岭爱花交换联系方式",
                    "联系方式　高岭爱花",
                    presentsChoice: false,
                    includedInStoryRoute: false,
                    visibleInSceneSelect: false,
                    openingCharacter: 0,
                    requiredStoryCharacter: 0),
                new LovePlusDemoSceneDefinition(
                    "p050-o01",
                    LovePlusStoryModeDemoContent.RinkoContactExchangeEventId,
                    "lp2:script:p050",
                    1,
                    "script_p050.scenario.json",
                    "朋友模式　p050/object1　与小早川凛子交换联系方式",
                    "联系方式　小早川凛子",
                    presentsChoice: false,
                    includedInStoryRoute: false,
                    visibleInSceneSelect: false,
                    openingCharacter: 1,
                    requiredStoryCharacter: 1),
                new LovePlusDemoSceneDefinition(
                    "p050-o02",
                    LovePlusStoryModeDemoContent.NeneContactExchangeEventId,
                    "lp2:script:p050",
                    2,
                    "script_p050.scenario.json",
                    "朋友模式　p050/object2　与姊崎宁宁交换联系方式",
                    "联系方式　姊崎宁宁",
                    presentsChoice: false,
                    includedInStoryRoute: false,
                    visibleInSceneSelect: false,
                    openingCharacter: 2,
                    requiredStoryCharacter: 2),
                new LovePlusDemoSceneDefinition(
                    "k000",
                    "demo-replay:k000-rinko-introduction",
                    "lp2:script:k000",
                    0,
                    "script_k000.scenario.json",
                    "角色介绍　k000　小早川凛子",
                    "02　小早川凛子介绍",
                    presentsChoice: false,
                    startsWithCharacter: false,
                    includedInStoryRoute: false,
                    openingCharacter: 1,
                    usesOpeningSeasonObject: true,
                    dependencies: new[]
                    {
                        new LovePlusDemoScenarioDependency(
                            "lp2:script:p900", "script_p900.scenario.json")
                    }),
                new LovePlusDemoSceneDefinition(
                    "a000",
                    "demo-replay:a000-nene-introduction",
                    "lp2:script:a000",
                    0,
                    "script_a000.scenario.json",
                    "角色介绍　a000　姊崎宁宁",
                    "03　姊崎宁宁介绍",
                    presentsChoice: false,
                    startsWithCharacter: false,
                    includedInStoryRoute: false,
                    openingCharacter: 2,
                    usesOpeningSeasonObject: true,
                    dependencies: new[]
                    {
                        new LovePlusDemoScenarioDependency(
                            "lp2:script:p900", "script_p900.scenario.json")
                    }),
                new LovePlusDemoSceneDefinition(
                    "t028",
                    "demo-replay:t028-object11-kiss-regression",
                    "lp2:script:t028",
                    11,
                    "script_t028_object11.scenario.json",
                    "场景 02　t028/object11　爱花对话",
                    "04　爱花路线后续对话",
                    presentsChoice: false,
                    includedInStoryRoute: false,
                    requiredStoryCharacter: 0,
                    dependencies: new[]
                    {
                        new LovePlusDemoScenarioDependency(
                            "lp2:script:t800", "script_t800_object1.scenario.json")
                    }),
                new LovePlusDemoSceneDefinition(
                    "t117",
                    "demo-story:02:t117-object10",
                    "lp2:NLP_01:t117",
                    10,
                    "NLP_01_t117_object10.scenario.json",
                    "隐藏回归　t117/object10　六项选择",
                    "六项选择（回归）",
                    presentsChoice: true,
                    showChoiceDebugResult: true,
                    includedInStoryRoute: false,
                    visibleInSceneSelect: false)
            });

        private readonly LovePlusDemoSceneDefinition[] scenes;
        private readonly LovePlusDemoSceneDefinition[] sceneSelectScenes;

        public LovePlusDemoStoryFlow(IEnumerable<LovePlusDemoSceneDefinition> scenes)
        {
            this.scenes = (scenes ?? throw new ArgumentNullException(nameof(scenes))).ToArray();
            if (this.scenes.Length == 0 ||
                this.scenes.Any(value => value == null) ||
                this.scenes.Select(value => value.Key).Distinct(StringComparer.Ordinal).Count() !=
                this.scenes.Length ||
                this.scenes.Select(value => value.StoryEventId)
                    .Distinct(StringComparer.Ordinal).Count() != this.scenes.Length)
            {
                throw new ArgumentException("Demo story flow has no scenes or repeats an identity.");
            }
            sceneSelectScenes = this.scenes
                .Where(value => value.VisibleInSceneSelect)
                .ToArray();
            if (sceneSelectScenes.Length == 0)
            {
                throw new ArgumentException("Demo story flow has no visible scene-select entries.");
            }
        }

        public static LovePlusDemoStoryFlow Default => defaultFlow;
        public IReadOnlyList<LovePlusDemoSceneDefinition> Scenes => scenes;
        public IReadOnlyList<LovePlusDemoSceneDefinition> SceneSelectScenes => sceneSelectScenes;

        public static uint OpeningBackgroundContextMask(uint season)
        {
            if (season > 3)
            {
                throw new ArgumentOutOfRangeException(nameof(season));
            }
            // p000 proves low BGParam bits 1/2/4/8 are spring/summer/autumn/winter.
            // The opening runs in the daytime time-slot represented by bit 0x10.
            return 0x10u | (1u << checked((int)season));
        }

        public LovePlusDemoSceneDefinition FindNextStoryScene(
            LovePlusProgressionState progression)
        {
            if (progression == null)
            {
                throw new ArgumentNullException(nameof(progression));
            }
            return scenes.FirstOrDefault(
                scene => scene.IncludedInStoryRoute &&
                         (scene.RequiredStoryCharacter < 0 ||
                          scene.RequiredStoryCharacter == progression.OpeningProfile.Character) &&
                         !progression.HasCompletedEvent(scene.StoryEventId));
        }

        public LovePlusDemoSceneDefinition RequireScene(string key)
        {
            var result = scenes.FirstOrDefault(
                scene => string.Equals(scene.Key, key, StringComparison.Ordinal));
            return result ?? throw new ArgumentOutOfRangeException(
                nameof(key), key, "Unknown playable demo scene.");
        }

        public LovePlusDemoSceneDefinition RequireScenarioRoute(
            string sceneId,
            int objectIndex,
            string scenarioIrFile)
        {
            var result = scenes.SingleOrDefault(scene =>
                string.Equals(scene.SceneId, sceneId, StringComparison.Ordinal) &&
                scene.ObjectIndex == objectIndex &&
                string.Equals(
                    scene.ScenarioIrFile, scenarioIrFile, StringComparison.Ordinal));
            return result ?? throw new KeyNotFoundException(
                $"No playable demo scene is packaged for {sceneId}/object{objectIndex} " +
                $"from {scenarioIrFile}.");
        }
    }
}
