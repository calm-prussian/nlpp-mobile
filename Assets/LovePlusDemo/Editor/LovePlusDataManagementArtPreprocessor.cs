using System;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public sealed class LovePlusDataManagementArtPreprocessor /* decoupled: external ROM/extra/other assets mount at runtime */
    {
        public int callbackOrder => 0;
        public void OnPreprocessBuild(BuildReport report) => Check();

        public static void Check()
        {
            const string root = "unity-assets/bootstrap/LovePlusDemo/UI/";
            const string imported = "Assets/Resources/LovePlusDemo/UI/";
            var catalog = JObject.Parse(File.ReadAllText(root + "DataManagementRedraw/catalog.json"));
            if ((string)catalog["schema"] != "loveplus-data-delete-icons-redraw-v1" ||
                (int)catalog["scale"] != 8 || ((JArray)catalog["sources"]).Count != 4)
                throw new BuildFailedException("Restore DataDelete icon art with tools.LovePlusDataManagementArt.");
            using var hash = SHA256.Create();
            string Sha(string file) => BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(file))).Replace("-", "").ToLowerInvariant();
            if (Sha(root + "DataManagementNative/presentation.json") != (string)catalog["nativePackSha256"])
                throw new BuildFailedException("DataDelete native icon presentation hash changed.");
            foreach (var row in catalog["sources"])
            {
                var name = (string)row["drawing"];
                var image = AssetDatabase.LoadAssetAtPath<Texture2D>(imported + "DataManagementRedraw/" + name + ".png");
                var native = AssetDatabase.LoadAssetAtPath<Texture2D>(imported + "DataManagementNative/" + name + ".png");
                if (image == null || image.width != 512 || image.height != 384 || !LovePlusBuildPreflightAudit.IsApprovedUiTextureFormat(image.format) ||
                    native == null || native.width != 64 || native.height != 48 || native.format != TextureFormat.RGBA32 ||
                    Sha(root + "DataManagementRedraw/" + name + ".png") != (string)row["sha256"] ||
                    Sha(root + "DataManagementNative/" + name + ".png") != (string)row["sourceSha256"] ||
                    (LovePlusBuildPreflightAudit.VerifyExtractedSources && Sha((string)row["source"]) != (string)row["sourceSha256"]))
                    throw new BuildFailedException("DataDelete icon PNG/import/source mismatch: " + name);
            }
            var presentation = JObject.Parse(File.ReadAllText(root + "DataManagementNative/presentation.json"));
            if (LovePlusBuildPreflightAudit.VerifyExtractedSources)
            {
                foreach (var row in presentation["sources"])
                    if (Sha((string)row["path"]) != (string)row["sha256"])
                        throw new BuildFailedException("DataDelete BCLYT/BCLAN source changed: " + (string)row["path"]);
            }
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(imported + "DataManagementNative/presentation.json");
            if (asset == null || asset.text != File.ReadAllText(root + "DataManagementNative/presentation.json"))
                throw new BuildFailedException("DataDelete icon native TextAsset differs from source.");
            Debug.Log("LOVEPLUS_DATA_DELETE_ART_OK: 4 RGBA32 8x redraws, 4 originals and native icon acts");
            var import = JObject.Parse(File.ReadAllText(root + "DataManagementRedraw/import-catalog.json"));
            var importImage = AssetDatabase.LoadAssetAtPath<Texture2D>(imported + "DataManagementRedraw/DD_Data_iconImport3ds.png");
            if ((string)import["schema"] != "loveplus-save-import-icon-v1" || importImage == null ||
                importImage.width != 640 || importImage.height != 384 || !LovePlusBuildPreflightAudit.IsApprovedUiTextureFormat(importImage.format) ||
                Sha(root + "DataManagementRedraw/DD_Data_iconImport3ds.png") != (string)import["sha256"] ||
                Sha("tools/LovePlusDataManagementArt.py") != (string)import["sharedCardSourceSha256"])
                throw new BuildFailedException("Restore the monochrome import icon with tools.LovePlusSaveImportIconArt --stage.");
            Debug.Log("LOVEPLUS_SAVE_IMPORT_ICON_ART_OK: grayscale 80x48 at 8x, shared GameDelete card geometry");
        }
    }
}
