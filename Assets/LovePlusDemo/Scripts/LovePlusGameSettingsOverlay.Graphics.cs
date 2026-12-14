using System;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusGameSettingsOverlay
    {
        private GameObject soundPage, graphicsPage, categoryPage;
        private RectTransform graphicsPanel, graphicsArea;
        private bool fromCategoryMenu;

        public void ShowGraphics(LovePlusGameSettingsHost host, Action onClosed, params GameObject[] hidden)
        {
            Show(host, onClosed, hidden);
            SelectCategory(graphicsPage);
        }

        public void ShowCategories()
        {
            fromCategoryMenu = true;
            SelectCategory(categoryPage);
        }

        private void SelectCategory(GameObject page)
        {
            soundPage.SetActive(page == soundPage);
            graphicsPage.SetActive(page == graphicsPage);
            categoryPage.SetActive(page == categoryPage);
        }

        private void BackFromCategory()
        {
            if (fromCategoryMenu && !categoryPage.activeSelf) SelectCategory(categoryPage);
            else Close();
        }

#if UNITY_ANDROID || UNITY_EDITOR
        private static readonly string[] HairModes = { "原版", "优化", "极速" };
        private LovePlusTexturedButton hairQualityButton;
#endif
        private void BuildGraphics()
        {
            categoryPage = CreateRectObject("Settings Categories", overlayRoot.transform);
            Stretch((RectTransform)categoryPage.transform);
            LovePlusTitleBar.CreateScreen(categoryPage.transform, font, "Category Title", "选项菜单");
            var menu = Area(categoryPage, "Category Area");
            LovePlusOptionMenuItem.Create(menu, font, "Room Sound", "声音与文字", new Vector2(0, 56),
                () => SelectCategory(soundPage), alignment: TextAnchor.MiddleCenter);
            LovePlusOptionMenuItem.Create(menu, font, "Room Graphics", "画质设置", Vector2.zero,
                () => SelectCategory(graphicsPage), alignment: TextAnchor.MiddleCenter);
            LovePlusOptionMenuItem.Create(menu, font, "Room About", "关于", new Vector2(0, -56),
                OpenAboutSubpage, alignment: TextAnchor.MiddleCenter);
            Back(menu, "Category Back");
            categoryPage.SetActive(false);

            graphicsPage = CreateRectObject("Graphics Page", overlayRoot.transform);
            Stretch((RectTransform)graphicsPage.transform);
            LovePlusTitleBar.CreateScreen(graphicsPage.transform, font, "Graphics Title", "画质设置");
            var safe = Area(graphicsPage, "Graphics Safe Area");
            Back(safe, "Graphics Back");
            graphicsArea = (RectTransform)CreateRectObject("Graphics Area", safe).transform;
            Stretch(graphicsArea);
            graphicsArea.offsetMin = new Vector2(0, 40);
            graphicsArea.offsetMax = new Vector2(0, -40);
#if UNITY_ANDROID || UNITY_EDITOR
            const float height = 444;
#else
            const float height = 150;
#endif
            graphicsPanel = LovePlusWindowFrame.Create(graphicsArea, "Graphics Panel",
                LovePlusWindowStyle.TelephonePlus, Vector2.zero, new Vector2(226, height)).rectTransform;
            var panel = graphicsPanel;
#if UNITY_ANDROID || UNITY_EDITOR
            SettingsLabel(panel, "Frame Rate Label", "目标帧率", 11, new Vector2(-70, 195),
                new Vector2(58, 20), TextAnchor.MiddleLeft);
            frameRateValue = SettingsLabel(panel, "Frame Rate Value", "", 11, new Vector2(32, 195),
                new Vector2(62, 20), TextAnchor.MiddleCenter);
            FrameRateButton("Previous", "<", -19, -1);
            FrameRateButton("Next", ">", 83, 1);

            void FrameRateButton(string id, string label, float x, int direction) =>
                LovePlusTexturedButton.Create(panel, font, "Frame Rate " + id, label,
                    new Vector2(x, 195), new Vector2(33, 23), () =>
                    {
                        settings.TargetFps = settings.StepFrameRate(direction);
                        Play(cursorSound);
                        RefreshPictureQualityButtons();
                        CommitChange();
                    }, fontSize: 12);
            SettingsLabel(panel, "Resolution Label", "3D分辨率", 11, new Vector2(-72, 158),
                new Vector2(56, 20), TextAnchor.MiddleLeft);
            scaleDown = LovePlusTexturedButton.Create(panel, font, "Resolution Down", "-",
                new Vector2(-21, 158), new Vector2(40, 22), () => StepScale(-5), fontSize: 14);
            scaleValue = SettingsLabel(panel, "Resolution Value", "", 12, new Vector2(29, 158),
                new Vector2(54, 20), TextAnchor.MiddleCenter);
            scaleUp = LovePlusTexturedButton.Create(panel, font, "Resolution Up", "+",
                new Vector2(79, 158), new Vector2(40, 22), () => StepScale(5), fontSize: 14);
            void StepScale(int delta)
            {
                int next = settings.ResolutionPercent + delta;
                if (!LovePlusGameSettingsState.ValidScale(next)) return;
                settings.ResolutionPercent = next;
                Play(cursorSound);
                RefreshPictureQualityButtons();
                CommitChange();
            }
            RowLabel("AA Label", "抗锯齿", 121);
            aaToggle = LovePlusTexturedButton.Create(panel, font, "World AA", "抗锯齿 关",
                new Vector2(32, 121), new Vector2(134, 25), () =>
                {
                    settings.WorldSamples = settings.WorldSamples == 1 ? 2 : settings.WorldSamples == 2 ? 4 : 1;
                    Play(cursorSound);
                    RefreshPictureQualityButtons();
                    CommitChange();
                }, fontSize: 11);
            var actual = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3
                ? "GLES 3" : SystemInfo.graphicsDeviceType.ToString();
            RowLabel("Graphics Backend Label", "图形接口", 84);
#if UNITY_ANDROID && !UNITY_EDITOR
            LovePlusTexturedButton.Create(panel, font, "Graphics Backend", actual + "  ›",
                new Vector2(32, 84), new Vector2(134, 25), () =>
                {
                    using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
                    activity.Call("selectGraphicsBackend", actual);
                }, fontSize: 11);
#else
            SettingsLabel(panel, "Backend Info", actual, 11, new Vector2(32,84),
                new Vector2(134,22), TextAnchor.MiddleCenter);
#endif
            RowLabel("Hair Quality Label", "头发画质", 47);
            hairQualityButton = LovePlusTexturedButton.Create(panel, font, "Hair Quality", "原版",
                new Vector2(32, 47), new Vector2(134, 25), () =>
                {
                    settings.HairQuality = (settings.HairQuality + 1) % HairModes.Length;
                    Play(cursorSound);
                    RefreshPictureQualityButtons();
                    CommitChange();
                }, fontSize: 11);
            Rule("Artwork Divider", 22);
            const int first = -5;
            Rule("Test Divider", -106);
            LovePlusTexturedButton.Create(panel, font, "Experimental Optimizations", "实验性优化  ›",
                new Vector2(0, -129), new Vector2(198, 29), OpenOptimizations, fontSize: 11);
            LovePlusTexturedButton.Create(panel, font, "Developer Tools", "开发者工具  ›",
                new Vector2(0, -164), new Vector2(198, 29), OpenTools, fontSize: 11);
            LovePlusTexturedButton.Create(panel, font, "Reset Graphics", "恢复默认画质",
                new Vector2(0, -198), new Vector2(198, 25), () =>
                {
#if UNITY_ANDROID && !UNITY_EDITOR
                    using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
                    activity.Call("resetGraphicsBackend");
#endif
                    settings.ResetGraphics();
                    Shader.SetGlobalFloat(DiagnosticKey, 0);
                    RefreshPictureQualityButtons();
                    RefreshOptimizations();
                    CommitChange();
                    Play(cursorSound);
                }, fontSize: 11);
            void Rule(string id, int y) => AddSolidImage(id, panel, new Color32(204,210,211,255),
                new Vector2(0,y), new Vector2(198,1));
#else
            const int first = 40;
#endif
            RowLabel("CG Quality Label", "CG图", first);
            cgHd = Choice("CG Redrawn", "重绘版", -3, first, () => SetPictureQuality(false,true));
            cgOriginal = Choice("CG Original", "原版", 68, first, () => SetPictureQuality(false,false));
            RowLabel("Background Quality Label", "背景图", first-37);
            backgroundHd = Choice("Background Redrawn", "重绘版", -3, first-37, () => SetPictureQuality(true,true));
            backgroundOriginal = Choice("Background Original", "原版", 68, first-37, () => SetPictureQuality(true,false));
            RowLabel("Background Blur Label", "背景虚化", first-74);
            backgroundBlurOn = Choice("Background Blur On", "开", -3, first-74, () => SetBackgroundBlur(true));
            backgroundBlurOff = Choice("Background Blur Off", "关", 68, first-74, () => SetBackgroundBlur(false));
            graphicsPage.SetActive(false);

            void RowLabel(string id, string text, int y) => SettingsLabel(panel, id, text, 11,
                new Vector2(-70,y), new Vector2(58,22), TextAnchor.MiddleLeft);
            LovePlusTexturedButton Choice(string id, string text, int x, int y, Action click) =>
                LovePlusTexturedButton.Create(panel, font, id, text, new Vector2(x,y), new Vector2(64,25), click, fontSize:11);
            RectTransform Area(GameObject page, string id)
            {
                var area = (RectTransform)CreateRectObject(id, page.transform).transform;
                Stretch(area);
                area.gameObject.AddComponent<LovePlusSafeArea>();
                return area;
            }
            void Back(RectTransform parent, string id)
            {
                var button = LovePlusTexturedButton.CreateArced(parent, font, id, "返回", Vector2.zero,
                    arcOnRight: true, onClick: BackFromCategory, height: 29);
                AnchorFontAction((RectTransform)button.transform, Vector2.zero);
            }
        }
    }
}
