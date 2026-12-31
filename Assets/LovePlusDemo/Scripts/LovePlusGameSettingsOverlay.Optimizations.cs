#if UNITY_ANDROID || UNITY_IOS || UNITY_EDITOR
using UnityEngine;
using UnityEngine.UI;
using Option = LovePlus.Demo.LovePlusGameSettingsState.Optimization;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusGameSettingsOverlay
    {
        private GameObject optimizationPage, toolsPage;
        private void OpenTools() => ShowSubpage(toolsPage);
        private RectTransform optimizationArea, optimizationPanel;
        private readonly (Option flag, LovePlusTexturedButton button)[] optimizationRows =
            new (Option, LovePlusTexturedButton)[4];

        private void OpenOptimizations()
        {
            RefreshOptimizations();
            ShowSubpage(optimizationPage);
        }

        private void RefreshOptimizations()
        {
            foreach (var row in optimizationRows)
            {
                bool on = (settings.Optimizations & row.flag) != 0;
                row.button.Selected = on;
                row.button.Label.text = on ? "已开" : "关闭";
            }
        }

        private void SetOptimizations(Option value)
        {
            if (settings.Optimizations == value) return;
            settings.Optimizations = value;
            Play(cursorSound);
            RefreshOptimizations();
            CommitChange();
        }

        internal const string DiagnosticKey = "_LovePlusDiagnostic";
        private GameObject diagnosticPage;
        private RectTransform diagnosticArea, diagnosticPanel;
        private readonly LovePlusTexturedButton[] diagnosticButtons = new LovePlusTexturedButton[5];
        private Text lightingNote;

        private void OnDestroy()
        {
            if (diagnosticPage != null) Shader.SetGlobalFloat(DiagnosticKey, 0);
        }

        private void RefreshDiagnostics()
        {
            int active = (int)Shader.GetGlobalFloat(DiagnosticKey);
            for (int i = 0; i < diagnosticButtons.Length; i++)
            {
                var button = diagnosticButtons[i];
                button.Selected = active == i + 1;
                button.Label.text = button.Selected ? "测试中" : "测试";
            }
            lightingNote.text = (settings.Optimizations & Option.SkipSpecular) != 0
                ? "已开简化光照，测试时恢复高光。" : "测试时跳过高光计算。";
        }

        private void SelectDiagnostic(int id)
        {
            Shader.SetGlobalFloat(DiagnosticKey, Shader.GetGlobalFloat(DiagnosticKey) == id ? 0 : id);
            RefreshDiagnostics();
            Play(cursorSound);
        }

        private void BuildDiagnosticPage()
        {
            diagnosticPage = CreateRectObject("Developer Diagnostics", overlayRoot.transform);
            Stretch((RectTransform)diagnosticPage.transform);
            diagnosticPage.AddComponent<Image>().color = Color.clear;
            diagnosticArea = (RectTransform)CreateRectObject("Diagnostic Area", diagnosticPage.transform).transform;
            Stretch(diagnosticArea);
            diagnosticArea.gameObject.AddComponent<LovePlusSafeArea>();
            diagnosticPanel = LovePlusWindowFrame.Create(diagnosticArea, "Diagnostic Panel",
                LovePlusWindowStyle.TelephonePlus, Vector2.zero, new Vector2(226, 430)).rectTransform;
            SettingsLabel(diagnosticPanel, "Diagnostic Title", "游戏内材质诊断", 15,
                new Vector2(0, 191), new Vector2(200, 24), TextAnchor.MiddleCenter);
            SettingsLabel(diagnosticPanel, "Diagnostic Help", "选好测试后返回游戏观察变化", 10,
                new Vector2(0, 165), new Vector2(196, 24), TextAnchor.MiddleCenter);
            Row(1, "眼睛材质", "仅显示基础贴图，眼睛可能变色。");
            Row(2, "面部叠加", "隐藏面部叠加层，表情可能变化。");
            Row(3, "头发材质", "仅显示基础贴图，发色可能变化。");
            lightingNote = Row(4, "场景高光", "");
            Row(5, "复杂纹理混合", "跳过多层混合，人物和背景均受影响。");
            SettingsLabel(diagnosticPanel, "Diagnostic Warning", "画面异常可恢复，重启游戏自动清除", 10,
                new Vector2(0, -147), new Vector2(202, 22), TextAnchor.MiddleCenter);
            LovePlusTexturedButton.Create(diagnosticPanel, font, "Reset Diagnostics", "恢复正常",
                new Vector2(-51, -180), new Vector2(94, 27), () => SelectDiagnostic(0), fontSize: 11);
            LovePlusTexturedButton.Create(diagnosticPanel, font, "Back Diagnostics", "返回",
                new Vector2(51, -180), new Vector2(94, 27), OpenTools, fontSize: 11);
            diagnosticPage.SetActive(false);

            Text Row(int id, string name, string note)
            {
                float y = 128 - (id - 1) * 54;
                string key = "Diagnostic " + id;
                AddSolidImage(key + " Divider", diagnosticPanel, new Color32(188, 206, 206, 255),
                    new Vector2(0, y + 18), new Vector2(198, 1));
                SettingsLabel(diagnosticPanel, key + " Name", id + "  " + name, 11,
                    new Vector2(-36, y), new Vector2(126, 20), TextAnchor.MiddleLeft);
                diagnosticButtons[id - 1] = LovePlusTexturedButton.Create(diagnosticPanel, font, key, "测试",
                    new Vector2(68, y), new Vector2(62, 24), () => SelectDiagnostic(id), fontSize: 10);
                return SettingsLabel(diagnosticPanel, key + " Note", note, 10,
                    new Vector2(0, y - 21), new Vector2(200, 19), TextAnchor.MiddleLeft);
            }
        }

        private void BuildOptimizationPage()
        {
            optimizationPage = CreateRectObject("Experimental Optimization Page", overlayRoot.transform);
            Stretch((RectTransform)optimizationPage.transform);
            optimizationPage.AddComponent<Image>().color = Color.clear;
            optimizationArea = (RectTransform)CreateRectObject("Optimization Area", optimizationPage.transform).transform;
            Stretch(optimizationArea);
            optimizationArea.gameObject.AddComponent<LovePlusSafeArea>();
            optimizationPanel = LovePlusWindowFrame.Create(optimizationArea, "Optimization Panel",
                LovePlusWindowStyle.TelephonePlus, Vector2.zero, new Vector2(226, 430)).rectTransform;

            void Line(string name, string text, int size, float y) =>
                SettingsLabel(optimizationPanel, name, text, size, new Vector2(0, y),
                    new Vector2(200, 28), TextAnchor.MiddleCenter).verticalOverflow = VerticalWrapMode.Overflow;

            Line("Optimization Title", "实验性优化", 15, 191);
            Line("Priority Guide", "按编号逐项试开，开关立即生效", 10, 169);
            Line("Cost Guide", "原开销越高，越值得先试（预估）", 9, 153);
            Row(0, Option.Character, "人物材质加速", "高", "人物出场时卡顿，优先开启。");
            Row(1, Option.Background, "背景材质加速", "高", "走路时卡顿，优先试这一项。");
            Row(2, Option.NearestMip, "简化纹理过滤", "中", "减少远景采样，移动时可能闪烁。");
            Row(3, Option.SkipSpecular, "简化光照", "中", "减少高光计算，头发和衣服可能变暗。");
            BuildLab();
            BuildDiagnosticPage();
            Line("Optimization Hint", "需要对比帧率？请前往开发者工具", 10, -137);
            toolsPage = CreateRectObject("Developer Page", overlayRoot.transform);
            Stretch((RectTransform)toolsPage.transform);
            var tools = LovePlusWindowFrame.Create(toolsPage.transform, "Tools Panel",
                LovePlusWindowStyle.TelephonePlus, Vector2.zero, new Vector2(226, 286)).rectTransform;
            SettingsLabel(tools, "Tools Title", "开发者工具", 15,
                new Vector2(0, 114), new Vector2(196, 24), TextAnchor.MiddleCenter);
            LovePlusTexturedButton.Create(tools, font, "Open Benchmark", "性能与启动测试  ›",
                new Vector2(0, 77), new Vector2(196, 29), OpenBenchmarkFromTools, fontSize: 11);
            SettingsLabel(tools, "Benchmark Help", "10秒帧率采样与启动各阶段耗时", 10,
                new Vector2(0, 52), new Vector2(196, 20), TextAnchor.MiddleCenter);
            LovePlusTexturedButton.Create(tools, font, "Graphics Lab", "实时人物测试  ›",
                new Vector2(0, 19), new Vector2(196, 29), () => ShowSubpage(labPage), fontSize: 11);
            SettingsLabel(tools, "Lab Help", "预览调整不会保存到游戏", 10,
                new Vector2(0, -6), new Vector2(196, 20), TextAnchor.MiddleCenter);
            LovePlusTexturedButton.Create(tools, font, "Open Diagnostics", "游戏内材质诊断  ›",
                new Vector2(0, -39), new Vector2(196, 29), () =>
                {
                    RefreshDiagnostics();
                    ShowSubpage(diagnosticPage);
                }, fontSize: 11);
            SettingsLabel(tools, "Tools Help", "影响实际游戏，重启后清除", 10,
                new Vector2(0, -64), new Vector2(196, 20), TextAnchor.MiddleCenter);
            LovePlusTexturedButton.Create(tools, font, "Tools Back", "返回",
                new Vector2(0, -108), new Vector2(112, 27), CloseSubpage, fontSize: 11);
            toolsPage.SetActive(false);
            LovePlusTexturedButton.Create(optimizationPanel, font, "Reset Optimizations", "全部关闭",
                new Vector2(-51, -176), new Vector2(94, 27), () => SetOptimizations(Option.None), fontSize: 11);
            LovePlusTexturedButton.Create(optimizationPanel, font, "Close Optimizations", "返回",
                new Vector2(51, -176), new Vector2(94, 27), CloseSubpage, fontSize: 11);
            optimizationPage.SetActive(false);

            void Row(int index, Option flag, string label, string cost, string note)
            {
                float y = 115 - 65 * index;
                string id = "Optimization " + flag;
                AddSolidImage(id + " Divider", optimizationPanel, new Color32(188, 206, 206, 255),
                    new Vector2(0, y + 23), new Vector2(198, 1));
                SettingsLabel(optimizationPanel, id + " Name", (index + 1) + "  " + label, 11,
                    new Vector2(-53, y), new Vector2(94, 19), TextAnchor.MiddleLeft);
                SettingsLabel(optimizationPanel, id + " Cost", "原开销 " + cost, 9,
                    new Vector2(15, y), new Vector2(56, 19), TextAnchor.MiddleCenter);
                SettingsLabel(optimizationPanel, id + " Note", note, 10,
                    new Vector2(0, y - 23), new Vector2(200, 19), TextAnchor.MiddleLeft);
                var toggle = LovePlusTexturedButton.Create(optimizationPanel, font, id, "关闭",
                    new Vector2(74, y), new Vector2(50, 25),
                    () => SetOptimizations(settings.Optimizations ^ flag), fontSize: 10);
                optimizationRows[index] = (flag, toggle);
            }
        }
    }
}
#endif
