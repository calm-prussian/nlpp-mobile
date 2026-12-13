using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using LovePlus.Content;
using LovePlus.Models;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusPresentationPreparationSmokeTest
    {
        private sealed class PreparationGate : IDeferAgent
        {
            public bool Armed;
            public readonly TaskCompletionSource<bool> Reached = new TaskCompletionSource<bool>();
            public readonly TaskCompletionSource<bool> Resume = new TaskCompletionSource<bool>();
            public bool ShouldDefer() => Armed;
            public bool ShouldDefer(float duration) => Armed;
            public Task BreakPoint(float duration) => BreakPoint();
            public Task BreakPoint()
            {
                if (!Armed) return Task.CompletedTask;
                Reached.TrySetResult(true);
                return Resume.Task;
            }
        }

        public static async void RunFromCommandLine()
        {
            try
            {
                var scan = LovePlusExternalContentScanner.ScanPackagesFast(LovePlusExternalContentRoot.DefaultPath,
                    new[] { LovePlusPerformanceLibrary.PackageId, LovePlusModelDebugLibrary.PackageId });
                if (!LovePlusPerformanceLibrary.TryCreate(scan, out var library, out var error))
                    throw new InvalidDataException(error);
                foreach (var character in library.Characters)
                {
                    await Verify(library, character.id, false);
                    await Verify(library, character.id, true);
                }
                Debug.Log("LOVEPLUS_PRESENTATION_PREPARATION_OK: all characters, hidden budget boundary and cancellation");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static async Task Verify(LovePlusPerformanceLibrary library, string character, bool cancel)
        {
            var root = new GameObject("Preparation smoke " + character);
            var gate = new PreparationGate();
            var diagnosticsSeen = false;
            using var cancellation = new CancellationTokenSource();
            LovePlusLoadedPerformanceModel model = null;
            void Timing(string phase, double milliseconds)
            {
                if (phase.EndsWith("/presentation-default-face", StringComparison.Ordinal)) gate.Armed = true;
                if (phase.EndsWith("/presentation-diagnostics", StringComparison.Ordinal)) diagnosticsSeen = true;
            }
            LovePlusModelLoadTiming.Sampled += Timing;
            Task<LovePlusLoadedPerformanceModel> loading = null;
            try
            {
                loading = LovePlusLoadedPerformanceModel.LoadAsync(library.CreateAsset(character),
                    library.Presentation, root.transform, 0, false, cancellation.Token, gate,
                    activateWhenReady: false);
                await Task.WhenAny(loading, gate.Reached.Task);
                if (loading.IsCompleted)
                {
                    model = await loading;
                    throw new InvalidOperationException("Model diagnostics have no preparation budget boundary.");
                }
                if (diagnosticsSeen || !gate.Armed)
                    throw new InvalidOperationException("Diagnostics executed before the budget checkpoint.");
                var renderers = root.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0 || renderers.Any(value => value.gameObject.activeInHierarchy))
                    throw new InvalidOperationException("Partially prepared model was missing or visible.");
                if (cancel) cancellation.Cancel();
                gate.Resume.TrySetResult(true);
                if (cancel)
                {
                    try
                    {
                        model = await loading;
                        throw new InvalidOperationException("Preparation ignored cancellation at its boundary.");
                    }
                    catch (OperationCanceledException) { }
                    if (diagnosticsSeen || renderers.Any(value => value != null))
                        throw new InvalidOperationException("Cancelled preparation retained objects or ran diagnostics.");
                }
                else
                {
                    model = await loading;
                    if (!diagnosticsSeen || model.Diagnostics == null || model.Container.activeInHierarchy)
                        throw new InvalidOperationException("Finished model lost diagnostics or became visible early.");
                }
            }
            finally
            {
                cancellation.Cancel();
                gate.Resume.TrySetResult(true);
                LovePlusModelLoadTiming.Sampled -= Timing;
                if (model == null && loading != null)
                {
                    try { model = await loading; }
                    catch (Exception) { /* Preserve the test's original failure after observing cleanup. */ }
                }
                model?.Dispose();
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
