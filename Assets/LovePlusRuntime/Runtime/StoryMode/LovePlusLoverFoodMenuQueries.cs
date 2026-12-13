namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverFoodMenuCatalog
    {
        //FoodTable+30/+34 are29 menu rows, distinct from the individual foods.
        //71d84c,71d928,71d88c all fall back to menu1 on an out-of-range unsigned ID.
        public static uint Query(uint native, uint category, uint selector)
        {
            if (category >= QueryRows.Length / 3) category = 1;
            var index = (int)category * 3;
            if (native == 870)
                return selector < 1 || selector > 5 || (QueryRows[index] & 1 << (int)(selector - 1)) != 0 ? 1u : 0u;
            if (native == 871)
                return selector < 1 || selector > 2 ? 2u : (uint)(QueryRows[index + 1] >> ((int)(selector - 1) * 4) & 15);
            if (native == 872)
                return selector >= 3 ? 1u : (uint)(QueryRows[index + 2] >> ((int)selector * 2) & 3);
            throw new System.ArgumentOutOfRangeException(nameof(native));
        }
        public static ScenarioCommandResult ExecuteQuery(NativeCommandContext context) =>
            ScenarioCommandResult.Completed(context.Arguments.Count != 2 ? (uint)context.Arguments.Count :
                Query((uint)context.Operation.function_id, context.RequireLastArgument(), context.RequireArgument(0)));
    }
}
