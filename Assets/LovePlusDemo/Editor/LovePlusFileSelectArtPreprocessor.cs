using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public sealed class LovePlusFileSelectArtPreprocessor /* decoupled: external ROM/extra/other assets mount at runtime */
    {
        public int callbackOrder=>0;
        public void OnPreprocessBuild(BuildReport report)=>Check();
        public static void Check()
        {
            const string disk="unity-assets/bootstrap/LovePlusDemo/UI/";
            var catalog=JObject.Parse(File.ReadAllText(disk+"FileSelectRedraw/catalog.json"));
            var sources = catalog["sources"] as JArray;
            var slotLabels = catalog["slot_labels"] as JArray;
            if ((string)catalog["schema"] != "loveplus-file-select-redraw-v1" || sources?.Count != 15 ||
                slotLabels?.Count != 3)
                throw new BuildFailedException("Restore FileSelect art with tools.LovePlusFileSelectArt.");
            for (var index = 0; index < slotLabels.Count; index++)
            {
                var name = $"D_Select_big_data_t{index + 4:00}";
                var row = slotLabels[index];
                if ((string)row["drawing"] != name || (string)row["resource"] != "LovePlusDemo/UI/FileSelectRedraw/" + name ||
                    (int)row["width"] != 2048 || (int)row["height"] != 512)
                    throw new BuildFailedException("Invalid FileSelect slot label: " + name);
            }
            using var hash=SHA256.Create();
            string Sha(string file)=>BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(file))).Replace("-","").ToLowerInvariant();
            var numbers = JObject.Parse(File.ReadAllText(disk + "FileSelectRedraw/slot-numbers-catalog.json"));
            var numberSources = numbers["sources"] as JArray;
            if ((string)numbers["schema"] != "loveplus-file-select-slot-numbers-v1" || numberSources?.Count != 3)
                throw new BuildFailedException("Restore FileSelect slot numbers with tools.LovePlusFileSelectSlotNumberArt --stage.");
            for (var index = 0; index < numberSources.Count; index++)
                if ((string)numberSources[index]["drawing"] != $"D_Select_slot_number{index + 4:00}" ||
                    (int)numberSources[index]["width"] != 384 || (int)numberSources[index]["height"] != 304)
                    throw new BuildFailedException("Invalid FileSelect slot number image.");
            foreach(var row in sources.Concat(slotLabels).Concat(numberSources))
            {
                var name=(string)row["drawing"];
                var image=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/LovePlusDemo/UI/FileSelectRedraw/"+name+".png");
                var sourceCheck = !LovePlusBuildPreflightAudit.VerifyExtractedSources ||
                    Sha((string)row["source"])==(string)row["source_sha256"];
                if(image==null || !LovePlusBuildPreflightAudit.MatchesApprovedDimensions(image,(int)row["width"],(int)row["height"],1024) ||
                    !LovePlusBuildPreflightAudit.IsApprovedUiTextureFormat(image.format) ||
                    Sha(disk+"FileSelectRedraw/"+name+".png")!=(string)row["png_sha256"] || !sourceCheck)
                    throw new BuildFailedException("FileSelect art/import/source mismatch: "+name);
                if(((string)row["resource"]).Contains("FileSelectNative/"))
                {
                    var native=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/LovePlusDemo/UI/FileSelectNative/"+name+".png");
                    if(native==null || Sha(disk+"FileSelectNative/"+name+".png")!=(string)row["source_sha256"])
                        throw new BuildFailedException("FileSelect original fallback missing: "+name);
                }
            }
            var presentation=JObject.Parse(File.ReadAllText(disk+"FileSelectNative/presentation.json"));
            if (LovePlusBuildPreflightAudit.VerifyExtractedSources)
            {
                foreach(var part in presentation["parts"])
                {
                    if(Sha("extracted/"+(string)part["layout"]["source_bclyt"])!=(string)part["layout"]["source_bclyt_sha256"])
                        throw new BuildFailedException("FileSelect BCLYT source changed.");
                    foreach(var act in part["animation_sources"])
                        if(Sha((string)act["path"])!=(string)act["sha256"])
                            throw new BuildFailedException("FileSelect BCLAN source changed.");
                }
            }
            Debug.Log("LOVEPLUS_FILE_SELECT_ART_OK: 15 RGBA32 redraws, 3 curved slot labels, 3 number images, native fallbacks and layouts");
        }
    }
}
