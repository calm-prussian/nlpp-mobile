using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverFoodSession
    {
        private static void ConfigureCookingRecords(NativeCommandRegistry commands)
        {
            foreach (var native in new uint[] { 881, 882 })
                commands.Register(native, ExecuteCookingRecord, replace: true);
        }
        private static ScenarioCommandResult ExecuteCookingRecord(NativeCommandContext context) =>
            LovePlusFoodProgressionCommands.Execute(context);
    }
}
