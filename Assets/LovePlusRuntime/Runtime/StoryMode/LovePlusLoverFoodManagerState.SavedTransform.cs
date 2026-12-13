using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverFoodManagerState
    {
        //2657a4/2656dc use one overwriteable slot, not a growing stack.
        public void SaveDishTransform(uint visibleIndex)
        {
            CheckAlive();
            var dish = VisibleDish(visibleIndex);
            if (dish == null) return;
            dish.SavedPosition = dish.Position.ToArray();
            dish.SavedRotation = dish.Rotation.ToArray();
            dish.SavedScale = dish.Scale.ToArray();
        }
        public void RestoreDishTransform(uint visibleIndex)
        {
            CheckAlive();
            var dish = VisibleDish(visibleIndex);
            if (dish == null) return;
            dish.Position = Array.AsReadOnly((float[])dish.SavedPosition.Clone());
            dish.Rotation = Array.AsReadOnly((float[])dish.SavedRotation.Clone());
            dish.Scale = Array.AsReadOnly((float[])dish.SavedScale.Clone());
            TransformsChanged?.Invoke();
        }
        public void ConfigureSavedDishTransform(NativeCommandRegistry commands)
        {
            commands.Register(742, context =>
            {
                if (context.Arguments.Count == 1) SaveDishTransform(context.RequireLastArgument());
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            commands.Register(743, context =>
            {
                if (context.Arguments.Count == 1) RestoreDishTransform(context.RequireLastArgument());
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
        }
    }
}
