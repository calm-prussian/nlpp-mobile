using System;
using System.Linq;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusEmbeddedFacePoseSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var clipsChecked = 0;
            var channelsChecked = 0;
            foreach (var girl in new[] { "manaka", "rinko", "nene" })
            {
                var resource = $"LovePlusDemo/Characters/{girl}_opening_presentation_animated";
                var path = "Assets/LovePlusContent/" + resource + ".glb";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var root = UnityEngine.Object.Instantiate(prefab);
                LovePlusEmbeddedMotionRuntime native = null;
                try
                {
                    var host = root.GetComponentInChildren<Animator>(true);
                    host.enabled = false;
                    root.SetActive(false);
                    native = new LovePlusEmbeddedMotionRuntime(root, LovePlusNativeGazeSolver.EmbeddedBones(resource));
                    var reference = root.GetComponentsInChildren<Transform>(true).Select(bone =>
                        (bone, bone.localPosition, bone.localRotation, bone.localScale)).ToArray();
                    foreach (var clip in AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(clip =>
                        clip.name.Contains("__mouth__") || clip.name.Contains("__eye__") || clip.name.Contains("__brow__")))
                    {
                        foreach (var pose in reference)
                        { pose.bone.localPosition = pose.localPosition; pose.bone.localRotation = pose.localRotation; pose.bone.localScale = pose.localScale; }
                        native.SampleFacialPose(clip.name);
                        foreach (var binding in AnimationUtility.GetCurveBindings(clip))
                        {
                            var bone = host.transform.Find(binding.path);
                            if (bone == null) throw new InvalidOperationException("Missing facial curve target: " + binding.path);
                            var axis = "xyzw".IndexOf(binding.propertyName[binding.propertyName.Length - 1]);
                            var actual = binding.propertyName.StartsWith("m_LocalPosition.", StringComparison.Ordinal) ? bone.localPosition[axis] :
                                binding.propertyName.StartsWith("m_LocalRotation.", StringComparison.Ordinal) ? bone.localRotation[axis] :
                                binding.propertyName.StartsWith("m_LocalScale.", StringComparison.Ordinal) ? bone.localScale[axis] : float.NaN;
                            var expected = AnimationUtility.GetEditorCurve(clip, binding).Evaluate(0);
                            if (float.IsNaN(actual) || Math.Abs(actual - expected) > .00002f)
                                throw new InvalidOperationException($"Native facial pose differs: {girl}/{clip.name}/{binding.path}/" +
                                    $"{binding.propertyName}: {actual} != {expected}");
                            channelsChecked++;
                        }
                        clipsChecked++;
                    }
                }
                finally { native?.Dispose(); UnityEngine.Object.DestroyImmediate(root); }
            }
            if (clipsChecked != 147 || channelsChecked == 0)
                throw new InvalidOperationException($"Incomplete facial oracle coverage: {clipsChecked}/{channelsChecked}");
            Debug.Log($"LOVEPLUS_EMBEDDED_FACE_POSES_OK: {clipsChecked} poses, {channelsChecked} channels");
        }
    }
}
