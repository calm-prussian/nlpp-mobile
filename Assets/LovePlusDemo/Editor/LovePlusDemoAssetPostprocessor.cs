using UnityEditor;

namespace LovePlus.Demo.Editor
{
    public sealed class LovePlusDemoAssetPostprocessor : AssetPostprocessor
    {
        public static void ReimportHighDefinitionTexturesFromCommandLine()
        {
            try
            {
                var root = "Assets/LovePlusContent/LovePlusDemo/HighDefinition";
                var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { root });
                foreach (var guid in guids)
                {
                    AssetDatabase.ImportAsset(
                        AssetDatabase.GUIDToAssetPath(guid),
                        ImportAssetOptions.ForceUpdate);
                }
                AssetDatabase.SaveAssets();
                UnityEngine.Debug.Log(
                    $"LOVEPLUS_HD_TEXTURES_REIMPORTED: count={guids.Length}");
                EditorApplication.Exit(0);
            }
            catch (System.Exception exception)
            {
                UnityEngine.Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private void OnPreprocessTexture()
        {
            if (assetPath.Contains("/LovePlusContent/LovePlusDemo/TownMap/Objects/"))
            {
                var objectImporter = (TextureImporter)assetImporter;
                objectImporter.textureShape = TextureImporterShape.Texture2D;
                objectImporter.textureType = TextureImporterType.Default;
                objectImporter.alphaIsTransparency = true;
                objectImporter.mipmapEnabled = false;
                objectImporter.npotScale = TextureImporterNPOTScale.None;
                objectImporter.wrapMode = UnityEngine.TextureWrapMode.Clamp;
                objectImporter.filterMode = UnityEngine.FilterMode.Bilinear;
                objectImporter.textureCompression = TextureImporterCompression.Uncompressed;
                return;
            }
            if (assetPath.Contains("/LovePlusContent/LovePlusDemo/UI/Gallery/Special/Images/") ||
                assetPath.Contains("/LovePlusContent/LovePlusDemo/UI/Gallery/Thumbnails/") ||
                assetPath.Contains("/Resources/LovePlusDemo/UI/Gallery/Special/Images/") ||
                assetPath.Contains("/Resources/LovePlusDemo/UI/Gallery/Thumbnails/"))
            {
                // Each CG is loaded independently by the gallery viewer. Keep
                // the native padded texture dimensions for its texi UV rectangle.
                var pictureImporter = (TextureImporter)assetImporter;
                pictureImporter.textureType = TextureImporterType.Default;
                pictureImporter.sRGBTexture = true;
                pictureImporter.mipmapEnabled = false;
                pictureImporter.npotScale = TextureImporterNPOTScale.None;
                pictureImporter.wrapMode = UnityEngine.TextureWrapMode.Clamp;
                pictureImporter.filterMode = UnityEngine.FilterMode.Bilinear;
                pictureImporter.textureCompression = TextureImporterCompression.CompressedHQ;
                ApplyMobileCompressionDefaults(pictureImporter, 2048, TextureImporterFormat.ASTC_4x4);
                return;
            }
            if (assetPath.Contains("/Resources/LovePlusDemo/Characters/FaceLayers/"))
            {
                var faceImporter = (TextureImporter)assetImporter;
                faceImporter.textureType = TextureImporterType.Default;
                faceImporter.alphaIsTransparency = true;
                faceImporter.sRGBTexture = true;
                faceImporter.mipmapEnabled = true;
                faceImporter.filterMode = UnityEngine.FilterMode.Bilinear;
                faceImporter.textureCompression = TextureImporterCompression.CompressedHQ;
                return;
            }
            if (!assetPath.Contains("/LovePlusContent/LovePlusDemo/UI/FileSelect/") &&
                !assetPath.Contains("/LovePlusContent/LovePlusDemo/UI/") &&
                !assetPath.Contains("/LovePlusContent/LovePlusDemo/Backgrounds/") &&
                !assetPath.Contains("/LovePlusContent/LovePlusDemo/HighDefinition/") &&
                !assetPath.Contains("/Resources/LovePlusDemo/UI/") &&
                !assetPath.Contains("/Resources/LovePlusDemo/Backgrounds/") &&
                !assetPath.Contains("/Resources/LovePlusDemo/HighDefinition/"))
            {
                return;
            }

            var importer = (TextureImporter)assetImporter;
            var isHighDefinitionUi = assetPath.Contains("/HighDefinition/UI/") ||
                assetPath.Contains("/Resources/LovePlusDemo/UI/MyroomIcons/") ||
                assetPath.Contains("/Resources/LovePlusDemo/UI/ModeBadges/") ||
                assetPath.Contains("/Resources/LovePlusDemo/UI/LplusStatus/") ||
                assetPath.Contains("/Resources/LovePlusDemo/UI/CommunicationIcons/");
            if (assetPath.Contains("/Resources/LovePlusDemo/UI/CommunicationIcons/")) importer.maxTextureSize = 1024;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            if (isHighDefinitionUi)
            {
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.wrapMode = UnityEngine.TextureWrapMode.Clamp;
            }
            var isPixelCalendarAtlas = assetPath.Contains("/HighDefinition/UI/Calendar/") &&
                assetPath.EndsWith("/Calendar_EventIcons.png");
            var isPixelDiarySymbol = assetPath.Contains("/HighDefinition/UI/Calendar/Diary/LayeredV4/") &&
                !System.IO.Path.GetFileName(assetPath).StartsWith("Scd_TimeLine_Btn_Base", System.StringComparison.Ordinal);
            importer.filterMode = isPixelCalendarAtlas || isPixelDiarySymbol || assetPath.EndsWith("/Startup/loadingicon_00.png")
                ? UnityEngine.FilterMode.Point
                : UnityEngine.FilterMode.Bilinear;
            var isHighDefinition = assetPath.Contains("/HighDefinition/");
            var isAstcBootstrapRedraw =
                assetPath.Contains("/Resources/LovePlusDemo/UI/FoodHeaderArt/") ||
                assetPath.Contains("/Resources/LovePlusDemo/UI/ShopRedraw/") ||
                assetPath.Contains("/Resources/LovePlusDemo/UI/MyroomIcons/");
            var hasBootstrapMobileOverrides = isAstcBootstrapRedraw &&
                importer.GetPlatformTextureSettings("Android").overridden &&
                importer.GetPlatformTextureSettings("iPhone").overridden;
            if (!hasBootstrapMobileOverrides)
            {
                importer.textureCompression =
                    assetPath.Contains("/Backgrounds/Recovered/") || isHighDefinition || isAstcBootstrapRedraw
                    ? TextureImporterCompression.CompressedHQ
                    : TextureImporterCompression.Uncompressed;
            }
            if (isHighDefinition)
            {
                var format = isHighDefinitionUi
                    ? TextureImporterFormat.ASTC_4x4
                    : TextureImporterFormat.ASTC_6x6;
                ApplyMobileCompressionDefaults(importer, 2048, format);
            }
            else if (isAstcBootstrapRedraw)
            {
                var maxSize = assetPath.Contains("/Resources/LovePlusDemo/UI/MyroomIcons/") ? 2048 : 4096;
                if (!hasBootstrapMobileOverrides)
                    importer.maxTextureSize = maxSize;
                ApplyMobileCompressionDefaults(importer, maxSize, TextureImporterFormat.ASTC_4x4);
            }
        }

        private static void ApplyMobileCompressionDefaults(TextureImporter importer, int maxSize, TextureImporterFormat format)
        {
            foreach (var platform in new[] { "Android", "iPhone" })
            {
                var settings = importer.GetPlatformTextureSettings(platform);
                // Explicit import settings include the per-asset mobile caps.
                if (settings.overridden) continue;
                settings.overridden = true;
                settings.maxTextureSize = maxSize;
                settings.format = format;
                settings.compressionQuality = 50;
                importer.SetPlatformTextureSettings(settings);
            }
        }
    }
}
