using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class RenewalCollisionIdentitySmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_RENEWAL_COLLISION_IDENTITY_OK: 3 heroine owners, nested prop, remapped slots, strict missing/duplicate/replaced bones");
        }

        public static void RunAll()
        {
            for (var girl = 0; girl < 3; girl++) CheckGirl(girl);
        }

        private static void CheckGirl(int girl)
        {
            var root = new GameObject("Original heroine model");
            try
            {
                var shapes = LovePlusRenewalCollisionCatalog.ForGirl(girl);
                var ids = shapes.Select(shape => shape.OriginalBoneId).Distinct().ToArray();
                // Deliberately different local slots: MCB IDs, not export order, bind the body.
                var identity = AddSkeleton(root, ids, 1000);
                var bones = identity.BoneTransforms();
                var ray = new Ray(shapes[0].A + Vector3.back * 5, Vector3.forward);
                var original = new LovePlusRenewalCollisionResolver(root.transform, root.transform, girl);
                Require(original.Resolve(ray, region => region == 1) == 1, "Original head sphere was not hit.");

                var gift = new GameObject("Attached original monthly gift");
                gift.transform.SetParent(bones[ids[0]], false);
                // Gift IDs and names deliberately overlap the heroine's IDs and local slots.
                AddSkeleton(gift, ids, 1000);
                new GameObject("bone_0").transform.SetParent(root.transform, false);
                new GameObject("bone_0").transform.SetParent(gift.transform, false);
                var attached = new LovePlusRenewalCollisionResolver(root.transform, root.transform, girl);
                Require(attached.Resolve(ray, region => region == 1) == 1, "Attached prop changed heroine hit.");
                gift.transform.localPosition = Vector3.right * 50;
                Require(attached.Resolve(ray, region => region == 1) == 1, "Prop motion changed heroine collision.");
                bones[ids[0]].localPosition = Vector3.right * 5;
                Require(attached.Resolve(ray, region => region == 1) == 0, "Collision no longer follows heroine bone.");
                bones[ids[0]].localPosition = Vector3.zero;

                var duplicate = new GameObject(bones[ids[0]].name);
                duplicate.transform.SetParent(root.transform, false);
                Throws<InvalidDataException>(() => new LovePlusRenewalCollisionResolver(root.transform, root.transform, girl),
                    "Duplicate within the same heroine owner was accepted.");
                UnityEngine.Object.DestroyImmediate(duplicate);
                UnityEngine.Object.DestroyImmediate(bones[ids[0]].gameObject);
                Throws<InvalidOperationException>(() => attached.Resolve(ray, region => region == 1),
                    "Destroyed bound skeleton was accepted.");
                // Reparenting was intentionally not used above: recreate another gift under root
                // to prove its matching ID cannot supply a missing heroine bone.
                var replacementProp = new GameObject("Unrelated prop with matching IDs");
                replacementProp.transform.SetParent(root.transform, false);
                AddSkeleton(replacementProp, ids, 1000);
                Throws<InvalidOperationException>(() => new LovePlusRenewalCollisionResolver(root.transform, root.transform, girl),
                    "Prop supplied a missing heroine bone.");
                UnityEngine.Object.DestroyImmediate(identity);
                Throws<InvalidOperationException>(() => new LovePlusRenewalCollisionResolver(root.transform, root.transform, girl),
                    "Root without identity used a descendant owner.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static LovePlusModelIdentity AddSkeleton(GameObject root, int[] ids, int slotOffset)
        {
            var nodes = new JArray();
            for (var index = 0; index < ids.Length; index++)
            {
                var name = "bone_" + (slotOffset + index);
                new GameObject(name).transform.SetParent(root.transform, false);
                nodes.Add(new JObject { ["name"] = name,
                    ["extras"] = new JObject { ["globalBoneId"] = ids[index] } });
            }
            var identity = root.AddComponent<LovePlusModelIdentity>();
            identity.InitializeDocument(new JObject { ["nodes"] = nodes });
            return identity;
        }

        private static void Throws<T>(Action action, string message) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException(message);
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
