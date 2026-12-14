using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusGomokuSmoke
    {
        public static async void Run()
        {
            try
            {
                var root = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
                if (File.Exists(Path.Combine(root, "rom-index.json"))) root = Directory.GetParent(root).FullName;
                var mount = LovePlus.Content.LovePlusResources.Mount(root);
                while (mount.MoveNext()) await System.Threading.Tasks.Task.Yield();
                var dir = Path.GetFullPath("Builds/tmp/gomoku");
                Directory.CreateDirectory(dir);
                Verify(dir);
                Debug.Log("GOMOKU_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
        }

        private static void Verify(string dir)
        {
            const int w = 1080, h = 2460;
            var root = new GameObject("Portrait",typeof(RectTransform),typeof(Canvas));
            var bounds = (RectTransform)root.transform;
            bounds.sizeDelta = new Vector2(240, h / 4.5f);
            root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var camera = new GameObject("Capture",typeof(Camera)).GetComponent<Camera>();
            var old = RenderTexture.active;
            var target = new RenderTexture(w,h,24);
            try
            {
                camera.transform.position = new Vector3(0,0,-10);
                camera.orthographic = true;
                camera.orthographicSize = h / 9f;
                camera.backgroundColor = new Color32(102,156,179,255);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.targetTexture = target;
                camera.cullingMask = 1 << 30;
                var font = LovePlusFonts.Current(LovePlusFontRole.Interface);
                var safe = (RectTransform)new GameObject("Safe", typeof(RectTransform)).transform;
                safe.SetParent(bounds,false);
                safe.gameObject.AddComponent<LovePlusSafeArea>();
                var host = new GameObject("Room test");
                host.SetActive(false);
                host.transform.SetParent(root.transform, false);
                var demo = host.AddComponent<LovePlusDemoBootstrap>();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(LovePlusDemoBootstrap);
                type.GetField("canvas",flags).SetValue(demo,root.GetComponent<Canvas>());
                type.GetField("safeAreaRoot",flags).SetValue(demo,safe);
                type.GetField("uiFont",flags).SetValue(demo,font);
                type.GetMethod("EnsureRoomEnvironmentCreated",flags).Invoke(demo,null);
                safe.anchorMin=Vector2.zero; safe.anchorMax=new Vector2(1,2338f/h);
                safe.offsetMin=safe.offsetMax=Vector2.zero;
                var folder=Path.Combine(dir,Guid.NewGuid().ToString("N"));
                var saves=Path.Combine(folder,"saves");
                Directory.CreateDirectory(saves);
                var store=new LovePlusJsonSaveStore(saves);
                var profile=new LovePlusPlayerProfile("相川","太郎","あいかわ","たろう",5,19);
                var doc=LovePlusStoryModeSession.PrepareQuickStart(profile,0,DateTime.Now,LovePlusStoryModeDemoContent.Create(),folder);
                doc.progression.casual_games=null;
                store.TryImportEmptySlot("save01",doc);
                var session=new LovePlusPersistentSession(store,"save01");
                if(!session.TryLoad()) throw new Exception("fixture");
                type.GetField("persistentSession",flags).SetValue(demo,session);
                type.GetMethod("ShowLoverMinigames",flags).Invoke(demo,null);
                void Click(string name)
                {
                    foreach(var button in safe.GetComponentsInChildren<Button>())
                        if(button.name==name && button.interactable) {button.onClick.Invoke();return;}
                    throw new Exception("Missing "+name);
                }
                void Shot(string name)
                {
                    foreach(var tr in root.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer=30;
                    Canvas.ForceUpdateCanvases();
                    camera.Render();
                    RenderTexture.active=target;
                    var shot=new Texture2D(w,h,TextureFormat.RGB24,false);
                    shot.ReadPixels(new Rect(0,0,w,h),0,0); shot.Apply();
                    File.WriteAllBytes(Path.Combine(dir,name+".png"),shot.EncodeToPNG());
                    Object.DestroyImmediate(shot);
                }
                Shot("menu");
                Click("More Games");
                Shot("home");
                Click("棋力与教练"); Click("棋力模式    固定评分");
                Click("初始棋力    初学者");
                Click("初始棋力    入门"); Click("初始棋力    普通");
                Click("初始棋力    熟练"); Click("初始棋力    零基础");
                Click("教练设置"); Click("对局教练    关闭"); Shot("coach");
                Click("返回"); Shot("brain"); Click("保存并返回");
                Click("游玩设置"); Shot("settings");
                Click("角色显示    二头身小人"); Click("保存并返回");
                Click("游玩记录设置"); Shot("records");
                Click("五子棋 · 保存棋谱    关闭"); Click("保存并返回");
                Click("五子棋"); Click("开始对局");
                var board=safe.GetComponentInChildren<LovePlusGomokuBoard>();
                var select=(Action<int>)typeof(LovePlusGomokuBoard).GetField("Selected",flags).GetValue(board);
                select(112); Click("落子"); Click("悔棋"); select(112); select(112);
                Shot("board"); Click("退出"); Click("落子");
                Shot("result");
                var zip=Path.Combine(folder,"export.zip");
                LovePlusLocalBackup.Export(saves,zip);
                var destination=Path.Combine(folder,"restore");
                Directory.CreateDirectory(destination);
                LovePlusLocalBackup.Prepare(destination,zip);
                LovePlusLocalBackup.Confirm(destination);
                LovePlusLocalBackup.Activate(destination);
                var restored=new LovePlusPersistentSession(new LovePlusJsonSaveStore(destination),"save01");
                if(!restored.TryLoad()) throw new Exception("restore");
                var log=restored.Progression.GameJournal(0);
                if(log.brain.tier!=1 || log.brain.experience[4]!=0 || !log.brain.natural || !log.brain.coach || log.brain.games!=0 || log.losses!=1 || log.recent.Count!=1 || log.scoresheets.Count!=1 ||
                    restored.Progression.GameJournal(1).losses!=0) throw new Exception("journal");
                Click("退出");
                Click("游玩记录设置"); Click("清除详细记录"); Click("确认清除"); Click("保存并返回");
                Click("返回小游戏"); Click("More Games");
                var clean=new LovePlusPersistentSession(store,"save01");
                if(!clean.TryLoad() || clean.Progression.GameJournal(0).scoresheets.Count!=0 ||
                    clean.Progression.GameJournal(0).losses!=1) throw new Exception("clear");
                var progress=session.Progression;
                var points=progress.PlayerActive;
                points.Add(4);
                int initial=points.Current;
                var affection=progress.LoverMode.Friendship;
                Click("游玩设置");
                Click("结算消耗 1 行动点    关闭");
                Click("影响恋爱关系    关闭");
                Click("保存并返回");
                for (int round=0; round<2; round++)
                {
                    Click("五子棋"); Click("开始对局");
                    var live=safe.GetComponentInChildren<LovePlusGomokuBoard>();
                    var tap=(Action<int>)typeof(LovePlusGomokuBoard).GetField("Selected",flags).GetValue(live);
                    for(int i=0;i<225;i++) { tap(i); tap(i); }
                    if(points.Current!=initial-round-1 || !affection.HasValue ||
                        progress.LoverMode.Friendship!=affection+1 ||
                        progress.GameJournal(0).recent.Count!=round+2)
                        throw new Exception("Natural settlement or daily cap");
                    Click("退出");
                }
                var saved=new LovePlusPersistentSession(store,"save01");
                if (!saved.TryLoad() || saved.Progression.LoverMode.Friendship!=affection+1 ||
                    saved.Progression.PlayerActive.Current!=initial-2) throw new Exception("Linked values not persisted");
                var brain=saved.Progression.GameJournal(0).brain;
                if(brain.experience[4]<=0 || brain.games!=2 || Array.TrueForAll(brain.weights,v=>v==0) ||
                    saved.Progression.GameJournal(1).brain.games!=0) throw new Exception("Training persistence");
                Click("棋力与教练"); Click("成长记录"); Shot("growth");
                Click("重置成长数据"); Click("取消"); Click("返回");
                Click("初始棋力    初学者"); Click("棋力模式    自然成长"); Click("保存并返回");
                var paused=new LovePlusPersistentSession(store,"save01");
                if(!paused.TryLoad() || paused.Progression.GameJournal(0).brain.natural ||
                    paused.Progression.GameJournal(0).brain.tier!=2 || paused.Progression.GameJournal(0).brain.games!=2) throw new Exception("Switch erased learning");
                Click("棋力与教练"); Click("成长记录"); Click("重置成长数据"); Click("确认重置");
                if(session.Progression.GameJournal(0).brain.experience[4]!=0 || session.Progression.GameJournal(0).brain.tier!=2 || session.Progression.GameJournal(0).brain.games!=0 ||
                    session.Progression.GameJournal(0).recent.Count!=3) throw new Exception("Reset scope");
                Directory.Delete(folder,true);
            }
            finally
            {
                RenderTexture.active=old;
                camera.targetTexture=null;
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(camera.gameObject);
                Object.DestroyImmediate(root);
            }
        }
    }
}
