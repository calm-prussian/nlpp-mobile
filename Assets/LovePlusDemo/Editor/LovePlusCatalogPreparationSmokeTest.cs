using System;
using System.Threading;
using System.Threading.Tasks;
using LovePlus.Content;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusCatalogPreparationSmokeTest
    {
        public static async void RunFromCommandLine()
        {
            try
            {
                await VerifyConcurrentStartAndAtomicCompletion();
                await VerifyFailureAdmission();
                Debug.Log("LOVEPLUS_CATALOG_PREPARATION_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static async Task VerifyConcurrentStartAndAtomicCompletion()
        {
            var required = new TaskCompletionSource<bool>();
            var optional = new TaskCompletionSource<string>();
            var started = new TaskCompletionSource<bool>();
            var result = LovePlusCatalogPreparation.CompleteOptionalAsync(required.Task,
                () => { started.SetResult(true); return optional.Task; }, value => value);
            try
            {
                if (await Task.WhenAny(started.Task, Task.Delay(1000)) != started.Task)
                    throw new InvalidOperationException("Image preparation is serialized behind performance parsing");
                optional.SetResult("prepared images");
                if (result.IsCompleted)
                    throw new InvalidOperationException("Optional catalog was published before its required package");
                required.SetResult(true);
                if (await result != "prepared images") throw new InvalidOperationException("Prepared catalog was lost");
            }
            finally
            {
                required.TrySetResult(true);
                optional.TrySetResult("cleanup");
                await result;
            }
        }

        private static async Task VerifyFailureAdmission()
        {
            var failure = new InvalidOperationException("optional failure fixture");
            foreach (var synchronous in new[] { false, true })
            {
                Task<string> Fail() => synchronous ? throw failure : Task.FromException<string>(failure);
                if (await LovePlusCatalogPreparation.CompleteOptionalAsync(Task.FromResult(false), Fail, value => value) != null)
                    throw new InvalidOperationException("Invalid package admitted optional resources");
                try
                {
                    await LovePlusCatalogPreparation.CompleteOptionalAsync(Task.FromResult(true), Fail, value => value);
                    throw new InvalidOperationException("Optional failure was suppressed for a valid package");
                }
                catch (InvalidOperationException exception) when (ReferenceEquals(exception, failure)) { }
            }
            var requiredFailure = new InvalidOperationException("required failure fixture");
            var optional = new TaskCompletionSource<string>();
            var complete = LovePlusCatalogPreparation.CompleteOptionalAsync(Task.FromException<bool>(requiredFailure),
                () => optional.Task, value => value);
            if (complete.IsCompleted)
                throw new InvalidOperationException("Failed required package abandoned in-flight optional work");
            optional.SetException(failure);
            try { await complete; throw new InvalidOperationException("Required failure was suppressed"); }
            catch (InvalidOperationException exception) when (ReferenceEquals(exception, requiredFailure)) { }
            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                var canceled = Task.FromCanceled<string>(cancellation.Token);
                if (await LovePlusCatalogPreparation.CompleteOptionalAsync(Task.FromResult(false), () => canceled, value => value) != null)
                    throw new InvalidOperationException("Invalid package admitted canceled resources");
                try
                {
                    await LovePlusCatalogPreparation.CompleteOptionalAsync(Task.FromResult(true), () => canceled, value => value);
                    throw new InvalidOperationException("Optional cancellation was suppressed for a valid package");
                }
                catch (OperationCanceledException) { }
            }
        }
    }
}
