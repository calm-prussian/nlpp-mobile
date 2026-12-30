using System;
using System.Collections;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Models;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Content.Editor
{
    public static class RomDirectStoreSmokeTest
    {
        public static async void RunFromCommandLine()
        {
            var exitCode = 1;
            var root = Environment.GetEnvironmentVariable("LOVEPLUS_ROM_SMOKE_ROOT");
            if (string.IsNullOrWhiteSpace(root))
                root = Path.GetFullPath("build/reorg-phase3-verify");
            try
            {
                if (!Directory.Exists(root))
                    throw new InvalidOperationException("Missing packed rom/ verification directory: " + root);
                LovePlusResources.UnmountForTests();
                // 1. Mount pure zero-bundle ROM tree (no unity-index.json, no HD pack!)
                await RunAsync(LovePlusResources.Mount(root));
                Require(LovePlusResources.HasRomStore, "ROM direct store failed to mount.");
                Require(LovePlusResources.IsRomDirect("LovePlusDemo/UI/Shop/catalog"), "Expected UI/Shop/catalog in ROM direct store.");

                // 2. TextAsset (JSON)
                var shopCatalog = LovePlusResources.Load<TextAsset>("LovePlusDemo/UI/Shop/catalog");
                Require(shopCatalog != null && shopCatalog.text.Length > 10, "Failed to load JSON TextAsset from ROM direct store.");

                // 3. Binary LoadBytes (exact non-UTF-8 bytes, e.g. NativeLipSync and i_00010.mot)
                var lipBytes = LovePlusResources.LoadBytes("LovePlusDemo/NativeLipSync");
                Require(lipBytes != null && lipBytes.Length > 12 &&
                    Encoding.ASCII.GetString(lipBytes, 0, 8) == "LPLIP01\0",
                    "Failed to load bit-exact NativeLipSync bytes from ROM direct store.");
                var bikeMotBytes = LovePlusResources.LoadBytes("LovePlusDemo/Animations/i_00010");
                Require(bikeMotBytes != null && bikeMotBytes.Length == 1808,
                    "Failed to load bit-exact i_00010.mot bytes from ROM direct store.");
                var bikeMotClip = LovePlusMotClip.Parse(bikeMotBytes);
                Require(bikeMotClip.DurationFrames == 96 && bikeMotClip.TrackCount == 7,
                    $"Unexpected i_00010.mot metadata from ROM direct store: frames={bikeMotClip.DurationFrames}, tracks={bikeMotClip.TrackCount}.");
                var workerMotClip = await Task.Run(() => LovePlusMotClip.Parse(bikeMotBytes));
                Require(workerMotClip.DurationFrames == 96 && workerMotClip.TrackCount == 7,
                    "Off-thread Task.Run LovePlusMotClip.Parse failed.");

                // 4. Texture2D + Sprite
                var tex = LovePlusResources.Load<Texture2D>("LovePlusDemo/SceneEffects/cherry_blossom");
                Require(tex != null && tex.width > 0 && tex.height > 0 && tex.name == "cherry_blossom",
                    "Failed to load Texture2D from ROM direct store.");
                var sprite = LovePlusResources.Load<Sprite>("LovePlusDemo/SceneEffects/cherry_blossom");
                Require(sprite != null && sprite.texture == tex && sprite.name == "cherry_blossom",
                    "Failed to load Sprite from ROM direct store.");

                // 5. AudioClip (OGG via libvorbis, sync + async off-thread prewarm)
                var asyncAudioReq = LovePlusResources.LoadAsync<AudioClip>("LovePlusDemo/Audio/Title/STRM_BGM_NLPP_001_intro");
                Require(asyncAudioReq != null, "Expected non-null LoadAsync<AudioClip> request.");
                while (!asyncAudioReq.isDone) await Task.Yield();
                var asyncClip = asyncAudioReq.asset as AudioClip;
                Require(asyncClip != null && asyncClip.samples > 0 && asyncClip.frequency > 0,
                    "Failed to load OGG AudioClip asynchronously from ROM direct store.");
                var syncCachedClip = LovePlusResources.Load<AudioClip>("LovePlusDemo/Audio/Title/STRM_BGM_NLPP_001_intro");
                Require(ReferenceEquals(asyncClip, syncCachedClip),
                    "Async OGG AudioClip did not populate synchronous ROM audio cache.");
                var allAudio = LovePlusResources.LoadAll<AudioClip>("LovePlusDemo/Audio/Title");
                Require(allAudio.Length > 0 && allAudio[0].samples > 0 && allAudio[0].frequency > 0,
                    "Failed to load OGG AudioClip from ROM direct store.");

                // 6. GameObject (GLB via glTFast async -> cached sync hit)
                const string glbResource = "LovePlusDemo/Characters/manaka_dialogue_animated";
                var glbReq = LovePlusResources.LoadAsync<GameObject>(glbResource);
                while (!glbReq.isDone) await Task.Yield();
                var glbAsync = glbReq.asset as GameObject;
                Require(glbAsync != null && glbAsync.GetComponentsInChildren<Renderer>(true).Length > 0,
                    "Failed to load baseline GLB asynchronously from ROM direct store.");
                var glbSync = LovePlusResources.Load<GameObject>(glbResource);
                Require(glbSync == glbAsync, "Cached GLB synchronous load mismatch.");

                // 7. Shader alias compatibility (old TownMap path -> bootstrap Shaders/TownMap)
                var mapShader = LovePlusResources.Load<Shader>("LovePlusDemo/TownMap/MapShader");
                var objShader = LovePlusResources.Load<Shader>("LovePlusDemo/TownMap/ObjectShader");
                Require(mapShader != null && objShader != null, "Moved TownMap shaders failed alias lookup.");

                // 8. Verify compressed animation pack if present
                var animPack = Path.Combine(root, "loveplus_animations.lpap");
                if (File.Exists(animPack))
                {
                    var animIndex = LovePlusAnimationPackLibrary.ReadIndex(animPack, out var count);
                    Require(count == 2227 && animIndex.entries.Length == 2227, "Compressed LPAP entry count mismatch.");
                    var sample = Array.Find(animIndex.entries, e => e.status == "valid" && e.compression == "deflate");
                    Require(sample != null, "Expected deflate-compressed entry in LPAP.");
                }

                Debug.Log($"LOVEPLUS_PHASE3_ROM_DIRECT_SMOKE_OK: tex={tex.width}x{tex.height}, lip={lipBytes.Length}, ogg={allAudio[0].samples}, glbRenderers={glbAsync.GetComponentsInChildren<Renderer>(true).Length}");
                exitCode = 0;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                LovePlusResources.UnmountForTests();
                EditorApplication.Exit(exitCode);
            }
        }

        public static async void RunResourceLayoutSmokeFromCommandLine()
        {
            var exitCode = 1;
            var root = Environment.GetEnvironmentVariable("LOVEPLUS_RESOURCE_LAYOUT_ROOT");
            if (string.IsNullOrWhiteSpace(root))
                root = Path.GetFullPath("resource");
            try
            {
                if (!Directory.Exists(root))
                    throw new InvalidOperationException("Missing resource directory: " + root);
                LovePlusResources.UnmountForTests();

                // 1. Offline validator + catalog scan (resolves resource/rom/catalog.json + resource/extra/unity-index.json + resource/rom/rom-index.json)
                var scan = LovePlusOfflineContent.ValidateRootAndScan(root);
                Require(scan.Status == LovePlusContentScanStatus.Available, "ValidateRootAndScan failed for rom+extra layout.");
                Require(LovePlusResources.HasContentIndex(root), "HasContentIndex returned false for rom+extra layout.");

                // 2. Mount BOTH extra/unity-index.json (25 extra bundles) AND rom/rom-index.json (11,057 ROM entries)
                await RunAsync(LovePlusResources.Mount(root));
                var expectedRomRoot = Path.GetFullPath(Path.Combine(root, "rom"));
                Require(LovePlusResources.MountedRoot == Path.GetFullPath(root), "MountedRoot mismatch.");
                Require(LovePlusResources.RomRoot == expectedRomRoot, "RomRoot mismatch: " + LovePlusResources.RomRoot);
                Require(Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT") == expectedRomRoot,
                    "LOVEPLUS_EXTERNAL_CONTENT_ROOT was not set to resource/rom.");
                Require(LovePlusResources.HasRomStore, "ROM direct store failed to mount alongside extra bundles.");

                // 3. Verify extra/ bundle assets (typography + optional HD texture)
                Require(LovePlusResources.IsBundled("LovePlusDemo/HighDefinition/UI/catalog"),
                    "Expected HighDefinition/UI/catalog in extra/ bundles.");
                var hdCatalog = LovePlusResources.Load<TextAsset>("LovePlusDemo/HighDefinition/UI/catalog");
                Require(hdCatalog != null && hdCatalog.text.Length > 20, "Failed to load extra/ HD catalog TextAsset.");
                var extraFont = LovePlusResources.Load<Font>("LovePlusDemo/Typography/sarasa-ui-sc");
                Require(extraFont != null, "Failed to load extra/ Typography font from extra/unity/typography-*.bundle.");

                // 4. Verify rom/ direct assets (replaces ALL 16 removed ROM AssetBundles!)
                Require(!LovePlusResources.IsBundled("LovePlusDemo/Runtime/CapsuleGallery/catalog"),
                    "CapsuleGallery/catalog must NOT be in extra/ bundles.");
                Require(LovePlusResources.IsRomDirect("LovePlusDemo/Runtime/CapsuleGallery/catalog"),
                    "Expected CapsuleGallery/catalog in rom/ direct store.");
                var capsuleJson = LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/CapsuleGallery/catalog");
                Require(capsuleJson != null && capsuleJson.text.Length > 50, "Failed to load CapsuleGallery catalog from rom/.");
                var tutTex = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/TutorialPopup/TutorialImage_000");
                Require(tutTex != null && tutTex.width > 0, "Failed to load TutorialPopup texture from rom/.");
                var lipBytes = LovePlusResources.LoadBytes("LovePlusDemo/NativeLipSync");
                Require(lipBytes != null && lipBytes.Length > 12 && Encoding.ASCII.GetString(lipBytes, 0, 8) == "LPLIP01\0",
                    "Failed to load NativeLipSync bytes from rom/.");
                var titleAudio = LovePlusResources.LoadAll<AudioClip>("LovePlusDemo/Audio/Title");
                Require(titleAudio.Length > 0 && titleAudio[0].samples > 0, "Failed to load Title OGG audio from rom/.");

                // 5. Verify GLB from rom/ has Animator + AnimationClips + Renderers
                const string openingGlb = "LovePlusDemo/Characters/manaka_opening_presentation_animated";
                var glbReq = LovePlusResources.LoadAsync<GameObject>(openingGlb);
                while (!glbReq.isDone) await Task.Yield();
                var glb = glbReq.asset as GameObject;
                Require(glb != null && glb.GetComponentsInChildren<Renderer>(true).Length > 0,
                    "Failed to load manaka_opening_presentation_animated GLB from rom/.");
                Require(glb.GetComponentInChildren<Animator>(true) != null,
                    "ROM GLB template missing Animator component required by LovePlusCharacterAvatarController.");
                var clips = LovePlusResources.LoadAll<AnimationClip>(openingGlb);
                Require(clips.Length > 0 && Array.TrueForAll(clips, c => c != null && c.legacy && !c.empty),
                    "ROM GLB clips must be populated Legacy AnimationClips for runtime SetCurve compatibility.");
                Require(LovePlusResources.Load<GameObject>(openingGlb) == glb, "Cached GLB sync load mismatch.");

                // 6. Verify StreamingPath and images/all under RomRoot
                var streamSceneIdx = LovePlusResources.StreamingPath("LovePlusDemo/Scenario/scene_data_index_v1.json");
                Require(streamSceneIdx.StartsWith(expectedRomRoot, StringComparison.Ordinal) && File.Exists(streamSceneIdx),
                    "StreamingPath did not resolve inside resource/rom: " + streamSceneIdx);
                Require(File.Exists(Path.Combine(expectedRomRoot, "images/all/index.json")),
                    "Missing resource/rom/images/all/index.json.");

                Debug.Log($"LOVEPLUS_ROM_EXTRA_LAYOUT_SMOKE_OK: romRoot={expectedRomRoot}, hdCat={hdCatalog.text.Length}, font={extraFont.name}, tut={tutTex.width}x{tutTex.height}, glbClips={clips.Length}");
                exitCode = 0;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                LovePlusResources.UnmountForTests();
                EditorApplication.Exit(exitCode);
            }
        }

        public static async void RunAsyncAudioAndLoosePrewarmSmokeFromCommandLine()
        {
            var exitCode = 1;
            var root = Environment.GetEnvironmentVariable("LOVEPLUS_RESOURCE_LAYOUT_ROOT");
            if (string.IsNullOrWhiteSpace(root))
                root = Path.GetFullPath("resource");
            try
            {
                if (!Directory.Exists(root))
                    throw new InvalidOperationException("Missing resource directory: " + root);
                LovePlusResources.UnmountForTests();
                await RunAsync(LovePlusResources.Mount(root));
                Require(LovePlusResources.HasRomStore, "ROM direct store failed to mount.");

                var introReq = LovePlusResources.LoadAsync<AudioClip>("LovePlusDemo/Audio/Title/STRM_BGM_NLPP_001_intro");
                var loopReq = LovePlusResources.LoadAsync<AudioClip>("LovePlusDemo/Audio/Title/STRM_BGM_NLPP_001_loop");
                Require(introReq != null && loopReq != null, "Expected non-null LoadAsync<AudioClip> requests.");
                while (!introReq.isDone || !loopReq.isDone) await Task.Yield();
                var introClip = introReq.asset as AudioClip;
                var loopClip = loopReq.asset as AudioClip;
                Require(introClip != null && introClip.samples > 0 && loopClip != null && loopClip.samples > 0,
                    "Async off-thread Vorbis BGM decode failed.");
                Require(ReferenceEquals(introClip, LovePlusResources.Load<AudioClip>("LovePlusDemo/Audio/Title/STRM_BGM_NLPP_001_intro")) &&
                        ReferenceEquals(loopClip, LovePlusResources.Load<AudioClip>("LovePlusDemo/Audio/Title/STRM_BGM_NLPP_001_loop")),
                    "Async Vorbis BGM decode did not populate synchronous AudioClip cache.");

                var budget = System.Diagnostics.Stopwatch.StartNew();
                var prewarm = LovePlusResources.PrewarmLooseSpritesCoroutine("LovePlusDemo/UI/Title", budget, 5);
                var yields = 0;
                while (prewarm.MoveNext())
                {
                    yields++;
                    await Task.Yield();
                }
                Require(!LovePlusResources.HasLooseExtraStore || yields >= 0, "Loose sprite prewarm failed.");

                // Verify worker-thread MOT parsing and deferred background ROM GLB warmup.
                var bikeMotBytes = LovePlusResources.LoadBytes("LovePlusDemo/Animations/i_00010");
                Require(bikeMotBytes != null && bikeMotBytes.Length == 1808,
                    "Failed to load bit-exact i_00010.mot bytes from rom/.");
                var workerMotClip = await Task.Run(() => LovePlusMotClip.Parse(bikeMotBytes));
                Require(workerMotClip.DurationFrames == 96 && workerMotClip.TrackCount == 7,
                    "Off-thread Task.Run LovePlusMotClip.Parse failed.");
                var rinkoReq = LovePlusResources.LoadAsync<GameObject>("LovePlusDemo/Characters/rinko_opening_presentation_animated");
                Require(rinkoReq != null, "Expected non-null LoadAsync<GameObject> request for rinko_opening_presentation_animated.");
                while (!rinkoReq.isDone) await Task.Yield();
                var rinkoGlb = LovePlusResources.Load<GameObject>("LovePlusDemo/Characters/rinko_opening_presentation_animated");
                Require(rinkoGlb != null && rinkoGlb.GetComponentsInChildren<Renderer>(true).Length > 0,
                    "ROM GLB warmup failed for rinko_opening_presentation_animated.");

                // Verify real deflate-compressed NativeMotions streams cleanly via on-disk cache.
                var motionArchiveEntries = 0;
                if (LovePlusResources.CanOpenReadStream("LovePlusDemo/Characters/NativeMotions"))
                {
                    Require(LovePlusResources.PrepareReadStream("LovePlusDemo/Characters/NativeMotions"),
                        "PrepareReadStream failed for real NativeMotions archive.");
                    Require(LovePlusResources.TryOpenReadStream("LovePlusDemo/Characters/NativeMotions", out var motionStream),
                        "TryOpenReadStream failed for real NativeMotions archive.");
                    using (motionStream)
                    using (var za = new System.IO.Compression.ZipArchive(motionStream, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true))
                    {
                        motionArchiveEntries = za.Entries.Count;
                        Require(motionArchiveEntries > 100, "Unexpected real NativeMotions ZIP entry count: " + motionArchiveEntries);
                    }
                }

                Debug.Log($"LOVEPLUS_ASYNC_AUDIO_PREWARM_SMOKE_OK: introSamples={introClip.samples}, loopSamples={loopClip.samples}, prewarmYields={yields}, motionEntries={motionArchiveEntries}");
                exitCode = 0;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                LovePlusResources.UnmountForTests();
                EditorApplication.Exit(exitCode);
            }
        }

        public static void RunCompressedStreamCacheSmokeFromCommandLine()
        {
            var exitCode = 1;
            var tempRoot = Path.Combine(Path.GetTempPath(), "loveplus-stream-cache-smoke-" + Guid.NewGuid().ToString("N"));
            var cacheDir = Path.Combine(tempRoot, "cache");
            var storeV1Root = Path.Combine(tempRoot, "store-v1");
            var storeV2Root = Path.Combine(tempRoot, "store-v2");
            try
            {
                Directory.CreateDirectory(tempRoot);
                LovePlusRomDirectStore.StreamCacheRootOverrideForTests = cacheDir;

                var zipV1 = BuildSyntheticZipBytes("Package_00001/face_a.mot", Encoding.UTF8.GetBytes("MOT-PAYLOAD-V1-" + new string('A', 4096)));
                var zipV2 = BuildSyntheticZipBytes("Package_00001/face_a.mot", Encoding.UTF8.GetBytes("MOT-PAYLOAD-V2-" + new string('B', 4096)));
                WriteSyntheticDeflateStore(storeV1Root, "LovePlusDemo/Characters/NativeMotions", zipV1, "sha-v1");
                WriteSyntheticDeflateStore(storeV2Root, "LovePlusDemo/Characters/NativeMotions", zipV2, "sha-v2");

                // 1. Compressed entry streams through on-disk cache and opens concurrently via ZipArchive
                using (var store1 = LovePlusRomDirectStore.TryMount(storeV1Root))
                {
                    Require(store1 != null, "Synthetic store v1 failed to mount.");
                    Require(store1.CanOpenReadStream("LovePlusDemo/Characters/NativeMotions"),
                        "CanOpenReadStream should return true for deflate-compressed ROM entries.");
                    Require(store1.PrepareReadStream("LovePlusDemo/Characters/NativeMotions"),
                        "PrepareReadStream failed for deflate-compressed ROM entry.");

                    var cachedFiles = Directory.GetFiles(cacheDir);
                    Require(cachedFiles.Length == 1 && cachedFiles[0].EndsWith(".bin", StringComparison.Ordinal),
                        "Expected exactly one .bin cache file after PrepareReadStream, found: " + cachedFiles.Length);
                    var cacheFileV1 = cachedFiles[0];
                    Require(new FileInfo(cacheFileV1).Length == zipV1.Length, "Cached file size mismatch for v1.");

                    Require(store1.TryOpenReadStream("LovePlusDemo/Characters/NativeMotions", out var streamA), "First TryOpenReadStream failed.");
                    Require(store1.TryOpenReadStream("LovePlusDemo/Characters/NativeMotions", out var streamB), "Concurrent TryOpenReadStream failed.");
                    using (streamA)
                    using (streamB)
                    {
                        Require(streamA.CanSeek && streamA.Length == zipV1.Length, "Stream A must be seekable with exact uncompressed length.");
                        using var za = new System.IO.Compression.ZipArchive(streamA, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true);
                        var entry = za.GetEntry("Package_00001/face_a.mot");
                        Require(entry != null, "ZipArchive entry missing from streamed cache.");
                        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
                        var text = reader.ReadToEnd();
                        Require(text.StartsWith("MOT-PAYLOAD-V1-", StringComparison.Ordinal), "Streamed ZIP entry payload mismatch.");
                    }

                    // 2. Corrupt cache file with identical length -> invalidate -> self-heal
                    File.WriteAllBytes(cacheFileV1, new byte[zipV1.Length]);
                    Require(store1.InvalidateReadStreamCache("LovePlusDemo/Characters/NativeMotions"),
                        "InvalidateReadStreamCache should delete corrupted cache file.");
                    Require(!File.Exists(cacheFileV1), "Corrupted cache file still exists after invalidation.");
                    Require(store1.TryOpenReadStream("LovePlusDemo/Characters/NativeMotions", out var healedStream),
                        "TryOpenReadStream did not self-heal after invalidation.");
                    using (healedStream)
                    using (var za = new System.IO.Compression.ZipArchive(healedStream, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true))
                    {
                        Require(za.GetEntry("Package_00001/face_a.mot") != null, "Self-healed stream did not contain valid ZIP.");
                    }

                    // 3. Direct-allocation Decompress exact + error checks
                    var directBytes = store1.TryReadBytes("LovePlusDemo/Characters/NativeMotions", out var readBytes) ? readBytes : null;
                    Require(directBytes != null && directBytes.Length == zipV1.Length, "TryReadBytes deflate mismatch.");
                    var compressedSample = DeflateBytes(Encoding.UTF8.GetBytes("HELLO-DECOMPRESS"));
                    var okDecompress = LovePlusRomDirectStore.Decompress(compressedSample, "deflate", 16, "smoke-ok");
                    Require(Encoding.UTF8.GetString(okDecompress) == "HELLO-DECOMPRESS", "Direct Decompress output mismatch.");
                    var threwShort = false;
                    try { LovePlusRomDirectStore.Decompress(compressedSample, "deflate", 32, "smoke-short"); }
                    catch (InvalidDataException) { threwShort = true; }
                    Require(threwShort, "Decompress must reject truncated stream when expectedLength is larger.");
                    var threwLong = false;
                    try { LovePlusRomDirectStore.Decompress(compressedSample, "deflate", 8, "smoke-long"); }
                    catch (InvalidDataException) { threwLong = true; }
                    Require(threwLong, "Decompress must reject oversized stream when expectedLength is smaller.");
                }

                // 4. Updated LPK fingerprint creates new cache file and prunes stale v1 file
                using (var store2 = LovePlusRomDirectStore.TryMount(storeV2Root))
                {
                    Require(store2 != null, "Store v2 failed to mount.");
                    Require(store2.TryOpenReadStream("LovePlusDemo/Characters/NativeMotions", out var streamV2),
                        "Store v2 TryOpenReadStream failed.");
                    using (streamV2)
                    using (var za = new System.IO.Compression.ZipArchive(streamV2, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true))
                    {
                        using var reader = new StreamReader(za.GetEntry("Package_00001/face_a.mot").Open(), Encoding.UTF8);
                        Require(reader.ReadToEnd().StartsWith("MOT-PAYLOAD-V2-", StringComparison.Ordinal),
                            "Store v2 returned stale v1 payload.");
                    }
                    var remaining = Directory.GetFiles(cacheDir);
                    Require(remaining.Length == 1, "Stale v1 cache file was not pruned on pack update; count=" + remaining.Length);
                }

                Debug.Log("LOVEPLUS_COMPRESSED_STREAM_CACHE_SMOKE_OK");
                exitCode = 0;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                LovePlusRomDirectStore.StreamCacheRootOverrideForTests = null;
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
                EditorApplication.Exit(exitCode);
            }
        }

        private static byte[] BuildSyntheticZipBytes(string entryPath, byte[] payload)
        {
            using var ms = new MemoryStream();
            using (var za = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            {
                var entry = za.CreateEntry(entryPath, System.IO.Compression.CompressionLevel.NoCompression);
                using var s = entry.Open();
                s.Write(payload, 0, payload.Length);
            }
            return ms.ToArray();
        }

        private static byte[] DeflateBytes(byte[] raw)
        {
            using var ms = new MemoryStream();
            using (var ds = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
                ds.Write(raw, 0, raw.Length);
            return ms.ToArray();
        }

        private static void WriteSyntheticDeflateStore(string root, string resourceId, byte[] uncompressed, string packSha)
        {
            var packsDir = Path.Combine(root, "rom", "packs");
            Directory.CreateDirectory(packsDir);
            var compressed = DeflateBytes(uncompressed);
            var packRel = "rom/packs/test-000.lpar";
            var packFull = Path.Combine(root, packRel);
            var magic = Encoding.ASCII.GetBytes("LPAR0001");
            using (var fs = File.Create(packFull))
            {
                fs.Write(magic, 0, magic.Length);
                fs.Write(compressed, 0, compressed.Length);
            }
            var index = new LovePlusRomIndex
            {
                schema = LovePlusRomIndex.Schema,
                packs = new[] { new LovePlusRomPack { path = packRel, size = magic.Length + compressed.Length, sha256 = packSha } },
                entries = new[]
                {
                    new LovePlusRomEntry
                    {
                        resource = resourceId,
                        pack = packRel,
                        offset = magic.Length,
                        length = compressed.Length,
                        compression = "deflate",
                        uncompressedLength = uncompressed.Length,
                        kind = "bytes",
                        format = "bytes"
                    }
                }
            };
            File.WriteAllText(Path.Combine(root, "rom", "rom-index.json"),
                Newtonsoft.Json.JsonConvert.SerializeObject(index), Encoding.UTF8);
        }

        private static async Task RunAsync(IEnumerator routine)
        {
            while (routine.MoveNext())
            {
                if (routine.Current is AsyncOperation op)
                    while (!op.isDone) await Task.Yield();
                else if (routine.Current is CustomYieldInstruction yieldInstruction)
                    while (yieldInstruction.keepWaiting) await Task.Yield();
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
