using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>Generate accessors from compiled DTO definitions, never from game/resource IDs.</summary>
    public static class LovePlusCatalogJsonGenerator
    {
        public static void GenerateFromCommandLine()
        {
            Directory.CreateDirectory("build/catalog-json");
            File.WriteAllText("build/catalog-json/LovePlusCatalogJson.Generated.cs", Generate());
            Debug.Log("LOVEPLUS_CATALOG_ACCESSORS_GENERATED");
        }

        public static void VerifyFromCommandLine()
        {
            VerifyCustomSettings();
            var resolver = new LovePlusCatalogJson();
            var fieldCount = 0;
            foreach (var type in Types())
            {
                var contract = (JsonObjectContract)resolver.ResolveContract(type);
                foreach (var field in Fields(type))
                {
                    var property = contract.Properties.Single(value => value.UnderlyingName == field.Name);
                    if (property.ValueProvider.GetType().DeclaringType != typeof(LovePlusCatalogJson))
                        throw new InvalidOperationException("Catalog field still uses reflection: " + type.Name + "." + field.Name);
                    fieldCount++;
                }
            }
            if (File.ReadAllText("Assets/LovePlusRuntime/Runtime/LovePlusCatalogJson.Generated.cs") != Generate())
                throw new InvalidOperationException("Regenerate catalog accessors after DTO changes");
            LovePlusPresentationCatalogSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_CATALOG_ACCESSORS_OK: fields=" + fieldCount);
        }

        private static void VerifyCustomSettings()
        {
            var previous = JsonConvert.DefaultSettings;
            try
            {
                var custom = new DefaultContractResolver { NamingStrategy = new CamelCaseNamingStrategy() };
                JsonConvert.DefaultSettings = () => new JsonSerializerSettings { ContractResolver = custom };
                if (!ReferenceEquals(LovePlusCatalogJson.CreateSerializer().ContractResolver, custom))
                    throw new InvalidOperationException("Catalog optimization replaced an explicit JSON resolver");
            }
            finally { JsonConvert.DefaultSettings = previous; }
        }

        private static IEnumerable<FieldInfo> Fields(Type type) => type.GetFields(
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(field => !field.IsInitOnly && !field.IsDefined(typeof(JsonIgnoreAttribute)))
            .OrderBy(field => field.Name, StringComparer.Ordinal);

        private static Type[] Types()
        {
            var found = new HashSet<Type>();
            void Visit(Type type)
            {
                if (type.IsArray) { Visit(type.GetElementType()); return; }
                if (type.IsGenericType)
                {
                    foreach (var argument in type.GetGenericArguments()) Visit(argument);
                    return;
                }
                if (type.Assembly != typeof(LovePlusFashionDocument).Assembly || !type.IsClass ||
                    !type.IsVisible || !found.Add(type)) return;
                if (type.GetConstructor(Type.EmptyTypes) == null)
                    throw new InvalidOperationException("Catalog DTO lacks a public default constructor: " + type);
                Visit(type.BaseType);
                foreach (var field in Fields(type)) Visit(field.FieldType);
            }
            Visit(typeof(LovePlusPresentationDocument));
            Visit(typeof(LovePlusFashionDocument));
            Visit(typeof(LovePlusNativePhysicsDocument));
            Visit(typeof(LovePlusModelDebugCatalog));
            Visit(typeof(LovePlusAnimationDebugCatalog));
            Visit(typeof(LovePlusAnimationPackIndex));
            Visit(typeof(LovePlusPerformanceCatalog));
            Visit(typeof(LovePlusContentCatalog));
            Visit(typeof(LovePlusFashionTextureLibrary.Index));
            Visit(typeof(ScenarioIrDocument));
            Visit(typeof(SceneDataDocument));
            Visit(typeof(SceneDataIndexDocument));
            return found.OrderBy(type => type.FullName, StringComparer.Ordinal).ToArray();
        }

        private static string Name(Type type)
        {
            if (type.IsArray) return Name(type.GetElementType()) + "[]";
            if (type.IsGenericType)
                return "global::" + type.GetGenericTypeDefinition().FullName.Split('`')[0] + "<" +
                    string.Join(", ", type.GetGenericArguments().Select(Name)) + ">";
            return "global::" + type.FullName.Replace('+', '.');
        }

        private static string Generate()
        {
            var text = new StringBuilder("// Generated by LovePlusCatalogJsonGenerator from compiled DTO fields.\n" +
                "// No resource IDs or mapping values are embedded here.\nnamespace LovePlus.Content\n{\n" +
                "    public sealed partial class LovePlusCatalogJson\n    {\n" +
                "        partial void RegisterGenerated()\n        {\n");
            foreach (var type in Types())
            {
                var name = Name(type);
                text.AppendLine($"            Register(typeof({name}), () => new {name}());");
                foreach (var field in Fields(type))
                    text.AppendLine($"            Field(typeof({name}), \"{field.Name}\", o => (({name})o).@{field.Name}, " +
                        $"(o, v) => (({name})o).@{field.Name} = ({Name(field.FieldType)})v);");
            }
            return text.Append("        }\n    }\n}\n").ToString();
        }
    }
}
