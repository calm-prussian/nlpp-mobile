using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Models
{
    // Original 0x222eb0 resource binding and 0x21fbe0 clock synchronization.
    public sealed class LovePlusNativeSkirtState
    {
        private sealed class Resource
        {
            public uint resource, auxiliary;
            public string animation;
            public int duration, offset;
            public bool hold;
        }

        private sealed class Document
        {
            public string schema;
            public uint fallback;
            public Resource[] resources, auxiliaries;
        }

        private static Dictionary<string, Resource> byKey;
        private static Dictionary<uint, Resource> byId;
        private static Dictionary<string, Resource> policies;
        private static string fallback;
        private readonly Func<string, int> duration;
        private LovePlusNativeMotionRegionState.Descriptor previousLower;
        private string previousBodyFirst, previousBodySecond;
        private int previousRevision = int.MinValue;
        public LovePlusNativeMotionRegionState.Descriptor Descriptor { get; private set; }
        public bool AnimationDriven { get; private set; }

        public LovePlusNativeSkirtState(Func<string, int> duration = null)
        {
            Load();
            this.duration = duration ?? (key => byKey[key].duration);
        }

        private static void Load()
        {
            if (byKey != null) return;
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeSkirt");
            Publish(Parse(asset == null ? null : asset.text));
        }

        public static async System.Threading.Tasks.Task PrepareAsync()
        {
            if (byKey != null) return;
            var parsed = await LovePlus.Content.LovePlusCatalogPreparation.ReadResourceAsync(
                "LovePlusDemo/NativeSkirt", Parse);
            if (byKey == null) Publish(parsed);
        }

        private static Document Parse(string json)
        {
            var data = json == null ? null : JsonConvert.DeserializeObject<Document>(json);
            if (data?.schema != "loveplus-native-skirt-v1")
                throw new InvalidDataException("Original skirt selection contract is missing.");
            return data;
        }

        private static void Publish(Document data)
        {
            byKey = data.resources.ToDictionary(row => row.animation, StringComparer.Ordinal);
            byId = data.resources.ToDictionary(row => row.resource);
            policies = data.auxiliaries.ToDictionary(row => row.animation, StringComparer.Ordinal);
            fallback = byId[data.fallback].animation;
        }

        public static string Animation(uint resource)
        {
            Load();
            return resource == 0 ? null : byId[resource].animation;
        }

        public static uint ResourceId(string animation)
        {
            Load();
            return animation == null ? 0 : byKey[animation].resource;
        }

        public static bool IsFallback(string animation)
        {
            Load();
            return animation == fallback;
        }

        public static string AnimationNamed(string name)
        {
            Load();
            var matches = byKey.Keys.Where(key => Path.GetFileNameWithoutExtension(key) == name).Take(2).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }

        public static int Duration(uint resource) { Load(); return byId[resource].duration; }

        private static string Auxiliary(string key) => key == null ? fallback : byId[byKey[key].auxiliary].animation;

        public void Tick(LovePlusNativeMotionRegionState lower,
            LovePlusNativeMotionRegionState.Descriptor body, int bodyRevision, bool synchronize)
        {
            var currentLower = lower.Descriptors[2];
            var lowerChanged = !ReferenceEquals(previousLower, currentLower);
            var bodyChanged = previousRevision != bodyRevision ||
                previousBodyFirst != body?.First.Resource || previousBodySecond != body?.Second.Resource;
            // A body change must not replace an active lower descriptor.
            if (lowerChanged || (bodyChanged && currentLower == null))
            {
                var source = currentLower ?? body;
                var first = Auxiliary(source?.First.Resource);
                var second = Auxiliary(source?.Second.Resource);
                Descriptor = currentLower == null && first == fallback && second == fallback ? null :
                    new LovePlusNativeMotionRegionState.Descriptor
                    {
                        First = new LovePlusNativeMotionRegionState.Clock { Resource = first },
                        Second = new LovePlusNativeMotionRegionState.Clock { Resource = second }
                    };
            }
            previousLower = currentLower;
            previousRevision = bodyRevision;
            previousBodyFirst = body?.First.Resource;
            previousBodySecond = body?.Second.Resource;
            AnimationDriven = false;
            if (!synchronize || Descriptor == null || Descriptor.First.Resource == fallback) return;
            var clockSource = lower.Selector != 0 || lower.Transitioning ? currentLower : body;
            if (clockSource?.First.Resource == null) return;
            void Sync(LovePlusNativeMotionRegionState.Clock target, LovePlusNativeMotionRegionState.Clock source)
            {
                var policy = policies[target.Resource];
                var frame = (float)Math.Floor(source.Frame);
                if (!policy.hold && frame >= policy.offset)
                    target.Frame = Math.Min(duration(target.Resource), Math.Max(0, frame - policy.offset));
            }
            Sync(Descriptor.First, clockSource.First);
            Sync(Descriptor.Second, clockSource.Second);
            Descriptor.Weight = Mathf.Clamp01(clockSource.Weight);
            AnimationDriven = true;
        }
    }
}
