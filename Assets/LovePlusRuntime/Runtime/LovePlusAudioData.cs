using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusAudioDocument
    {
        public const string Schema = "loveplus-unity-audio-v1";

        public string schema;
        public int selector_count;
        public Dictionary<string, string> archive_codes = new Dictionary<string, string>();
        public Dictionary<string, int> status_counts = new Dictionary<string, int>();
        public LovePlusRandomAudioFidelityData random_variant_fidelity;
        public LovePlusDynamicAudioSelectorData[] dynamic_selectors =
            Array.Empty<LovePlusDynamicAudioSelectorData>();
        public LovePlusGirlBgmData girl_bgm;
        public LovePlusSpotBgmData spot_bgm;
        public LovePlusAudioEntryData[] entries = Array.Empty<LovePlusAudioEntryData>();
        public LovePlusAudioRuntimeContractData runtime_contract;

        [JsonIgnore] private Dictionary<uint, LovePlusAudioEntryData> entriesBySelector;
        [JsonIgnore] private LovePlusSpotBgmResolver spotBgmResolver;

        public static LovePlusAudioDocument FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ArgumentException("LovePlus audio JSON is empty.", nameof(json));
            }

            LovePlusAudioDocument document;
            try
            {
                document = JsonConvert.DeserializeObject<LovePlusAudioDocument>(json);
            }
            catch (JsonException exception)
            {
                throw new FormatException("LovePlus audio JSON is malformed.", exception);
            }
            if (document == null || document.schema != Schema)
            {
                throw new FormatException(
                    $"Unsupported LovePlus audio schema: {document?.schema ?? "<missing>"}.");
            }
            document.ValidateAndIndex();
            return document;
        }

        public bool TryGet(uint selector, out LovePlusAudioEntryData entry)
        {
            EnsureIndexed();
            return entriesBySelector.TryGetValue(selector, out entry);
        }

        public bool TryResolveDynamic(
            uint selector,
            uint girlSelector,
            out LovePlusAudioEntryData entry)
        {
            EnsureIndexed();
            entry = null;
            foreach (var dynamicSelector in dynamic_selectors)
            {
                if (dynamicSelector.selector != selector)
                {
                    continue;
                }
                foreach (var girl in dynamicSelector.by_girl)
                {
                    if (girl.girl_selector == girlSelector)
                    {
                        return entriesBySelector.TryGetValue(girl.audio.selector, out entry);
                    }
                }
                return false;
            }
            return false;
        }

        public bool TryResolveGirlBgm(
            uint girlSelector,
            int? originalRelationshipState,
            bool useRelationshipState,
            out LovePlusAudioEntryData entry)
        {
            EnsureIndexed();
            entry = null;
            if (girl_bgm?.girls == null)
            {
                return false;
            }
            foreach (var girl in girl_bgm.girls)
            {
                if (girl.girl_selector != girlSelector)
                {
                    continue;
                }
                var reference = girl.default_audio;
                if (useRelationshipState && originalRelationshipState.HasValue)
                {
                    foreach (var state in girl.active_relationship_states)
                    {
                        if (state.original_state == originalRelationshipState.Value)
                        {
                            reference = state.audio;
                            break;
                        }
                    }
                }
                return reference != null &&
                    entriesBySelector.TryGetValue(reference.selector, out entry);
            }
            return false;
        }

        public bool TryResolveSpotBgm(
            LovePlusSpotBgmContext context,
            out LovePlusSpotBgmResolution resolution)
        {
            EnsureIndexed();
            if (spotBgmResolver == null)
            {
                spotBgmResolver = new LovePlusSpotBgmResolver(this, spot_bgm);
            }
            return spotBgmResolver.TryResolve(context, out resolution);
        }

        internal bool ResolveNativeSpotBgm(LovePlusSpotBgmContext context,
            Action<uint?, bool> applyBgm, out LovePlusSpotBgmResolution resolution)
        {
            EnsureIndexed();
            spotBgmResolver ??= new LovePlusSpotBgmResolver(this, spot_bgm);
            return spotBgmResolver.TryResolve(context, out resolution, applyBgm);
        }

        public bool TryCreateCurrentSpotScheduleContext(
            int rawSpotId,
            out LovePlusSpotScheduleContext context)
        {
            EnsureIndexed();
            if (!spot_bgm.TryNormalizeAndFind(
                    rawSpotId, out var resolverSpotId, out _))
            {
                context = null;
                return false;
            }
            context = spot_bgm.ScheduleContextForCurrentSpot(resolverSpotId);
            return true;
        }

        private void EnsureIndexed()
        {
            if (entriesBySelector == null)
            {
                ValidateAndIndex();
            }
        }

        private void ValidateAndIndex()
        {
            if (selector_count != 1774 || entries == null || entries.Length != selector_count ||
                dynamic_selectors == null || dynamic_selectors.Length != 2 ||
                girl_bgm == null || girl_bgm.girls == null || girl_bgm.girls.Length != 3 ||
                archive_codes == null || archive_codes.Count != 2 ||
                !archive_codes.TryGetValue("1", out var mainArchive) || mainArchive != "LP2_CTR" ||
                !archive_codes.TryGetValue("65", out var dlcArchive) ||
                dlcArchive != "LP2_CTR_DLC_SE_001" ||
                status_counts == null ||
                !status_counts.TryGetValue("rendered", out var renderedCount) || renderedCount != 1572 ||
                !status_counts.TryGetValue("intentional_silence", out var silenceCount) || silenceCount != 34 ||
                !status_counts.TryGetValue("portable_random_sample_scheduler", out var sampleCount) ||
                sampleCount != 34 ||
                !status_counts.TryGetValue(
                    "portable_random_loop_sample_scheduler", out var loopSampleCount) ||
                loopSampleCount != 132 ||
                !status_counts.TryGetValue("missing_soundfont_preset", out var missingCount) || missingCount != 2)
            {
                throw new FormatException(
                    "LovePlus audio data does not match the verified 1774-selector archive layout.");
            }

            entriesBySelector = new Dictionary<uint, LovePlusAudioEntryData>(entries.Length);
            foreach (var entry in entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.name) ||
                    entry.selector != ((entry.archive_code << 24) | entry.sound_index_zero_based) ||
                    entry.archive_volume > byte.MaxValue ||
                    (entry.archive_code != 1 && entry.archive_code != 65) ||
                    (entry.source_kind != "bcstm" && entry.source_kind != "bcseq") ||
                    !IsKnownStatus(entry.playback_status) || entry.layers == null ||
                    entry.variants == null || entry.bcseq_global_writes == null)
                {
                    throw new FormatException("LovePlus audio selector row is malformed.");
                }
                if (entry.playback_status == "rendered")
                {
                    if (entry.layers.Length == 0)
                    {
                        throw new FormatException($"Rendered audio {entry.name} has no layers.");
                    }
                    ValidateLayers(entry.name, entry.layers);
                    if (entry.variants.Length != 0)
                    {
                        throw new FormatException($"Rendered audio {entry.name} unexpectedly has variants.");
                    }
                }
                else if (entry.playback_status == "bounded_random_variants" ||
                         entry.playback_status == "portable_random_sample_scheduler" ||
                         entry.playback_status == "portable_random_loop_sample_scheduler")
                {
                    if (entry.layers.Length != 0 || entry.variants.Length != 4)
                    {
                        throw new FormatException(
                            $"Random audio {entry.name} does not contain exactly four variants.");
                    }
                    var seeds = new HashSet<ulong>();
                    foreach (var variant in entry.variants)
                    {
                        if (variant == null || !seeds.Add(variant.seed))
                        {
                            throw new FormatException($"Random audio {entry.name} repeats a seed.");
                        }
                        ValidateLayers(entry.name, variant.layers);
                    }
                }
                else if (entry.layers.Length != 0 || entry.variants.Length != 0)
                {
                    throw new FormatException(
                        $"Non-rendered audio {entry.name} unexpectedly contains portable layers.");
                }
                var globalVariables = new HashSet<int>();
                foreach (var write in entry.bcseq_global_writes)
                {
                    if (write == null || write.variable < 16 || write.variable >= 32 ||
                        write.value < short.MinValue || write.value > short.MaxValue ||
                        !globalVariables.Add(write.variable))
                    {
                        throw new FormatException(
                            $"BCSEQ global-variable writes for {entry.name} are malformed.");
                    }
                }
                if (entry.bcseq_global_writes.Length != 0 &&
                    entry.playback_status != "intentional_silence")
                {
                    throw new FormatException(
                        $"Audible audio {entry.name} unexpectedly publishes state-only writes.");
                }
                if (!entriesBySelector.TryAdd(entry.selector, entry))
                {
                    throw new FormatException($"LovePlus audio selector {entry.selector} is duplicated.");
                }
            }
            if (entries.Count(entry => entry.bcseq_global_writes.Length != 0) != 7 ||
                entries.Sum(entry => entry.bcseq_global_writes.Length) != 8)
            {
                throw new FormatException(
                    "LovePlus audio data lost the seven silent BCSEQ state controls.");
            }
            ValidateDynamicBgm();
            if (spot_bgm == null)
            {
                throw new FormatException("LovePlus audio data has no sdBgmSpot resolver.");
            }
            spot_bgm.ValidateAndIndex(selector => entriesBySelector.ContainsKey(selector));
            spotBgmResolver = null;
        }

        private void ValidateDynamicBgm()
        {
            var expectedDynamic = new Dictionary<uint, uint[]>
            {
                { 1000, new uint[] { 0x0100021A, 0x0100021B, 0x0100021C } },
                { 1001, new uint[] { 0x010001F4, 0x010001FA, 0x01000200 } },
            };
            var seen = new HashSet<uint>();
            foreach (var dynamicSelector in dynamic_selectors)
            {
                if (dynamicSelector == null ||
                    !expectedDynamic.TryGetValue(dynamicSelector.selector, out var expected) ||
                    !seen.Add(dynamicSelector.selector) ||
                    dynamicSelector.by_girl == null || dynamicSelector.by_girl.Length != 3)
                {
                    throw new FormatException("LovePlus dynamic BGM selector table is malformed.");
                }
                for (var girl = 0; girl < expected.Length; girl++)
                {
                    var row = dynamicSelector.by_girl[girl];
                    if (row == null || row.girl_selector != girl || row.audio == null ||
                        row.audio.selector != expected[girl])
                    {
                        throw new FormatException(
                            $"LovePlus dynamic BGM selector {dynamicSelector.selector} differs from ARM data.");
                    }
                    ValidateAudioReference(row.audio);
                }
            }
            if (seen.Count != expectedDynamic.Count)
            {
                throw new FormatException("LovePlus dynamic BGM selector table is incomplete.");
            }

            var expectedDefaults = new uint[] { 0x010001EF, 0x010001F5, 0x010001FB };
            var expectedStates = new[]
            {
                new uint[] { 0x010001F2, 0x010001F2, 0x010001F1, 0x010001F3 },
                new uint[] { 0x010001F9, 0x010001F8, 0x010001F7, 0x010001F7 },
                new uint[] { 0x010001FF, 0x010001FE, 0x010001FD, 0x010001FD },
            };
            for (var girl = 0; girl < girl_bgm.girls.Length; girl++)
            {
                var row = girl_bgm.girls[girl];
                if (row == null || row.girl_selector != girl || row.default_audio == null ||
                    row.default_audio.selector != expectedDefaults[girl] ||
                    row.active_relationship_states == null ||
                    row.active_relationship_states.Length != 4)
                {
                    throw new FormatException("LovePlus sdBgmGirl table is malformed.");
                }
                ValidateAudioReference(row.default_audio);
                for (var state = 0; state < 4; state++)
                {
                    var stateRow = row.active_relationship_states[state];
                    if (stateRow == null || stateRow.original_state != state ||
                        stateRow.audio == null || stateRow.audio.selector != expectedStates[girl][state])
                    {
                        throw new FormatException("LovePlus sdBgmGirl relationship table differs from ARM data.");
                    }
                    ValidateAudioReference(stateRow.audio);
                }
            }
        }

        private void ValidateAudioReference(LovePlusAudioReferenceData reference)
        {
            if (!entriesBySelector.TryGetValue(reference.selector, out var entry) ||
                entry.name != reference.name || entry.playback_status != "rendered")
            {
                throw new FormatException(
                    $"Dynamic BGM reference 0x{reference.selector:X8} is not a rendered SDNM entry.");
            }
        }

        private static bool IsKnownStatus(string value) =>
            value == "rendered" || value == "intentional_silence" ||
            value == "bounded_random_variants" ||
            value == "portable_random_sample_scheduler" ||
            value == "portable_random_loop_sample_scheduler" ||
            value == "missing_soundfont_preset";

        private static void ValidateLayers(string name, LovePlusAudioLayerData[] layers)
        {
            if (layers == null || layers.Length == 0)
            {
                throw new FormatException($"Rendered audio {name} has no layers.");
            }
            foreach (var layer in layers)
            {
                if (layer == null || layer.assets == null || layer.assets.Length == 0)
                {
                    throw new FormatException($"Rendered audio {name} has an empty layer.");
                }
                if (layer.loop_source != null &&
                    layer.loop_source != "bcseq_control_flow" &&
                    layer.loop_source != "sf2_sample")
                {
                    throw new FormatException(
                        $"Rendered audio {name} has an unknown loop source.");
                }
                var oneShot = 0;
                var intro = 0;
                var loop = 0;
                foreach (var asset in layer.assets)
                {
                    if (asset == null || string.IsNullOrWhiteSpace(asset.path) ||
                        asset.bytes <= 0 || string.IsNullOrWhiteSpace(asset.sha256) ||
                        asset.duration_seconds <= 0)
                    {
                        throw new FormatException($"Rendered audio {name} has an invalid asset.");
                    }
                    oneShot += asset.role == "one_shot" ? 1 : 0;
                    intro += asset.role == "intro" ? 1 : 0;
                    loop += asset.role == "loop" ? 1 : 0;
                }
                if (!((oneShot == 1 && intro == 0 && loop == 0) ||
                      (oneShot == 0 && intro <= 1 && loop == 1)))
                {
                    throw new FormatException(
                        $"Rendered audio {name} layer roles are not one-shot or intro/loop.");
                }
                if (layer.loop_source != null && loop != 1)
                {
                    throw new FormatException(
                        $"Rendered audio {name} marks a loop source without one loop asset.");
                }
            }
        }
    }

    [Serializable]
    public sealed class LovePlusAudioEntryData
    {
        public uint selector;
        public string selector_hex;
        public uint archive_code;
        public uint sound_index_zero_based;
        public uint archive_volume;
        public string name;
        public string semantic_family;
        public Dictionary<string, int> script_usage = new Dictionary<string, int>();
        public string source_kind;
        public string playback_status;
        public int original_channels;
        public int sample_rate;
        public double original_duration_seconds;
        public double? original_loop_start_seconds;
        public int bcseq_entry_offset;
        public int track_count;
        public LovePlusAudioLayerData[] layers = Array.Empty<LovePlusAudioLayerData>();
        public LovePlusAudioVariantData[] variants = Array.Empty<LovePlusAudioVariantData>();
        public LovePlusRandomAudioSourceData random_source;
        public LovePlusBcseqGlobalWriteData[] bcseq_global_writes =
            Array.Empty<LovePlusBcseqGlobalWriteData>();

        [JsonIgnore]
        public float ArchiveGain => archive_volume / 255f;

        public bool UsesPortableRandomSampleScheduler =>
            playback_status == "portable_random_sample_scheduler" ||
            playback_status == "portable_random_loop_sample_scheduler";

        public bool HasBoundedControlFlowLoopLayer()
        {
            if ((playback_status != "bounded_random_variants" &&
                 playback_status != "portable_random_loop_sample_scheduler") ||
                variants == null || variants.Length == 0)
            {
                return false;
            }
            foreach (var layer in variants[0].layers)
            {
                if (CanResampleControlFlowLayer(layer.layer_index))
                {
                    return true;
                }
            }
            return false;
        }

        public bool CanResampleControlFlowLayer(int layerIndex)
        {
            if ((playback_status != "bounded_random_variants" &&
                 playback_status != "portable_random_loop_sample_scheduler") ||
                variants == null || variants.Length != 4)
            {
                return false;
            }
            foreach (var variant in variants)
            {
                LovePlusAudioLayerData match = null;
                foreach (var layer in variant.layers)
                {
                    if (layer.layer_index == layerIndex)
                    {
                        if (match != null)
                        {
                            return false;
                        }
                        match = layer;
                    }
                }
                if (match == null || match.loop_source != "bcseq_control_flow" ||
                    Array.FindAll(match.assets, asset => asset.role == "loop").Length != 1)
                {
                    return false;
                }
            }
            return true;
        }
    }

    [Serializable]
    public sealed class LovePlusBcseqGlobalWriteData
    {
        public int variable;
        public int value;
    }

    [Serializable]
    public sealed class LovePlusAudioVariantData
    {
        public int variant_index;
        public ulong seed;
        public LovePlusAudioLayerData[] layers = Array.Empty<LovePlusAudioLayerData>();
    }

    [Serializable]
    public sealed class LovePlusAudioLayerData
    {
        public int layer_index;
        public string loop_source;
        public LovePlusAudioAssetData[] assets = Array.Empty<LovePlusAudioAssetData>();
    }

    [Serializable]
    public sealed class LovePlusAudioAssetData
    {
        public string role;
        public string path;
        public long bytes;
        public string sha256;
        public double duration_seconds;
    }

    [Serializable]
    public sealed class LovePlusRandomAudioSourceData
    {
        public string bcseq;
        public string bcseq_sha256;
        public string soundfont;
        public string soundfont_sha256;
        public int random_value_count_in_seed_zero_trace;
    }

    [Serializable]
    public sealed class LovePlusDynamicAudioSelectorData
    {
        public uint selector;
        public string name;
        public int observed_sdBgmCall_count;
        public uint table_runtime_address;
        public string table_runtime_address_hex;
        public LovePlusDynamicAudioGirlData[] by_girl = Array.Empty<LovePlusDynamicAudioGirlData>();
    }

    [Serializable]
    public sealed class LovePlusDynamicAudioGirlData
    {
        public uint girl_selector;
        public LovePlusAudioReferenceData audio;
    }

    [Serializable]
    public sealed class LovePlusAudioReferenceData
    {
        public uint selector;
        public string selector_hex;
        public string name;
    }

    [Serializable]
    public sealed class LovePlusGirlBgmData
    {
        public string argument_contract;
        public string selection_rule;
        public bool starts_playback;
        public uint table_runtime_address;
        public string table_runtime_address_hex;
        public LovePlusGirlBgmGirlData[] girls = Array.Empty<LovePlusGirlBgmGirlData>();
    }

    [Serializable]
    public sealed class LovePlusGirlBgmGirlData
    {
        public uint girl_selector;
        [JsonProperty("default")]
        public LovePlusAudioReferenceData default_audio;
        public LovePlusGirlBgmStateData[] active_relationship_states =
            Array.Empty<LovePlusGirlBgmStateData>();
    }

    [Serializable]
    public sealed class LovePlusGirlBgmStateData
    {
        public int original_state;
        public LovePlusAudioReferenceData audio;
    }

    [Serializable]
    public sealed class LovePlusAudioRuntimeContractData
    {
        public string asset_path_base;
        public string one_shot;
        public string loop;
        public string multi_layer;
        public string intentional_silence;
        public string bounded_random_variants;
        public string portable_random_sample_scheduler;
        public string portable_random_loop_sample_scheduler;
        public string missing_soundfont_preset;
        public string dynamic_girl_bgm;
        public string sdBgmGirl;
        public string sdBgmSpot;
    }

    [Serializable]
    public sealed class LovePlusRandomAudioFidelityData
    {
        public string status;
        public int variant_count_per_sound;
        public string selection;
        public string limitation;
        public int portable_sample_scheduler_selector_count;
        public int portable_loop_sample_scheduler_selector_count;
        public int bounded_control_flow_fallback_selector_count;
    }
}
