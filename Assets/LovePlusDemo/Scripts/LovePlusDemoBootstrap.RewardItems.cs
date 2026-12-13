using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void ConfigureRewardItemCommands(NativeCommandRegistry commands, ScenarioRuntime runtime,
            byte replay, LovePlusLoverModeState lover, Action validateOwner)
        {
            LovePlusRewardItemCommands.Configure(commands,runtime,new LovePlusRewardItemCommands.Inputs
            {
                Replay=replay,
                Inventory=LovePlusLoverItemSession.BoundInventory(runtime) ?? lover?.Inventory,
                Clock=()=>runtime.ScriptInputClock,
                Validate=validateOwner
            });
        }
    }
}
