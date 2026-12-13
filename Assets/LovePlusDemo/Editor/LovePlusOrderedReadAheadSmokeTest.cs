using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LovePlus.Models;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusOrderedReadAheadSmokeTest
    {
        public static async void RunFromCommandLine()
        {
            try
            {
                await VerifyOrderAndBound();
                await VerifyFailureAndCancellation();
                await VerifyReadFailureAndEmptyInput();
                Debug.Log("LOVEPLUS_ORDERED_READ_AHEAD_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        private static async Task VerifyOrderAndBound()
        {
            var secondRead = new TaskCompletionSource<bool>();
            var thirdRead = 0;
            var consumed = new List<int>();
            var ownerThread = Thread.CurrentThread.ManagedThreadId;
            await LovePlusOrderedReadAhead.RunAsync(new[] { 0, 1, 2 }, item =>
            {
                if (Thread.CurrentThread.ManagedThreadId == ownerThread)
                    throw new InvalidOperationException("Read ran on Unity thread.");
                if (item == 1) secondRead.SetResult(true);
                if (item == 2) Interlocked.Increment(ref thirdRead);
                return new[] { (byte)item };
            }, async (item, bytes) =>
            {
                if (Thread.CurrentThread.ManagedThreadId != ownerThread || bytes[0] != item)
                    throw new InvalidOperationException("Consumer context or input identity changed.");
                if (item == 0)
                {
                    if (await Task.WhenAny(secondRead.Task, Task.Delay(2000)) != secondRead.Task)
                        throw new InvalidOperationException("Next read is serialized behind current consumption.");
                    if (Volatile.Read(ref thirdRead) != 0)
                        throw new InvalidOperationException("Read-ahead exceeded one item.");
                }
                consumed.Add(item);
            }, CancellationToken.None);
            if (string.Join(",", consumed) != "0,1,2")
                throw new InvalidOperationException("Consumption order changed.");
        }

        private static async Task VerifyFailureAndCancellation()
        {
            foreach (var cancel in new[] { false, true })
            {
                using var cancellation = new CancellationTokenSource();
                using var readStarted = new ManualResetEventSlim();
                using var finishRead = new ManualResetEventSlim();
                var readEnded = 0;
                var consumed = 0;
                var failure = new InvalidOperationException("consumer fixture");
                var running = LovePlusOrderedReadAhead.RunAsync(new[] { 0, 1, 2 }, item =>
                {
                    if (item == 0) return item;
                    if (item != 1) throw new InvalidOperationException("Read past failed consumer.");
                    readStarted.Set();
                    if (!finishRead.Wait(5000)) throw new TimeoutException("Read not released.");
                    Interlocked.Increment(ref readEnded);
                    throw new InvalidOperationException("unused read fixture");
                }, async (item, data) =>
                {
                    consumed++;
                    if (!await Task.Run(() => readStarted.Wait(2000)))
                        throw new TimeoutException("Read-ahead did not start.");
                    if (cancel)
                    {
                        cancellation.Cancel();
                        cancellation.Token.ThrowIfCancellationRequested();
                    }
                    throw failure;
                }, cancellation.Token);
                try
                {
                    if (!await Task.Run(() => readStarted.Wait(2000)))
                        throw new TimeoutException("Read fixture did not start.");
                    await Task.Delay(30);
                    if (running.IsCompleted)
                        throw new InvalidOperationException("Abandoned a live read after cancellation/failure.");
                }
                finally { finishRead.Set(); }
                try
                {
                    await running;
                    throw new InvalidOperationException("Failure or cancellation was swallowed.");
                }
                catch (OperationCanceledException) when (cancel) { }
                catch (InvalidOperationException error) when (!cancel && ReferenceEquals(error, failure)) { }
                if (readEnded != 1 || consumed != 1)
                    throw new InvalidOperationException("Failed operation leaked work or consumed another item.");
            }
        }

        private static async Task VerifyReadFailureAndEmptyInput()
        {
            var failure = new System.IO.InvalidDataException("required read fixture");
            var consumed = 0;
            try
            {
                await LovePlusOrderedReadAhead.RunAsync(new[] { 0, 1 }, item =>
                {
                    if (item == 1) throw failure;
                    return item;
                }, (item, data) => { consumed++; return Task.CompletedTask; }, CancellationToken.None);
                throw new InvalidOperationException("Required read failure was swallowed.");
            }
            catch (System.IO.InvalidDataException error) when (ReferenceEquals(error, failure)) { }
            if (consumed != 1) throw new InvalidOperationException("Consumed a failed read.");
            var reads = 0;
            await LovePlusOrderedReadAhead.RunAsync(Array.Empty<int>(), item => ++reads,
                (item, data) => throw new InvalidOperationException("Consumed empty input."), CancellationToken.None);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            try
            {
                await LovePlusOrderedReadAhead.RunAsync(new[] { 0 }, item => ++reads,
                    (item, data) => Task.CompletedTask, cancellation.Token);
                throw new InvalidOperationException("Accepted pre-canceled operation.");
            }
            catch (OperationCanceledException) { }
            if (reads != 0) throw new InvalidOperationException("Empty/canceled operation performed a read.");
        }
    }
}
