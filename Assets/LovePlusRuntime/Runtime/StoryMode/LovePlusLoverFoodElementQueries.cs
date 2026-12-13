using System;

namespace LovePlus.Scenario
{
    /// <summary>Original 3f55cc/6707e0/25ecec food table queries. This class does not create the meal interaction owner.</summary>
    public static partial class LovePlusLoverFoodElementQueries
    {
        public static void Configure(NativeCommandRegistry commands, Func<bool> hasFoodManagerOwner,
            ScenarioRuntime runtime = null)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            if (hasFoodManagerOwner == null) throw new ArgumentNullException(nameof(hasFoodManagerOwner));
            foreach (var native in new uint[] { 611, 612, 613, 614, 740, 941, 1083, 1084, 1179 })
                commands.Register(native, context =>
                {
                    if (runtime != null)
                    {
                        if (!ReferenceEquals(context.Runtime, runtime))
                            throw new InvalidOperationException("Food metadata belongs to another VM.");
                        return LovePlusFoodSelectionCommands.Execute(context);
                    }
                    var id = context.Operation.function_id;
                    if (id == 941 || id == 1083 || id == 1084 || id == 1179)
                        return LovePlusFoodSelectionCommands.Execute(context);
                    if (context.Arguments.Count != (id == 611 ? 2 : 1))
                        return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
                    //The old two-argument overload is an explicit isolated
                    //component with an observed logical Process/manager.
                    var present = hasFoodManagerOwner();
                    return LovePlusFoodSelectionCommands.Execute(context, new LovePlusFoodSelectionCommands.Inputs
                    {
                        Flags = new LovePlusSharedFlagCommands.Inputs { ProcessPresent = true },
                        FoodManagerPresent = present, FoodChildPresent = present
                    });
                }, replace: true);
        }

        public static uint Query(int native, int arity, uint food, uint elementIndex, bool hasFoodManagerOwner)
        {
            if (native == 1083)
                return arity != 2 ? (uint)arity : food == uint.MaxValue ? 1u :
                    ElementPreferences[elementIndex < ElementPreferences.Length ? elementIndex : 0][food < 3 ? food : 0];
            if (native == 1084)
                return arity == 1 ? Recipes[food < Recipes.Length ? food : 0] : (uint)arity;
            if (native == 941)
                return arity == 2 ? (LovePlusLoverFoodChoice.BelongsToMenu(food, elementIndex) ? 1u : 0u) : (uint)arity;
            if (native == 1179)
                return arity == 1 ? Portions[food < Portions.Length ? food : 0] : 2u;
            if (native != 611 && native != 612 && native != 613 && native != 614 && native != 740)
                throw new ArgumentOutOfRangeException(nameof(native));
            // A rejected arity leaves the original VM accumulator (the arity marker) untouched.
            if (arity != (native == 611 ? 2 : 1)) return (uint)arity;
            // 6707e0: absent process/manager; 25ecec: absent manager+5c.
            if (!hasFoodManagerOwner) return 0;
            if (native == 611)
            {
                if (elementIndex >= 8)
                    throw new ArgumentOutOfRangeException(nameof(elementIndex), "Original foodset exposes eight element slots.");
                return FoodElements[food < FoodElements.Length ? food : 0][elementIndex];
            }
            // 71d8dc falls back to element row zero.
            var fields = ElementFields[food < ElementFields.Length ? food : 0];
            return fields[native == 612 ? 0 : native == 613 ? 1 : native == 614 ? 2 : 3];
        }
    }
}
