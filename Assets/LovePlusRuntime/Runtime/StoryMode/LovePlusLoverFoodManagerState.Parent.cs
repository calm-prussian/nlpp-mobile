namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverFoodManagerState
    {
        public void SetDishParent(uint visibleIndex, int bone)
        {
            CheckAlive();
            var dish = VisibleDish(visibleIndex);
            if (dish == null) return;
            dish.ParentBone = bone;
            TransformsChanged?.Invoke();
        }
        public void ConfigureDishParent(NativeCommandRegistry commands)
        {
            commands.Register(753, context =>
            {
                if (context.Arguments.Count == 2)
                    SetDishParent(context.RequireLastArgument(), unchecked((int)context.RequireArgument(0)));
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
        }
    }
}
