using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>Shared helpers for APK build preprocessors and a batchmode runner that executes
    /// every IPreprocessBuildWithReport without relying on extracted/ or archived intermediates.</summary>
    public static class LovePlusBuildPreflightAudit
    {
        /// <summary>False by default so APK builds depend only on unity-assets/ and resource/.
        /// Set LOVEPLUS_VERIFY_EXTRACTED_SOURCES=1 when regenerating assets from extracted/.</summary>
        public static bool VerifyExtractedSources =>
            Environment.GetEnvironmentVariable("LOVEPLUS_VERIFY_EXTRACTED_SOURCES") == "1";

        public static string ResolveUnityAssetPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            if (path.StartsWith("resource/unity/", StringComparison.Ordinal))
                return "unity-assets/content/" + path.Substring("resource/unity/".Length);
            if (path.StartsWith("resource/bootstrap/", StringComparison.Ordinal))
                return "unity-assets/bootstrap/" + path.Substring("resource/bootstrap/".Length);
            return path;
        }

        /// <summary>Accepts Desktop RGBA32 and mobile hardware-compressed ASTC formats.</summary>
        public static bool IsApprovedUiTextureFormat(TextureFormat format, bool allowAlpha8 = false)
        {
            if (format == TextureFormat.RGBA32 || format == TextureFormat.ASTC_4x4 || format == TextureFormat.ASTC_6x6)
                return true;
            return allowAlpha8 && format == TextureFormat.Alpha8;
        }

        /// <summary>Accepts exact source dimensions or aspect-ratio-preserving mobile maxTextureSize downscale.</summary>
        public static bool MatchesApprovedDimensions(Texture2D texture, int sourceWidth, int sourceHeight, int mobileMaxCap)
        {
            if (texture == null || texture.width <= 0 || texture.height <= 0 || sourceWidth <= 0 || sourceHeight <= 0)
                return false;
            if (texture.width == sourceWidth && texture.height == sourceHeight)
                return true;
            var sourceMax = Math.Max(sourceWidth, sourceHeight);
            var actualMax = Math.Max(texture.width, texture.height);
            if (mobileMaxCap <= 0 || sourceMax <= mobileMaxCap || actualMax != mobileMaxCap)
                return false;
            var expectedAspect = sourceWidth / (float)sourceHeight;
            var actualAspect = texture.width / (float)texture.height;
            return Mathf.Abs(actualAspect - expectedAspect) / Mathf.Max(expectedAspect, 0.001f) <= 0.015f;
        }

        public static void RunAllPreprocessorsFromCommandLine()
        {
            var preprocessors = TypeCache.GetTypesDerivedFrom<IPreprocessBuildWithReport>()
                .Where(t => !t.IsAbstract && !t.IsInterface && t.Namespace != null && t.Namespace.StartsWith("LovePlus.", StringComparison.Ordinal))
                .Select(t => (IPreprocessBuildWithReport)Activator.CreateInstance(t))
                .OrderBy(p => p.callbackOrder)
                .ThenBy(p => p.GetType().Name, StringComparer.Ordinal)
                .ToArray();

            foreach (var p in preprocessors)
            {
                Debug.Log($"LOVEPLUS_PREFLIGHT_RUN: {p.GetType().Name} (order={p.callbackOrder})");
                p.OnPreprocessBuild(null);
            }
            Debug.Log($"LOVEPLUS_ALL_BUILD_PREPROCESSORS_OK: count={preprocessors.Length}, verifyExtracted={VerifyExtractedSources}");
        }
    }
}
