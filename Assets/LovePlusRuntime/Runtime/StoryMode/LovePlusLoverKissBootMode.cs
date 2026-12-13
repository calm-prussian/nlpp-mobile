namespace LovePlus.Scenario
{
    public static class LovePlusLoverKissBootMode
    {
        //5794d4: explicit +58 owner and +3c phase query. A missing
        //ScriptProcess/+110 is handled separately by native241's caller.
        public static uint Resolve(bool skinshipOwnerPresent, uint? phase, uint? dateStage)
        {
            if (!skinshipOwnerPresent) return 0;
            if (phase != 3) return 2;
            if (!dateStage.HasValue) return 1;
            switch (dateStage.Value)
            {
                case 4: case 19: case 24: return 4;
                case 14: case 15: case 23: case 27: case 28: return 6;
                case 29: case 37: return 7;
                default: return 0;
            }
        }
    }
}
