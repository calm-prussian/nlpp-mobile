using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverFoodManagerState
    {
        // Each original dish's +8 collection contains food parts, excluding the
        // separate body/container. 26520c initializes every part +28 to one.
        public event Action FoodPartVisibilityChanged;

        public bool AreFoodPartsVisible(LovePlusLoverFoodManagerData.Dish dish)
        {
            CheckAlive();
            if (dish == null) throw new ArgumentNullException(nameof(dish));
            return dish.FoodPartsVisible;
        }
        public void SetFoodPartsVisible(uint visibleIndex, bool visible)
        {
            CheckAlive();
            var dish = VisibleDish(visibleIndex);
            if (dish == null) return;
            dish.FoodPartsVisible = visible;
            FoodPartVisibilityChanged?.Invoke();
        }
        public void ConfigureFoodPartVisibility(NativeCommandRegistry commands)
        {
            commands.Register(741, context =>
            {
                if (context.Arguments.Count == 2)
                    SetFoodPartsVisible(context.RequireLastArgument(), context.RequireArgument(0) != 0);
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
        }
    }
}
