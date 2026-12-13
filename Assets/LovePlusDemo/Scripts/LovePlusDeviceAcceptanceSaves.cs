using System;
using System.IO;
using System.Linq;

namespace LovePlus.Demo
{
    /// <summary>Development-only test copies; never replaces the player's saves.</summary>
    public static class LovePlusDeviceAcceptanceSaves
    {
        public static string ResolveRecoveryRoot(
            string persistentRoot, bool developmentBuild, bool requested, string caseId)
        {
            if (!developmentBuild || !requested || string.IsNullOrEmpty(caseId))
                return ResolveRoot(persistentRoot, developmentBuild, requested);
            if (caseId.Length > 64 || caseId.Any(character =>
                    !(character >= 'a' && character <= 'z') &&
                    !(character >= 'A' && character <= 'Z') &&
                    !(character >= '0' && character <= '9') && character != '-' && character != '_'))
                throw new ArgumentException("Acceptance case ID must contain only ASCII letters, digits, '-' or '_'.", nameof(caseId));

            var root = Path.Combine(persistentRoot, "FriendModeDebug", "RecoveryAcceptance");
            var caseRoot = Path.Combine(root, caseId);
            var saves = Path.Combine(caseRoot, "saves");
            foreach (var path in new[] { persistentRoot, Path.Combine(persistentRoot, "FriendModeDebug"), root, caseRoot, saves })
            {
                if (Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Acceptance directories cannot be symbolic links: " + path);
            }
            // Existing isolated cases survive process death. Never recopy the
            // player's files over a fixture or over partially completed work.
            if (Directory.Exists(saves)) return saves;
            Directory.CreateDirectory(saves);
            var source = Path.Combine(persistentRoot, "LovePlusSaves");
            CopySaveFiles(source, saves);
            return saves;
        }

        public static string ResolveRoot(string persistentRoot, bool developmentBuild, bool requested)
        {
            var source = Path.Combine(persistentRoot, "LovePlusSaves");
            if (!developmentBuild || !requested) return source;

            var destination = Path.Combine(persistentRoot, "FriendModeDebug", "AcceptanceSaves",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(destination);
            CopySaveFiles(source, destination);
            return destination;
        }

        private static void CopySaveFiles(string source, string destination)
        {
            if (Directory.Exists(source))
            {
                foreach (var file in Directory.EnumerateFiles(source))
                {
                    var extension = Path.GetExtension(file);
                    if (extension != ".json" && extension != ".bak") continue;
                    File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), false);
                }
            }
        }
    }
}
