using System;
using System.IO;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusCapturedInterpolationSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var paths = Environment.GetEnvironmentVariable("LOVEPLUS_INTERPOLATION_FIXTURES");
            if (string.IsNullOrEmpty(paths)) throw new InvalidOperationException("Set LOVEPLUS_INTERPOLATION_FIXTURES.");
            LovePlusCapturedInterpolationValidation.RunFiles(paths.Split(Path.PathSeparator),
                Environment.GetEnvironmentVariable("LOVEPLUS_INTERPOLATION_SUBPIXEL_BITS"),
                Environment.GetEnvironmentVariable("LOVEPLUS_INTERPOLATION_AFFINE_CONTROL") == "1");
        }
    }
}
