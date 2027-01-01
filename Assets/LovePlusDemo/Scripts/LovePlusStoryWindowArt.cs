using System;
using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;
namespace LovePlus.Demo
{
 /// <summary>Approved full-canvas 16x pixels, preserving original slices/UVs.</summary>
 public static class LovePlusStoryWindowArt
 {
  public const string Root="LovePlusDemo/UI/StoryWindowRedraw/";
  [Serializable] private sealed class Catalog{public Asset[] assets;}
  [Serializable] private sealed class Asset{public string original,resource;}
  private static Dictionary<string,string> replacements;
  private static bool catalogAttempted;
  internal static void ClearCache() { replacements = null; catalogAttempted = false; }
  public static Sprite LoadSprite(string original)
  {
   var sprite=LovePlusResources.Load<Sprite>(original);
   if(sprite==null||!original.StartsWith("LovePlusDemo/UI/ScenarioHud/",StringComparison.Ordinal))return sprite;
   if(!catalogAttempted)
   {
    catalogAttempted=true;
    var catalog=LovePlusResources.Load<TextAsset>(Root+"catalog");
    if(catalog!=null)
    {
     replacements=new Dictionary<string,string>(StringComparer.Ordinal);
     foreach(var a in JsonUtility.FromJson<Catalog>(catalog.text).assets)replacements.Add(a.original,a.resource);
    }
   }
   if(replacements!=null&&replacements.TryGetValue(original,out var resource))
   {
    var texture=LovePlusResources.Load<Texture2D>(resource);
    if(texture!=null)LovePlusHighDefinitionUi.RegisterEmbeddedReplacement(sprite.texture,texture);
   }
   return sprite;
  }
 }
}
