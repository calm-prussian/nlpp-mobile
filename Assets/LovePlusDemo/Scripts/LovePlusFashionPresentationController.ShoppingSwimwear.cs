using System.Runtime.CompilerServices;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusFashionPresentationController
    {
        // Actor resets must not erase Fashion+60. Use the actual private scene
        // manager lifetime (a Date Process shared across stage VMs where known),
        // never the renderer's previous scene or a persistent player key.
        private readonly ConditionalWeakTable<object, LovePlusShoppingSwimwear.Cache[]> shoppingSwimwear =
            new ConditionalWeakTable<object, LovePlusShoppingSwimwear.Cache[]>();

        public LovePlusShoppingSwimwear.Cache ShoppingSwimwearCache(object manager, uint girl) => girl >= 3 ? null :
            shoppingSwimwear.GetValue(manager, _ => new[] { new LovePlusShoppingSwimwear.Cache(),
                new LovePlusShoppingSwimwear.Cache(), new LovePlusShoppingSwimwear.Cache() })[girl];
    }
}
