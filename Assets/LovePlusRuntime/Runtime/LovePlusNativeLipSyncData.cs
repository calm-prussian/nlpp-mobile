using System;
using System.IO;
using UnityEngine;

namespace LovePlus.Models
{
    public sealed class LovePlusNativeLipSyncTrack
    {
        private readonly int[] times;
        private readonly byte[] codes;
        private int nextPlaybackEvent;
        private int playbackMouth;
        private int playbackSilenceEvents;
        private int lastPlaybackMilliseconds = int.MinValue;

        internal LovePlusNativeLipSyncTrack(byte[] bytes, int offset, int count, int beats, int duration)
        {
            DurationMilliseconds = duration;
            times = new int[count];
            codes = new byte[count];
            for (var index = 0; index < count; index++)
                codes[index] = (byte)((bytes[offset + index / 2] >> (index % 2 == 0 ? 4 : 0)) & 15);
            var elapsedBeats = 0;
            for (var index = 0; index < count; index++)
            {
                var correction = index > 0 && codes[index - 1] >= 8 ? 2 : 0;
                if (codes[index] >= 8) correction = -2;
                // 0x742f80: signed divisions truncate toward zero, twice.
                times[index] = beats == 0 ? duration : (int)(((long)duration * (elapsedBeats * 10 + correction) / beats) / 10);
                if (codes[index] < 8) elapsedBeats++;
            }
        }

        public int DurationMilliseconds { get; }
        public int EventCount => codes.Length;
        public int EventTime(int index) => times[index];
        public int EventCode(int index) => codes[index];

        public int MouthAt(int elapsedMilliseconds)
        {
            if (elapsedMilliseconds >= DurationMilliseconds) return 0;
            var mouth = 0;
            var silenceEvents = 0;
            for (var index = 0; index < codes.Length && times[index] <= elapsedMilliseconds; index++)
                ApplyEvent(codes[index], ref mouth, ref silenceEvents);
            return mouth;
        }

        public int AdvancePlayback(int elapsedMilliseconds)
        {
            if (elapsedMilliseconds < lastPlaybackMilliseconds)
            {
                nextPlaybackEvent = playbackMouth = playbackSilenceEvents = 0;
                // Restore the pose at the seek point. Events at that point still
                // enter in order on successive updates, including a restart at zero.
                while (nextPlaybackEvent < codes.Length && times[nextPlaybackEvent] < elapsedMilliseconds)
                    ApplyEvent(codes[nextPlaybackEvent++], ref playbackMouth, ref playbackSilenceEvents);
            }
            lastPlaybackMilliseconds = elapsedMilliseconds;
            // 0x6f3f0c advances one event per worker update, even when
            // consecutive phonemes have the same deadline.
            if (nextPlaybackEvent < codes.Length && times[nextPlaybackEvent] <= elapsedMilliseconds)
                ApplyEvent(codes[nextPlaybackEvent++], ref playbackMouth, ref playbackSilenceEvents);
            else if (nextPlaybackEvent == codes.Length && elapsedMilliseconds >= DurationMilliseconds)
                playbackMouth = 0;
            return playbackMouth;
        }

        private static void ApplyEvent(int code, ref int mouth, ref int silenceEvents)
        {
            if (code == 7)
            {
                if (++silenceEvents > 2) mouth = 0;
                return;
            }
            silenceEvents = 0;
            switch (code)
            {
                case 0: case 6: case 12: mouth = 0; break;
                case 1: mouth = 1; break;
                case 2: case 13: mouth = 2; break;
                case 3: case 8: case 9: case 10: case 11: mouth = 3; break;
                case 4: mouth = 4; break;
                case 5: mouth = 5; break;
            }
        }
    }

    public static class LovePlusNativeLipSyncData
    {
        private static byte[] data;
        private static int count;

        public static LovePlusNativeLipSyncTrack Find(uint voiceId)
        {
            if (data == null)
            {
                var raw = LovePlus.Content.LovePlusResources.LoadBytes("LovePlusDemo/NativeLipSync");
                if (raw == null) throw new InvalidDataException("Original lip-sync contract is missing.");
                data = raw;
                if (data.Length < 12 || System.Text.Encoding.ASCII.GetString(data, 0, 8) != "LPLIP01\0")
                    throw new InvalidDataException("Invalid original lip-sync contract.");
                count = checked((int)ReadUInt(8));
                if (count < 0 || count > (data.Length - 12) / 16)
                    throw new InvalidDataException("Invalid lip-sync index size.");
            }
            // 0x6f4ac4 normalizes the original alternate regular-voice namespace.
            if ((voiceId & 0xff000000) == 0x10000000) voiceId = unchecked(voiceId + 0xf0014b83);
            if ((voiceId & 0xff000000) > 0x10000000) voiceId = 0x20000000 | (voiceId & 0xffffff);
            var low = 0;
            var high = count - 1;
            while (low <= high)
            {
                var middle = low + (high - low) / 2;
                var row = 12 + middle * 16;
                var id = ReadUInt(row);
                if (id < voiceId) low = middle + 1;
                else if (id > voiceId) high = middle - 1;
                else
                {
                    var events = data[row + 8] | data[row + 9] << 8;
                    var beats = data[row + 10] | data[row + 11] << 8;
                    var offset = checked(12 + count * 16 + (int)ReadUInt(row + 12));
                    if (events > 512 || offset > data.Length - (events + 1) / 2)
                        throw new InvalidDataException("Lip-sync event range exceeds contract.");
                    return new LovePlusNativeLipSyncTrack(data, offset, events, beats, unchecked((int)ReadUInt(row + 4)));
                }
            }
            return null;
        }

        private static uint ReadUInt(int offset) => (uint)(data[offset] | data[offset + 1] << 8 |
            data[offset + 2] << 16 | data[offset + 3] << 24);
    }
}
