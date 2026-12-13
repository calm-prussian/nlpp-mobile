using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusExternalFashionInstructionSmokeTest
    {
        private const string ScenePath =
            "Assets/LovePlusDemo/Scenes/LovePlusDemo.unity";
        private static int stage;
        private static double deadline;
        private static double nextActionTime;
        private static bool stopping;
        private static string failure;
        private static LovePlusInstructionDebugPage page;
        private static LovePlusDemoBootstrap bootstrap;
        private static uint focusedSelector;
        private static bool presentBoxOnly;
        private const string ManakaPresentBox = "Package_02139/m_i_hand_001_00";
        private static Renderer boxRenderer;

        [MenuItem("LovePlus/Demo/Run External Fashion Instruction Smoke Test")]
        public static void Run() => RunInternal(0);

        public static void RunSelector77FromCommandLine() => RunInternal(77);

        public static void RunSelector78FromCommandLine() => RunInternal(78);

        public static void RunSelector160FromCommandLine() => RunInternal(160);

        public static void RunSelector161FromCommandLine() => RunInternal(161);

        public static void RunSelector252FromCommandLine() => RunInternal(252);

        public static void RunPresentBoxFromCommandLine() => RunInternal(0, presentBoxOnly: true);

        private static void RunInternal(uint selector, bool presentBoxOnly = false)
        {
            focusedSelector = selector;
            LovePlusExternalFashionInstructionSmokeTest.presentBoxOnly = presentBoxOnly;
            boxRenderer = null;
            EditorSceneManager.OpenScene(ScenePath);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions =
                EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.isPlaying = true;
        }

        public static void RunFromCommandLine() => Run();

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                stage = 0;
                failure = null;
                stopping = false;
                deadline = EditorApplication.timeSinceStartup + 20.0;
                nextActionTime = EditorApplication.timeSinceStartup + 1.5;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                if (failure != null)
                {
                    Debug.LogError(
                        "LOVEPLUS_EXTERNAL_FASHION_INSTRUCTION_SMOKE_FAILED: " +
                        failure);
                    if (Application.isBatchMode)
                    {
                        EditorApplication.Exit(1);
                    }
                    return;
                }
                Debug.Log("LOVEPLUS_EXTERNAL_FASHION_INSTRUCTION_SMOKE_COMPLETE");
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(0);
                }
            }
        }

        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup < nextActionTime)
            {
                return;
            }
            try
            {
                switch (stage)
                {
                    case 0:
                        if (presentBoxOnly)
                        {
                            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                            var host = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                            var type = typeof(LovePlusDemoBootstrap);
                            if (host == null || !(bool)type.GetField("demoInitialized", flags).GetValue(host))
                            {
                                if (EditorApplication.timeSinceStartup > deadline)
                                    throw new InvalidOperationException("The game host did not finish initializing.");
                                return;
                            }
                            type.GetMethod("ShowInstructionDebug", flags).Invoke(host, null);
                            Advance(1, 2.0);
                            break;
                        }
                        RequireButton("Touch Anywhere").onClick.Invoke();
                        Advance(1, 2.0);
                        break;
                    case 1:
                        if (!presentBoxOnly) RequireButton("Button", "指令调试").onClick.Invoke();
                        page = UnityEngine.Object.FindObjectOfType<
                            LovePlusInstructionDebugPage>();
                        bootstrap = UnityEngine.Object.FindObjectOfType<
                            LovePlusDemoBootstrap>();
                        Require(page != null && page.IsVisible,
                            "Instruction Debug did not open.");
                        Require(bootstrap?.ExternalFashionSession != null,
                            "External Fashion session was not configured.");
                        Execute($"on(girl: {FocusedStoryGirl})");
                        Advance(2, 60.0);
                        break;
                    case 2:
                        if (!WaitFor(
                            Session.HasLoadedExternalModel &&
                            Session.CurrentVariantId.StartsWith(
                                FocusedCharacterId + "-",
                                StringComparison.Ordinal),
                            $"on({FocusedStoryGirl}) did not load " +
                            $"{FocusedCharacterId} from external content"))
                        {
                            break;
                        }
                        if (presentBoxOnly)
                        {
                            Advance(4, 60.0);
                            break;
                        }
                        if (focusedSelector == 160 || focusedSelector == 161 ||
                            focusedSelector == 252)
                        {
                            Execute(
                                $"fashionSetCloth(variant: 0, " +
                                $"selector: {focusedSelector}, " +
                                $"girl: {FocusedStoryGirl})");
                            Execute($"on(girl: {FocusedStoryGirl})");
                            Advance(
                                focusedSelector == 160 ? 25 :
                                focusedSelector == 161 ? 26 : 27,
                                60.0);
                            break;
                        }
                        Execute(focusedSelector == 78
                            ? "fashionSetCloth(variant: 0, selector: 78, girl: 0)"
                            : "fashionSetCloth(variant: 0, selector: 77, girl: 0)");
                        Execute("on(girl: 0)");
                        Advance(focusedSelector == 78 ? 22 : 24, 60.0);
                        break;
                    case 25:
                        RequireDirectSelectorComposition(
                            "fsp:rinko:0xa4:v0",
                            new[]
                            {
                                "Package_01585/r_01_000",
                                "Package_01990/r_04_001_05",
                                "Package_01990/r_04_001_06"
                            },
                            "selector 160 remapped to 164 by MP3=0");
                        break;
                    case 26:
                        RequireDirectSelectorComposition(
                            "fsp:rinko:0xa5:v0",
                            new[]
                            {
                                "Package_01586/r_01_001",
                                "Package_01990/r_04_001_05",
                                "Package_01990/r_04_001_06"
                            },
                            "selector 161 remapped to 165 by MP3=0");
                        break;
                    case 27:
                        RequireDirectSelectorComposition(
                            "fsp:nene:0xfc:v0",
                            new[]
                            {
                                "Package_00985/n_01_010",
                                "Package_01404/n_04_029_06",
                                "Package_02309/n_i_head_005_00"
                            },
                            "selector 252 + implicit item 8",
                            new[] { "Package_02316/m_i_head_014_00" });
                        break;
                    case 24:
                        if (!WaitFor(
                            Session.CurrentVariantId == "fsp:manaka:0x4d:v0" &&
                            Session.ActiveFashionComponentIds.SequenceEqual(
                                new[]
                                {
                                    "Package_00313/m_01_000",
                                    "Package_00720/m_04_001_05",
                                    "Package_00720/m_04_001_06"
                                }) &&
                            Session.IsBaseRoleVisible("lower_00") &&
                            Session.IsBaseRoleVisible("lower_04") &&
                            !Session.IsBaseRoleVisible("lower_05") &&
                            !Session.IsBaseRoleVisible("lower_06") &&
                            Session.TryGetFashionComponentBounds(
                                "Package_00720/m_04_001_05", out _) &&
                            Session.TryGetFashionComponentBounds(
                                "Package_00720/m_04_001_06", out _),
                            "selector 77 did not assemble the autumn/winter " +
                            "uniform body, socks, and shoes"))
                        {
                            break;
                        }
                        if (focusedSelector == 77)
                        {
                            Finish();
                            break;
                        }
                        Execute(
                            "fashionSetCloth(variant: 0, selector: 78, girl: 0)");
                        Execute("on(girl: 0)");
                        Advance(22, 60.0);
                        break;
                    case 22:
                        if (!WaitFor(
                            Session.CurrentVariantId == "fsp:manaka:0x4e:v0" &&
                            Session.ActiveFashionComponentIds.SequenceEqual(
                                new[]
                                {
                                    "Package_00314/m_01_001",
                                    "Package_00720/m_04_001_05",
                                    "Package_00720/m_04_001_06"
                                }) &&
                            Session.IsBaseRoleVisible("lower_00") &&
                            Session.IsBaseRoleVisible("lower_04") &&
                            !Session.IsBaseRoleVisible("lower_05") &&
                            !Session.IsBaseRoleVisible("lower_06") &&
                            Session.TryGetFashionComponentBounds(
                                "Package_00720/m_04_001_05", out _) &&
                            Session.TryGetFashionComponentBounds(
                                "Package_00720/m_04_001_06", out _),
                            "selector 78 did not assemble the summer-uniform " +
                            "body and linked selector 678 lower component"))
                        {
                            break;
                        }
                        if (focusedSelector == 78)
                        {
                            Finish();
                            break;
                        }
                        ResetDebugPage();
                        Execute("on(girl: 0)");
                        Advance(23, 60.0);
                        break;
                    case 23:
                        if (!WaitFor(
                            Session.HasLoadedExternalModel &&
                            Session.CurrentVariantId.StartsWith(
                                "manaka-", StringComparison.Ordinal),
                            "reset after selector 78 did not restore Manaka"))
                        {
                            break;
                        }
                        Execute("fashionAddItem(selector: 30, girl: 0)");
                        Advance(3, 60.0);
                        break;
                    case 3:
                        if (!WaitFor(
                            HasComponent("Package_02144/m_i_hand_005_00"),
                            "item 30 did not load Package_02144/m_i_hand_005_00"))
                        {
                            break;
                        }
                        Execute("fashionRemoveItem(selector: 30, girl: 0)");
                        Advance(4, 60.0);
                        break;
                    case 4:
                        if (!WaitFor(
                            Session.HasLoadedExternalModel &&
                            Session.ActiveFashionComponentIds.Count == 0,
                            "fashionRemoveItem retained an external item component"))
                        {
                            break;
                        }
                        Execute("fashionSetPresentBoxVisible(visible: 0, girl: 2)");
                        Execute("fashionInitPresentBox(option: 1, girl: 0)");
                        Advance(5, 60.0);
                        break;
                    case 5:
                        Require(!HasComponent(ManakaPresentBox),
                            "fashionInitPresentBox allocated the attachment before on.");
                        Execute("on(girl: 0)");
                        Advance(6, 60.0);
                        break;
                    case 6:
                        if (!WaitFor(PresentBoxVisible() && Session.CurrentPresentBoxAuxiliaryPackage == 2140,
                            "on must allocate a visible box with the correct native option=1 skin.")) break;
                        boxRenderer = PresentBoxRenderer();
                        Require(boxRenderer != null, "The box is missing from the actual character draw order.");
                        Execute("fashionSetPresentBoxVisible(visible: 0, girl: 1)");
                        Advance(7, 60.0);
                        break;
                    case 7:
                        Require(HasComponent(ManakaPresentBox) && !PresentBoxVisible() &&
                            ReferenceEquals(boxRenderer, PresentBoxRenderer()),
                            "Hiding the box removed or replaced its original allocated renderer.");
                        Execute("fashionSetPresentBoxVisible(visible: 256, girl: 2)");
                        Advance(8, 60.0);
                        break;
                    case 8:
                        Require(PresentBoxVisible() && ReferenceEquals(boxRenderer, PresentBoxRenderer()),
                            "The visible value is full-width and must reveal the same allocated Studio renderer.");
                        Execute("fashionClearItem(girl: 0)");
                        Advance(9, 60.0);
                        break;
                    case 9:
                        if (!WaitFor(!HasComponent(ManakaPresentBox), "The original box did not retire.")) break;
                        Execute("fashionSetPresentBoxVisible(visible: 0, girl: 2)");
                        Execute("fashionInitPresentBox(option: 0, girl: 0)");
                        Execute("on(girl: 0)");
                        Advance(11, 60.0);
                        break;
                    case 11:
                        if (!WaitFor(PresentBoxVisible() && Session.CurrentPresentBoxAuxiliaryPackage == 2138,
                            "A future box inherited stale visibility or selected the wrong option=0 skin.")) break;
                        Require(!ReferenceEquals(boxRenderer, PresentBoxRenderer()),
                            "Reallocating the box reused the retired renderer's visibility scope.");
                        Execute("fashionClearItem(girl: 0)");
                        Advance(12, 60.0);
                        break;
                    case 12:
                        if (!WaitFor(!HasComponent(ManakaPresentBox), "The second box did not retire.")) break;
                        if (presentBoxOnly)
                        {
                            Finish();
                            break;
                        }
                        Execute("fashionSetHairType(field04: 1, field02: 6, girl: 0)");
                        Advance(19, 60.0);
                        break;
                    case 19:
                        if (!WaitFor(
                            HasComponent("Package_00279/m_00_116") &&
                            HasComponent("Package_00243/m_00_004"),
                            "hair fields 1/6 without cloth did not load the " +
                            "external primary/fixed hair assembly"))
                        {
                            break;
                        }
                        Execute(
                            "fashionSetHairColor(r: 255, g: 0, b: 0, girl: 0)");
                        Advance(20, 60.0);
                        break;
                    case 20:
                        if (!WaitFor(
                            HasComponentHairColor(
                                "Package_00279/m_00_116",
                                new Color32(0, 0, 255, 255)),
                            "hair color without cloth did not reach the " +
                            "external primary hair material"))
                        {
                            break;
                        }
                        Execute(
                            "fashionSetHairType(hair_field_1: 2, " +
                            "hair_field_2: 19, girl_selector: 0)");
                        Advance(21, 60.0);
                        break;
                    case 21:
                        if (!WaitFor(
                            HasComponent("Package_00261/m_00_018") &&
                            HasComponent("Package_00243/m_00_004") &&
                            !HasComponent("Package_00279/m_00_116") &&
                            Session.ActiveFashionComponentIds.Count == 2,
                            "hair fields 2/19 did not fully replace the " +
                            "previous primary/fixed hair assembly"))
                        {
                            break;
                        }
                        ResetDebugPage();
                        Execute(
                            "fashionSetCloth(variant: 0, selector: 131, girl: 0)");
                        Execute("on(girl: 0)");
                        Advance(13, 60.0);
                        break;
                    case 13:
                        if (!WaitFor(
                            HasComponent("Package_00464/m_01_504"),
                            "selector 131 did not load external m_01_504"))
                        {
                            break;
                        }
                        Execute(
                            "fashionSetHairType(field04: 2, field02: 6, girl: 0)");
                        Advance(14, 60.0);
                        break;
                    case 14:
                        if (!WaitFor(
                            HasComponent("Package_00252/m_00_013"),
                            "hair fields 2/6 did not load external m_00_013"))
                        {
                            break;
                        }
                        ResetDebugPage();
                        Execute(
                            "fashionSetCloth(variant: 0, selector: 503, girl: 0)");
                        Execute("on(girl: 0)");
                        Advance(15, 60.0);
                        break;
                    case 15:
                        if (!WaitFor(
                            HasComponent("Package_00558/m_02_036"),
                            "outer=0 did not normalize selector 503 to m_02_036"))
                        {
                            break;
                        }
                        Execute("fashionSetOuterEquip(equip: 1, girl: 0)");
                        Advance(16, 60.0);
                        break;
                    case 16:
                        if (!WaitFor(
                            HasComponent("Package_00564/m_02_037") &&
                            !HasComponent("Package_00558/m_02_036"),
                            "outer=1 did not replace m_02_036 with m_02_037"))
                        {
                            break;
                        }
                        ResetDebugPage();
                        Execute("on(girl: 1)");
                        Execute("fashionSetMP3Equip(equip: 2)");
                        Advance(17, 60.0);
                        break;
                    case 17:
                        if (!WaitFor(
                            HasComponent("Package_02382/r_i_neck_001_00") &&
                            !HasComponent("Package_02386/r_i_neck_005_00"),
                            "MP3 did not use external neck001, or regressed to neck005"))
                        {
                            break;
                        }
                        page.Hide();
                        Advance(18, 10.0);
                        break;
                    case 18:
                        if (!WaitFor(
                            !Session.IsActive &&
                            !Session.HasLoadedExternalModel,
                            "leaving Instruction Debug retained the external Fashion session"))
                        {
                            break;
                        }
                        Finish();
                        break;
                }
            }
            catch (Exception exception)
            {
                failure = exception.ToString();
                Finish();
            }
        }

        private static LovePlusExternalModelCommandSession Session =>
            bootstrap.ExternalFashionSession;

        private static int FocusedStoryGirl => focusedSelector == 252
            ? 2
            : focusedSelector == 160 || focusedSelector == 161
                ? 1
                : 0;

        private static string FocusedCharacterId => focusedSelector == 252
            ? "nene"
            : focusedSelector == 160 || focusedSelector == 161
                ? "rinko"
                : "manaka";

        private static void RequireDirectSelectorComposition(
            string expectedVariant,
            string[] components,
            string label,
            string[] excludedComponents = null)
        {
            var replacesLower05 = components.Any(value =>
                value.EndsWith("_05", StringComparison.Ordinal));
            var replacesLower06 = components.Any(value =>
                value.EndsWith("_06", StringComparison.Ordinal));
            if (!WaitFor(
                    Session.CurrentVariantId == expectedVariant &&
                    components.All(value =>
                        Session.ActiveFashionComponentIds.Contains(value)) &&
                    (excludedComponents ?? Array.Empty<string>()).All(value =>
                        !Session.ActiveFashionComponentIds.Contains(value)) &&
                    Session.IsBaseRoleVisible("lower_05") != replacesLower05 &&
                    Session.IsBaseRoleVisible("lower_06") != replacesLower06 &&
                    components.All(value =>
                        Session.TryGetFashionComponentBounds(value, out _)),
                    label + " did not apply its data-driven FSP composition"))
            {
                return;
            }
            Finish();
        }

        private static bool HasComponent(string id) =>
            Session.ActiveFashionComponentIds.Contains(id);

        private static bool PresentBoxVisible() => Session.TryGetFashionComponentBounds(ManakaPresentBox, out _);

        private static Renderer PresentBoxRenderer() => Session.PublishedDrawOwners
            .Where(draw => draw.Models.Contains(ManakaPresentBox))
            .SelectMany(draw => draw.Renderers).FirstOrDefault();

        private static bool HasComponentHairColor(
            string id,
            Color expected) =>
            Session.TryGetFashionComponentHairColor(id, out var actual) &&
            Mathf.Abs(actual.r - expected.r) < 0.01f &&
            Mathf.Abs(actual.g - expected.g) < 0.01f &&
            Mathf.Abs(actual.b - expected.b) < 0.01f;

        private static void Execute(string command)
        {
            page.CommandText = command;
            page.ExecuteInput();
            Require(page.LastExecutionSucceeded, "Command failed: " + command);
        }

        private static void ResetDebugPage()
        {
            page.Hide();
            page.Show();
        }

        private static bool WaitFor(bool condition, string message)
        {
            if (condition)
            {
                return true;
            }
            if (EditorApplication.timeSinceStartup > deadline)
            {
                throw new InvalidOperationException(
                    message + "; status=" + Session.Status +
                    "; variant=" + Session.CurrentVariantId +
                    "; components=[" +
                    string.Join(",", Session.ActiveFashionComponentIds) + "]");
            }
            nextActionTime = EditorApplication.timeSinceStartup + 0.1;
            return false;
        }

        private static void Advance(int nextStage, double timeoutSeconds)
        {
            stage = nextStage;
            deadline = EditorApplication.timeSinceStartup + timeoutSeconds;
            nextActionTime = EditorApplication.timeSinceStartup + 0.35;
        }

        private static Button RequireButton(string objectName, string label = null)
        {
            var result = Resources.FindObjectsOfTypeAll<Button>()
                .FirstOrDefault(value =>
                    value.gameObject.scene.IsValid() &&
                    value.gameObject.activeInHierarchy &&
                    value.gameObject.name == objectName &&
                    (label == null ||
                     value.transform.parent?.GetComponentInChildren<Text>()?.text == label));
            return result ?? throw new InvalidOperationException(
                $"Button not found: {objectName}/{label}");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }

        private static void Finish()
        {
            if (stopping)
            {
                return;
            }
            stopping = true;
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
        }
    }
}
