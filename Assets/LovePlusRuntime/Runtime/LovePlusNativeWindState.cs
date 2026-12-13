using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Models
{
    // 0x235d58, 0x237380, 0x23599c. State belongs to the scene, not each
    // character or each physics part. Changing direction/strength keeps time.
    public sealed class LovePlusNativeWindState
    {
        private sealed class Data
        {
            public string schema;
            public float[][] directions, strengths;
            public float initial_period, tau, radians_to_index;
            public float[] trig;
            public Dictionary<int, uint> backgrounds;
        }
        private static Data data;
        private Vector3 direction;
        private float baseline, amplitude, period;
        public float ElapsedSeconds { get; private set; }
        public Vector3 Acceleration { get; private set; }
        public uint Strength { get; private set; }

        public LovePlusNativeWindState()
        {
            if (data == null)
            {
                var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeWind");
                data = asset == null ? null : JsonConvert.DeserializeObject<Data>(asset.text);
                if (data?.schema != "loveplus-native-wind-v1") throw new InvalidDataException("Native wind contract is missing");
            }
            period = data.initial_period;
        }

        public void SetBackground(int resolvedBackground)
        {
            if (!data.backgrounds.TryGetValue(resolvedBackground, out var selector))
                throw new InvalidDataException("Unverified native wind background: " + resolvedBackground);
            SetDirection(selector);
        }

        public void SetDirection(uint selector)
        {
            var row = data.directions[selector < data.directions.Length ? selector : 0];
            direction = new Vector3(row[0], row[1], row[2]);
        }

        public void SetStrength(uint selector)
        {
            // 0x3eeaf0 rejects unsigned values above two. Strength zero does
            // not overwrite period, and none of the setters restart +0x2c4.
            if (selector >= data.strengths.Length) return;
            Strength = selector;
            var row = data.strengths[selector];
            baseline = row[0]; amplitude = row[1];
            if (selector != 0) period = row[2];
        }

        public Vector3 Tick(float seconds)
        {
            ElapsedSeconds += seconds;
            var radians = ElapsedSeconds * data.tau / period;
            Acceleration = direction * (baseline - CosRadians(radians) * amplitude);
            return Acceleration;
        }

        internal float CosRadians(float radians)
        {
            // Native 6325b8 cosine uses the recovered interpolated 256-row table.
            var index = Math.Abs(radians * data.radians_to_index);
            while (index >= 65536f) index -= 65536f;
            var whole = (int)index;
            var slot = (whole & 255) * 4 + 1;
            return data.trig[slot] + (index - whole) * data.trig[slot + 2];
        }
    }
}
