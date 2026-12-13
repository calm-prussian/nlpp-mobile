using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Models;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLplusHomeUiSmokeTest
    {
        private static readonly List<object> hairHistory = new List<object>();
        private static Dictionary<string, object> pendingHairFrame;
        private static readonly List<Dictionary<string, object>> hairResetHistory = new List<Dictionary<string, object>>();
        private static void BeginHairHistory()
        {
            hairHistory.Clear(); hairResetHistory.Clear(); pendingHairFrame = null;
            LovePlusNativePhysicsController.EditorSolverStep -= ObserveHairStep;
            if (Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_HAIR_DIAGNOSTICS") == "1")
                LovePlusNativePhysicsController.EditorSolverStep += ObserveHairStep;
        }
        private static void EndHairHistory()
        {
            LovePlusNativePhysicsController.EditorSolverStep -= ObserveHairStep;
            if (hairHistory.Count != 0)
                File.WriteAllText(Path.Combine(output, "hair-live-history.json"),
                    JsonConvert.SerializeObject(hairResetHistory.Cast<object>().Concat(hairHistory).Distinct()
                        .OrderBy(row => (int)((Dictionary<string, object>)row)["frame"])));
        }
        private static void ObserveHairStep(LovePlusNativePhysicsController owner, int part, float seconds, bool reset, bool after)
        {
            if (part != 0 || demo == null || entries != 1) return;
            var fashion = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
            if (fashion?.ActiveVisual != owner.gameObject) return;
            object Field(object value, string name) => value?.GetType().GetField(name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(value);
            float[][] V(Vector3[] values) => values?.Select(v => new[] { v.x, v.y, v.z }).ToArray();
            var group = ((System.Collections.IEnumerable)Field(owner, "groups")).Cast<object>()
                .Single(g => ((LovePlusPhysicsGroup)Field(g, "Definition")).part == part);
            var solver = (LovePlusNativePhysicsSolver)Field(group, "Solver");
            if (after)
            {
                if (pendingHairFrame == null) return;
                pendingHairFrame["output"] = V(solver.Positions);
                // Original 70bdc8 may rebuild bones between the observer's
                // pre-reset snapshot and the actual solver integration.
                pendingHairFrame["solver_targets"] = V((Vector3[])Field(group, "Targets"));
                pendingHairFrame["solver_spheres"] = V((Vector3[])Field(group, "SphereTargets"));
                pendingHairFrame["solver_capsules"] = ((Vector3[][])Field(group, "CapsuleTargets")).Select(V).ToArray();
                pendingHairFrame["rest_lengths"] = ((float[])Field(solver, "lengths")).ToArray();
                hairHistory.Add(pendingHairFrame);
                if ((bool)pendingHairFrame["reset"] || (bool)pendingHairFrame["created"])
                    hairResetHistory.Add(pendingHairFrame);
                if (hairHistory.Count > 1800) hairHistory.RemoveAt(0);
                pendingHairFrame = null;
                return;
            }
            pendingHairFrame = new Dictionary<string, object>
            {
                ["frame"] = Time.frameCount, ["seconds"] = seconds,
                ["owner_world"] = Enumerable.Range(0, 16).Select(i => owner.transform.localToWorldMatrix[i]).ToArray(),
                ["motion"] = fashion.CurrentMotion, ["motion_frame"] = fashion.MotionPhaseFrame,
                ["reset"] = reset, ["created"] = solver == null,
                ["group"] = Field(group, "Definition"),
                ["controller_reference_source"] = owner.ControllerReferenceSource,
                ["targets"] = V((Vector3[])Field(group, "Targets")),
                ["spheres"] = V((Vector3[])Field(group, "SphereTargets")),
                ["capsules"] = ((Vector3[][])Field(group, "CapsuleTargets")).Select(V).ToArray(),
                ["input"] = V(solver?.Positions),
                ["previous"] = V((Vector3[])Field(solver, "previous")),
                ["velocity"] = V((Vector3[])Field(solver, "velocity")),
                ["target_history"] = V((Vector3[])Field(solver, "target")),
                ["sphere_history"] = V((Vector3[])Field(solver, "spherePositions")),
                ["capsule_history"] = ((Vector3[][])Field(solver, "capsulePositions"))?.Select(V).ToArray(),
                ["acceleration"] = V(new[] { owner.ExternalAccelerationForPart(part) })[0]
            };
            if (reset || solver == null)
            {
                var native = owner.GetComponent<LovePlusNativeBoneMatrices>();
                var bones = owner.GetComponent<LovePlusModelIdentity>().BoneTransforms();
                var reverse = bones.ToDictionary(row => row.Value, row => row.Key);
                pendingHairFrame["reset_bones"] = bones.Select(row => new
                {
                    id = row.Key,
                    parent = reverse.TryGetValue(row.Value.parent, out var id) ? id : -1,
                    world = Enumerable.Range(0, 16).Select(i => native.World(row.Value)[i]).ToArray()
                }).ToArray();
            }
        }
    }
}
