using System;
using LovePlus.Scenario;
using UnityEngine;
namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private GameObject loverOutingShopRoot;
        private LovePlusShopMenuPanel loverOutingShopMenu;
        private void ShowLoverOutingShop(LovePlusLoverShopSession shop)
        {
            HideLoverOutingShop();
            var activity = IsDeferredScene ? loverDeferred : null;
            var owners = ScheduledLoverProgression;
            loverOutingShopMenu = CreateShopMenu("Lover Outing Shop", "Lover Outing Shop", "挑选商品", shop,
                () => owners.LoverMode.Wallet.balance,
                () => (activity != null ? ReferenceEquals(loverDeferred, activity) && !activity.IsComplete && !activity.IsPublished :
                    ReferenceEquals(persistentSession.Progression, owners)) && ReferenceEquals(loverOutingScript?.Shop, shop),
                HideLoverOutingShop);
            loverOutingShopRoot = loverOutingShopMenu.Root;
        }
        private void HideLoverOutingShop()
        {
            loverOutingShopMenu?.Dispose(); loverOutingShopMenu = null;
            loverOutingShopRoot = null;
        }
    }
}
