using System;
using System.Collections;
using System.Linq;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusDateDiningUiSmokeTest
    {
        private static IEnumerator RunShopProof(ScenarioRuntimeDriver driver)
        {
            LovePlusFoodHeaderArtAssets.Validate();
            LovePlusShopUiPreflight.Validate();
            // All original aliases must select existing approved art. This does
            // not replace the native category classifier with a UI-name table.
            foreach (var index in Enumerable.Range(0, 40))
            {
                var art = LovePlusFoodHeaderArt.Load(index);
                Need(art.Panel.width > 1000 && art.Title.width > 1000, "Header redraw was downscaled/missing: " + index);
            }
            foreach (var selector in new[] { 2, 4, 1, 9, 14, 15 })
            {
                var run = RunShopSkinProof(driver, selector);
                while (run.MoveNext()) yield return run.Current;
            }
        }
        private static IEnumerator RunShopSkinProof(ScenarioRuntimeDriver driver, int selector)
        {
            var spot = selector <= 2 ? 9 : selector <= 6 ? 602 : 302;
            var background = Enumerable.Range(0, 9001).First(id => LovePlusMapBackgroundRules.IsValidSpot((uint)id) &&
                LovePlusMapBackgroundRules.MainMap((uint)id) == spot);
            var presentation = Get<LovePlusBackgroundPresentationController>("backgroundPresentation");
            presentation.SetBackground((uint)background, 0); presentation.SetBackgroundVisible(true);
            while (presentation.IsLoading) yield return null;
            var game = new ScenarioGameState(); LovePlusLoverSharedStock.InitializeNewPlayer(game);
            var inventory = LovePlusLoverItemInventory.CreateNew(); var wallet = LovePlusLoverWallet.CreateNew(); wallet.balance = 50;
            LovePlusShopMenuPanel panel = null;
            void Close() { panel?.Dispose(); panel = null; }
            var shop = new LovePlusLoverShopSession(inventory, new DateTime(2026, 11, 16, 12, 0, 0), 0, _ => 3,
                20, 1, wallet.TrySpend, value =>
                {
                    panel = (LovePlusShopMenuPanel)Call("CreateShopMenu", "Shop Graphics", "Shop Graphics", "商品一览", value,
                        (Func<int>)(() => wallet.balance), (Func<bool>)(() => true), (Action)Close, LovePlusShopMenuPanel.Style.Activity);
                }, new LovePlusLoverSharedStock(game, inventory));
            shop.BindRegisteredWait(value => (ScenarioAsyncTicket)Call("CreateRegisteredShopWait", value));
            var commands = LovePlusNativeCommands.CreateDefault(Get<UnityScenarioPresentationSink>("scenarioPresentation"),
                createAllWaitTicket: () => (ScenarioAsyncTicket)Call("CreateScenarioAllWaitTicket"));
            LovePlusLoverShopSession.Register(commands); driver.Initialize(game, commands);
            LovePlusLoverShopSession.Attach(driver.Runtime, shop);
            try
            {
                Need(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(908, (uint)selector),
                    LoverDateScriptSmokeTest.Call(1))) == ScenarioRuntimeStatus.Suspended, "Actual shop input failed to wait.");
                yield return null;
                for (var frames = 0; frames < 180 && !panel.Root.GetComponentsInChildren<LovePlusInventoryArtwork>().All(p => p.IsReady); frames++) yield return null;
                Need(panel.Root.GetComponentsInChildren<LovePlusInventoryArtwork>().All(p => p.IsReady), "Item images did not load.");
                Need(shop.ShopIndex == selector, "Shop selector was not retained for original skin selection.");
                var skin = LovePlusShopUiAssets.Load(selector);
                var baseImage = panel.Root.GetComponentsInChildren<RawImage>().First(x => x.name == "Shop Product Base");
                Need(baseImage.color == skin.TileColor, "Wrong initialized store colour.");
                Need(baseImage.texture.width == 80 * 8 && skin.Detail.width == 256 * 8, "Shop still shows low resolution art.");
                CaptureShop("shop-" + selector + "-unselected", panel);
                if (shop.Offers.Count > 4)
                {
                    Click("Shop Graphics Next"); yield return null;
                    Need(panel.Page == 1 && wallet.balance == 50 && shop.IsPending, "Borderless next arrow did not page without purchase.");
                    Click("Shop Graphics Previous"); yield return null;
                    Need(panel.Page == 0, "Borderless previous arrow did not restore first page.");
                    for (var frames = 0; frames < 180 && !panel.Root.GetComponentsInChildren<LovePlusInventoryArtwork>().All(p => p.IsReady); frames++) yield return null;
                }
                var before = wallet.balance; var item = shop.Offers[0]; var cost = shop.Price(0);
                Click("Shop Graphics Product 0"); yield return null;
                Need(wallet.balance == before && shop.IsPending, "Preview spent money or completed908.");
                var metadata = LovePlusInventoryPresentationCatalog.Resolve(item.Category, item.ItemId);
                var text = LovePlusFriendMailTextCatalog.LoadFromResources();
                Need(panel.Root.GetComponentsInChildren<Text>().Single(t => t.name == "Shop Detail Description").text ==
                    text.Resolve((ushort)metadata.DescriptionTable, metadata.DescriptionEntry), "Wrong original product description.");
                var detail = panel.Root.GetComponentsInChildren<RawImage>().Single(x => x.name == "Shop Detail Skin");
                Need(detail.texture == skin.Detail, "Wrong original store detail artwork.");
                Need(panel.Root.GetComponentsInChildren<RawImage>().Count(x => x.name == "Shop Product Selection") == 1,
                    "Original selected-product cursor missing or shown on unselected products.");
                Need(panel.Root.GetComponentsInChildren<RawImage>().First(x => x.name == "Shop Product Category").texture.name ==
                    "Shop_Pnl4_category" + LovePlusShopUiAssets.ProductLabel(item.Category, item.ItemId).ToString("00"), "Wrong retail category label.");
                CaptureShop("shop-" + selector + "-selected", panel);
                Click("Shop Graphics Confirm"); CaptureShop("shop-" + selector + "-confirmation", panel);
                var staleYes = panel.Root.GetComponentsInChildren<Button>().Single(b => b.name == "Information Confirm").onClick;
                Click("Information Cancel"); Need(wallet.balance == before && shop.IsPending, "Decline charged money.");
                Click("Shop Graphics Confirm"); staleYes.Invoke();
                Need(wallet.balance == before && shop.IsPending, "Retired confirmation purchased another selection.");
                Click("Information Confirm"); yield return null;
                Need(wallet.balance == before - cost && !shop.IsPending && panel == null, "Confirmed shop did not pay exactly once.");
                staleYes.Invoke(); Need(wallet.balance == before - cost, "Old confirmation paid twice.");
                for (var poll = 0; poll < 12 && driver.Runtime.Status == ScenarioRuntimeStatus.Suspended; poll++)
                {
                    if (Get<ScenarioAllPresentationBarrier>("allPresentationBarrier").IsComplete(driver.Runtime.PendingTicket)) driver.ResumePending();
                    yield return null;
                }
                Need(driver.Runtime.Status == ScenarioRuntimeStatus.Completed, "Actual908/all-wait did not finish.");
                observations.Add(new { shop = selector, skin.TextureIndex, tileColor = skin.TileColor.ToString(),
                    background, item = item.ItemId, category = item.Category, cost, images = true, paidOnce = true });
            }
            finally { Close(); shop.Retire(); }
        }
        private static void CaptureShop(string name, LovePlusShopMenuPanel panel)
        {
            foreach (var height in new[] { 1280, 1592 })
                LovePlusScenarioCapture.Capture(host, output, name + "-" + height, 720, height, verify: () =>
                {
                    var root = panel.Root.transform;
                    var money = (RectTransform)root.Find("Shop Balance Window");
                    var detail = (RectTransform)root.Find("Shop Detail Window");
                    var window = (RectTransform)root.Find("Shop Products Window");
                    Need(Mathf.Abs(money.rect.width - window.rect.width) < .01f, "Shop frame widths differ.");
                    if (detail.gameObject.activeSelf) Need(Mathf.Abs(detail.rect.width - window.rect.width) < .01f, "Shop detail width differs.");
                    var bottom = window.TransformPoint(new Vector3(0, window.rect.yMin));
                    Need(root.InverseTransformPoint(bottom).y >= ((RectTransform)root).rect.yMin + 40, "Shop overlaps fixed footer.");
                    foreach (var button in root.GetComponentsInChildren<Button>().Where(b => b.name == "Shop Graphics Previous" || b.name == "Shop Graphics Next"))
                    {
                        var graphic = button.targetGraphic;
                        Need(graphic != null && graphic.canvasRenderer != null && !graphic.canvasRenderer.cull &&
                            graphic.canvasRenderer.GetColor().a > .5f, "Navigation arrow has no visible renderer.");
                        var mesh = graphic.canvasRenderer.GetMesh();
                        Need(mesh != null && mesh.vertexCount > 0 && mesh.colors32.Any(c => c.a > 128),
                            "Navigation arrow did not submit visible geometry.");
                    }
                });
        }
    }
}
