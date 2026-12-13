using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverShopTransaction loverShopTransaction;
        private LovePlusLoverShopSession loverShopSession;
        private GameObject loverShopRoot;
        private LovePlusShopMenuPanel loverShopMenu;
        private DateTime loverShopDate;
        private LovePlusLoverDateTextScope loverShopScriptText;
        private LovePlusLoverPlayerNameSession loverShopVoiceNames;

        private void StartLoverGiftShop()
        {
            if (loverShopTransaction != null && scenarioSessionActive && activePlayMode == DemoPlayMode.LoverShop) return;
            var lover = persistentSession.Progression.LoverMode;
            if (!lover.IsActive || lover.Inventory == null || lover.Wallet == null)
            {
                loverHomeStatus.text = "此存档缺少原版物品或钱包记录，暂时无法购物。";
                return;
            }
            try
            {
                if (!EnsureScriptBankCatalogLoaded()) throw new InvalidOperationException("礼物店剧情资源尚未就绪。");
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, 0x1003ab0000000000ul);
                ObserveLoverHomeClock();
                // Clock publication replaces the Lover owner. Transactions must
                // commit into its current inventory and wallet, not the prior copy.
                lover = persistentSession.Progression.LoverMode;
                var current = storyModeSession.LoverCurrentDay?.Date ??
                    throw new InvalidOperationException("恋人日期记录缺失。");
                loverShopDate = current.Add(LoverLocalNow.TimeOfDay);
                loverShopTransaction = new LovePlusLoverShopTransaction(persistentSession.ScenarioState, lover.Inventory, lover.Wallet);
                // p936 object95 writes 102 before calling this exact p939 route.
                // This is the user's selected gift-store destination.
                loverShopTransaction.State.WriteGlobal(10, 102);
                var scene = new LovePlusDemoSceneDefinition("lover-gift-shop", "lover-gift-shop",
                    loaded.Entry.sceneId, loaded.ScenarioObject.index, loaded.Entry.script + ".scenario.json.gz",
                    "礼物店", "挑选礼物", presentsChoice: false, startsWithCharacter: false,
                    includedInStoryRoute: false, visibleInSceneSelect: false, openingCharacter: -1);
                StartScene(scene, DemoPlayMode.LoverShop, 0, "lover-gift-shop", loaded);
            }
            catch (Exception exception)
            {
                loverShopTransaction = null;
                ShowLoverHome();
                loverHomeStatus.text = "礼物店暂时无法打开：" + exception.Message;
                Debug.LogWarning("LOVEPLUS_LOVER_SHOP_START_FAILED: " + exception);
            }
        }

        private ScenarioGameState CreateLoverShopScenarioState() => loverShopTransaction?.State ??
            throw new InvalidOperationException("Missing Lover shop transaction.");

        private void ConfigureLoverShopRuntime(NativeCommandRegistry commands)
        {
            if (activePlayMode != DemoPlayMode.LoverShop || loverShopTransaction == null) return;
            var runtime = scenarioDriver.Runtime;
            if (!ReferenceEquals(runtime.GameState, loverShopTransaction.State))
                throw new InvalidOperationException("Shop runtime must use its transaction clone.");
            DisposeLoverShopScriptBindings();
            loverShopScriptText = CreateLoverHomeTextScope();
            BindLoverCallingNameText(loverShopScriptText, runtime.GameState,
                persistentSession.Progression.LoverMode, persistentSession.StoryMode.Profile);
            loverShopScriptText.SetStageClock(LovePlusLoverDateStageRules.Clock.FromDateTime(loverShopDate));
            BindSceneCallingNameVoice(ref loverShopVoiceNames, loverShopScriptText, runtime.GameState,
                persistentSession.Progression.LoverMode, persistentSession.StoryMode.Profile);
            LovePlusLoverShopSession.Register(commands);
            loverShopSession = new LovePlusLoverShopSession(loverShopTransaction.Inventory,
                loverShopDate, persistentSession.Progression.LoverMode.GirlId,
                shop => LovePlusFriendSpotHistory.ReadLevel(runtime.GameState, ShopSkillSpot(shop)),
                runtime.GameState.ReadU8Flag(0x0400081e), 1f, loverShopTransaction.Wallet.TrySpend,
                ShowLoverShopProducts);
            loverShopSession.BindRegisteredWait(CreateRegisteredShopWait);
            LovePlusLoverShopSession.Attach(runtime, loverShopSession);
        }

        private static int ShopSkillSpot(int shop) => shop == 0 ? 10 : shop <= 2 ? 9 : shop <= 6 ? 602 :
            shop == 7 ? 104 : shop == 8 ? 105 : shop <= 15 ? 302 : 1;

        private void ShowLoverShopProducts(LovePlusLoverShopSession shop)
        {
            StopLoverShopUi();
            var transaction = loverShopTransaction;
            loverShopMenu = CreateShopMenu("Lover Gift Shop", "Lover Gift Shop", "礼物店", shop,
                () => transaction.Wallet.balance,
                () => ReferenceEquals(loverShopTransaction, transaction) && ReferenceEquals(loverShopSession, shop),
                StopLoverShopUi, LovePlusShopMenuPanel.Style.GiftStore);
            loverShopRoot = loverShopMenu.Root;
        }

        private bool TryCompleteLoverShop(uint returnValue)
        {
            if (activePlayMode != DemoPlayMode.LoverShop || loverShopTransaction == null) return false;
            loverShopTransaction.Commit(scenarioDriver.Runtime);
            DisposeLoverShopScriptBindings();
            persistentSession.CompleteEvent();
            scenarioRuntimeCompleted = true;
            scenarioRunSucceeded = true;
            loverShopTransaction = null;
            StopOriginalScenario();
            ShowLoverHome();
            return true;
        }

        // StartScene calls StopOriginalScenario before binding its prepared clone.
        // Only hide presentation here; never discard the pending transaction.
        private void StopLoverShopUi()
        {
            if (loverShopMenu != null) { loverShopMenu.Dispose(); loverShopMenu = null; }
            else if (loverShopRoot != null) { loverShopRoot.SetActive(false); Destroy(loverShopRoot); }
            loverShopRoot = null;
        }

        private void DisposeLoverShopScriptBindings()
        {
            loverShopSession?.Retire();
            loverShopSession = null;
            ReleaseSceneCallingNameVoice(ref loverShopVoiceNames);
            loverShopScriptText?.Dispose(); loverShopScriptText = null;
        }
    }
}
