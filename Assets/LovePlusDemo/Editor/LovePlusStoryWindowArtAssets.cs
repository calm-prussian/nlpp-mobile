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
 public sealed class LovePlusStoryWindowArtAssets /* decoupled: external ROM/extra/other assets mount at runtime */
 {
  [Serializable] private sealed class Catalog{public Asset[] assets;}
  [Serializable] private sealed class Asset{public string name,original,resource,sha256;public int[] size;}
  public int callbackOrder=>-79;
  public void OnPreprocessBuild(BuildReport report)=>Validate();
  public static void Validate()
  {
   var text=LovePlusResources.Load<TextAsset>(LovePlusStoryWindowArt.Root+"catalog");
   if(text==null)throw new BuildFailedException("Missing approved story window art.");
   var rows=JsonUtility.FromJson<Catalog>(text.text).assets;
   var expected=new[]{"main_left_icon_type","main_left_icon_feeling","dat_talkwin_base_00","dat_talkwin_base_01","dat_talkwin_base02","dat_talkwin_base02_01","dat_talkwin_base02_02","dat_talkwin_show","dat_talkwin_show_on","dat_talkwin_autoplay_off","dat_talkwin_autoplay_off_t","dat_talkwin_autoplay_on","dat_talkwin_autoplay_on_t"};
   if(rows==null||!rows.Select(a=>a.name).OrderBy(n=>n).SequenceEqual(expected.OrderBy(n=>n)))throw new BuildFailedException("Story window requires all13 exact approved identities.");
   foreach(var a in rows)
   {
    var t=LovePlusResources.Load<Texture2D>(a.resource);var source=LovePlusStoryWindowArt.LoadSprite(a.original);
    if(t==null||source==null||a.resource!=LovePlusStoryWindowArt.Root+a.name||!LovePlusBuildPreflightAudit.IsApprovedUiTextureFormat(t.format)||!LovePlusBuildPreflightAudit.MatchesApprovedDimensions(t,a.size[0],a.size[1],1024)||a.size[0]!=source.texture.width*16||a.size[1]!=source.texture.height*16||LovePlusHighDefinitionUi.Resolve(source.texture)?.Texture!=t)throw new BuildFailedException("Story window texture/UV replacement differs: "+a.name);
    using(var sha=SHA256.Create())if(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(AssetDatabase.GetAssetPath(t)))).Replace("-","").ToLowerInvariant()!=a.sha256)throw new BuildFailedException("Approved story window bytes changed: "+a.name);
   }
   Debug.Log("LOVEPLUS_STORY_WINDOW_ART_OK assets=13 scale=16 RGBA32 SHA original-UV");
  }
 }
}
