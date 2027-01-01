using System;
using System.Reflection;

namespace LovePlus.Scenario.Editor
{
    /// <summary>
    /// Invokes static smoke-test or postprocessor methods declared in
    /// <c>LovePlus.Demo.Editor</c> without introducing an assembly cycle from
    /// <c>LovePlus.Runtime.Editor</c> back to <c>LovePlus.Demo.Editor</c>.
    /// </summary>
    internal static class LovePlusDemoEditorBridge
    {
        private const string DemoEditorAssemblyName = "LovePlus.Demo.Editor";
        private const BindingFlags StaticAny = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        internal static void Invoke(string fullTypeName, string methodName, params object[] args)
        {
            Invoke<object>(fullTypeName, methodName, args);
        }

        internal static T Invoke<T>(string fullTypeName, string methodName, params object[] args)
        {
            var type = Type.GetType($"{fullTypeName}, {DemoEditorAssemblyName}", throwOnError: false);
            if (type == null)
            {
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    type = assembly.GetType(fullTypeName, throwOnError: false);
                    if (type != null)
                    {
                        break;
                    }
                }
            }
            if (type == null)
            {
                throw new TypeLoadException($"Could not locate editor type '{fullTypeName}' in '{DemoEditorAssemblyName}'.");
            }

            MethodInfo match = null;
            var candidates = type.GetMethods(StaticAny);
            for (var i = 0; i < candidates.Length; i++)
            {
                var candidate = candidates[i];
                if (!string.Equals(candidate.Name, methodName, StringComparison.Ordinal))
                {
                    continue;
                }
                var parameters = candidate.GetParameters();
                if (parameters.Length == args.Length)
                {
                    match = candidate;
                    break;
                }
            }
            if (match == null)
            {
                throw new MissingMethodException(fullTypeName, methodName);
            }

            try
            {
                var result = match.Invoke(null, args);
                return result == null ? default : (T)result;
            }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                throw;
            }
        }
    }
}
