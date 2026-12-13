using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusShoppingSwimwearCommands shoppingSwimwearCommands;

        // Called after the actual scene VM and its private Lover have been
        // constructed. The model's real Fashion owner retains candidate slots
        // across nested t/k/a008 calls, never the current rendered Cloth.
        private void ConfigureShoppingSwimwearCommands(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverModeState lover, byte replay)
        {
            RetireShoppingSwimwearCommands();
            if (fashionPresentation == null || lover == null) throw new ArgumentNullException();
            var manager = ResolveScriptFashionManager(runtime, lover);
            var validateManager = ScriptFashionManagerValidation(runtime, manager);
            shoppingSwimwearCommands = new LovePlusShoppingSwimwearCommands(commands, runtime, replay, girl =>
            {
                var cache = fashionPresentation.ShoppingSwimwearCache(manager, girl);
                if (cache == null) return null;
                return new LovePlusShoppingSwimwearCommands.Owner
                {
                    Cache = cache,
                    AcquireAppearance = () =>
                    {
                        //421f7c only publishes the mode2 active Lover's+98
                        //record; another girl's Fashion has no such owner.
                        if (!lover.IsActive || lover.NativeMode != 2 || lover.GirlId != girl) return null;
                        if (lover.Appearance == null || !lover.CharacterType.HasValue)
                            throw new NotSupportedException("The actual shopping Lover appearance is unavailable.");
                        lover.Appearance.EnsureInitializedForFashion(girl, (uint)lover.CharacterType.Value);
                        return lover.Appearance;
                    },
                    OwnsSecondary = lover.Inventory == null ? null : (Func<int, bool>)(item =>
                        lover.Inventory.TryReadSecondaryOwned(item, out var value) ? value :
                        throw new NotSupportedException("Original shopping inventory ownership is unknown.")),
                    //420448 calls the same pending41d3ec setter as native36;
                    //the script's normal on/commit command publishes visuals.
                    Preview = garment => fashionPresentation.SetCloth(unchecked((uint)garment.Selector), garment.Variant, girl)
                };
            }, () =>
            {
                validateManager();
                return true;
            });
        }

        private void RetireShoppingSwimwearCommands()
        {
            shoppingSwimwearCommands?.Dispose();
            shoppingSwimwearCommands = null;
        }
    }
}
