using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Models
{
    // Native 0x69fa90 advances only when the owner +0x795 flag is enabled.
    // This component binds the head MANM selected by 0x79d718 to the original
    // MDL matname symbol; neither shader names nor eye colour select a track.
    public sealed class LovePlusNativeHeadManm : MonoBehaviour
    {
        private sealed class Track
        {
            public int parameter;
            public float[][] keys;
        }
        private sealed class Binding
        {
            public string model;
            public int slot, duration;
            public Track[] tracks;
        }
        private sealed class Data
        {
            public string schema;
            public float frames_per_second, maximum_step_ms;
            public bool[] face_enabled;
            public Binding[] bindings;
        }
        private sealed class Player
        {
            public Material material;
            public Binding binding;
            public Vector4[] initial, values;
            public float frame;
        }
        private static Data data;
        private readonly List<Player> players = new List<Player>();
        private readonly List<Vector4> constants = new List<Vector4>(6);
        private bool facePlaybackEnabled;
        private bool? kissPlaybackOverride;
        public bool PlaybackEnabled => kissPlaybackOverride ?? facePlaybackEnabled;
        public int BindingCount => players.Count;

        private static Data Database
        {
            get
            {
                if (data != null) return data;
                var text = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeHeadManm");
                if (text == null) throw new InvalidDataException("Native head MANM data is missing.");
                data = JsonConvert.DeserializeObject<Data>(text.text);
                if (data?.schema != "loveplus-native-head-manm-v1") throw new InvalidDataException("Invalid head MANM schema.");
                return data;
            }
        }

        public static void Bind(GameObject root, Material material, string model, int slot)
        {
            foreach (var binding in Database.bindings)
            {
                if (binding.model != model || binding.slot != slot) continue;
                var controller = root.GetComponent<LovePlusNativeHeadManm>() ?? root.AddComponent<LovePlusNativeHeadManm>();
                if (controller.players.Exists(value => value.material == material)) return;
                var initial = material.GetVectorArray("_NativeTevConstants");
                if (initial == null || initial.Length != 6) throw new InvalidDataException("Head MANM requires full native constants.");
                controller.players.Add(new Player { material=material,binding=binding,
                    initial=(Vector4[])initial.Clone(),values=(Vector4[])initial.Clone() });
                return;
            }
        }

        public void SetFace(uint selector)
        {
            if (selector < Database.face_enabled.Length) facePlaybackEnabled = Database.face_enabled[selector];
        }

        // 56b3c0 -> 1fcd00 controls +795 independently of the face selector.
        public void SetKissPlaybackOverride(bool? enabled) => kissPlaybackOverride = enabled;

        private void LateUpdate() => StepSeconds(Time.deltaTime);

        public void StepSeconds(float deltaSeconds)
        {
            if (!PlaybackEnabled) return;
            var frames = Mathf.Min(Mathf.Max(deltaSeconds,0)*1000,Database.maximum_step_ms)*.001f*Database.frames_per_second;
            StepFrames(frames);
        }

        public void StepFrames(float frames)
        {
            foreach (var player in players)
            {
                if (player.material == null) continue;
                player.material.GetVectorArray("_NativeTevConstants", constants);
                if (constants.Count < 6) continue;
                var dirty0 = false;
                var dirty1 = false;
                foreach (var track in player.binding.tracks)
                {
                    var index = (track.parameter - 1) / 4;
                    var channel = (track.parameter - 1) % 4;
                    if (TryEvaluate(track.keys, player.frame, out var scalar))
                        player.values[index][channel] = scalar;
                    // Original 0x6a0f64 truncates; it does not round.
                    // Update only animated track channels so other constant owners
                    // (e.g. skin Constant 0, blink highlight Constant 4) remain intact.
                    var value = constants[index];
                    value[channel] = Mathf.Floor(player.values[index][channel] * 255) / 255;
                    constants[index] = value;
                    if (index == 0) dirty0 = true;
                    else if (index == 1) dirty1 = true;
                }
                player.material.SetVectorArray("_NativeTevConstants", constants);
                // FaceOverlay (_FaceConstant0/_FaceConstant1), Hair (_NativeConstant0/_HairColor)
                // and CharacterUnlit (_NativeConstant0) pass dedicated uniform properties into
                // EvaluateNativeTev*; mirror animated Constant 0/1 tracks to those properties.
                if (dirty0)
                {
                    var c0 = (Color)constants[0];
                    if (player.material.HasProperty("_FaceConstant0"))
                        player.material.SetColor("_FaceConstant0", c0);
                    if (player.material.HasProperty("_NativeConstant0"))
                        player.material.SetColor("_NativeConstant0", c0);
                }
                if (dirty1)
                {
                    var c1 = (Color)constants[1];
                    if (player.material.HasProperty("_FaceConstant1"))
                        player.material.SetColor("_FaceConstant1", c1);
                    if (player.material.HasProperty("_HairColor"))
                        player.material.SetColor("_HairColor", c1);
                }
                player.frame += Mathf.Max(0, frames);
                if (player.frame > player.binding.duration)
                {
                    // Reset cached values after publishing this frame. Original
                    // material bytes are not restored until the following step.
                    player.frame = 0;
                    player.values = (Vector4[])player.initial.Clone();
                }
            }
        }

        private static bool TryEvaluate(float[][] keys,float frame,out float value)
        {
            value=0;
            for (var index=0;index+1<keys.Length;index++)
            {
                var a=keys[index]; var b=keys[index+1];
                if (frame<a[0] || frame>b[0]) continue;
                var duration=b[0]-a[0];
                var t=(frame-a[0])/duration;
                var t2=t*t; var t3=t2*t;
                value=(2*t3-3*t2+1)*a[1]+(t3-2*t2+t)*duration*a[3]+
                    (-2*t3+3*t2)*b[1]+(t3-t2)*duration*b[2];
                return true;
            }
            // 0x69fa90 holds the preceding value outside a key interval.
            return false;
        }
    }
}
