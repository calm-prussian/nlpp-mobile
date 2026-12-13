using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverFoodManagerState
    {
        public event Action<LovePlusLoverFoodManagerData.Dish> BodyCloneCreated;
        public event Action<LovePlusLoverFoodManagerData.Dish> BodyCloneReleased;
        public event Action<LovePlusLoverFoodManagerData.Dish, uint, bool> BodyMeshVisibilityChanged;

        public void CreateBodyClone(uint visibleIndex)
        {
            CheckAlive();
            var dish = VisibleDish(visibleIndex);
            var body = dish?.Parts.SingleOrDefault(part => part.IsBody);
            //The source is the original+c wrapper, constructed from food data
            //before resource loading. Its GPU renderer/Ready flag is not a gate.
            if (body == null) return;
            if (dish.HasBodyClone) ReleaseBodyClone(visibleIndex);
            dish.BodyClone = new LovePlusLoverFoodManagerData.BodyCloneSnapshot(body, dish, FoodsetModelPresent);
            BodyCloneCreated?.Invoke(dish);
        }
        public void ReleaseBodyClone(uint visibleIndex)
        {
            CheckAlive();
            var dish = VisibleDish(visibleIndex);
            if (dish == null || !dish.HasBodyClone) return;
            dish.BodyClone = null;
            BodyCloneReleased?.Invoke(dish);
        }
        public void SetBodyMeshVisible(uint visibleIndex, uint token, bool visible)
        {
            CheckAlive();
            var dish = VisibleDish(visibleIndex);
            if (dish == null) return;
            BodyMeshVisibilityChanged?.Invoke(dish, token, visible);
        }
        public void ConfigureBodyClone(NativeCommandRegistry commands)
        {
            commands.Register(744, context =>
            {
                if (context.Arguments.Count == 1) CreateBodyClone(context.RequireLastArgument());
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            commands.Register(745, context =>
            {
                if (context.Arguments.Count == 1) ReleaseBodyClone(context.RequireLastArgument());
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            commands.Register(754, context =>
            {
                if (context.Arguments.Count == 3)
                    SetBodyMeshVisible(context.RequireLastArgument(), context.RequireArgument(1), context.RequireArgument(0) != 0);
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
        }
    }
}
