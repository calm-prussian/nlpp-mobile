using System;
using System.Linq;
using LovePlus.Scenario.Editor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class ShopMenuSmokeTest
    {
        private static int cases;

        public static void RunFromCommandLine()
        {
            RunUiCasesFromCommandLine();
            LoverShopOriginalScriptSmokeTest.RunFromCommandLine();
            LoverPartialShopSmokeTest.RunFromCommandLine();
            NativeNameVoiceSmokeTest.RunRegressionsFromCommandLine();
            Debug.Log("LOVEPLUS_SHOP_MENU_OK cases=" + cases + " original-p939/partial-records/name-regressions");
        }
        public static void RunUiCasesFromCommandLine()
        {
            cases = 0;
            foreach (var style in new[] { LovePlusShopMenuPanel.Style.Activity, LovePlusShopMenuPanel.Style.GiftStore })
            {
                Check(style, 0); Check(style, 1); Check(style, 4); Check(style, 5); Check(style, 13);
            }
            Debug.Log("LOVEPLUS_SHOP_UI_INPUT_OK cases=" + cases);
        }
        public static void RunInputChecksFromCommandLine()
        {
            RunUiCasesFromCommandLine();
            LovePlusShopSelectionWaitSmokeTest.RunFromCommandLine();
        }

        private static void Check(LovePlusShopMenuPanel.Style style, int count)
        {
            var root = new GameObject("Shop Contract", typeof(RectTransform));
            var canvas = new GameObject("Shop Contract Canvas", typeof(RectTransform), typeof(Canvas));
            root.transform.SetParent(canvas.transform, false);
            root.GetComponent<RectTransform>().sizeDelta = new Vector2(240, 531);
            var current = true; var affordable = false;
            var selected = 0; var cancelled = 0;
            using (var menu = new LovePlusShopMenuPanel(root, Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"), new LovePlusShopMenuPanel.Content
            {
                Title = "挑选商品", ButtonPrefix = "QA", Balance = () => 3, IsCurrent = () => current,
                Products = Enumerable.Range(0, count).Select(i => new LovePlusShopMenuPanel.Product { Name = "很长的原商品名称 " + i, Description = "正式商品说明", Price = 100 }).ToArray(),
                Choose = _ => { selected++; return affordable; }, Cancel = () => cancelled++
            }, style))
            {
                var controls = root.GetComponentsInChildren<Button>();
                Need(controls.Count(b => b.name.StartsWith("QA Product ")) == Math.Min(4, count), "Wrong visible product page.");
                Need(controls.Single(b => b.name == "QA Cancel").GetComponentInChildren<Text>().text == "取消", "Shop cancel caption changed.");
                var oldEvents = controls.Select(b => b.onClick).ToArray();
                if (count > 4)
                {
                    controls.Single(b => b.name == "QA Next").onClick.Invoke();
                    Need(menu.Page == 1, "Next page failed.");
                    foreach (var input in oldEvents) input.Invoke();
                    Need(menu.Page == 1 && selected == 0 && cancelled == 0, "Old page input affected current shop.");
                    while (menu.Page != 0) root.GetComponentsInChildren<Button>().Single(b => b.name == "QA Next").onClick.Invoke();
                }
                controls = root.GetComponentsInChildren<Button>();
                // An unrelated VM/ticket replaced this panel's owner. Both
                // navigation and financial callbacks must become inert.
                current = false;
                foreach (var control in controls) control.onClick.Invoke();
                Need(menu.Page == 0 && selected == 0 && cancelled == 0, "Retired owner accepted input.");
                current = true;
                if (count > 0)
                {
                    var product = controls.First(b => b.name.StartsWith("QA Product "));
                    var products = (RectTransform)menu.Root.transform.Find("Shop Products Window");
                    var listPosition = products.anchoredPosition;
                    var listSize = products.sizeDelta;
                    product.interactable = false; product.onClick.Invoke();
                    Need(selected == 0, "Disabled product accepted input.");
                    product.interactable = true; product.onClick.Invoke();
                    Need(selected == 0 && root.GetComponentsInChildren<Text>().Any(t => t.name == "Shop Detail Title"),
                        "Preview charged money or hid product details.");
                    Need(products.anchoredPosition == listPosition && products.sizeDelta == listSize,
                        "Selecting a product moved or resized its list.");
                    void Click(string name) => root.GetComponentsInChildren<Button>().Single(b => b.name == name).onClick.Invoke();
                    Click("QA Confirm");
                    var oldYes = root.GetComponentsInChildren<Button>().Single(b => b.name == "Information Confirm").onClick;
                    var oldNo = root.GetComponentsInChildren<Button>().Single(b => b.name == "Information Cancel").onClick;
                    Click("Information Cancel"); Need(selected == 0, "Declining a purchase charged money.");
                    Click("QA Confirm"); oldYes.Invoke(); oldNo.Invoke();
                    Need(selected == 0 && root.GetComponentsInChildren<LovePlusInformationDialog>().Length == 1, "Retired dialog affected its replacement.");
                    Click("Information Confirm");
                    Need(selected == 1 && root.GetComponentsInChildren<Text>().Any(t => t.text.Contains("金钱不足")),
                        "Insufficient funds did not allow a safe retry.");
                    Click("Information Confirm");
                    affordable = true; Click("QA Confirm"); Click("Information Confirm");
                    foreach (var control in controls) control.onClick.Invoke();
                    Need(selected == 2 && cancelled == 0 && menu.Page == 0, "Accepted input was submitted twice.");
                }
                else
                {
                    controls.Single(b => b.name == "QA Cancel").onClick.Invoke();
                    controls.Single(b => b.name == "QA Cancel").onClick.Invoke();
                    Need(cancelled == 1, "Empty-shop cancel was submitted twice.");
                }
                var retired = controls.Select(b => b.onClick).ToArray();
                menu.Dispose(); menu.Dispose();
                foreach (var input in retired) input.Invoke();
                Need(root == null || !root.activeSelf, "Closed panel is still visible.");
                cases++;
            }
            UnityEngine.Object.DestroyImmediate(canvas);
        }

        private static Text Label(string name, Transform parent, string value, int size, Vector2 position, Vector2 dimensions)
        {
            var node = Rect(name, parent, position, dimensions);
            var text = node.AddComponent<Text>(); text.text = value;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.fontSize = size;
            return text;
        }

        private static Button Button(Transform parent, string value, Vector2 position, Vector2 dimensions, int size, Action action)
        {
            var node = Rect(value, parent, position, dimensions);
            var button = node.AddComponent<Button>(); button.onClick.AddListener(() => action()); return button;
        }

        private static GameObject Rect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var node = new GameObject(name, typeof(RectTransform)); node.transform.SetParent(parent, false);
            var rect = (RectTransform)node.transform; rect.anchoredPosition = position; rect.sizeDelta = size; return node;
        }

        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
