using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo
{
    // Explicit development-only scenario replay diagnostics; never runs in a normal session.
    public sealed class LovePlusStorySkirtProbe : MonoBehaviour
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Private).GetValue(owner);
        private static JArray Vector(Vector3 v) => new JArray(v.x, v.y, v.z);
        private static JArray Matrix(Matrix4x4 m) => new JArray(Enumerable.Range(0, 16).Select(i => m[i]));

        public static JArray Snapshot(LovePlusNativePhysicsController physics)
        {
            var matrices = physics.GetComponent<LovePlusNativeBoneMatrices>();
            var groups = new JArray();
            foreach (var group in Field<System.Collections.IEnumerable>(physics, "groups"))
            {
                var type = group.GetType();
                object Read(string name) => type.GetField(name).GetValue(group);
                var bones = (Transform[])Read("Bones");
                var solver = (LovePlusNativePhysicsSolver)Read("Solver");
                groups.Add(new JObject
                {
                    ["definition"] = JToken.FromObject(Read("Definition")),
                    ["animationDriven"] = (bool)Read("AnimationDriven"),
                    ["positions"] = solver == null ? null : new JArray(solver.Positions.Select(Vector)),
                    ["lengths"] = solver == null ? null : new JArray(Field<float[]>(solver, "lengths")),
                    ["targets"] = new JArray(((Vector3[])Read("Targets")).Select(Vector)),
                    ["sphereTargets"] = new JArray(((Vector3[])Read("SphereTargets")).Select(Vector)),
                    ["capsuleTargets"] = new JArray(((Vector3[][])Read("CapsuleTargets")).Select(p => new JArray(p.Select(Vector)))),
                    ["bones"] = new JArray(bones.Select(b => new JObject
                    {
                        ["name"] = b.name, ["localPosition"] = Vector(b.localPosition),
                        ["localScale"] = Vector(b.localScale), ["local"] = Matrix(matrices.Local(b)),
                        ["world"] = Matrix(matrices.World(b))
                    }))
                });
            }
            return groups;
        }

        public IEnumerator Run(LovePlusDemoBootstrap host)
        {
            var output = Path.Combine(Application.persistentDataPath, "StorySkirtProbe");
            Directory.CreateDirectory(output);
            var deadline = Time.realtimeSinceStartup + 120;
            var lines = 0;
            var generation = -1;
            while (lines < 3 && Time.realtimeSinceStartup < deadline)
            {
                var driver = Field<ScenarioRuntimeDriver>(host, "scenarioDriver");
                var next = Field<int>(host, "scenarioDialoguePresentationGeneration");
                if (driver?.Runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                {
                    if (next != generation)
                    {
                        generation = next;
                        lines++;
                    }
                    if (lines < 3)
                    {
                        yield return new WaitForSecondsRealtime(1);
                        typeof(LovePlusDemoBootstrap).GetMethod("OnScenarioAdvance", Private).Invoke(host, null);
                    }
                }
                yield return null;
            }
            if (lines < 3) throw new InvalidOperationException("Nene replay did not reach its third dialogue");
            yield return new WaitForSecondsRealtime(4);
            var physics = FindObjectsOfType<LovePlusNativePhysicsController>().First(value => value.HasPart(2));
            var matrices = physics.GetComponent<LovePlusNativeBoneMatrices>();
            File.WriteAllText(Path.Combine(output, "physics.json"), Snapshot(physics).ToString());
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot("StorySkirtProbe/with-physics.png");
            yield return new WaitForSecondsRealtime(.5f);
            physics.enabled = false;
            physics.RestoreAnimatedPose();
            matrices.Publish();
            yield return new WaitForSecondsRealtime(1);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot("StorySkirtProbe/without-physics.png");
            yield return new WaitForSecondsRealtime(.5f);
            physics.enabled = true;
            Debug.Log("LOVEPLUS_STORY_SKIRT_PROBE_OK: " + output);
        }
    }
}
