#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
 public static class CameraSmokeTest
 {
  public static void RunFromCommandLine()
  {
   RunAll(Path.GetFullPath(Path.Combine(Application.dataPath,"..")));
   Debug.Log("LOVEPLUS_CAMERA_SMOKE_PASS");
  }
  public static void RunEventPhotographyFromCommandLine()
  {
   Album.Run();
   Equipment.Run();
   VerifyStoryCameraCommands();
   Capture.VerifyEventPhotographAlbumPersistence();
   Debug.Log("LOVEPLUS_EVENT_PHOTOGRAPHY_SMOKE_PASS");
  }
  public static void RunAll(string repositoryRoot)
  {
   CameraStudioSmokeTest.RunAll(repositoryRoot); CameraToneSmokeTest.RunAll(repositoryRoot); CameraPoseSmokeTest.RunAll(repositoryRoot); CameraFramingSmokeTest.RunAll(repositoryRoot); CameraSoftFocusSmokeTest.RunAll(repositoryRoot); OriginalWork.Run(repositoryRoot); Album.Run(); VerifyMiniGameMenu(); Capture.Run(repositoryRoot); Equipment.Run(); VerifyVm(); VerifyBackground(repositoryRoot); VerifySceneFilm(repositoryRoot);
   VerifyStoryCameraCommands();
  }
  private static void VerifyStoryCameraCommands()
  {
   var state = new ScenarioGameState();
   LovePlusCameraWork.InitializeNewPlayer(state);
   var camera = new LovePlusPhotographySession(state);
   var commands = LovePlusNativeCommands.CreateDefault(null);
   byte[] presented = null;

   uint Run(params ScenarioOperation[] operations)
   {
    var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = operations.Last().source_offsets[0] };
    var program = new ScenarioObjectIr
    {
     entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
     blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
      state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
      terminator = new ScenarioTerminator { op = "return", value = result } } }
    };
    var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
    if (runtime.Start(program) != ScenarioRuntimeStatus.Completed) throw new Exception("Story camera command failed: " + runtime.Error);
    return runtime.ReturnValue;
   }

   var initial = JsonConvert.SerializeObject(state.CaptureSnapshot());
   if (Run(Call(947, 0, 0, 1)) != 2 || Run(Call(1112, 0)) != 0 ||
       Run(Call(1109, 0)) != 1 || JsonConvert.SerializeObject(state.CaptureSnapshot()) != initial)
    throw new Exception("An absent camera invented film, a view, or a persistent write.");
   camera.ConfigureStoryCameraCommands(commands, _ => { });
   camera.ConfigureEventPhotographCommands(commands, _ => { }, frame => presented = frame);

   if (Run(Call(522, 0, 256), Call(522, 10)) != 0 || !camera.CanOpenStoryView)
    throw new Exception("522 did not use the full nonzero argument or changed it with no arguments.");
   if (Run(Call(522, 0, 1)) != 1 || !camera.CanOpenStoryView)
    throw new Exception("522 did not re-enable the camera or return arity.");
   Run(Call(1103, 0), Call(1104, 10, 100), Call(1105, 20));
   camera.OpenStoryView(0);
   camera.MarkPresentationReady();
   camera.CycleStoryFilter(1);
   if (camera.CaptureFilterItem != -1) throw new Exception("Camera without owned filters must wrap to standard.");
   camera.AcceptPhotographyShutter();
   if (!camera.PrepareMatchedStoryFrame || camera.CapturedFilterItem != 0 || camera.CaptureFilterItem != -1 ||
       !LovePlusPhotographySession.IsShortShutterRelease(.4f) ||
       LovePlusPhotographySession.IsShortShutterRelease(.40000004f) || LovePlusPhotographySession.IsLongShutterHold(.8f) ||
       !LovePlusPhotographySession.IsLongShutterHold(.8000001f))
    throw new Exception("Original 170734 thresholds or matched raw5 preparation differs.");
   camera.CloseStoryView();
   if (Run(Call(1106, 0)) != 1 || Run(Call(1106, 0)) != 0 || camera.Remaining != 5)
    throw new Exception("Temporary camera probability results did not follow original consumption or closing spent film.");
   var borrower = new LovePlusPhotographySession(state);
   borrower.BindNativeGyroOwner(camera.NativeGyroOwner);
   borrower.ConfigureStoryCameraCommands(commands, _ => { });
   if (Run(Call(1107, 0)) != 1 || Run(Call(1107, 0)) != 0)
    throw new Exception("Moving between hosts lost or duplicated the shared camera outcome.");
   camera.ConfigureStoryCameraCommands(commands, _ => { });
   if (Run(Call(1108, 0), Call(1109, 10, 1)) != 0 || !camera.HasEventPhotographView)
    throw new Exception("An existing event view without a frame must publish result zero.");
   var frame = new byte[] { 1, 2, 3 };
   camera.BindPoseOwners(_ => 2u, () => 201, _ => 0, false);
   camera.Prepare2D(0, 60);
   camera.MarkPresentationReady();
   Run(Call(1103, 0), Call(1104, 10, 100), Call(1105, 20), Call(1108, 30));
   camera.AcceptPhotographyShutter();
   if (camera.CapturedFilterItem != 0 || !camera.CaptureEventPhotograph(frame) ||
       camera.Remaining != 4 || camera.CompletedPhotographs != 0 ||
       new LovePlusCameraWork(state).ReadOriginalField(0x34) != 0 || Run(Call(1106, 0)) != 1)
    throw new Exception("Task88 must use the matched filter and spend film without writing album statistics.");
   if (Run(Call(1108, 0), Call(1109, 10)) != 1 || !ReferenceEquals(frame, presented) ||
       Run(Call(1109, 0, 0)) != 1 || presented != null || camera.HasEventPhotographView)
    throw new Exception("Event photo did not retain its first frame or release it on close.");
   Debug.Log("LOVEPLUS_STORY_CAMERA_COMMANDS_OK");
  }
  private static void VerifySceneFilm(string root)
  {
   var rows=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/photography_scene_film_native.json")))["rows"];
   foreach(var row in rows)
   {
    var state=new ScenarioGameState();LovePlusCameraWork.InitializeNewPlayer(state);var work=new LovePlusCameraWork(state);
    var selected=row["selected"].Values<int>().ToArray();
    for(var slot=0;slot<selected.Length;slot++)work.ApplyOriginalSelection(slot,selected[slot]);
    var owner=new LovePlusPhotographySession(state);owner.InitializeSceneFilm((bool)row["storage_limit_flag"]);
    if(owner.Capacity!=(int)row["capacity"]||owner.Remaining!=(int)row["remaining"])
     throw new Exception("Scene film differs before native947: "+row);
    var commands=LovePlusNativeCommands.CreateDefault(null);
    owner.Configure(commands,_=>{},_=>{},_=>throw new Exception("Unexpected task wait"),()=>{});
    var result=new ScenarioExpression{kind="operation_result",operation="call_native",source_offset=0};
    var program=new ScenarioObjectIr{entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},blocks=new[]{new ScenarioBasicBlock
    {label="main",operations=new[]{Call(1112,0)},state_out=new ScenarioBlockState{accumulator=result,condition_flag=new ScenarioExpression{kind="constant",value=0}},terminator=new ScenarioTerminator{op="return",value=result}}}};
    var runtime=new ScenarioRuntime(state,commands){RejectGenericPortableCommands=true};
    if(runtime.Start(program)!=ScenarioRuntimeStatus.Completed||runtime.ReturnValue!=(uint)row["remaining"])
     throw new Exception("Original1112 did not observe initialized scene film: "+runtime.Error);
    runtime.LoverScriptProcess=new LovePlusLoverScriptProcessState(1);
    if(runtime.Start(program)!=ScenarioRuntimeStatus.Completed||runtime.ReturnValue!=0)
     throw new Exception("1112 exposed live film during archival replay.");
   }
   Debug.Log("PHOTOGRAPHY_SCENE_FILM_PASS_136");
  }
  private static void VerifyMiniGameMenu()
  {
   for(var mask=0;mask<4;mask++)
   {
    var state=new ScenarioGameState();var items=new LovePlusLoverSpecialItemState(state);items.InitializeNewSave();
    if((mask&1)!=0)items.Acquire(0x91);if((mask&2)!=0)items.Acquire(0x93);
    var actual=LovePlusLoverMiniGameMenu.Read(state,out var complete);
    var expected=new System.Collections.Generic.List<int>{0};if((mask&2)!=0)expected.Add(2);if((mask&1)!=0)expected.Add(1);
    if(!complete||!actual.SequenceEqual(expected))throw new Exception("original minigame acquired-item gates");
   }
   if(LovePlusLoverMiniGameMenu.Read(new ScenarioGameState(),out var known).Count!=1||known)throw new Exception("legacy minigame record fabricated");
  }
  private static void VerifyBackground(string root)
  {
   foreach(var row in JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/camera_background_native.json")))["rows"])
   {
    var present=(int)row["present"];
    var reset=LovePlusPhotographySession.ResetsBackgroundPositions(present>0?(int?)row["model_type"]:null,present==2?(int?)row["child_type"]:null);
    for(var i=0;i<12;i++)
    {
     var expected=reset&&((int)row["mask"]&(1<<i))!=0?0f:i+.5f;
     if((float)row["positions"][i]!=expected)throw new Exception("Original1059 differs: "+row);
    }
   }
  }
  private static void VerifyVm()
  {
   var game=new ScenarioGameState();LovePlusCameraWork.InitializeNewPlayer(game);
   var camera=new LovePlusPhotographySession(game);camera.BindPoseOwners(_=>2u,()=>201,_=>0,false);var commands=LovePlusNativeCommands.CreateDefault(null);
   var readyTicket=new ScenarioAsyncTicket(ScenarioTicketKind.Platform,949,"camera-ready");
   var ticket=new ScenarioAsyncTicket(ScenarioTicketKind.Platform,950,"actual-camera-test");var closeCount=0;var cameraSelectors=new System.Collections.Generic.List<uint>();
   camera.Configure(commands,cameraSelectors.Add,owner=>{},owner=>ScenarioCommandResult.Suspended(ticket),()=>closeCount++,owner=>ScenarioCommandResult.Suspended(readyTicket));
   var ops=new[]{Call(947,0,0,1),Call(695,10),Call(903,20,60,1),Call(949,30),Call(950,40),Call(907,50)};
   var result=new ScenarioExpression{kind="operation_result",operation="call_native",source_offset=50};
   var program=new ScenarioObjectIr{entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},blocks=new[]{new ScenarioBasicBlock
   {label="main",operations=ops,state_out=new ScenarioBlockState{accumulator=result,condition_flag=new ScenarioExpression{kind="constant",value=0}},terminator=new ScenarioTerminator{op="return",value=result}}}};
   var runtime=new ScenarioRuntime(game,commands){RejectGenericPortableCommands=true};
   if(runtime.Start(program)!=ScenarioRuntimeStatus.Suspended||runtime.PendingTicket!=readyTicket||camera.IsReady||camera.ControlRequest!=2)throw new Exception("949 did not wait for preparation and readiness.");
   camera.MarkPresentationReady();
   if(runtime.Resume(readyTicket,camera.ResumeValue)!=ScenarioRuntimeStatus.Suspended||runtime.PendingTicket!=ticket||closeCount!=0||camera.Remaining!=5)
    throw new Exception("Native903/949/950 did not wait at the actual photography host: "+runtime.Error);
   if(!cameraSelectors.SequenceEqual(new uint[]{85,85})||camera.ControlRequest!=0)throw new Exception("Camera preparation request was not consumed.");
   camera.Finish();
   if(runtime.Resume(ticket,camera.ResumeValue)!=ScenarioRuntimeStatus.Completed||closeCount!=1||runtime.ReturnValue!=0)
    throw new Exception("Photography finish failed to resume original cleanup: "+runtime.Error);
   if(new LovePlusCameraWork(game).ReadOriginalField(0x34)!=0)throw new Exception("A canceled photograph counted as success.");
  }
  private static ScenarioOperation Call(int id,int offset,params uint[] args)=>new ScenarioOperation
  {op="call_native",function_id=id,argument_count=args.Length,source_offsets=new[]{offset,offset+1},arguments=args.Select((v,i)=>new ScenarioArgument{push_index=i,value=new ScenarioExpression{kind="constant",value=v}}).ToArray()};
private static class OriginalWork
{
 public static void Run(string repositoryRoot)
 {
  var data=JObject.Parse(File.ReadAllText(Path.Combine(repositoryRoot,"tools/data/camera_native.json")));var offsets=data["offsets"].Values<int>().ToArray();
  foreach(var row in data["rows"])
  {
   var state=new ScenarioGameState();LovePlusCameraWork.InitializeNewPlayer(state);var work=new LovePlusCameraWork(state);
   foreach(var pair in offsets.Select((o,i)=>new{o,i}))state.WriteNativeValue(LovePlusCameraWork.KnownKey+0x100u+(uint)pair.o,unchecked((uint)(long)row["before"][pair.i]));
   var inv=LovePlusLoverItemInventory.CreateNew();LovePlusLoverSharedStock.InitializeNewPlayer(state);var stock=new LovePlusLoverSharedStock(state,inv);
   foreach(var item in row["owned"].Values<int>())stock.Acquire(0,item,new DateTime(2026,10,25));
   var actual=work.BuildLoadout(stock);
   Need(JToken.DeepEquals(JArray.FromObject(actual.Choices),row["choices"]),"choices",row);
   Need(JToken.DeepEquals(JArray.FromObject(actual.SelectedIndices),row["selected"]),"selected",row);
   Need(JToken.DeepEquals(JArray.FromObject(actual.Statistics),row["stats"]),"stats",row);
   Need(actual.BodyKind==(int)row["body"]&&actual.EffectKind==(int)row["effect"],"body/effect",row);
   foreach(var p in offsets.Select((o,i)=>new{o,i}))Need(work.ReadOriginalField(p.o)==unchecked((uint)(long)row["after"][p.i]),"after",row);
  }
  foreach(var key in new[]{"setters","captures"})foreach(var row in data[key])
  {
   var state=new ScenarioGameState();LovePlusCameraWork.InitializeNewPlayer(state);var work=new LovePlusCameraWork(state);
   foreach(var p in offsets.Select((o,i)=>new{o,i}))state.WriteNativeValue(LovePlusCameraWork.KnownKey+0x100u+(uint)p.o,unchecked((uint)(long)row["before"][p.i]));
   if(key=="setters")work.ApplyOriginalSelection((int)row["slot"],(int)row["item"]);else work.RecordCompletedPhotograph();
   foreach(var p in offsets.Select((o,i)=>new{o,i}))Need(work.ReadOriginalField(p.o)==unchecked((uint)(long)row["after"][p.i]),key,row);
  }
  foreach(var row in data["settings"])
  {
   var state=new ScenarioGameState();LovePlusCameraWork.InitializeNewPlayer(state);var work=new LovePlusCameraWork(state);
   var selected=row["selected"].Values<int>().ToArray();for(var slot=0;slot<5;slot++)work.ApplyOriginalSelection(slot,selected[slot]);
   Need(JToken.DeepEquals(new JArray(work.CaptureOriginalSettings().Select(x=>(int)x)),row["settings"]),"capture settings",row);
  }
  System.Diagnostics.Debug.WriteLine("CAMERA_PASS_661");
 }
 static void Need(bool b,string message,JToken row){if(!b)throw new Exception(message+row.ToString());}
}

private static class Album
{
 public static void Run()
 {
  var root=Path.Combine(Path.GetTempPath(), "loveplus-album-"+Guid.NewGuid().ToString("N"));
  try
  {
   var a=new LovePlusPhotoAlbum(root);
   if(a.Read().Count!=0)throw new Exception("new album");
   var png=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jF6kAAAAASUVORK5CYII=");
   var r=a.Save(png,new DateTime(2012,7,15,12,0,0),1,1,1,"test actual PNG");
   if(a.Read().Count!=1||!a.Read()[0].IsAvailable)throw new Exception("published");
   if(!Convert.ToBase64String(File.ReadAllBytes(a.Read()[0].ImagePath)).Equals(Convert.ToBase64String(png)))throw new Exception("image bytes");
   a.Update(r.id,"旅途照片",true);
   var updated=a.Read()[0].Record;
   if(updated.title!="旅途照片"||!updated.favorite||updated.taken_at!=r.taken_at)throw new Exception("album metadata edit");
   if(LovePlusPhotoAlbum.Filter(a.Read(),LovePlusPhotoAlbumFilter.Favorites,new DateTime(2012,7,15)).Count!=1)throw new Exception("favorite filter");
   if(LovePlusPhotoAlbum.Filter(a.Read(),LovePlusPhotoAlbumFilter.Today,new DateTime(2012,7,16)).Count!=0)throw new Exception("today filter");
   if(LovePlusPhotoAlbum.Filter(a.Read(),LovePlusPhotoAlbumFilter.PastWeek,new DateTime(2012,7,21)).Count!=1||LovePlusPhotoAlbum.Filter(a.Read(),LovePlusPhotoAlbumFilter.PastWeek,new DateTime(2012,7,22)).Count!=0)throw new Exception("week boundary");
   if(LovePlusPhotoAlbum.Filter(a.Read(),LovePlusPhotoAlbumFilter.PastMonth,new DateTime(2012,8,14)).Count!=1||LovePlusPhotoAlbum.Filter(a.Read(),LovePlusPhotoAlbumFilter.PastMonth,new DateTime(2012,8,15)).Count!=0)throw new Exception("month boundary");
   var second=a.Save(png,new DateTime(2012,7,16),1,1,1,"delete test",-1,42);
   if(a.Read().Single(e=>e.Record.id==second.id).Record.background!=42)throw new Exception("photo location");
   if(!a.Delete(second.id)||a.Delete(second.id)||a.Read().Count!=1)throw new Exception("album deletion");
   try{a.Delete("../escape");throw new Exception("accepted path traversal");}catch(ArgumentException){}
   Directory.CreateDirectory(Path.Combine(root,".pending-dead"));
   if(a.Read().Count!=1)throw new Exception("unfinished visible");
   try{a.Save(new byte[24],DateTime.Now,1,1,1,"invalid");throw new Exception("accepted invalid");}catch(ArgumentException){}
   if(a.Read().Count!=1)throw new Exception("invalid published");
   File.Delete(a.Read()[0].ImagePath);
   if(a.Read()[0].IsAvailable||a.Read()[0].Record.id!=r.id)throw new Exception("missing file hidden");
   File.WriteAllText(Path.Combine(root,r.id,"photo.json"),"{broken");
   if(a.Read()[0].IsAvailable)throw new Exception("corrupt index");
   var blocked=Path.Combine(root,"blocked");File.WriteAllText(blocked,"file");
   try{new LovePlusPhotoAlbum(blocked).Save(png,DateTime.Now,1,1,1,"failed");throw new Exception("accepted blocked storage");}catch(IOException){}
   System.Diagnostics.Debug.WriteLine("PHOTO_ALBUM_PASS_8");
  }
  finally{if(Directory.Exists(root))Directory.Delete(root,true);}
 }
}

private static class Capture
{
 public static void Run(string repositoryRoot)
 {
  var fixture=JObject.Parse(File.ReadAllText(Path.Combine(repositoryRoot,"tools/data/camera_remaining_native.json")));int count=0;
  foreach(var r in fixture["cases"]){var actual=LovePlusPhotographySession.ReadOriginalRemaining((bool)r["process"],(byte)r["replay"],(bool)r["camera"],(byte)r["hidden"],(int)r["remaining"]);if(actual!=(uint)r["result"])throw new Exception(r.ToString());count++;}
  var waiting=JObject.Parse(File.ReadAllText(Path.Combine(repositoryRoot,"tools/data/camera_wait_native.json")));
  foreach(var r in waiting["rows"])
  {
   byte? phase=r["phase"].Type==JTokenType.Null?null:(byte?)((byte)r["phase"]);
   var actual=(int)r["native"]==904||(int)r["native"]==949 ? LovePlusPhotographySession.OriginalReady((bool)r["model_busy"],(bool)r["camera_ready"],phase) : LovePlusPhotographySession.OriginalEnded(phase);
   if(actual!=((int)r["result"]!=0))throw new Exception("original photography wait differs"+r);
  }
  var control=JObject.Parse(File.ReadAllText(Path.Combine(repositoryRoot,"tools/data/camera_control_native.json")));
  foreach(var r in control["rows"]){var actual=LovePlusPhotographySession.OriginalControlRequest((uint)r["native"],(bool)r["present"],(bool)r["child"]?(byte?)((byte)r["raw"]):null,119);if(actual!=(byte)r["request"])throw new Exception(r.ToString());count++;}
  var dispatch=JObject.Parse(File.ReadAllText(Path.Combine(repositoryRoot,"tools/data/camera_dispatch_native.json")));
  foreach(var row in dispatch["rows"])
  {
   var native=(uint)row["native"];if(native==947)continue;
   var args=row["args"].Values<uint>().ToArray();var request=LovePlusPhotographySession.DecodeTaskArguments(native,args);
   var call=row["calls"].FirstOrDefault(r=>(uint)r[0]==0x3f1ff0);
   if(request==null||(bool)row["existing_task"]){if(call!=null)throw new Exception("unexpected task"+row);}
   else if(call==null||!request.SequenceEqual(call[1].Values<uint>().Skip(1)))throw new Exception("argument contract"+row);
  }
  var root=Path.Combine(Path.GetTempPath(),"photo-session-"+Guid.NewGuid().ToString("N"));
  try
  {
   var state=new ScenarioGameState();LovePlusCameraWork.InitializeNewPlayer(state);var work=new LovePlusCameraWork(state);
   var session=new LovePlusPhotographySession(state);session.BindPoseOwners(_=>2u,()=>201,_=>0,false);session.Create();session.Prepare2D(1,60);session.MarkPresentationReady();
   if(session.Remaining!=5)throw new Exception("default original capacity");
   var album=new LovePlusPhotoAlbum(root);
   try{session.Capture(album,new byte[24],DateTime.Now,1,1);throw new Exception("bad capture accepted");}catch(ArgumentException){}
   if(work.ReadOriginalField(0x34)!=0||session.Remaining!=5||album.Read().Count!=0)throw new Exception("failed capture wrote success");
   var png=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jF6kAAAAASUVORK5CYII=");
   for(var i=0;i<5;i++)session.Capture(album,png,DateTime.Now,1,1);
   if(work.ReadOriginalField(0x34)!=5||session.Remaining!=0||album.Read().Count!=5)throw new Exception("completion mismatch");
   try{session.Capture(album,png,DateTime.Now,1,1);throw new Exception("exhausted accepted");}catch(InvalidOperationException){}
   session.Finish();if(!session.IsFinished)throw new Exception("finish");
   var diskBlock=Path.Combine(root,"blocked");File.WriteAllText(diskBlock,"x");
   var second=new LovePlusPhotographySession(state);second.BindPoseOwners(_=>2u,()=>201,_=>0,false);second.Create();second.Prepare2D(2,60);second.MarkPresentationReady();
   try{second.Capture(new LovePlusPhotoAlbum(diskBlock),png,DateTime.Now,1,1);throw new Exception("io failed accepted");}catch(IOException){}
   if(work.ReadOriginalField(0x34)!=5||second.Remaining!=5)throw new Exception("io failed count");
   second.Finish();if(work.ReadOriginalField(0x34)!=5)throw new Exception("cancel counted");
   //410560 distinguishes item0 (soft focus strong) from an empty filter slot.
   for(var filter=2;filter<6;filter++)
   {
    var filteredState=new ScenarioGameState();LovePlusCameraWork.InitializeNewPlayer(filteredState);
    var filteredWork=new LovePlusCameraWork(filteredState);filteredWork.ApplyOriginalSelection(2,filter);
    LovePlusLoverSharedStock.InitializeNewPlayer(filteredState);
    var filteredStock=new LovePlusLoverSharedStock(filteredState,LovePlusLoverItemInventory.CreateNew());
    filteredStock.Acquire(0,filter,new DateTime(2012,7,15));
    var filtered=new LovePlusPhotographySession(filteredState,filteredStock);filtered.BindPoseOwners(_=>2u,()=>201,_=>0,false);filtered.Create();
    filtered.Prepare2D(0,60);
    if(filtered.CaptureFilterItem!=filter || !filtered.RequiresSceneMask)throw new Exception("Owned masked filter was not selected.");
    try{filtered.FilterCapturedPixels(new byte[16*16*4],16,16);throw new Exception("Masked filter accepted missing scene9 readback.");}catch(ArgumentException){}
    if(filteredWork.ReadOriginalField(0x10)!=(uint)filter||filteredWork.ReadOriginalField(0x34)!=0)
     throw new Exception("Preparing a masked filter changed persistent camera counters.");
   }
   foreach(var filter in new[]{0,1,6,7,8,9,10,11,12,13,14,15,16,17})
   {
    var filteredState=new ScenarioGameState();LovePlusCameraWork.InitializeNewPlayer(filteredState);
    var filteredWork=new LovePlusCameraWork(filteredState);filteredWork.ApplyOriginalSelection(2,filter);
    LovePlusLoverSharedStock.InitializeNewPlayer(filteredState);
    var stock=new LovePlusLoverSharedStock(filteredState,LovePlusLoverItemInventory.CreateNew());
    var absent=new LovePlusPhotographySession(filteredState,stock);absent.BindPoseOwners(_=>2u,()=>201,_=>0,false);absent.Create();absent.Prepare2D(0,60);
    if(absent.CaptureFilterItem!=-1)throw new Exception("Unowned filter activated an effect.");
    stock.Acquire(0,filter,new DateTime(2012,7,15));
    var filtered=new LovePlusPhotographySession(filteredState,stock);filtered.BindPoseOwners(_=>2u,()=>201,_=>0,false);filtered.Create();filtered.Prepare2D(0,60);filtered.MarkPresentationReady();
    if(filtered.CaptureFilterItem!=filter)throw new Exception("Owned soft-focus filter was not selected.");
    var record=filtered.Capture(album,png,DateTime.Now,1,1);
    if(record.camera_filter_item!=filter)throw new Exception("Photo index lost actual filter selection.");
   }
   VerifyEventPhotographAlbumPersistence();
   System.Diagnostics.Debug.WriteLine("PHOTOGRAPHY_PASS_"+count+"_NATIVE_10_LIFECYCLE_12_FILTER_BOUNDARIES");
  }finally{if(Directory.Exists(root))Directory.Delete(root,true);}
 }

 public static void VerifyEventPhotographAlbumPersistence()
 {
  var root=Path.Combine(Path.GetTempPath(),"event-photo-session-"+Guid.NewGuid().ToString("N"));
  try
  {
   var album=new LovePlusPhotoAlbum(root);
   var png=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jF6kAAAAASUVORK5CYII=");
   // Issue #41 regression (FUN_00172f28 + FUN_00170464): 1108 event photograph view buffers frame for 1109:showPhoto
   // AND saves to PhotoAlbum when storage is available, while falling back to RAM-only when StorageUnavailable is true.
   var evState=new ScenarioGameState();LovePlusCameraWork.InitializeNewPlayer(evState);
   var evCommands=LovePlusNativeCommands.CreateDefault(null);
   byte[] evPresented=null;
   var evSession=new LovePlusPhotographySession(evState);
   evSession.BindPoseOwners(_=>2u,()=>201,_=>0,false);
   evSession.ConfigureStoryCameraCommands(evCommands,_=>{});
   evSession.ConfigureEventPhotographCommands(evCommands,_=>{},f=>evPresented=f);
   uint RunEv(params ScenarioOperation[] ops)
   {
    var res=new ScenarioExpression{kind="operation_result",operation="call_native",source_offset=ops.Last().source_offsets[0]};
    var prog=new ScenarioObjectIr{entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},
     blocks=new[]{new ScenarioBasicBlock{label="main",operations=ops,state_out=new ScenarioBlockState{accumulator=res,condition_flag=new ScenarioExpression{kind="constant",value=0}},terminator=new ScenarioTerminator{op="return",value=res}}}};
    var rt=new ScenarioRuntime(evState,evCommands){RejectGenericPortableCommands=true};
    if(rt.Start(prog)!=ScenarioRuntimeStatus.Completed)throw new Exception("Event camera command failed: "+rt.Error);
    return rt.ReturnValue;
   }
   evSession.Create();RunEv(Call(1108,0));evSession.Prepare2D(0,60);evSession.MarkPresentationReady();
   var beforeAlbumCount=album.Read().Count;
   var evRecord=evSession.Capture(album,png,DateTime.Now,1,1);
   if(evRecord==null||album.Read().Count!=beforeAlbumCount+1||evSession.CompletedPhotographs!=1)
    throw new Exception("1108 event photograph failed to persist to PhotoAlbum when storage is available.");
   evSession.Finish();
   if(RunEv(Call(1109,0))!=1||!ReferenceEquals(evPresented,png)||RunEv(Call(1109,0,0))!=1)
    throw new Exception("1108 event photograph lost its 1109:showPhoto RAM buffer after saving to PhotoAlbum.");
   var fullSession=new LovePlusPhotographySession(evState){StorageUnavailable=true};
   fullSession.BindPoseOwners(_=>2u,()=>201,_=>0,false);
   fullSession.ConfigureStoryCameraCommands(evCommands,_=>{});
   fullSession.ConfigureEventPhotographCommands(evCommands,_=>{},f=>evPresented=f);
   fullSession.Create();RunEv(Call(1108,0));fullSession.Prepare2D(0,60);fullSession.MarkPresentationReady();
   if(fullSession.Capture(album,png,DateTime.Now,1,1)!=null||album.Read().Count!=beforeAlbumCount+1)
    throw new Exception("StorageUnavailable event photograph must fall back to RAM-only without softlocking.");
   fullSession.Finish();
   if(RunEv(Call(1109,0))!=1||!ReferenceEquals(evPresented,png)||RunEv(Call(1109,0,0))!=1)
    throw new Exception("StorageUnavailable event photograph failed 1109:showPhoto RAM preview.");
  }finally{if(Directory.Exists(root))Directory.Delete(root,true);}
 }
}

private static class Equipment
{
 public static void Run()
 {
  var root=Path.Combine(Path.GetTempPath(),"camera-settings-"+Guid.NewGuid().ToString("N"));
  try
  {
   var store=new LovePlusJsonSaveStore(root);var p=new LovePlusPersistentSession(store,"slot");p.StartNewGame();
   if(!new LovePlusCameraWork(p.ScenarioState).IsKnown)LovePlusCameraWork.InitializeNewPlayer(p.ScenarioState);
   p.StoryMode.BeginOpening();p.StoryMode.CompleteOpening();p.Progression.FriendMode.Complete(0);
   p.Progression.LoverMode.CompleteConfession(0,p.Progression.Relationship(0),p.Progression.Calendar.OriginalDate);
   p.StoryMode.CompleteFriendMode();p.StoryMode.SetPhase(LovePlusStoryModePhase.LoverHome);
   var stock=new LovePlusLoverSharedStock(p.ScenarioState,p.Progression.LoverMode.Inventory);
   foreach(var item in new[]{41,20,0,63,40})stock.Acquire(0,item,new DateTime(2012,7,15));
   var baseline=p.Save();var before=JsonConvert.SerializeObject(p.ScenarioState.CaptureSnapshot());
   try{p.SaveCameraEquipment(new[]{42,20,0,63,40},baseline);throw new Exception("unowned accepted");}catch(InvalidOperationException){}
   if(before!=JsonConvert.SerializeObject(p.ScenarioState.CaptureSnapshot()))throw new Exception("unowned wrote");
   p.SaveCameraEquipment(new[]{41,20,0,63,40},baseline);
   var reloaded=LovePlusSaveCodec.Restore(store.Load("slot"));var work=new LovePlusCameraWork(reloaded.ScenarioState);
   if(work.ReadOriginalField(0x59)!=31||work.ReadOriginalField(0x12)!=63)throw new Exception("equipment did not persist");
   try{p.SaveCameraEquipment(new[]{-1,-1,-1,-1,-1},baseline);throw new Exception("stale accepted");}catch(InvalidOperationException){}
   baseline=LovePlusSaveCodec.Capture(p.Progression,p.ScenarioState,p.Revision,storyMode:p.StoryMode);
   p.ScenarioState.WriteU8Flag(0x04000200,1);
   try{p.SaveCameraEquipment(new[]{-1,-1,-1,-1,-1},baseline);throw new Exception("conflicting accepted");}catch(InvalidOperationException){}
   baseline=LovePlusSaveCodec.Capture(p.Progression,p.ScenarioState,p.Revision,storyMode:p.StoryMode);
   before=JsonConvert.SerializeObject(p.ScenarioState.CaptureSnapshot());
   var revision=p.Revision;Directory.Move(root,root+"-old");File.WriteAllText(root,"blocked storage");
   try{p.SaveCameraEquipment(new[]{-1,-1,-1,-1,-1},baseline);throw new Exception("failed save accepted");}catch(IOException){}
   if(p.Revision!=revision||before!=JsonConvert.SerializeObject(p.ScenarioState.CaptureSnapshot()))throw new Exception("failed save published");
   File.Delete(root);Directory.Move(root+"-old",root);
   p.SaveCameraEquipment(new[]{-1,-1,-1,-1,-1},baseline);
   if(new LovePlusCameraWork(p.ScenarioState).ReadOriginalField(0x59)!=31)throw new Exception("unselected category invented an unequip");
   System.Diagnostics.Debug.WriteLine("CAMERA_EQUIPMENT_SAVE_PASS_6");
  }finally{if(File.Exists(root))File.Delete(root);if(Directory.Exists(root))Directory.Delete(root,true);if(Directory.Exists(root+"-old"))Directory.Delete(root+"-old",true);}
 }
}

 }
}
#endif
