using System;
using System.IO;
using System.Runtime.InteropServices;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.EventSystems;

namespace LovePlus.Demo.Experiments
{
    public sealed class PrismMobileHost : MonoBehaviour
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void lp_save_choose(string receiverObjectName, string destDirPath);
#endif

        Canvas owner;
        UnityScenarioAudioSink homeAudio;
        bool previousMusicMute;
        EventSystem events;
        ScreenOrientation previous;
        bool prevAutoLeft, prevAutoRight, prevAutoPortrait, prevAutoPortraitDown;
        int lastScreenW, lastScreenH;
        float transitionFade = 1f;
        PrismDuelView view;
        Font font;
        PrismAudio sound;
        Bee.ArcadeCompanion companion;
        string message;
        bool closed, picking;
        AndroidJavaClass picker;

        ScenarioGameState saveState;
        Action onSaveMutated;
        int activeHeroine, partner = -1, personality;
        bool testMode;
        string defaultInitials = "YOU";
        LovePlusCommittedFashionState outfit;
        LovePlusPerformanceLibrary performance;
        LovePlusContentScanResult scan;

        internal bool Closed => closed;
        string FileName => Path.Combine(Application.persistentDataPath,"PrismDuel.zip");

        internal void SetPartnerContext(ScenarioGameState state, int activeGirl, int partnerGirl,
            int partnerPersonality, string initials, bool testing, Action onMutated,
            LovePlusCommittedFashionState dateOutfit = null,
            LovePlusPerformanceLibrary perfLib = null,
            LovePlusContentScanResult contentScan = null)
        {
            saveState = state;
            activeHeroine = activeGirl;
            partner = partnerGirl;
            personality = partnerPersonality;
            defaultInitials = initials ?? "YOU";
            testMode = testing;
            onSaveMutated = onMutated;
            outfit = dateOutfit;
            performance = perfLib;
            scan = contentScan;
        }

        static string FindIosDocumentsSupplement()
        {
            try
            {
                var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (!string.IsNullOrEmpty(docs))
                {
                    var p = Path.Combine(docs, "PrismDuel.zip");
                    if (File.Exists(p)) return p;
                }
            }
            catch { /* ignore */ }
            return null;
        }

        internal void Open(Canvas canvas, Font uiFont, UnityScenarioAudioSink audio, Vector3 volumes)
        {
            font=uiFont;
            if(audio)
            {
                previousMusicMute=audio.IsModeMuted(ScenarioAudioBus.BackgroundMusic);
                audio.SetModeMuted(ScenarioAudioBus.BackgroundMusic,true);
                homeAudio=audio;
            }
            var initialZip = File.Exists(FileName) ? FileName : (FindIosDocumentsSupplement() ?? FileName);
            sound=new PrismAudio(gameObject,initialZip,volumes);
            var voiceLoader = GetComponentInParent<LovePlusExternalScenarioVoiceLoader>();
            companion = new Bee.ArcadeCompanion(this, voiceLoader, volumes.z);
            companion.SetOutfit(outfit, performance, scan);

            owner=canvas.enabled ? canvas : null;
            if(owner) owner.enabled=false;
            events=EventSystem.current;
            if(events) events.enabled=false;
            previous=Screen.orientation;
            prevAutoLeft = Screen.autorotateToLandscapeLeft;
            prevAutoRight = Screen.autorotateToLandscapeRight;
            prevAutoPortrait = Screen.autorotateToPortrait;
            prevAutoPortraitDown = Screen.autorotateToPortraitUpsideDown;
            lastScreenW = Screen.width;
            lastScreenH = Screen.height;
            transitionFade = 1f;
            ApplyOrientation();
            Load(initialZip);
        }

        void ApplyOrientation()
        {
            bool portrait = (view != null ? view.PartnerMode : partner >= 0) && !(testMode && view == null);
            transitionFade = 1f;
            if (!Application.isMobilePlatform) return;
            if (portrait)
            {
                Screen.autorotateToLandscapeLeft = false;
                Screen.autorotateToLandscapeRight = false;
                Screen.autorotateToPortrait = true;
                Screen.autorotateToPortraitUpsideDown = false;
                Screen.orientation = ScreenOrientation.Portrait;
            }
            else
            {
                Screen.autorotateToPortrait = false;
                Screen.autorotateToPortraitUpsideDown = false;
                Screen.autorotateToLandscapeLeft = true;
                Screen.autorotateToLandscapeRight = true;
                if (Screen.orientation != ScreenOrientation.LandscapeLeft && Screen.orientation != ScreenOrientation.LandscapeRight)
                    Screen.orientation = ScreenOrientation.LandscapeLeft;
                Screen.orientation = ScreenOrientation.AutoRotation;
            }
        }

        void SyncCompanionMode()
        {
            if (view == null || companion == null) return;
            view.Companion = companion;
            ApplyOrientation();
            if (view.PartnerMode)
            {
                int p = partner >= 0 ? partner : activeHeroine;
                companion.SetOutfit(outfit, performance, scan);
                companion.StartSession(p, personality, Environment.TickCount);
            }
            else
            {
                companion.StopModel();
            }
        }

        void Load(string path)
        {
            var next=new PrismDuelView();
            next.ConfigureContext(saveState, activeHeroine, partner, personality, defaultInitials, testMode, onSaveMutated);
            try
            {
                bool isExternalImport = path != FileName && File.Exists(path);
                using(var source=new PrismMobileArt(path,isExternalImport)) next.OpenMobile(source,font);
                if(isExternalImport)
                {
                    if(view!=null)
                    {
                        using(var pack=new LovePlusResources.Supplement(path))
                            if(pack.LoadBytes("Audio/SAR_SE_PZL05.ogg")==null && pack.LoadBytes("Audio/SAR_SE_PZL05.pcm")==null)
                                throw new InvalidDataException("No audio in update");
                    }
                    if(File.Exists(FileName)) File.Replace(path,FileName,null);
                    else File.Copy(path,FileName,true);
                }
                view?.Dispose();
                view=next;
                sound.Reload();
                view.Sound=sound;
                SyncCompanionMode();
                if(isExternalImport) sound.Cue(5);
                message=null;
            }
            catch(Exception e)
            {
                next.Dispose();
                message=path==FileName?"LPK 图片不完整，可选择备用 ZIP":"请重新选择 PrismDuel-OGG.zip";
                Debug.LogWarning(e.Message);
            }
        }

        void Import()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                picking=true;
                picker=new AndroidJavaClass("dev.loveplus.content.ContentPicker");
                picker.CallStatic("chooseSave",gameObject.name,Application.temporaryCachePath);
            }
            catch(Exception e) { FinishImport("error"); Debug.LogWarning(e.Message); }
#elif UNITY_IOS && !UNITY_EDITOR
            try
            {
                var doc = FindIosDocumentsSupplement();
                if (doc != null) { Load(doc); return; }
                picking=true;
                lp_save_choose(gameObject.name, Application.temporaryCachePath);
            }
            catch(Exception e) { FinishImport("error"); Debug.LogWarning(e.Message); }
#elif UNITY_EDITOR
            var path=UnityEditor.EditorUtility.OpenFilePanel("对战方块","","zip");
            if(path.Length==0) return;
            File.Copy(path,FileName+".tmp",true);
            Load(FileName+".tmp");
#else
            message="请将 PrismDuel.zip 放入应用数据目录";
#endif
        }

        void FinishImport(string result)
        {
            picking=false;
            picker?.Dispose();
            picker=null;
            var tmp=FileName+".tmp";
            if(result=="ok") Load(tmp);
            else if(result!="cancel") message="文件读取失败，请重新选择";
            if(File.Exists(tmp)) File.Delete(tmp);
        }

        public void OnPackCopyProgress(string value) { }
        public void OnPackError(string error) => FinishImport("error");
        public void OnPackSelected(string path)
        {
            if(!picking && picker==null) return;
            if(string.IsNullOrEmpty(path)) { FinishImport("cancel"); return; }
            try
            {
                var file=new FileInfo(path);
                if(!file.Exists || file.Extension.ToLowerInvariant()!=".zip")
                    throw new InvalidDataException("Unexpected temporary file");
                File.Copy(path,FileName+".tmp",true);
                if(file.DirectoryName==Path.GetFullPath(Application.temporaryCachePath))
                    file.Delete();
                FinishImport("ok");
            }
            catch(Exception ex) { Debug.LogWarning(ex.Message); FinishImport("error"); }
        }

        void Update()
        {
            if(picking || picker!=null) return;
            if(Input.GetKeyDown(KeyCode.Escape) && (view==null || view.Back())) { Close(); return; }
            if(view==null) return;
            if(view.RequestTestReload)
            {
                view.RequestTestReload=false;
                partner = view.PartnerMode ? (partner >= 0 ? partner : activeHeroine) : -1;
                SyncCompanionMode();
            }
            bool readyOrientation = view.PartnerMode ? Screen.height >= Screen.width || !Application.isMobilePlatform
                : Screen.width >= Screen.height || !Application.isMobilePlatform;
            if (Screen.width != lastScreenW || Screen.height != lastScreenH)
            {
                lastScreenW = Screen.width;
                lastScreenH = Screen.height;
                transitionFade = 1f;
            }
            if(!readyOrientation) { transitionFade = 1f; return; }
            if (transitionFade > 0f) transitionFade = Mathf.Max(0f, transitionFade - Time.unscaledDeltaTime / .22f);
            companion?.UpdateFrame();
            sound.Update();
            view.Touch();
            view.Tick();
        }

        void OnApplicationPause(bool suspended) { if(suspended) view?.Suspend(); }
        void OnApplicationFocus(bool focused) { if(!focused) view?.Suspend(); }

        void OnGUI()
        {
            var matrix=GUI.matrix;
            var color=GUI.color;
            var depth=GUI.depth;
            try
            {
                GUI.depth=-1000;
                GUI.matrix=Matrix4x4.identity;
                GUI.color=Color.black;
                GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);
                GUI.color=Color.white;
                var safe=PrismDuelView.Safe(Screen.width,Screen.height,Screen.safeArea);
                if(safe.width<=0 || safe.height<=0) return;
                bool readyOrientation = view != null && (view.PartnerMode
                    ? (Screen.height >= Screen.width || !Application.isMobilePlatform)
                    : (Screen.width >= Screen.height || !Application.isMobilePlatform));
                if(view!=null && readyOrientation)
                {
                    if(view.DrawMobile(safe)) Close();
                    else if(view.RequestPack && !picking && picker==null)
                    {
                        view.RequestPack=false;
                        Import();
                    }
                    if(view!=null && message!=null && view.AtStart)
                    {
                        GUI.matrix=Matrix4x4.identity;
                        GUI.Label(safe,message,new GUIStyle(GUI.skin.label){font=font,fontSize=22,alignment=TextAnchor.UpperCenter});
                    }
                    if(transitionFade > .01f)
                    {
                        GUI.matrix = Matrix4x4.identity;
                        GUI.color = new Color(0f, 0f, 0f, transitionFade);
                        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                        GUI.color = Color.white;
                    }
                    return;
                }
                float k=Mathf.Min(safe.width/480,safe.height/240);
                GUI.matrix=Matrix4x4.TRS(safe.center,Quaternion.identity,new Vector3(k,k,1));
                var style=new GUIStyle(GUI.skin.label){font=font,fontSize=16,alignment=TextAnchor.MiddleCenter};
                GUI.Label(new Rect(-240,-90,480,48),view!=null?(view.PartnerMode?"请竖屏游玩":"请横屏游玩"):message??"首次游玩请选择 PrismDuel-OGG.zip",style);
                style=new GUIStyle(GUI.skin.button){font=font,fontSize=17};
                if(!picking && picker==null && view==null && GUI.Button(new Rect(-110,-28,220,48),"选择资源包",style)) Import();
                if(!picking && picker==null && GUI.Button(new Rect(-110,36,220,48),"返回",style)) Close();
            }
            finally { GUI.matrix=matrix; GUI.color=color; GUI.depth=depth; }
        }

        void Close() { enabled=false; Destroy(gameObject); }
        void OnDisable()
        {
            if(closed) return;
            closed=true;
            if(Application.isMobilePlatform)
            {
                Screen.autorotateToLandscapeLeft = prevAutoLeft;
                Screen.autorotateToLandscapeRight = prevAutoRight;
                Screen.autorotateToPortrait = prevAutoPortrait;
                Screen.autorotateToPortraitUpsideDown = prevAutoPortraitDown;
                Screen.orientation = previous;
            }
            if(owner) owner.enabled=true;
            if(events) events.enabled=true;
            picker?.Dispose();
            companion?.Dispose();
            view?.Dispose();
            sound?.Dispose();
            if(homeAudio) homeAudio.SetModeMuted(ScenarioAudioBus.BackgroundMusic,previousMusicMute);
        }
    }
}
