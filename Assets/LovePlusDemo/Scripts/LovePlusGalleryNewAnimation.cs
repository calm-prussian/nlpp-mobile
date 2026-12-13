using System;
using System.Linq;
using LovePlus.Content;
using LovePlus.UiAnimation;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Demo
{
    // All NEW badges on this single-screen list share its original color act.
    public sealed class LovePlusGalleryNewAnimation : MonoBehaviour
    {
        private static readonly int BlackRgb = Shader.PropertyToID("_BlackRgb");
        private LovePlusUiAnimationClock clock;
        private LovePlusBclanChannel[] black;
        public Material Material { get; private set; }

        internal void Initialize()
        {
            const string act = "Pts_Gal_Txt_new_Tag_Act01.bclan";
            var source = LovePlusResources.Load<TextAsset>(LovePlusGalleryMenuStyle.ResourceRoot + act);
            var clip = source == null ? null : JsonConvert.DeserializeObject<LovePlusBclanDocument>(source.text)?.sections?.pai1;
            if (clip == null || !clip.loop || clip.frame_size <= 0)
                throw new InvalidOperationException("Missing original Gallery NEW loop: " + act);

            var material = clip.entries.Single(entry => entry.target == 1 && entry.name == "Pic_Txt_new01");
            var colors = material.tags.Single(tag => tag.tag == "CLMC").entries;
            black = new[] { "BlackColorRed", "BlackColorGreen", "BlackColorBlue" }
                .Select(name => colors.Single(channel => channel.target_name == name)).ToArray();
            var shader = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/GalleryNewTint");
            if (shader == null) throw new InvalidOperationException("Missing Gallery NEW tint shader.");
            Material = new Material(shader) { hideFlags = HideFlags.DontSave };
            clock = new LovePlusUiAnimationClock(clip.frame_size, clip.loop);
            Restart();
        }

        internal void Restart()
        {
            clock.Restart();
            ApplyFrame();
        }

        private void Update() => Advance(Time.unscaledDeltaTime);

        public void Advance(float seconds)
        {
            if (!isActiveAndEnabled || clock == null || seconds <= 0) return;
            clock.Advance(seconds);
            ApplyFrame();
        }

        private void ApplyFrame()
        {
            Material.SetVector(BlackRgb, new Vector4(
                LovePlusUiAnimationEvaluator.Evaluate(black[0], clock.Frame) / 255f,
                LovePlusUiAnimationEvaluator.Evaluate(black[1], clock.Frame) / 255f,
                LovePlusUiAnimationEvaluator.Evaluate(black[2], clock.Frame) / 255f, 0f));
        }

        internal void Release()
        {
            if (Material == null) return;
            clock = null;
            if (Application.isPlaying) Destroy(Material);
            else DestroyImmediate(Material);
            Material = null;
        }

        private void OnDestroy() => Release();
    }
}
