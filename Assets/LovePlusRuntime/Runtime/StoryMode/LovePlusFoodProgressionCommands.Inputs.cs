using System;

namespace LovePlus.Scenario
{
    public static partial class LovePlusFoodProgressionCommands
    {
        //Reuse the already sealed transaction bindings. In particular, a
        //Gallery/Capsule query never falls back to the selected live save.
        private static Inputs FromRuntime(NativeCommandContext c)
        {
            var runtime = c.Runtime;
            if (runtime.LoverDateStageContext?.IsDisposed == true)
                throw new InvalidOperationException("Cooking commands belong to a retired Date stage.");
            var boundFlags = LovePlusSharedFlagCommands.TryGetBoundInputs(runtime, out var flags);
            LovePlusLoverFoodSession component = null;
            //A component can explicitly bind its flag banks and the old food
            //getter independently. Actual typed hosts use their sealed owners.
            if (runtime.LoverScriptProcess == null && runtime.LoverDateStageContext == null)
                LovePlusLoverFoodSession.TryGetComponent(runtime, out component);
            if (!boundFlags)
            {
                if (runtime.LoverScriptProcess != null || runtime.LoverDateStageContext != null)
                {
                    //The actual Process already proves its replay byte. Keep
                    //unobserved owner pointers unknown: replay1 writers may
                    //return before touching them, but replay0 cannot borrow VM
                    //banks or pretend they are NULL.
                    var process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext.Process;
                    flags = new LovePlusSharedFlagCommands.Inputs { ProcessPresent = true, Replay = process.Replay };
                }
                else
                {
                    //An isolated VM's own banks are actual component inputs,
                    //like the shared-flag adapter. No history is guessed.
                    flags = new LovePlusSharedFlagCommands.Inputs
                    {
                        Replay = component?.CommandReplay ?? 0, ContextMode = 0,
                        BitOwnerPresent = true, U8OwnerPresent = true, TimeOwnerPresent = true,
                        BitState = c.GameState, U8State = c.GameState, TimeState = c.GameState,
                        PlayerPresent = false
                    };
                }
            }
            var input = new Inputs
            {
                Flags = flags,
                Month = () => runtime.ScriptInputClock.HasValue ? runtime.ScriptInputClock.Value.Month : component?.CommandMonth,
                Day = () => runtime.ScriptInputClock.HasValue ? runtime.ScriptInputClock.Value.Day : component?.CommandDay,
                EffectiveBackground = boundFlags ? () => LovePlusReviewedStateQueryCommands.EffectiveBackground(runtime) :
                    component != null ? component.CommandBackground : () => LovePlusReviewedStateQueryCommands.EffectiveBackground(runtime),
                NextRandom = c.GameState.NextRandom,
                RelationshipPresent = boundFlags ? (bool?)null : false,
                ItemMasterPresent = boundFlags ? (bool?)null : false
            };
            if (component?.CommandCookingBound == true) input.DebugCookingOverride = component.CommandCookingDebug;
            if ((c.Operation.function_id == 918 || c.Operation.function_id == 923) &&
                flags.ContextMode.HasValue && unchecked((sbyte)flags.ContextMode.Value) == 0)
            {
                if (LovePlusRelationshipParameterCommands.TryGetBoundInputs(runtime, out var relationship))
                {
                    relationship.Validate?.Invoke();
                    input.RelationshipPresent = relationship.RelationshipPresent;
                    input.RelationshipMode = relationship.Lover?.NativeMode;
                    input.Girl = relationship.Lover == null ? (uint?)null : unchecked((uint)relationship.Lover.GirlId);
                }
                else if (component?.CommandCookingBound == true)
                {
                    input.ComponentGirl = component.CommandGirl;
                    input.DebugCookingOverride = component.CommandCookingDebug;
                }
            }
            if (c.Operation.function_id == 920)
            {
                if (LovePlusGiftInventoryCommands.TryGetBoundInputs(runtime, out var items))
                {
                    items.Validate?.Invoke();
                    input.ItemMasterPresent = items.ItemMasterPresent;
                    input.CategoryPresent = items.CategoryPresent;
                    input.Inventory = items.Inventory;
                }
                else if (LovePlusLoverFoodSession.TryGetComponent(runtime, out var food) && food.CommandCookingBound)
                {
                    input.ItemMasterPresent = food.CommandInventory != null;
                    input.CategoryPresent = _ => true;
                    input.Inventory = food.CommandInventory;
                }
            }
            return input;
        }
    }
}
