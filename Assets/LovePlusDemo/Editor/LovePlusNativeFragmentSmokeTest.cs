using System;
using System.IO;
using Newtonsoft.Json.Linq;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeFragmentSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var white = UnityEngine.Color.white;
            var expected = UnityEngine.Vector4.one;
            if (!LovePlusNativeFragmentValidation.WithinTolerance(white, expected, .0005f))
                throw new InvalidOperationException("Equal fragment values must pass.");
            foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 1.01f })
            {
                white.r = invalid;
                if (LovePlusNativeFragmentValidation.WithinTolerance(white, expected, .0005f))
                    throw new InvalidOperationException("Invalid fragment values must fail.");
            }
            var paths = Environment.GetEnvironmentVariable("LOVEPLUS_PAIRED_FRAGMENT_FIXTURES");
            if (string.IsNullOrEmpty(paths)) throw new InvalidOperationException("Set LOVEPLUS_PAIRED_FRAGMENT_FIXTURES.");
            var production = Environment.GetEnvironmentVariable("LOVEPLUS_FRAGMENT_PRODUCTION") == "1";
            var lightOnly = Environment.GetEnvironmentVariable("LOVEPLUS_FRAGMENT_LIGHT_ONLY") == "1";
            var shaders = production ? LovePlusNativeFragmentValidation.ProductionShaders :
                new[] { lightOnly ? "Hidden/LovePlus Native Lighting Probe" : "Hidden/LovePlus Native Fragment Probe" };
            foreach (var path in paths.Split(Path.PathSeparator))
            foreach (var shader in shaders)
                LovePlusNativeFragmentValidation.Run(JObject.Parse(File.ReadAllText(path)), shader, production, lightOnly);
        }
    }
}
