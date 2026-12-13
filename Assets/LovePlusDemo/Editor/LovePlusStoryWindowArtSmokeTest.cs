using System;
using System.Reflection;
using LovePlus.Content;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
namespace LovePlus.Demo.Editor
{
 public static class LovePlusStoryWindowArtSmokeTest
 {
  static void Need(bool ok,string message){if(!ok)throw new Exception(message);}
  public static void Verify()
  {
   LovePlusStoryWindowArtAssets.Validate();
   var root=new GameObject("Actual story window image and input-state checks",typeof(RectTransform));
   try
   {
    var target=root.AddComponent<LovePlusHighDefinitionUiImage>();
    var visual=root.AddComponent<LovePlusAutoModeButtonVisual>();visual.Initialize(target);
    foreach(bool on in new[]{false,true})foreach(bool press in new[]{false,true})
    {
     visual.SetAutoModeEnabled(on);if(press)visual.OnPointerDown(null);
     var name="dat_talkwin_autoplay_"+(on?"on":"off")+(press?"_t":"");
     Need(target.mainTexture==LovePlusResources.Load<Texture2D>(LovePlusStoryWindowArt.Root+name),"AUTO state used low resolution: "+name);
     Need(target.sprite.border==new Vector4(64,0,16,0),"AUTO native slice boundaries changed.");
    }
    var pressed=root.AddComponent<LovePlusPressedSpriteVisual>();pressed.Initialize(target,"LovePlusDemo/UI/ScenarioHud/TalkWindow/dat_talkwin_show","LovePlusDemo/UI/ScenarioHud/TalkWindow/dat_talkwin_show_on");
    pressed.OnPointerDown(null);Need(target.mainTexture==LovePlusResources.Load<Texture2D>(LovePlusStoryWindowArt.Root+"dat_talkwin_show_on"),"Pressed chevron used low resolution.");
    pressed.OnPointerUp(null);Need(target.mainTexture==LovePlusResources.Load<Texture2D>(LovePlusStoryWindowArt.Root+"dat_talkwin_show"),"Released chevron used low resolution.");
    var crop=(Sprite)typeof(LovePlusDemoBootstrap).GetMethod("LoadTopLeftSprite",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{"LovePlusDemo/UI/ScenarioHud/TalkWindow/dat_talkwin_base_00",30,74});
    target.sprite=crop;Need(crop.rect.size==new Vector2(30,74),"Native crop coordinates were scaled.");
    Need(target.mainTexture==LovePlusResources.Load<Texture2D>(LovePlusStoryWindowArt.Root+"dat_talkwin_base_00"),"Cropped dialogue arc used low resolution.");
   }
   finally{UnityEngine.Object.DestroyImmediate(root);}
   Debug.Log("LOVEPLUS_STORY_WINDOW_RENDER_BINDINGS_OK auto=4 arrow=2 native-crop=1");
  }
  public static void RunFromCommandLine(){try{Verify();LovePlusStoryOwnerBootstrapSmokeTest.Verify();EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
 }
}
