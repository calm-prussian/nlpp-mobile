using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.Networking;

namespace LovePlus.Scenario
{
    public enum LovePlusAudioDebugPlaybackState
    {
        Idle,
        Loading,
        Playing,
        Paused,
        Unavailable,
        DecodeFailure
    }

    [Serializable]
    public sealed class LovePlusAudioDebugLogEntry
    {
        public string timestamp_utc;
        public string event_name;
        public string item_key;
        public string item_name;
        public string bus;
        public string detail;
    }

    [DisallowMultipleComponent]
    public sealed class LovePlusAudioDebugPlayback : MonoBehaviour
    {
        private sealed class LoadedAsset
        {
            public LovePlusAudioLayerData Layer;
            public LovePlusAudioAssetData Asset;
            public AudioClip Clip;
        }

        private LovePlusAudioContentLibrary library;
        private LovePlusAudioCatalogItem currentItem;
        private readonly List<AudioSource> sources = new List<AudioSource>();
        private readonly List<AudioClip> clips = new List<AudioClip>();
        private readonly Dictionary<AudioSource, float> sourceGains =
            new Dictionary<AudioSource, float>();
        private readonly HashSet<AudioSource> loopSources = new HashSet<AudioSource>();
        private readonly List<LovePlusAudioDebugLogEntry> logs =
            new List<LovePlusAudioDebugLogEntry>();
        private int generation;
        private int variantCursor;
        private float volume = 1f;
        private bool loopEnabled = true;
        private double introDuration;
        private double loopDuration;
        private double totalDuration;
        private double positionSeconds;

        public event Action StateChanged;
        public event Action<LovePlusAudioDebugLogEntry> LogAdded;

        public LovePlusAudioDebugPlaybackState State { get; private set; } =
            LovePlusAudioDebugPlaybackState.Idle;
        public LovePlusAudioCatalogItem CurrentItem => currentItem;
        public IReadOnlyList<LovePlusAudioDebugLogEntry> Logs => logs;
        public int ActiveSourceCount => sources.Count;
        public int Generation => generation;
        public int SelectedVariant { get; private set; } = -1;
        public float Volume => volume;
        public bool LoopEnabled => loopEnabled;
        public double PositionSeconds => positionSeconds;
        public double IntroDuration => introDuration;
        public double LoopDuration => loopDuration;
        public double TotalDuration => totalDuration;
        public string Phase
        {
            get
            {
                if (State == LovePlusAudioDebugPlaybackState.Loading) return "LOADING";
                if (State == LovePlusAudioDebugPlaybackState.Paused) return "PAUSED";
                if (State == LovePlusAudioDebugPlaybackState.Unavailable) return "UNAVAILABLE";
                if (State == LovePlusAudioDebugPlaybackState.DecodeFailure) return "DECODE FAILURE";
                if (State == LovePlusAudioDebugPlaybackState.Idle) return "IDLE";
                return introDuration > 0 && positionSeconds < introDuration ? "INTRO" :
                    loopDuration > 0 ? "LOOP" : "ONE SHOT";
            }
        }
        public float ProgressNormalized
        {
            get
            {
                if (introDuration > 0 && positionSeconds < introDuration)
                {
                    return Mathf.Clamp01((float)(positionSeconds / introDuration));
                }
                if (loopDuration > 0)
                {
                    var loopPosition = Math.Max(0, positionSeconds - introDuration);
                    if (loopEnabled)
                    {
                        loopPosition %= loopDuration;
                    }
                    return Mathf.Clamp01((float)(loopPosition / loopDuration));
                }
                return totalDuration <= 0
                    ? 0f
                    : Mathf.Clamp01((float)(positionSeconds / totalDuration));
            }
        }

        public void Initialize(LovePlusAudioContentLibrary contentLibrary)
        {
            StopInternal("reinitialize", false);
            library = contentLibrary ?? throw new ArgumentNullException(nameof(contentLibrary));
            variantCursor = 0;
            StateChanged?.Invoke();
        }

        public void Play(LovePlusAudioCatalogItem item)
        {
            if (library == null)
            {
                throw new InvalidOperationException("Audio debug playback is not initialized.");
            }
            StopInternal("switch", true);
            currentItem = item ?? throw new ArgumentNullException(nameof(item));
            positionSeconds = 0;
            introDuration = 0;
            loopDuration = 0;
            totalDuration = item.DurationSeconds;
            SelectedVariant = -1;
            if (item.ResourceStatus != LovePlusAudioResourceStatus.Available)
            {
                State = LovePlusAudioDebugPlaybackState.Unavailable;
                AddLog("unavailable", item.ResourceDetail);
                StateChanged?.Invoke();
                return;
            }
            State = LovePlusAudioDebugPlaybackState.Loading;
            var requestGeneration = generation;
            StateChanged?.Invoke();
            StartCoroutine(LoadAndSchedule(item, requestGeneration));
        }

        public void Pause()
        {
            if (State != LovePlusAudioDebugPlaybackState.Playing)
            {
                return;
            }
            foreach (var source in sources)
            {
                if (source != null) source.Pause();
            }
            State = LovePlusAudioDebugPlaybackState.Paused;
            AddLog("paused", Phase);
            StateChanged?.Invoke();
        }

        public void Resume()
        {
            if (State != LovePlusAudioDebugPlaybackState.Paused)
            {
                return;
            }
            foreach (var source in sources)
            {
                if (source != null) source.UnPause();
            }
            State = LovePlusAudioDebugPlaybackState.Playing;
            AddLog("resumed", Phase);
            StateChanged?.Invoke();
        }

        public void Stop(string reason = "user") => StopInternal(reason, true);

        public void SetVolume(float value)
        {
            volume = Mathf.Clamp01(value);
            foreach (var pair in sourceGains.ToArray())
            {
                if (pair.Key != null)
                {
                    pair.Key.volume = volume * pair.Value;
                }
            }
            StateChanged?.Invoke();
        }

        public void SetLoop(bool enabled)
        {
            loopEnabled = enabled;
            foreach (var source in loopSources)
            {
                if (source != null) source.loop = enabled;
            }
            StateChanged?.Invoke();
        }

        private IEnumerator LoadAndSchedule(LovePlusAudioCatalogItem item, int requestGeneration)
        {
            if (item.Voice != null)
            {
                var file = library.ResolveVoiceFile(item.Voice);
                yield return LoadVoice(item, file, requestGeneration);
                yield break;
            }

            var layers = library.PlaybackLayersFor(item, variantCursor++, out var selectedVariant);
            SelectedVariant = selectedVariant;
            if (layers.Length == 0)
            {
                FailUnavailable(requestGeneration, "playback_contract_has_no_portable_layers");
                yield break;
            }

            var loaded = new List<LoadedAsset>();
            foreach (var layer in layers)
            {
                foreach (var asset in layer.assets)
                {
                    var inspection = library.Inspect(asset);
                    if (inspection.Status != LovePlusAudioResourceStatus.Available ||
                        string.IsNullOrWhiteSpace(inspection.FullPath))
                    {
                        DestroyLoaded(loaded);
                        FailUnavailable(requestGeneration,
                            $"resource_{inspection.Status.ToString().ToLowerInvariant()}:{asset.path}");
                        yield break;
                    }
                    AudioClip clip = null;
                    string requestError = null;
                    using (var request = UnityWebRequestMultimedia.GetAudioClip(
                               new Uri(inspection.FullPath).AbsoluteUri, AudioType.OGGVORBIS))
                    {
                        ((DownloadHandlerAudioClip)request.downloadHandler).streamAudio = false;
                        yield return request.SendWebRequest();
                        if (request.result != UnityWebRequest.Result.Success)
                        {
                            requestError = request.error;
                        }
                        else
                        {
                            clip = DownloadHandlerAudioClip.GetContent(request);
                        }
                    }
                    if (requestGeneration != generation)
                    {
                        if (clip != null) Destroy(clip);
                        DestroyLoaded(loaded);
                        yield break;
                    }
                    if (clip == null)
                    {
                        DestroyLoaded(loaded);
                        FailDecode(requestGeneration,
                            $"{asset.path}:{requestError ?? "decoder_returned_null"}");
                        yield break;
                    }
                    loaded.Add(new LoadedAsset { Layer = layer, Asset = asset, Clip = clip });
                }
            }
            if (requestGeneration != generation)
            {
                DestroyLoaded(loaded);
                yield break;
            }
            ScheduleArchive(item, layers, loaded);
        }

        private IEnumerator LoadVoice(
            LovePlusAudioCatalogItem item,
            LovePlusContentFileResult file,
            int requestGeneration)
        {
            if (file == null || file.Status != LovePlusContentFileStatus.Available)
            {
                FailUnavailable(requestGeneration, "scene_voice_resource_missing_or_corrupt");
                yield break;
            }
            AudioClip clip = null;
            string requestError = null;
            using (var request = UnityWebRequestMultimedia.GetAudioClip(
                       new Uri(file.FullPath).AbsoluteUri, AudioType.WAV))
            {
                ((DownloadHandlerAudioClip)request.downloadHandler).streamAudio = false;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    requestError = request.error;
                }
                else
                {
                    clip = DownloadHandlerAudioClip.GetContent(request);
                }
            }
            if (requestGeneration != generation)
            {
                if (clip != null) Destroy(clip);
                yield break;
            }
            if (clip == null)
            {
                FailDecode(requestGeneration,
                    $"{item.Voice.path}:{requestError ?? "decoder_returned_null"}");
                yield break;
            }
            clips.Add(clip);
            totalDuration = clip.length;
            var source = CreateSource(clip, false, 1f);
            source.Play();
            State = LovePlusAudioDebugPlaybackState.Playing;
            AddLog("started", $"scene={item.Voice.scene_id}; duration={clip.length:F3}s");
            StateChanged?.Invoke();
        }

        private void ScheduleArchive(
            LovePlusAudioCatalogItem item,
            LovePlusAudioLayerData[] layers,
            List<LoadedAsset> loaded)
        {
            clips.AddRange(loaded.Select(value => value.Clip));
            var startDsp = AudioSettings.dspTime + 0.08;
            introDuration = 0;
            loopDuration = 0;
            totalDuration = 0;
            foreach (var layer in layers)
            {
                var layerAssets = loaded.Where(value => ReferenceEquals(value.Layer, layer)).ToArray();
                var oneShot = layerAssets.FirstOrDefault(value => value.Asset.role == "one_shot");
                if (oneShot != null)
                {
                    var source = CreateSource(oneShot.Clip, false, item.Entry.ArchiveGain);
                    source.PlayScheduled(startDsp);
                    totalDuration = Math.Max(totalDuration, oneShot.Clip.length);
                    continue;
                }
                var intro = layerAssets.FirstOrDefault(value => value.Asset.role == "intro");
                var loop = layerAssets.FirstOrDefault(value => value.Asset.role == "loop");
                if (loop == null)
                {
                    FailUnavailable(generation, $"layer_{layer.layer_index}_has_no_loop_asset");
                    return;
                }
                var loopStart = startDsp;
                if (intro != null)
                {
                    var introSource = CreateSource(intro.Clip, false, item.Entry.ArchiveGain);
                    introSource.PlayScheduled(startDsp);
                    loopStart += intro.Clip.length;
                    introDuration = Math.Max(introDuration, intro.Clip.length);
                }
                var loopSource = CreateSource(loop.Clip, loopEnabled, item.Entry.ArchiveGain);
                loopSources.Add(loopSource);
                loopSource.PlayScheduled(loopStart);
                loopDuration = Math.Max(loopDuration, loop.Clip.length);
                totalDuration = Math.Max(totalDuration,
                    (intro?.Clip.length ?? 0) + loop.Clip.length);
            }
            State = LovePlusAudioDebugPlaybackState.Playing;
            var variant = SelectedVariant < 0 ? "fixed" : "variant=" + SelectedVariant;
            AddLog("started",
                $"{variant}; layers={layers.Length}; loop={loopEnabled}; gain={item.Entry.ArchiveGain:F3}");
            StateChanged?.Invoke();
        }

        private AudioSource CreateSource(AudioClip clip, bool loop, float baseGain)
        {
            var child = new GameObject("M5 Audio Source");
            child.transform.SetParent(transform, false);
            var source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = clip;
            source.loop = loop;
            source.volume = volume * baseGain;
            sources.Add(source);
            sourceGains[source] = baseGain;
            return source;
        }

        private void Update()
        {
            if (State != LovePlusAudioDebugPlaybackState.Playing)
            {
                return;
            }
            positionSeconds += Time.unscaledDeltaTime;
            if (loopSources.Count > 0 && introDuration > 0 &&
                positionSeconds >= introDuration + 0.15)
            {
                CleanupFinishedIntroSources();
            }
            if ((!loopEnabled || loopSources.Count == 0) && totalDuration > 0 &&
                positionSeconds >= totalDuration + 0.15)
            {
                StopInternal("completed", true);
                return;
            }
            StateChanged?.Invoke();
        }

        private void CleanupFinishedIntroSources()
        {
            for (var index = sources.Count - 1; index >= 0; index--)
            {
                var source = sources[index];
                if (source == null || loopSources.Contains(source) || source.isPlaying)
                {
                    continue;
                }
                sources.RemoveAt(index);
                sourceGains.Remove(source);
                Destroy(source.gameObject);
            }
        }

        private void FailUnavailable(int requestGeneration, string detail)
        {
            if (requestGeneration != generation) return;
            ClearSourcesAndClips();
            State = LovePlusAudioDebugPlaybackState.Unavailable;
            AddLog("unavailable", detail);
            StateChanged?.Invoke();
        }

        private void FailDecode(int requestGeneration, string detail)
        {
            if (requestGeneration != generation) return;
            ClearSourcesAndClips();
            State = LovePlusAudioDebugPlaybackState.DecodeFailure;
            AddLog("decode_failure", detail);
            StateChanged?.Invoke();
        }

        private void StopInternal(string reason, bool writeLog)
        {
            var previous = State;
            var previousItem = currentItem;
            generation++;
            ClearSourcesAndClips();
            State = LovePlusAudioDebugPlaybackState.Idle;
            positionSeconds = 0;
            introDuration = 0;
            loopDuration = 0;
            totalDuration = 0;
            SelectedVariant = -1;
            if (writeLog && previousItem != null && previous != LovePlusAudioDebugPlaybackState.Idle)
            {
                currentItem = previousItem;
                AddLog("stopped", $"reason={reason}; previous={previous}");
            }
            currentItem = null;
            StateChanged?.Invoke();
        }

        private void ClearSourcesAndClips()
        {
            foreach (var source in sources)
            {
                if (source == null) continue;
                source.Stop();
                Destroy(source.gameObject);
            }
            sources.Clear();
            sourceGains.Clear();
            loopSources.Clear();
            foreach (var clip in clips)
            {
                if (clip != null) Destroy(clip);
            }
            clips.Clear();
        }

        private static void DestroyLoaded(IEnumerable<LoadedAsset> loaded)
        {
            foreach (var value in loaded)
            {
                if (value.Clip != null) Destroy(value.Clip);
            }
        }

        private void AddLog(string eventName, string detail)
        {
            var record = new LovePlusAudioDebugLogEntry
            {
                timestamp_utc = DateTime.UtcNow.ToString("O"),
                event_name = eventName,
                item_key = currentItem?.Key,
                item_name = currentItem?.Name,
                bus = currentItem?.Bus,
                detail = detail
            };
            logs.Add(record);
            if (logs.Count > 200) logs.RemoveAt(0);
            LogAdded?.Invoke(record);
            Debug.Log($"LOVEPLUS_AUDIO_DEBUG: event={eventName}, item={record.item_name}, {detail}");
        }

        private void OnDisable() => StopInternal("page_disabled", true);

        private void OnApplicationPause(bool paused)
        {
            if (paused) StopInternal("application_paused", true);
        }

        private void OnDestroy() => StopInternal("destroyed", false);
    }
}
