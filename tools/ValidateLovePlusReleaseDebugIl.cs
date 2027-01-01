// Read-only check of the actual non-Development player assembly. Compile with
// the Unity-bundled C# compiler and Mono.Cecil; no Unity Editor API is required.
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class ValidateLovePlusReleaseDebugIl
{
    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    private static bool Calls(Instruction instruction, string type, string name)
    {
        var method = instruction.Operand as MethodReference;
        return instruction.OpCode == OpCodes.Call && method != null &&
            method.DeclaringType.FullName == type && method.Name == name;
    }

    private static int Main(string[] args)
    {
        try
        {
            Require(args.Length == 1 || args.Length == 2,
                "Pass the compiled Android LovePlus.Demo.dll (and optional LovePlus.Runtime.dll) or legacy Assembly-CSharp.dll");
            var demoPath = args[0];
            var runtimePath = args.Length == 2 ? args[1] : Path.Combine(Path.GetDirectoryName(demoPath) ?? ".", "LovePlus.Runtime.dll");
            using (var demoAssembly = AssemblyDefinition.ReadAssembly(demoPath))
            using (var runtimeAssembly = File.Exists(runtimePath) && !string.Equals(Path.GetFullPath(runtimePath), Path.GetFullPath(demoPath), StringComparison.Ordinal)
                ? AssemblyDefinition.ReadAssembly(runtimePath)
                : null)
            {
                var bootstrap = demoAssembly.MainModule.Types.Single(type => type.FullName == "LovePlus.Demo.LovePlusDemoBootstrap");
                var method = bootstrap.Methods.Single(item => item.Name == "ShowInstructionDebug");
                var il = method.Body.Instructions.Where(item => item.OpCode != OpCodes.Nop).ToArray();
                Require(Calls(il[0], "UnityEngine.Application", "get_isEditor") &&
                    Calls(il[1], "UnityEngine.Debug", "get_isDebugBuild") &&
                    Calls(il[2], bootstrap.FullName, "ShouldAllowDeveloperTools"),
                    "Debug page lacks its build guard before any session side effects");
                Require((il[3].OpCode == OpCodes.Brtrue || il[3].OpCode == OpCodes.Brtrue_S) &&
                    il[4].OpCode == OpCodes.Ret && ReferenceEquals(il[3].Operand, il[5]),
                    "Denied debug-page entry does not immediately return");
                var title = bootstrap.Methods.Single(item => item.Name == "DispatchTitleSelection");
                Require(title.Body.Instructions.Any(item => Calls(item, bootstrap.FullName, "ShouldOpenTitleInstructionDebug")),
                    "Title dispatch omitted developer gate");
                var registryOwner = runtimeAssembly ?? demoAssembly;
                var registry = registryOwner.MainModule.Types.Single(type => type.FullName == "LovePlus.Scenario.NativeCommandRegistry");
                var constructor = registry.Methods.Single(item => item.IsConstructor && !item.IsStatic);
                Require(constructor.Body.Instructions.Any(item => item.OpCode == OpCodes.Ldstr &&
                    (string)item.Operand == "Native command compatibility fallbacks are forbidden in non-development players."),
                    "Assembly lacks the non-Editor/non-Development preprocessor branch");
                Require(!demoAssembly.MainModule.AssemblyReferences.Any(item => item.Name.StartsWith("UnityEditor", StringComparison.Ordinal)),
                    "Player demo assembly unexpectedly references UnityEditor");
                if (runtimeAssembly != null)
                {
                    Require(!runtimeAssembly.MainModule.AssemblyReferences.Any(item => item.Name.StartsWith("UnityEditor", StringComparison.Ordinal)),
                        "Player runtime assembly unexpectedly references UnityEditor");
                }
                using (var sha = SHA256.Create())
                    Console.WriteLine("LOVEPLUS_RELEASE_DEBUG_IL_OK sha256=" +
                        BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(demoPath))).Replace("-", "").ToLowerInvariant());
                Console.WriteLine("Verified: non-Development branch, denied-entry return, title gate, no UnityEditor reference.");
                Console.WriteLine("Scope: player assembly only; APK/IL2CPP/device UI not executed.");
            }
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }
}
