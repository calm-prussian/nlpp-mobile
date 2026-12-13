using System;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
namespace LovePlus.Demo.Editor
{
 public static class LovePlusStoryOwnerBootstrapSmokeTest
 {
  public static void Verify()
  {
   var hostType=typeof(LovePlusDemoBootstrap);var flags=BindingFlags.Instance|BindingFlags.NonPublic;
   foreach(var mode in new[]{"ScheduledEvent","StoryOpening","SceneReplay"})
   {
    var root=new GameObject("Friend obento binding regression");
    try
    {
     var host=root.AddComponent<LovePlusDemoBootstrap>();host.enabled=false;
     var commands=LovePlusNativeCommands.CreateDefault(null);
     var runtime=new ScenarioRuntime(new ScenarioGameState(),commands);
     var driver=root.AddComponent<ScenarioRuntimeDriver>();driver.enabled=false;driver.Initialize(runtime);
     hostType.GetField("scenarioDriver",flags).SetValue(host,driver);
     var modeField=hostType.GetField("activePlayMode",flags);modeField.SetValue(host,Enum.Parse(modeField.FieldType,mode));
     // Friend ScheduledEvent has no Lover scheduledInteraction. Configuring the
     // shared native660 must not dereference a Lover-only scene guard.
     hostType.GetMethod("ConfigureLoverObentoRuntime",flags).Invoke(host,new object[]{commands});
     if(!commands.TryGetHandler(660,out _))throw new Exception("Shared native660 was skipped.");
    }
    finally{UnityEngine.Object.DestroyImmediate(root);}
   }
   Debug.Log("LOVEPLUS_STORY_OWNER_BOOTSTRAP_OK modes=3");
  }
  public static void RunFromCommandLine(){try{Verify();EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}}
 }
}
