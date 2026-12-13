using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Models;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>Read-only real-catalog timings; not an Android performance verdict.</summary>
    public static class LovePlusPresentationCatalogBenchmark
    {
        public static void RunFromCommandLine()
        {
            var root = LovePlusExternalContentRoot.DefaultPath;
            var scan = LovePlusExternalContentScanner.ScanPackagesFast(root,
                new[] { LovePlusPerformanceLibrary.PackageId, LovePlusModelDebugLibrary.PackageId });
            if (scan.Status != LovePlusContentScanStatus.Available)
                throw new InvalidDataException(scan.CatalogError);
            var reports = new System.Collections.Generic.List<object>();
            for (var run = 0; run < 3; run++)
            {
                double Measure(Action action)
                {
                    var clock = Stopwatch.StartNew();
                    action();
                    return clock.Elapsed.TotalMilliseconds;
                }
                var elapsed = Task.Run(() => new
                {
                    performance = Measure(() =>
                    {
                        if (!LovePlusPerformanceLibrary.TryCreate(scan, out var library, out var error))
                            throw new InvalidDataException(error);
                        GC.KeepAlive(library);
                    }),
                    animation = Measure(() =>
                    {
                        if (!LovePlusAnimationPackLibrary.TryCreate(scan, out var library, out var error))
                            throw new InvalidDataException(error);
                        GC.KeepAlive(library);
                    }),
                    model = Measure(() =>
                    {
                        if (!LovePlusModelDebugLibrary.TryCreate(scan, out var library, out var error))
                            throw new InvalidDataException(error);
                        GC.KeepAlive(library);
                    }),
                    textures = Measure(() => GC.KeepAlive(new LovePlusFashionTextureLibrary(root)))
                }).GetAwaiter().GetResult();
                reports.Add(new { run, elapsed });
            }
            UnityEngine.Debug.Log("LOVEPLUS_PRESENTATION_CATALOG_TIMINGS: " + JsonConvert.SerializeObject(reports));
        }
    }
}
