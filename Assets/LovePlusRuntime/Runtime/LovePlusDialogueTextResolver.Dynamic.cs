using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusDialogueTextResolver
    {
        private readonly List<DynamicScope> dynamicScopes = new List<DynamicScope>();

        private IReadOnlyList<string> NativeSlotOrder
        {
            get
            {
                for (var i = dynamicScopes.Count - 1; i >= 0; i--)
                    if (dynamicScopes[i].NativeSlots != null) return dynamicScopes[i].NativeSlots;
                return null;
            }
        }

        /// <summary>Bindings belong to one live owner. Disposal removes only this
        /// owner, including when scopes finish out of order.</summary>
        public DynamicScope CreateDynamicScope()
        {
            var scope = new DynamicScope(this);
            dynamicScopes.Add(scope);
            return scope;
        }

        private bool TryResolveDynamicToken(string token, out string value)
        {
            for (var i = dynamicScopes.Count - 1; i >= 0; i--)
                if (dynamicScopes[i].Values.TryGetValue(token, out value)) return true;
            value = null;
            return false;
        }

        private bool TryResolveDynamicLiteral(string token, out string value)
        {
            for (var i = dynamicScopes.Count - 1; i >= 0; i--)
                if (dynamicScopes[i].Literals.TryGetValue(token, out value)) return true;
            value = null;
            return false;
        }

        public sealed class DynamicScope : IDisposable
        {
            private LovePlusDialogueTextResolver owner;
            internal readonly Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.Ordinal);
            internal readonly Dictionary<string, string> Literals = new Dictionary<string, string>(StringComparer.Ordinal);
            internal string[] NativeSlots { get; private set; }
            internal DynamicScope(LovePlusDialogueTextResolver owner) { this.owner = owner; }
            internal void SetNativeSlotOrder(IReadOnlyList<string> tokens)
            {
                if (owner == null) throw new ObjectDisposedException(nameof(DynamicScope));
                if (tokens == null || tokens.Count != LovePlusScriptTextBank.SlotCount)
                    throw new ArgumentException("Expected the actual44-slot TextResource table.", nameof(tokens));
                var copy = new string[tokens.Count];
                for (var i = 0; i < copy.Length; i++)
                    copy[i] = !string.IsNullOrEmpty(tokens[i]) ? tokens[i] :
                        throw new ArgumentException("A native text marker is missing.", nameof(tokens));
                NativeSlots = copy;
            }
            public void Set(string nativeToken, string value)
            {
                if (owner == null) throw new ObjectDisposedException(nameof(DynamicScope));
                if (string.IsNullOrEmpty(nativeToken) || nativeToken.Length < 3 ||
                    nativeToken[0] != '▲' || nativeToken[nativeToken.Length - 1] != '▲')
                    throw new ArgumentException("Expected an original delimited text marker.", nameof(nativeToken));
                Values[nativeToken.Substring(1, nativeToken.Length - 2)] = value ?? string.Empty;
            }
            public void SetUnavailable(string nativeToken)
            {
                Set(nativeToken, string.Empty);
                Values[nativeToken.Substring(1, nativeToken.Length - 2)] = null;
            }
            public void SetLiteral(string nativeToken, string value, bool unavailable = false)
            {
                if (owner == null) throw new ObjectDisposedException(nameof(DynamicScope));
                if (nativeToken != "●" && nativeToken != "○○○○○○○○")
                    throw new ArgumentException("Expected original text slot0/3 literal.", nameof(nativeToken));
                Literals[nativeToken] = unavailable ? null : value ?? string.Empty;
            }
            public void Dispose()
            {
                owner?.dynamicScopes.Remove(this);
                owner = null;
                Values.Clear();
                Literals.Clear();
                NativeSlots = null;
            }
        }
    }
}
