using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Models
{
    // Parsed MANM tracks and MDL symbols, generated from original resources.
    // Raw game archives are not embedded in this contract.
    public sealed class LovePlusNativeNonHeadData
    {
        public sealed class Track
        {
            public int target, parameter;
            public float[][] keys;
        }
        public sealed class Clip
        {
            public int duration;
            public Track[] tracks;

            internal LovePlusManmClip Create()
            {
                if (duration < 0 || tracks == null) throw new InvalidDataException("Invalid parsed MANM clip");
                return new LovePlusManmClip(duration, tracks.Select(track =>
                {
                    if (track.keys == null || track.keys.Any(key => key.Length != 4 || key.Any(value => !float.IsFinite(value))))
                        throw new InvalidDataException("Invalid parsed MANM key");
                    return new LovePlusManmClip.Track
                    {
                        TargetId = track.target, ParameterId = track.parameter,
                        Keys = track.keys.Select(key => new LovePlusManmClip.Key
                        { Frame = key[0], Scalar = key[1], Incoming = key[2], Outgoing = key[3] }).ToArray()
                    };
                }).ToArray());
            }
        }
        public sealed class Binding
        {
            public string model;
            public int symbol, slot;
            public int[][] colors;
        }
        public sealed class Owner
        {
            public string model;
            public int scene_type;
            public uint model_resource, animation_resource;
        }
        public sealed class Animation
        {
            public string animation;
            public Binding[] bindings;
            public Owner owner;
            public Clip clip;
        }
        public sealed class Background
        {
            public int selector, scene_type;
            public uint background_id;
            // Original order: far background, then the three moving slots.
            // Null preserves an absent native slot (scene307 has no far model).
            public string[] models;
            public float cycle, translation_z;
        }
        public sealed class Clock
        {
            public float maximum_movement_ms, frames_per_ms, speed_scale,
                milliseconds_scale, default_speed, acceleration, segment_factor;
        }

        public string schema, code_sha256;
        public Animation[] animations;
        public Background[] background_scenes;
        public Clock background_clock;
        private static LovePlusNativeNonHeadData database;
        public static LovePlusNativeNonHeadData Database
        {
            get
            {
                if (database != null) return database;
                var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeNonHeadManm");
                if (asset == null) throw new InvalidDataException("Native non-head MANM data is missing");
                var parsed = JsonConvert.DeserializeObject<LovePlusNativeNonHeadData>(asset.text);
                if (parsed?.schema != "loveplus-native-nonhead-manm-v1" || parsed.background_clock == null ||
                    parsed.animations == null || parsed.background_scenes == null)
                    throw new InvalidDataException("Invalid native non-head MANM data");
                database = parsed;
                return database;
            }
        }
    }
}
