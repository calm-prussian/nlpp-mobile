using System;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private ScenarioAsyncTicket CreateRegisteredShopWait(LovePlusLoverShopSession shop)
        {
            var runtime = scenarioDriver?.Runtime;
            if (!shop.OwnsProcess(runtime))
                throw new InvalidOperationException("Shop wait requires its actual Process owner.");
            return CreateRegisteredPresentationWait(null, null, taskNative: 908,
                taskPending: () => ReferenceEquals(scenarioDriver?.Runtime, runtime) &&
                    shop.OwnsProcess(runtime) && !shop.PollCompletion());
        }

        private LovePlusShopMenuPanel CreateShopMenu(string rootName, string prefix, string title,
            LovePlusLoverShopSession shop, Func<int> balance, Func<bool> ownerIsCurrent, Action close,
            LovePlusShopMenuPanel.Style style = LovePlusShopMenuPanel.Style.Activity)
        {
            var runtime = scenarioDriver.Runtime;
            var ticket = shop.Ticket ?? throw new InvalidOperationException("Shop input requires its actual request.");
            var generation = shop.RequestGeneration;
            void Finish()
            {
                close();
                if (ReferenceEquals(scenarioDriver?.Runtime, runtime) && ReferenceEquals(runtime.PendingTicket, ticket))
                    scenarioDriver.ResumePending();
            }
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            var products = shop.Offers.Select((offer, index) =>
            {
                var metadata = LovePlusInventoryPresentationCatalog.Resolve(offer.Category, offer.ItemId);
                return new LovePlusShopMenuPanel.Product
                {
                    Name = text.Resolve((ushort)metadata.NameTable, metadata.NameEntry),
                    Description = text.Resolve((ushort)metadata.DescriptionTable, metadata.DescriptionEntry),
                    Artwork = metadata.Artwork, Price = shop.Price(index),
                    CategoryLabel = LovePlusShopUiAssets.ProductLabel(offer.Category, offer.ItemId),
                    Owned = (offer.Category == 0 || offer.Category == 1) && shop.IsOfferOwned(index)
                };
            }).ToArray();
            var panel = new LovePlusShopMenuPanel(CreateSolidPanel(rootName, safeAreaRoot, Color.clear),
                uiFont, new LovePlusShopMenuPanel.Content
                {
                    Title = title, ButtonPrefix = prefix, Products = products, Balance = balance, ShopIndex = shop.ShopIndex,
                    IsCurrent = () => ownerIsCurrent() && ReferenceEquals(scenarioDriver?.Runtime, runtime) &&
                        shop.OwnsProcess(runtime) && ReferenceEquals(shop.Ticket, ticket),
                    Choose = index =>
                    {
                        if (!shop.Purchase(index)) return false;
                        Finish();
                        return true;
                    },
                    Cancel = () => { shop.Cancel(); Finish(); }
                }, style);
            LovePlusUiOverlayLayer.BindScreenFade(panel.Root,
                () => screenPresentation != null ? screenPresentation.OverlayAlpha : 0f);
            void Retire()
            {
                //A late old VM/request retires only its own panel, never the
                //new page referenced by the host's shared close callback.
                if (ownerIsCurrent() && ReferenceEquals(scenarioDriver?.Runtime, runtime) &&
                    shop.RequestGeneration == generation && LovePlusLoverShopSession.TryGet(runtime, out var actual) &&
                    ReferenceEquals(actual, shop)) close();
                panel.Dispose();
            }
            runtime.ExecutionCompleted += (_, steps) => Retire();
            runtime.ExecutionFaulted += error => Retire();
            return panel;
        }

    }
}
