using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusPhysicsRuntimeProjectionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var sourcePath = Environment.GetEnvironmentVariable("LOVEPLUS_FULL_PHYSICS_DOCUMENT");
            if (string.IsNullOrEmpty(sourcePath))
                throw new InvalidOperationException("Require a separately retained original full physics document.");
            var full = File.ReadAllText(sourcePath);
            var shipped = File.ReadAllText("Assets/LovePlusContent/LovePlusDemo/NativePhysics.json");
            var parse = typeof(LovePlusNativePhysicsController).GetMethod("ParseDatabase",
                BindingFlags.Static | BindingFlags.NonPublic);
            var expected = parse.Invoke(null, new object[] { full });
            var actual = parse.Invoke(null, new object[] { shipped });
            if (!JToken.DeepEquals(JToken.FromObject(expected), JToken.FromObject(actual)))
                throw new InvalidOperationException("Runtime projection changed the actual physics reader result.");
            var projected = JObject.Parse(full);
            // Derive the projection from compiled runtime DTOs, independently
            // of the Python exporter, so a future reader field cannot vanish.
            var modelFields = typeof(LovePlusNativePhysicsDocument.Model).GetFields().Select(f => f.Name).ToArray();
            var groupFields = typeof(LovePlusNativePhysicsDocument.SourceGroup).GetFields().Select(f => f.Name).ToArray();
            foreach (var model in ((JObject)projected["models"]).Properties())
            {
                var entry = (JObject)model.Value;
                foreach (var field in entry.Properties().ToArray())
                    if (!modelFields.Contains(field.Name)) field.Remove();
                foreach (JObject group in entry["groups"])
                    foreach (var field in group.Properties().ToArray())
                        if (!groupFields.Contains(field.Name)) field.Remove();
            }
            if (!JToken.DeepEquals(projected, JObject.Parse(shipped)))
                throw new InvalidOperationException("Shipped physics still carries resolved audit copies, or omits runtime inputs.");
            Debug.Log($"LOVEPLUS_PHYSICS_RUNTIME_PROJECTION_OK: models={((JObject)projected["models"]).Count}, fullBytes={new FileInfo(sourcePath).Length}, runtimeBytes={new FileInfo("Assets/LovePlusContent/LovePlusDemo/NativePhysics.json").Length}");
            LovePlusNativePhysicsSmokeTest.RunFromCommandLine();
        }
    }
}
