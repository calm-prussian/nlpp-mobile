using System;
using System.Reflection;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class PhotographyCoordinateSpaceSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        public static int Verify()
        {
            var root = new GameObject("Photography native coordinate fixture");
            var room = new GameObject("Photography room coordinate fixture");
            var host = new GameObject("Photography coordinate host");
            try
            {
                var dynamic = host.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                var camera = host.AddComponent<LovePlusCameraPresentationController>();
                Set(dynamic, "coordinateRoot", root.transform); Set(dynamic, "presentationRoot", room.transform);
                Set(camera, "originalCharacterRoot", root.transform);
                camera.ConfigureNativeXReflection(() => false); // The existing moving-background gate.
                var cameraType = camera.GetType();
                var poseType = cameraType.GetNestedType("OriginalCameraPose", BindingFlags.NonPublic);
                var getPoints = cameraType.GetMethod("GetWorldPosePoints", Private);
                var changeBasis = dynamic.GetType().GetMethod("SetNativePhotographyCoordinates", Private);
                var checks = 0;
                for (var variant = 0; variant < 3; variant++)
                {
                    root.transform.SetPositionAndRotation(new Vector3(variant, -1.26f, -.3f), Quaternion.Euler(0, 180 + variant * 23, 0));
                    root.transform.localScale = Vector3.one * (1.55f + variant * .1f);
                    dynamic.GetType().GetMethod("AlignWithOriginalCoordinateSpace", Private).Invoke(dynamic, null);
                    var originalRoom = room.transform.localToWorldMatrix;
                    changeBasis.Invoke(dynamic, new object[] { true });
                    for (var girl = 0; girl < 3; girl++)
                    for (var pose = 0; pose < 6; pose++)
                    {
                        var framing = LovePlusPhotographyFraming.For(girl, pose);
                        var orbit = new LovePlusPhotographyOrbit(girl, pose);
                        orbit.Advance(0, 0, framing.Distance);
                        Set(camera, "photographyFraming", framing);
                        var value = Activator.CreateInstance(poseType);
                        var position = new Vector3(orbit.Position[0], orbit.Position[1], orbit.Position[2]);
                        var target = new Vector3(orbit.Target[0], orbit.Target[1], orbit.Target[2]);
                        poseType.GetField("PositionCentimeters").SetValue(value, position);
                        poseType.GetField("LookAtCentimeters").SetValue(value, target);
                        var args = new object[] { value, null, null }; getPoints.Invoke(camera, args);
                        var expected = root.transform.TransformPoint(new Vector3(-position.x, position.y, position.z) * .01f);
                        Require(Vector3.Distance((Vector3)args[1], expected) < .00001f, "Photography camera does not share the actor's reflected native basis.");
                        var roomPoint = room.transform.TransformPoint(new Vector3(-position.x, position.y, position.z) * .01f);
                        Require(Vector3.Distance(roomPoint, expected) < .00001f, "Room retained the walking-background half turn during native photography.");
                        checks += 2;
                    }
                    dynamic.EndNativePhotographyCoordinates();
                    for (var i = 0; i < 16; i++) Require(Mathf.Abs(room.transform.localToWorldMatrix[i] - originalRoom[i]) < .00001f, "Photography changed the ordinary background coordinate basis after exit.");
                    checks++;
                }
                Debug.Log("PHOTOGRAPHY_COORDINATE_SPACE_PASS " + checks);
                return checks;
            }
            finally { UnityEngine.Object.DestroyImmediate(host); UnityEngine.Object.DestroyImmediate(room); UnityEngine.Object.DestroyImmediate(root); }
        }
        private static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        public static void RunFromCommandLine() { try { Verify(); UnityEditor.EditorApplication.Exit(0); } catch (Exception error) { Debug.LogException(error); UnityEditor.EditorApplication.Exit(1); } }
    }
}
