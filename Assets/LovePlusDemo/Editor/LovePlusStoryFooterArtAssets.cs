using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Content;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>Reject missing or downsampled approved story HUD art before Player build.</summary>
    public sealed class LovePlusStoryFooterArtAssets /* decoupled: external ROM/extra/other assets mount at runtime */
    {
        [Serializable] private sealed class Catalog { public Asset[] assets; }
        [Serializable] private sealed class Asset
        {
            public string name, resource, sha256;
            public int[] size;
            public int x, y, width, height;
        }
        public int callbackOrder => -80;
        public void OnPreprocessBuild(BuildReport report) => Validate();
        public static void Validate()
        {
            var text=LovePlusResources.Load<TextAsset>(LovePlusStoryFooterArt.Root+"catalog");
            if(text==null) throw new BuildFailedException("Restore approved story HUD art with tools.LovePlusStoryFooterArt stage.");
            var assets=JsonUtility.FromJson<Catalog>(text.text).assets;
            var expected=Enumerable.Range(0,5).Select(i=>"main_left_icon_type"+i.ToString("00"))
                .Concat(new[]{"main_left_icon_spot","main_left_icon_handshake","main_left_icon_skinship_00"})
                .Concat(new[]{"manaka","nene","rinko"}.SelectMany(g=>Enumerable.Range(0,3).Select(i=>"main_left_icon_"+g+"_feel"+i.ToString("00"))));
            if(assets==null || !assets.Select(a=>a.name).OrderBy(n=>n).SequenceEqual(expected.OrderBy(n=>n)))
                throw new BuildFailedException("Story HUD art must contain exactly the approved 17 identities.");
            foreach(var a in assets)
            {
                var texture=LovePlusResources.Load<Texture2D>(a.resource);
                if(a.resource!=LovePlusStoryFooterArt.Root+a.name || texture==null || a.size==null || a.size.Length!=2 ||
                    !LovePlusBuildPreflightAudit.MatchesApprovedDimensions(texture,a.size[0],a.size[1],512) ||
                    !LovePlusBuildPreflightAudit.IsApprovedUiTextureFormat(texture.format) ||
                    Math.Min(texture.width,texture.height)<64 || a.x<0 || a.y<0 || a.width<=0 || a.height<=0 ||
                    a.x+a.width>a.size[0] || a.y+a.height>a.size[1])
                    throw new BuildFailedException("Story HUD art missing, compressed or downsampled: "+a.name);
                using(var sha=SHA256.Create())
                {
                    var digest=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(AssetDatabase.GetAssetPath(texture)))).Replace("-","").ToLowerInvariant();
                    if(digest!=a.sha256) throw new BuildFailedException("Approved story HUD PNG bytes changed: "+a.name);
                }
            }
        }
    }
}
