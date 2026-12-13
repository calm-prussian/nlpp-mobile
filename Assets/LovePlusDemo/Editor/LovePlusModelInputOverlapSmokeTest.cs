using System;
using System.Threading;
using System.Threading.Tasks;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusModelInputOverlapSmokeTest
    {
        public static async void RunFromCommandLine()
        {
            try
            {
                await VerifyOverlap();
                await VerifyFailureCleanup();
                await VerifyIdentityFailureCleanup();
                await VerifyActiveCancellation();
                Debug.Log("LOVEPLUS_MODEL_INPUT_OVERLAP_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static async Task VerifyOverlap()
        {
            using var gate = new ManualResetEventSlim();
            var started = new TaskCompletionSource<bool>();
            var decoded = new TaskCompletionSource<bool>();
            var document = new JObject();
            var ownerThread = Thread.CurrentThread.ManagedThreadId;
            var preparation = LovePlusModelIdentity.PrepareAlongsideAsync(() =>
            {
                if (Thread.CurrentThread.ManagedThreadId == ownerThread)
                    throw new InvalidOperationException("Identity parser ran on Unity thread.");
                if (!gate.Wait(5000)) throw new TimeoutException("Identity fixture was not released.");
                return document;
            }, () =>
            {
                if (Thread.CurrentThread.ManagedThreadId != ownerThread)
                    throw new InvalidOperationException("Decoder left Unity thread.");
                started.SetResult(true);
                return decoded.Task;
            }, CancellationToken.None);
            try
            {
                if (await Task.WhenAny(started.Task, Task.Delay(1000)) != started.Task)
                    throw new InvalidOperationException("glTF decoding is serialized behind identity parsing.");
                decoded.SetResult(true);
                if (preparation.IsCompleted) throw new InvalidOperationException("Published before identity finished.");
                gate.Set();
                var result = await preparation;
                if (!ReferenceEquals(result.Document, document) || !result.Decoded)
                    throw new InvalidOperationException("Prepared input identity was lost.");
            }
            finally
            {
                gate.Set();
                decoded.TrySetResult(true);
                await preparation;
            }
        }

        private static async Task VerifyFailureCleanup()
        {
            foreach (var synchronous in new[] { false, true })
            {
                using var gate = new ManualResetEventSlim();
                using var cancellation = new CancellationTokenSource();
                var started = new TaskCompletionSource<bool>();
                var exited = false;
                var failure = new InvalidOperationException("decoder fixture failure");
                var pending = LovePlusModelIdentity.PrepareAlongsideAsync(() =>
                {
                    started.SetResult(true);
                    if (!gate.Wait(5000)) throw new TimeoutException();
                    exited = true;
                    return new JObject();
                }, () => synchronous ? throw failure : Task.FromException<bool>(failure), cancellation.Token);
                try
                {
                    if (await Task.WhenAny(started.Task, Task.Delay(1000)) != started.Task)
                        throw new InvalidOperationException("Identity worker never started.");
                    if (pending.IsCompleted) throw new InvalidOperationException("Failed decode abandoned its worker.");
                    cancellation.Cancel();
                }
                finally { gate.Set(); }
                try { await pending; throw new InvalidOperationException("Decode failure was suppressed."); }
                catch (InvalidOperationException exception) when (ReferenceEquals(exception, failure)) { }
                if (!exited) throw new InvalidOperationException("Input worker survived cleanup.");
            }
            using var canceled = new CancellationTokenSource();
            canceled.Cancel();
            var called = false;
            try
            {
                await LovePlusModelIdentity.PrepareAlongsideAsync(() => new JObject(),
                    () => { called = true; return Task.FromResult(true); }, canceled.Token);
                throw new InvalidOperationException("Pre-canceled input was accepted.");
            }
            catch (OperationCanceledException) { }
            if (called) throw new InvalidOperationException("Pre-canceled input started decoding.");
        }

        private static async Task VerifyIdentityFailureCleanup()
        {
            var started = new TaskCompletionSource<bool>();
            var decoded = new TaskCompletionSource<bool>();
            var failure = new InvalidOperationException("identity fixture failure");
            var pending = LovePlusModelIdentity.PrepareAlongsideAsync(() =>
            {
                started.TrySetResult(true);
                throw failure;
            }, () => decoded.Task, CancellationToken.None);
            try
            {
                if (await Task.WhenAny(started.Task, Task.Delay(1000)) != started.Task)
                    throw new TimeoutException("Identity failure fixture never started.");
                if (await Task.WhenAny(pending, Task.Delay(30)) == pending)
                    throw new InvalidOperationException("Identity failure abandoned its decoder.");
            }
            finally { decoded.TrySetResult(true); }
            try { await pending; throw new InvalidOperationException("Identity failure was suppressed."); }
            catch (InvalidOperationException exception) when (ReferenceEquals(exception, failure)) { }
        }

        private static async Task VerifyActiveCancellation()
        {
            foreach (var identityFirst in new[] { false, true })
            {
                using var gate = new ManualResetEventSlim();
                using var cancellation = new CancellationTokenSource();
                var started = new TaskCompletionSource<bool>();
                var decoded = new TaskCompletionSource<bool>();
                var pending = LovePlusModelIdentity.PrepareAlongsideAsync(() =>
                {
                    started.TrySetResult(true);
                    if (!gate.Wait(5000)) throw new TimeoutException();
                    return new JObject();
                }, () => decoded.Task, cancellation.Token);
                try
                {
                    if (await Task.WhenAny(started.Task, Task.Delay(1000)) != started.Task)
                        throw new TimeoutException("Cancellation fixture never started.");
                    cancellation.Cancel();
                    if (identityFirst) gate.Set();
                    else decoded.TrySetResult(true);
                    if (await Task.WhenAny(pending, Task.Delay(30)) == pending)
                        throw new InvalidOperationException("Cancellation abandoned an active input reader.");
                }
                finally
                {
                    gate.Set();
                    decoded.TrySetResult(true);
                }
                try { await pending; throw new InvalidOperationException("Canceled input was published."); }
                catch (OperationCanceledException) { }
            }
        }
    }
}
