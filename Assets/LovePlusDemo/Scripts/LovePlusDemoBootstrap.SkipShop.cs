using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private GameObject skipShopRoot;
        private LovePlusShopMenuPanel skipShopMenu;

        private void ShowSkipShop(LovePlusLoverShopSession shop)
        {
            HideSkipShop();
            var owner = skipSession;
            skipShopMenu = CreateShopMenu("Skip Shop", "Skip Shop", "挑选商品", shop,
                () => owner.Progression.LoverMode.Wallet.balance,
                () => ReferenceEquals(skipSession, owner) && ReferenceEquals(owner?.Shop, shop), HideSkipShop);
            skipShopRoot = skipShopMenu.Root;
        }

        private void HideSkipShop()
        {
            skipShopMenu?.Dispose(); skipShopMenu = null;
            skipShopRoot = null;
        }
    }
}
