using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario
{
    public static class LovePlusNativeMotionTiming
    {
        // 0x6a131c: mode 0 preserves the stored looping bit; 1/2 force
        // looping/clamping for this step only. The original flag is restored.
        public static bool StepClock(ref float frame, int duration, float speed,
            float deltaFrames, ref uint flags, int mode)
        {
            var loop = mode == 1 || (mode != 2 && (flags & 1u) != 0);
            frame += speed * deltaFrames;
            var ended = frame >= duration || frame < 0f;
            if (ended)
            {
                frame = loop ? (frame < 0f ? duration : 0f) :
                    (frame < 0f ? 0f : duration);
            }
            flags = ended ? flags | 2u : flags & ~2u;
            return ended;
        }

        private sealed class Data
        {
            public string schema;
            public int[] zero_blend_selectors;
            public float maximum_frame_milliseconds;
        }
        private static HashSet<int> zeroBlendSelectors;
        private static float maximumFrameMilliseconds;

        public static int ResolveBlend(uint selector, int requestedMilliseconds)
        {
            if (zeroBlendSelectors == null)
            {
                var source = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMotionTiming");
                if (source == null) throw new InvalidDataException("Native motion timing data is missing.");
                var data = JsonConvert.DeserializeObject<Data>(source.text);
                if (data?.schema != "loveplus-native-motion-timing-v1")
                    throw new InvalidDataException("Invalid native motion timing schema.");
                zeroBlendSelectors = new HashSet<int>(data.zero_blend_selectors);
                maximumFrameMilliseconds = data.maximum_frame_milliseconds;
            }
            return zeroBlendSelectors.Contains(unchecked((short)selector)) ? 0 :
                requestedMilliseconds < 0 ? 1000 : requestedMilliseconds;
        }

        public static float ClampAnimationStep(float deltaSeconds)
        {
            if (zeroBlendSelectors == null) ResolveBlend(0, 0);
            return Mathf.Min(Mathf.Max(deltaSeconds, 0), maximumFrameMilliseconds * .001f);
        }
    }
}
