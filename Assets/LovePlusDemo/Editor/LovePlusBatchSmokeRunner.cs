using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LovePlus.Demo.Editor
{
    /// <summary>
    /// Executes multiple Unity Editor smoke tests sequentially inside a single
    /// batchmode Unity process to avoid paying N cold Unity startups.
    ///
    /// Usage:
    ///   LOVEPLUS_SMOKE_METHODS="TypeA.RunFromCommandLine,Namespace.TypeB.Run" \
    ///   "$UNITY_BIN" -batchmode -nographics -quit -projectPath "$PWD" \
    ///     -executeMethod LovePlus.Demo.Editor.LovePlusBatchSmokeRunner.RunFromCommandLine \
    ///     -logFile Builds/tmp/smoke-batch.log
    ///
    /// Optional:
    ///   LOVEPLUS_SMOKE_METHODS_FILE=path/to/list.txt  (one method per line; '#' comments ignored)
    ///   LOVEPLUS_SMOKE_CONTINUE_ON_ERROR=1            (run remaining tests even after a failure)
    /// </summary>
    public static class LovePlusBatchSmokeRunner
    {
        private const BindingFlags StaticAny = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        public static void RunFromCommandLine()
        {
            var entries = ReadRequestedEntries();
            if (entries.Count == 0)
            {
                throw new InvalidOperationException(
                    "Set LOVEPLUS_SMOKE_METHODS (comma/newline separated) or LOVEPLUS_SMOKE_METHODS_FILE.");
            }

            var continueOnError = Environment.GetEnvironmentVariable("LOVEPLUS_SMOKE_CONTINUE_ON_ERROR") == "1";
            var totalWatch = Stopwatch.StartNew();
            var failures = new List<string>();
            var passed = 0;

            Debug.Log($"LOVEPLUS_BATCH_SMOKE_START: count={entries.Count}");
            foreach (var spec in entries)
            {
                var method = ResolveMethod(spec);
                var label = $"{method.DeclaringType.FullName}.{method.Name}";
                var stepWatch = Stopwatch.StartNew();
                Debug.Log($"LOVEPLUS_BATCH_SMOKE_CASE_START: {label}");
                try
                {
                    method.Invoke(null, null);
                    stepWatch.Stop();
                    passed++;
                    Debug.Log($"LOVEPLUS_BATCH_SMOKE_CASE_PASS: {label} ({stepWatch.Elapsed.TotalSeconds:F2}s)");
                }
                catch (TargetInvocationException ex)
                {
                    stepWatch.Stop();
                    var inner = ex.InnerException ?? ex;
                    Debug.LogError($"LOVEPLUS_BATCH_SMOKE_CASE_FAIL: {label} ({stepWatch.Elapsed.TotalSeconds:F2}s) -> {inner.GetType().Name}: {inner.Message}");
                    Debug.LogException(inner);
                    failures.Add($"{label}: {inner.GetType().Name}: {inner.Message}");
                    if (!continueOnError)
                    {
                        break;
                    }
                }
                catch (Exception ex)
                {
                    stepWatch.Stop();
                    Debug.LogError($"LOVEPLUS_BATCH_SMOKE_CASE_FAIL: {label} ({stepWatch.Elapsed.TotalSeconds:F2}s) -> {ex.GetType().Name}: {ex.Message}");
                    Debug.LogException(ex);
                    failures.Add($"{label}: {ex.GetType().Name}: {ex.Message}");
                    if (!continueOnError)
                    {
                        break;
                    }
                }
            }

            totalWatch.Stop();
            Debug.Log(
                $"LOVEPLUS_BATCH_SMOKE_SUMMARY: passed={passed}/{entries.Count}, failed={failures.Count}, totalSeconds={totalWatch.Elapsed.TotalSeconds:F2}");
            if (failures.Count > 0)
            {
                throw new InvalidOperationException(
                    "Batch smoke tests failed:\n - " + string.Join("\n - ", failures));
            }
        }

        private static List<string> ReadRequestedEntries()
        {
            var results = new List<string>();
            var inline = Environment.GetEnvironmentVariable("LOVEPLUS_SMOKE_METHODS");
            if (!string.IsNullOrWhiteSpace(inline))
            {
                foreach (var token in inline.Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var trimmed = token.Trim();
                    if (!string.IsNullOrEmpty(trimmed) && !trimmed.StartsWith("#", StringComparison.Ordinal))
                    {
                        results.Add(trimmed);
                    }
                }
            }

            var filePath = Environment.GetEnvironmentVariable("LOVEPLUS_SMOKE_METHODS_FILE");
            if (!string.IsNullOrWhiteSpace(filePath))
            {
                if (!File.Exists(filePath))
                {
                    throw new FileNotFoundException("Smoke test list file not found: " + filePath, filePath);
                }
                foreach (var rawLine in File.ReadAllLines(filePath))
                {
                    var trimmed = rawLine.Trim();
                    if (!string.IsNullOrEmpty(trimmed) && !trimmed.StartsWith("#", StringComparison.Ordinal))
                    {
                        results.Add(trimmed);
                    }
                }
            }

            return results;
        }

        private static MethodInfo ResolveMethod(string spec)
        {
            var lastDot = spec.LastIndexOf('.');
            if (lastDot <= 0 || lastDot >= spec.Length - 1)
            {
                throw new ArgumentException($"Invalid smoke method spec '{spec}'. Expected 'TypeName.MethodName' or 'Namespace.TypeName.MethodName'.");
            }

            var typeSpec = spec.Substring(0, lastDot);
            var methodName = spec.Substring(lastDot + 1);
            var assemblies = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => !a.IsDynamic && a.GetName().Name.StartsWith("LovePlus", StringComparison.Ordinal))
                .ToArray();

            var matches = new List<Type>();
            foreach (var assembly in assemblies)
            {
                var exact = assembly.GetType(typeSpec, throwOnError: false);
                if (exact != null)
                {
                    matches.Add(exact);
                    continue;
                }
                if (typeSpec.IndexOf('.') < 0)
                {
                    foreach (var candidate in GetLoadableTypes(assembly))
                    {
                        if (string.Equals(candidate.Name, typeSpec, StringComparison.Ordinal))
                        {
                            matches.Add(candidate);
                        }
                    }
                }
            }

            if (matches.Count == 0)
            {
                throw new TypeLoadException($"Could not locate smoke test type '{typeSpec}' across LovePlus assemblies.");
            }
            if (matches.Count > 1)
            {
                throw new AmbiguousMatchException(
                    $"Ambiguous smoke test type '{typeSpec}': {string.Join(", ", matches.Select(t => t.FullName))}");
            }

            var method = matches[0].GetMethod(methodName, StaticAny, null, Type.EmptyTypes, null);
            if (method == null)
            {
                throw new MissingMethodException(matches[0].FullName, methodName + "()");
            }
            return method;
        }

        private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                return ex.Types.Where(t => t != null);
            }
        }
    }
}
