namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeWriteGateSmokeTest
    {
        public static void RunFromCommandLine()
        {
            LovePlusNativeWriteGateValidation.Run();
            LovePlusNativeRenderStateSmokeTest.RunFromCommandLine();
        }
    }
}
