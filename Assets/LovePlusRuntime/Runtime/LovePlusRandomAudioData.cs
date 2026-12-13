using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusRandomAudioRuntimeDocument
    {
        public const string Schema = "loveplus-random-audio-runtime-contract-v1";

        public string schema;
        public int row_count;
        public int sequence_file_count;
        public int soundfont_count;
        public int command_count;
        public int sample_binding_count;
        public LovePlusRandomAudioRuntimeRow[] rows = Array.Empty<LovePlusRandomAudioRuntimeRow>();
        public LovePlusRandomSequenceData[] sequences = Array.Empty<LovePlusRandomSequenceData>();
        public LovePlusRandomSoundFontData[] soundfonts = Array.Empty<LovePlusRandomSoundFontData>();

        [JsonIgnore] private Dictionary<uint, LovePlusRandomAudioRuntimeRow> rowsBySelector;
        [JsonIgnore] private Dictionary<string, LovePlusRandomSequenceData> sequencesByHash;
        [JsonIgnore] private Dictionary<string, LovePlusRandomSoundFontData> soundfontsByHash;

        public static LovePlusRandomAudioRuntimeDocument FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ArgumentException("LovePlus random audio JSON is empty.", nameof(json));
            }
            LovePlusRandomAudioRuntimeDocument document;
            try
            {
                document = JsonConvert.DeserializeObject<LovePlusRandomAudioRuntimeDocument>(json);
            }
            catch (JsonException exception)
            {
                throw new FormatException("LovePlus random audio JSON is malformed.", exception);
            }
            if (document == null || document.schema != Schema)
            {
                throw new FormatException(
                    $"Unsupported LovePlus random audio schema: {document?.schema ?? "<missing>"}.");
            }
            document.ValidateAndIndex();
            return document;
        }

        public bool TryGet(
            uint selector,
            out LovePlusRandomAudioRuntimeRow row,
            out LovePlusRandomSequenceData sequence,
            out LovePlusRandomSoundFontData soundfont)
        {
            EnsureIndexed();
            sequence = null;
            soundfont = null;
            return rowsBySelector.TryGetValue(selector, out row) &&
                sequencesByHash.TryGetValue(row.bcseq_sha256, out sequence) &&
                soundfontsByHash.TryGetValue(row.soundfont_sha256, out soundfont);
        }

        private void EnsureIndexed()
        {
            if (rowsBySelector == null)
            {
                ValidateAndIndex();
            }
        }

        private void ValidateAndIndex()
        {
            if (row_count != 166 || sequence_file_count != 9 || soundfont_count != 43 ||
                command_count != 5059 || sample_binding_count != 9254 ||
                rows == null || rows.Length != row_count ||
                sequences == null || sequences.Length != sequence_file_count ||
                soundfonts == null || soundfonts.Length != soundfont_count)
            {
                throw new FormatException(
                    "LovePlus random audio data does not match the verified corpus totals.");
            }

            sequencesByHash = new Dictionary<string, LovePlusRandomSequenceData>(
                sequence_file_count, StringComparer.Ordinal);
            var actualCommands = 0;
            foreach (var sequence in sequences)
            {
                if (sequence == null || !IsSha256(sequence.sha256) || sequence.bytes <= 0 ||
                    sequence.payload_bytes <= 0 || sequence.commands == null ||
                    sequence.commands.Length == 0 ||
                    !sequencesByHash.TryAdd(sequence.sha256, sequence))
                {
                    throw new FormatException("LovePlus random BCSEQ table is malformed.");
                }
                var offsets = new HashSet<int>();
                foreach (var command in sequence.commands)
                {
                    if (command == null || command.offset < 0 || command.size <= 0 ||
                        command.arguments == null || command.time_arguments == null ||
                        string.IsNullOrWhiteSpace(command.argument_mode) ||
                        string.IsNullOrWhiteSpace(command.raw_hex) ||
                        !offsets.Add(command.offset))
                    {
                        throw new FormatException("LovePlus random BCSEQ command is malformed.");
                    }
                }
                actualCommands += sequence.commands.Length;
            }
            if (actualCommands != command_count)
            {
                throw new FormatException("LovePlus random BCSEQ command total differs.");
            }

            soundfontsByHash = new Dictionary<string, LovePlusRandomSoundFontData>(
                soundfont_count, StringComparer.Ordinal);
            var actualBindings = 0;
            foreach (var soundfont in soundfonts)
            {
                if (soundfont == null || !IsSha256(soundfont.sha256) ||
                    !IsSha256(soundfont.sample_pcm_sha256) || soundfont.bytes <= 0 ||
                    soundfont.sample_data_offset <= 0 || soundfont.sample_data_bytes <= 0 ||
                    soundfont.sample_data_bytes != soundfont.sample_frame_count * 2L ||
                    string.IsNullOrWhiteSpace(soundfont.source) ||
                    string.IsNullOrWhiteSpace(soundfont.runtime_path) ||
                    !soundfont.runtime_path.StartsWith(
                        "random_source/soundfonts/", StringComparison.Ordinal) ||
                    soundfont.bindings == null || soundfont.bindings.Length == 0 ||
                    !soundfontsByHash.TryAdd(soundfont.sha256, soundfont))
                {
                    throw new FormatException("LovePlus random SoundFont table is malformed.");
                }
                foreach (var binding in soundfont.bindings)
                {
                    if (binding == null || binding.encoded_program < 0 ||
                        binding.key < 0 || binding.key > 127 ||
                        binding.velocity < 0 || binding.velocity > 127 ||
                        binding.samples == null || binding.samples.Length == 0)
                    {
                        throw new FormatException("LovePlus random SoundFont binding is malformed.");
                    }
                    foreach (var sample in binding.samples)
                    {
                        if (sample == null || sample.start_frame < 0 ||
                            sample.end_frame <= sample.start_frame ||
                            sample.end_frame > soundfont.sample_frame_count ||
                            sample.sample_rate <= 0 || sample.playback_ratio <= 0 ||
                            sample.duration_seconds <= 0 ||
                            (sample.loops && !(sample.start_frame <= sample.loop_start_frame &&
                                sample.loop_start_frame < sample.loop_end_frame &&
                                sample.loop_end_frame <= sample.end_frame)))
                        {
                            throw new FormatException(
                                "LovePlus random SoundFont resolved sample is malformed.");
                        }
                    }
                }
                actualBindings += soundfont.bindings.Length;
            }
            if (actualBindings != sample_binding_count)
            {
                throw new FormatException("LovePlus random SoundFont binding total differs.");
            }

            rowsBySelector = new Dictionary<uint, LovePlusRandomAudioRuntimeRow>(row_count);
            foreach (var row in rows)
            {
                if (row == null || string.IsNullOrWhiteSpace(row.name) ||
                    (row.archive != "LP2_CTR" && row.archive != "LP2_CTR_DLC_SE_001") ||
                    row.sound_index_zero_based < 0 || row.sound_index_zero_based > 0xFFFFFF ||
                    row.portable_pcg32_seed != row.Selector || row.portable_trace == null ||
                    row.portable_continuation_trace == null ||
                    row.portable_trace.control_loop_iterations != 1 ||
                    row.portable_continuation_trace.control_loop_iterations != 2 ||
                    (row.may_have_control_flow_loop !=
                        (row.portable_resume_trace != null)) ||
                    (row.portable_resume_trace != null &&
                        (row.portable_resume_trace.control_loop_iterations != 1 ||
                         !IsSha256(row.portable_resume_trace.event_trace_sha256) ||
                         !IsSha256(row.portable_resume_trace.track_trace_sha256))) ||
                    !IsSha256(row.portable_trace.event_trace_sha256) ||
                    !IsSha256(row.portable_trace.track_trace_sha256) ||
                    !IsSha256(row.portable_continuation_trace.event_trace_sha256) ||
                    !IsSha256(row.portable_continuation_trace.track_trace_sha256) ||
                    row.initial_soundfont_encoded_program < 0 ||
                    row.portable_trace.event_count <= 0 || row.portable_trace.note_count <= 0 ||
                    row.portable_trace.random_value_count <= 0 ||
                    row.portable_trace.track_count <= 0 ||
                    row.portable_trace.loop_track_count < 0 ||
                    row.portable_trace.looping_note_finish_wait_track_count < 0 ||
                    row.portable_trace.loop_track_count +
                        row.portable_trace.looping_note_finish_wait_track_count >
                        row.portable_trace.track_count ||
                    !sequencesByHash.TryGetValue(row.bcseq_sha256, out var sequence) ||
                    !soundfontsByHash.ContainsKey(row.soundfont_sha256) ||
                    Array.Find(sequence.commands, command =>
                        command.offset == row.bcseq_entry_offset) == null ||
                    !rowsBySelector.TryAdd(row.Selector, row))
                {
                    throw new FormatException("LovePlus random audio selector row is malformed.");
                }
            }
        }

        private static bool IsSha256(string value)
        {
            if (value == null || value.Length != 64)
            {
                return false;
            }
            foreach (var character in value)
            {
                if (!((character >= '0' && character <= '9') ||
                      (character >= 'a' && character <= 'f')))
                {
                    return false;
                }
            }
            return true;
        }
    }

    [Serializable]
    public sealed class LovePlusRandomAudioRuntimeRow
    {
        public string archive;
        public int sound_index_zero_based;
        public string name;
        public string bcseq_sha256;
        public int bcseq_entry_offset;
        public string soundfont_sha256;
        public int initial_soundfont_encoded_program;
        public int seed_zero_random_value_count;
        public uint portable_pcg32_seed;
        public bool may_have_control_flow_loop;
        public LovePlusRandomPortableTraceData portable_trace;
        public LovePlusRandomPortableTraceData portable_resume_trace;
        public LovePlusRandomPortableTraceData portable_continuation_trace;

        [JsonIgnore]
        public uint Selector => ((archive == "LP2_CTR_DLC_SE_001" ? 65u : 1u) << 24) |
            (uint)sound_index_zero_based;
    }

    [Serializable]
    public sealed class LovePlusRandomPortableTraceData
    {
        public int control_loop_iterations;
        public int event_count;
        public int note_count;
        public int random_value_count;
        public int track_count;
        public int loop_track_count;
        public int looping_note_finish_wait_track_count;
        public int duration_ticks;
        public int track_end_tick_sum;
        public string event_trace_sha256;
        public string track_trace_sha256;
    }

    [Serializable]
    public sealed class LovePlusRandomSequenceData
    {
        public string sha256;
        public string representative_source;
        public string[] source_aliases = Array.Empty<string>();
        public long bytes;
        public int version;
        public int payload_bytes;
        public LovePlusRandomSequenceCommandData[] commands =
            Array.Empty<LovePlusRandomSequenceCommandData>();
    }

    [Serializable]
    public sealed class LovePlusRandomSequenceCommandData
    {
        public int offset;
        public int size;
        public int opcode;
        public bool extended;
        public bool conditional;
        public string argument_mode;
        public int[] arguments = Array.Empty<int>();
        public string time_mode;
        public int[] time_arguments = Array.Empty<int>();
        public string raw_hex;
    }

    [Serializable]
    public sealed class LovePlusRandomSoundFontData
    {
        public string sha256;
        public string source;
        public long bytes;
        public string runtime_path;
        public int sample_data_offset;
        public int sample_data_bytes;
        public int sample_frame_count;
        public string sample_pcm_sha256;
        public int sample_header_count;
        public int preset_count;
        public int note_input_count;
        public LovePlusRandomSampleBindingData[] bindings =
            Array.Empty<LovePlusRandomSampleBindingData>();
    }

    [Serializable]
    public sealed class LovePlusRandomSampleBindingData
    {
        public int encoded_program;
        public int key;
        public int velocity;
        public LovePlusRandomResolvedSampleData[] samples =
            Array.Empty<LovePlusRandomResolvedSampleData>();
    }

    [Serializable]
    public sealed class LovePlusRandomResolvedSampleData
    {
        public int preset;
        public int bank;
        public int key;
        public int velocity;
        public int instrument_index;
        public int sample_index;
        public string sample_name;
        public int sample_link;
        public int sample_type;
        public int start_frame;
        public int end_frame;
        public int loop_start_frame;
        public int loop_end_frame;
        public int sample_rate;
        public int root_key;
        public int coarse_tune_semitones;
        public int fine_tune_cents;
        public int pitch_correction_cents;
        public int pan_units;
        public int initial_attenuation_centibels;
        public int exclusive_class;
        public double playback_ratio;
        public double duration_seconds;
        public double? loop_start_seconds;
        public double? loop_end_seconds;
        public int sample_mode;
        public bool loops;
    }
}
