using System;
using System.Threading.Tasks;
using System.IO;
using UnityEngine;

namespace LovePlus.Content
{
    public static class LovePlusCatalogPreparation
    {
        public static async Task<T> ReadResourcePairAsync<T>(string first, string second,
            Func<byte[], byte[], T> parse)
        {
            if (LovePlus.Content.LovePlusResources.IsDirectBytes(first) && LovePlus.Content.LovePlusResources.IsDirectBytes(second))
            {
                return await Task.Run(() =>
                {
                    if (!LovePlus.Content.LovePlusResources.TryReadDirectBytes(first, out var fBytes) ||
                        !LovePlus.Content.LovePlusResources.TryReadDirectBytes(second, out var sBytes))
                        throw new InvalidDataException("Required catalogs are missing: " + first + ", " + second);
                    return parse(fBytes, sBytes);
                });
            }
            var firstRequest = LovePlus.Content.LovePlusResources.LoadAsync<TextAsset>(first);
            var secondRequest = LovePlus.Content.LovePlusResources.LoadAsync<TextAsset>(second);
            while (!firstRequest.isDone || !secondRequest.isDone) await Task.Yield();
            var firstAsset = firstRequest.asset as TextAsset;
            var secondAsset = secondRequest.asset as TextAsset;
            if (firstAsset == null || secondAsset == null)
                throw new InvalidDataException("Required catalogs are missing: " + first + ", " + second);
            var firstBytes = firstAsset.bytes;
            var secondBytes = secondAsset.bytes;
            return await Task.Run(() => parse(firstBytes, secondBytes));
        }

        public static async Task<T> ReadResourceBytesAsync<T>(string path, Func<byte[], T> parse)
        {
            if (LovePlus.Content.LovePlusResources.IsDirectBytes(path))
            {
                return await Task.Run(() =>
                {
                    if (!LovePlus.Content.LovePlusResources.TryReadDirectBytes(path, out var raw))
                        throw new InvalidDataException("Required catalog is missing: " + path);
                    return parse(raw);
                });
            }
            var request = LovePlus.Content.LovePlusResources.LoadAsync<TextAsset>(path);
            while (!request.isDone) await Task.Yield();
            var asset = request.asset as TextAsset;
            if (asset == null) throw new InvalidDataException("Required catalog is missing: " + path);
            var bytes = asset.bytes;
            return await Task.Run(() => parse(bytes));
        }

        // LovePlus.Content.LovePlusResourceRequest and TextAsset access belong to the Unity thread;
        // only the detached JSON string crosses into the parsing worker.
        public static async Task<T> ReadResourceAsync<T>(string path, Func<string, T> parse)
        {
            if (LovePlus.Content.LovePlusResources.IsDirectBytes(path))
            {
                return await Task.Run(() =>
                {
                    if (!LovePlus.Content.LovePlusResources.TryReadDirectBytes(path, out var raw))
                        throw new InvalidDataException("Required catalog is missing: " + path);
                    return parse(System.Text.Encoding.UTF8.GetString(raw));
                });
            }
            var request = LovePlus.Content.LovePlusResources.LoadAsync<TextAsset>(path);
            while (!request.isDone) await Task.Yield();
            var asset = request.asset as TextAsset;
            if (asset == null) throw new InvalidDataException("Required catalog is missing: " + path);
            var json = asset.text;
            return await Task.Run(() => parse(json));
        }

        // Copy Unity-owned bytes on the main thread, then verify/parse against
        // a prepared dependency off-thread. Never block a worker awaiting it.
        public static async Task<T> ReadResourceAfterAsync<TPrepared, T>(string path,
            Task<TPrepared> preparation, Func<byte[], TPrepared, T> parse)
        {
            if (LovePlus.Content.LovePlusResources.IsDirectBytes(path))
            {
                var directBytesTask = Task.Run(() =>
                {
                    if (!LovePlus.Content.LovePlusResources.TryReadDirectBytes(path, out var raw))
                        throw new InvalidDataException("Required catalog is missing: " + path);
                    return raw;
                });
                var directBytes = await directBytesTask;
                var directPrepared = await preparation;
                return await Task.Run(() => parse(directBytes, directPrepared));
            }
            var request = LovePlus.Content.LovePlusResources.LoadAsync<TextAsset>(path);
            while (!request.isDone) await Task.Yield();
            var asset = request.asset as TextAsset;
            if (asset == null) throw new InvalidDataException("Required catalog is missing: " + path);
            var bytes = asset.bytes;
            var prepared = await preparation;
            return await Task.Run(() => parse(bytes, prepared));
        }

        // Optional, read-only catalog work is relevant only when its required
        // package is usable. All started work must be observed before return.
        public static async Task<TOptional> CompleteOptionalAsync<TRequired, TOptional>(
            Task<TRequired> required, Func<Task<TOptional>> prepareOptional, Func<TRequired, bool> isValid)
            where TOptional : class
        {
            Task<TOptional> optional;
            try { optional = prepareOptional(); }
            catch (Exception exception) { optional = Task.FromException<TOptional>(exception); }
            try { await Task.WhenAll(required, optional); }
            catch
            {
                // Both tasks are now observed. Re-await below to preserve the
                // required failure first, or the optional failure only when
                // the required package is valid. Nothing is published here.
            }
            var result = await required;
            return isValid(result) ? await optional : null;
        }
    }
}
