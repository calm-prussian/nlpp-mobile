using System;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverCookingInitialization
    {
        //4b15bc checks both actual player banks before4b15e0 ->263be8.
        //This is an event side effect, never a load/Home/zero-value repair.
        public static bool ApplyAcceptedCoda(ScenarioGameState bits, ScenarioGameState bytes, uint girl)
        {
            if (girl >= InitialRecipeFlags.Length || bits == null || bytes == null) return false;
            foreach (var flag in InitialRecipeFlags[girl]) bits.WriteBitFlag(flag, 1);
            for (var axis = 0; axis < 5; axis++)
                bytes.WriteU8Flag(0x04000137u + (uint)axis, InitialSkillValues[girl][axis]);
            return true;
        }
    }
}
