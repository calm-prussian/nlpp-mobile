using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace LovePlus.Content
{
    /// <summary>Static field access for verified DTOs on IL2CPP; JSON semantics remain Newtonsoft's.</summary>
    public sealed partial class LovePlusCatalogJson : DefaultContractResolver
    {
        private sealed class FieldAccess : IValueProvider
        {
            private readonly Func<object, object> get;
            private readonly Action<object, object> set;
            public FieldAccess(Func<object, object> get, Action<object, object> set)
            { this.get = get; this.set = set; }
            public object GetValue(object target) => get(target);
            public void SetValue(object target, object value) => set(target, value);
        }

        private readonly Dictionary<Type, Func<object>> constructors = new Dictionary<Type, Func<object>>();
        private readonly Dictionary<Type, Dictionary<string, IValueProvider>> fields =
            new Dictionary<Type, Dictionary<string, IValueProvider>>();
        private static readonly LovePlusCatalogJson Shared = new LovePlusCatalogJson();
        private static readonly IContractResolver ImplicitDefault = new JsonSerializer().ContractResolver;

        public LovePlusCatalogJson() => RegisterGenerated();
        partial void RegisterGenerated();

        public static T Deserialize<T>(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            using (var input = new StringReader(json))
            using (var reader = new JsonTextReader(input))
                return CreateSerializer().Deserialize<T>(reader);
        }

        public static JsonSerializer CreateSerializer()
        {
            var serializer = JsonSerializer.CreateDefault();
            // Respect explicitly installed/custom application resolvers.
            if (ReferenceEquals(serializer.ContractResolver, ImplicitDefault))
                serializer.ContractResolver = Shared;
            serializer.CheckAdditionalContent = true;
            return serializer;
        }

        private void Register(Type type, Func<object> create)
        {
            constructors.Add(type, create);
            fields.Add(type, new Dictionary<string, IValueProvider>(StringComparer.Ordinal));
        }

        private void Field(Type type, string name, Func<object, object> get, Action<object, object> set) =>
            fields[type].Add(name, new FieldAccess(get, set));

        protected override JsonObjectContract CreateObjectContract(Type objectType)
        {
            var contract = base.CreateObjectContract(objectType);
            if (constructors.TryGetValue(objectType, out var create)) contract.DefaultCreator = create;
            return contract;
        }

        protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization serialization)
        {
            var property = base.CreateProperty(member, serialization);
            if (member is FieldInfo && fields.TryGetValue(member.DeclaringType, out var access) &&
                access.TryGetValue(member.Name, out var provider)) property.ValueProvider = provider;
            return property;
        }
    }
}
