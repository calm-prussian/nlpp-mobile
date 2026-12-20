using System;
using System.IO;
using System.Text;

namespace LovePlus.AI
{
    // Provider-independent, interleaved normalized samples. No Unity or service types cross this boundary.
    public sealed class LovePlusAiSpeechAudio
    {
        public float[] Samples { get; }
        public int SampleRate { get; }
        public int Channels { get; }
        public double Duration => (double)Samples.Length / SampleRate / Channels;
        public LovePlusAiSpeechAudio(float[] samples, int sampleRate = 24000, int channels = 1)
        {
            if (samples == null || samples.Length == 0 || sampleRate < 8000 || sampleRate > 96000 ||
                channels < 1 || channels > 2 || samples.Length % channels != 0 ||
                samples.Length > (long)sampleRate * channels * 60) throw new FormatException("Invalid speech audio.");
            foreach (var sample in samples)
                if (float.IsNaN(sample) || float.IsInfinity(sample) || sample < -1 || sample > 1) throw new FormatException("Invalid speech sample.");
            Samples = samples; SampleRate = sampleRate; Channels = channels;
        }
        public static LovePlusAiSpeechAudio FromWave(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 44 || bytes.Length > 12 * 1024 * 1024) throw new FormatException("Invalid WAV size.");
            using var stream = new MemoryStream(bytes, false);
            using var reader = new BinaryReader(stream, Encoding.ASCII);
            string FourCC() => Encoding.ASCII.GetString(reader.ReadBytes(4));
            if (FourCC() != "RIFF") throw new FormatException("Missing RIFF.");
            var end = (long)reader.ReadUInt32() + 8;
            if (end > bytes.Length || end < 44 || FourCC() != "WAVE") throw new FormatException("Invalid WAVE container.");
            var sampleRate = 0; var channels = 0; var blockAlign = 0; var dataOffset = -1; var dataLength = 0;
            while (stream.Position < end)
            {
                if (end - stream.Position < 8) throw new FormatException("Truncated WAV chunk.");
                var type = FourCC(); var size = (long)reader.ReadUInt32(); var start = stream.Position;
                var next = start + size + (size & 1);
                if (next > end) throw new FormatException("WAV chunk outside RIFF.");
                if (type == "fmt ")
                {
                    if (sampleRate != 0 || size < 16 || reader.ReadUInt16() != 1) throw new FormatException("Only PCM WAV is supported.");
                    channels = reader.ReadUInt16(); sampleRate = reader.ReadInt32(); var byteRate = reader.ReadUInt32();
                    blockAlign = reader.ReadUInt16(); var bits = reader.ReadUInt16();
                    if (channels < 1 || channels > 2 || sampleRate < 8000 || sampleRate > 96000 || bits != 16 ||
                        blockAlign != channels * 2 || byteRate != (long)sampleRate * blockAlign) throw new FormatException("Unsupported WAV format.");
                }
                else if (type == "data")
                {
                    if (dataOffset >= 0 || size > int.MaxValue) throw new FormatException("Invalid WAV data.");
                    dataOffset = (int)start; dataLength = (int)size;
                }
                stream.Position = next;
            }
            if (sampleRate == 0 || dataOffset < 0 || dataLength == 0 || dataLength % blockAlign != 0 ||
                dataLength / blockAlign > (long)sampleRate * 60) throw new FormatException("Incomplete WAV.");
            var samples = new float[dataLength / 2]; stream.Position = dataOffset;
            for (var i = 0; i < samples.Length; i++) samples[i] = reader.ReadInt16() / 32768f;
            return new LovePlusAiSpeechAudio(samples, sampleRate, channels);
        }
    }
}
