using System;
using System.IO;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.EventSystems;

namespace LovePlus.Demo.Bee
{
    public sealed partial class TwinHost : MonoBehaviour
    {
        Canvas canvas;
        EventSystem events;
        UnityScenarioAudioSink home;
        bool muted,changed,paused,picking,closed;
        ScreenOrientation previous;
        Font font;
        int partner;
        bool testing, protect, previewIntro;
        int testLook=1;
        string testWarning;
        // A date already knows its partner before the first instruction page.
        bool InRound=>game!=null || duel!=null;
        bool PortraitIntro=>!InRound && partner>=0 && (!testing || previewIntro);
        bool PortraitLayout=>PortraitIntro || Vertical;
        int firstStage=1;
        static readonly string[] TestPilots={"单人","爱花","凛子","宁宁"};
        TwinArt art;
        TwinFlight game;
        TwinSound sound;
        float accumulator;
        string error;
        string PathOnDevice=>Path.Combine(Application.persistentDataPath,"TwinBee.zip");
        string NameOfPartner=>partner==0?"爱花":partner==1?"凛子":"宁宁";
        bool Over=>kung ? duel!=null && duel.Over : game!=null && (game.State==TwinFlight.Phase.Lost || game.State==TwinFlight.Phase.Won);
        internal bool Closed=>closed;
        int page;
        const string TopKey="MiniGames.Twin.Top.";
        const int RankedPlaces=9;
        readonly int[] scores=new int[RankedPlaces+1];
        int rank;
        bool ranking;

        // The last cell stores the displaced ninth score. It is not an
        // additional insertion candidate. Ties enter above the older score.
        internal static int InsertScore(int[] board,int score)
        {
            if(score<board[RankedPlaces]) return 0;
            for(int i=0;i<RankedPlaces;i++)
            {
                if(score<board[i]) continue;
                Array.Copy(board,i,board,i+1,RankedPlaces-i);
                board[i]=score;
                return i+1;
            }
            return 0;
        }

        void Record()
        {
            for(int i=0;i<scores.Length;i++) scores[i]=PlayerPrefs.GetInt(TopKey+(i+1),0);
            rank=InsertScore(scores,game.TeamScore);
            // Test runs can preview a placement and the corresponding reaction
            // without writing scores, even when invulnerability is enabled.
            if(!testing && rank>0)
            {
                for(int i=rank-1;i<scores.Length;i++) PlayerPrefs.SetInt(TopKey+(i+1),scores[i]);
                PlayerPrefs.Save();
            }
            FinishCompanion(rank==1);
            sound.Track(rank==1?13:12);
        }
        Vector2 stick=>Vertical?new Vector2(-90,512):new Vector2(-165,176);
        Vector2 fire=>Vertical?new Vector2(102,491):new Vector2(184,148);
        Vector2 bomb=>Vertical?new Vector2(48,525):new Vector2(147,197);

        internal void Open(Canvas owner,Font uiFont,UnityScenarioAudioSink audio,Vector3 volumes,int girl,bool testMode,bool kungFu=false)
        {
            kung=kungFu; partner=girl; testing=testMode; font=uiFont;
            previous=Screen.orientation;
            changed=true;
            if(owner && owner.enabled){canvas=owner;canvas.enabled=false;}
            var current=EventSystem.current;
            if(current && current.enabled){events=current;events.enabled=false;}
            if(audio)
            {
                home=audio; muted=home.IsModeMuted(ScenarioAudioBus.BackgroundMusic);
                home.SetModeMuted(ScenarioAudioBus.BackgroundMusic,true);
            }
            if(Application.isMobilePlatform)
                Screen.orientation=PortraitLayout?ScreenOrientation.Portrait:ScreenOrientation.LandscapeLeft;
            sound=new TwinSound(gameObject,volumes,kung);
            voices=GetComponentInParent<LovePlusExternalScenarioVoiceLoader>();
            dialogue=gameObject.AddComponent<AudioSource>();
            dialogue.playOnAwake=false;
            dialogue.volume=volumes.z;
            if(kung) LoadKung();
            else if(File.Exists(PathOnDevice)) Load(PathOnDevice);
        }

        void Load(string file)
        {
            var next=new TwinArt();
            string temp=PathOnDevice+".part";
            try
            {
                next.Load(file);
                if(file!=PathOnDevice)
                {
                    File.Copy(file,temp,true);
                    if(File.Exists(PathOnDevice)) File.Replace(temp,PathOnDevice,null);
                    else File.Move(temp,PathOnDevice);
                }
                art?.Dispose(); art=next; next=null;
                page=0; error=null;
            }
            catch(Exception ex)
            {
                error="无法读取，请选择从本人 ROM 生成的 TwinBee.zip";
                Debug.LogWarning(ex);
            }
            finally { next?.Dispose(); if(File.Exists(temp)) File.Delete(temp); }
        }

        void Select()
        {
#if UNITY_EDITOR
            string path=UnityEditor.EditorUtility.OpenFilePanel("TwinBee.zip","","zip");
            if(!string.IsNullOrEmpty(path)) Load(path);
#elif UNITY_ANDROID
            try
            {
                picking=true;
                using(var picker=new AndroidJavaClass("dev.loveplus.content.ContentPicker"))
                    picker.CallStatic("chooseSave",gameObject.name,Application.temporaryCachePath);
            }
            catch(Exception ex){OnPackError(ex.Message);}
#else
            error="请将 TwinBee.zip 放入应用数据目录";
#endif
        }

        public void OnPackCopyProgress(string value){}
        public void OnPackError(string message){picking=false; error="导入失败，请重新选择"; Debug.LogWarning(message);}
        public void OnPackSelected(string path)
        {
            if(!picking) return;
            picking=false;
            if(string.IsNullOrEmpty(path)) return;
            var file=new FileInfo(path);
            if(file.DirectoryName!=Path.GetFullPath(Application.temporaryCachePath) ||
                !file.Name.StartsWith("selected-",StringComparison.Ordinal) || file.Extension!=".zip") return;
            try { Load(file.FullName); }
            finally { file.Delete(); }
        }

        void StartRound()
        {
            ranking=false; rank=0;
            ReleaseControls();
            if(kung)
            {
                duel=new KungMatch(firstStage,partner,protect,Environment.TickCount)
                    { Sound=sound.Cue, Music=sound.Track, Dialogue=Speak };
            }
            else
            {
                game=new TwinFlight(art.Stages,partner,Environment.TickCount,firstStage,protect);
                game.Sound=sound.Cue; game.Music=sound.Track;
                sound.Track(game.StageMusic);
            }
            accumulator=0; paused=false;
            if(Application.isMobilePlatform)
                Screen.orientation=Vertical?ScreenOrientation.Portrait:ScreenOrientation.LandscapeLeft;
            StartCompanion();
        }

        void ResetTest()
        {
            RemoveCompanion();
            previewIntro=false;
            page=0;
            outfit=null;
            testWarning=null;
            if(Application.isMobilePlatform) Screen.orientation=ScreenOrientation.LandscapeLeft;
            sound.Pause(false);
            sound.Track(1);
            game=null; duel=null;
            paused=false;
            ReleaseControls();
        }

        void Close()
        {
            if(closed) return;
            closed=true;
            if(changed)
            {
                if(home) home.SetModeMuted(ScenarioAudioBus.BackgroundMusic,muted);
                if(canvas) canvas.enabled=true;
                if(events) events.enabled=true;
                if(Application.isMobilePlatform) Screen.orientation=previous;
            }
            RemoveCompanion();
            ReleaseKung(); art?.Dispose(); sound?.Dispose();
        }

        void Exit(){Close(); Destroy(gameObject);}
        void OnDestroy()=>Close();
        void OnDisable(){ if(changed && !closed) Exit(); }
        void Pause(bool active)
        {
            if(!InRound || Over) return;
            ReleaseControls();
            paused=active; sound.Pause(paused);
            dressed?.SetPlaybackPaused(paused);
            if(motion) motion.SetPlaybackPaused(paused);
            if(active) dialogue.Pause(); else dialogue.UnPause();
        }
        void OnApplicationPause(bool value){ if(value) Pause(true); }
        void OnApplicationFocus(bool value){ if(!value) Pause(true); }

        // Logical positions share the same safe rectangle for touch and rendering.
        void Frame(out float scale,out Vector2 origin)
        {
            Rect area=Screen.safeArea;
            if(area.width<1 || area.height<1) area=new Rect(0,0,Screen.width,Screen.height);
            float h=PortraitLayout?578:240;
            scale=Mathf.Min(area.width/(PortraitLayout?300:448),area.height/h);
            origin=new Vector2(area.center.x,Screen.height-area.center.y-h*.5f*scale);
        }
        TwinFlight.Pad pad;
        const int MousePointer=-1;
        int? stickOwner;

        void ReleaseControls()
        {
            stickOwner=null;
            pad=default;
            buffered=default; takeBack=false;
        }

        // Finger IDs survive changes in the order of the touch array.
        static bool Held(int id,int count)
        {
            if(id==MousePointer) return count==0 && Input.GetMouseButton(0);
            for(int i=0;i<count;i++)
            {
                var t=Input.GetTouch(i);
                if(t.fingerId==id && t.phase!=TouchPhase.Ended && t.phase!=TouchPhase.Canceled)
                    return true;
            }
            return false;
        }

        void Pointer(Vector2 pos,int id,bool began)
        {
            Frame(out float s,out var origin);
            var point=(new Vector2(pos.x,Screen.height-pos.y)-origin)/s;
            // The joystick may already own the primary IMGUI pointer.
            if(began && Vertical && kung && CanTakeBack && TakeBackArea.Contains(point))
            { takeBack=true; return; }
            if(began && Vertical && chat.Asking && !lending && speaking?.Options.Length==3)
                for(int i=0;i<3;i++)
                    if(AnswerRect(i).Contains(point)){Reply(i);return;}
            var delta=point-stick;
            // Only hit-test the initial press. Keep the centre fixed and
            // clamp deflection, even when dragging across the action buttons.
            if(!stickOwner.HasValue && began && delta.sqrMagnitude<66f*66f)
                stickOwner=id;
            if(stickOwner==id)
            {
                var v=delta.magnitude<4 ? Vector2.zero : Vector2.ClampMagnitude(delta/23f,1);
                pad.X=v.x; pad.Y=v.y;
                return;
            }
            if((point-fire).magnitude<31) pad.Shoot=true;
            if((point-bomb).magnitude<26) pad.Bomb=true;
        }
        void Update()
        {
            if(closed || picking) return;
            if(Input.GetKeyDown(KeyCode.Escape))
            {
                if(testing && PortraitIntro) ResetTest(); else if(!InRound || Over) Exit(); else Pause(!paused);
                return;
            }
            if(art==null) return;
            if(Input.GetKeyDown(KeyCode.Return) && !InRound && error==null){ Next(); return; }
            CompanionUpdate();
            if(!InRound || paused || Over || (Vertical && !ready)) return;
            pad=new TwinFlight.Pad{
                X=(Input.GetKey(KeyCode.RightArrow)?1:0)-(Input.GetKey(KeyCode.LeftArrow)?1:0),
                Y=(Input.GetKey(KeyCode.DownArrow)?1:0)-(Input.GetKey(KeyCode.UpArrow)?1:0),
                Shoot=Input.GetKey(KeyCode.Z) || Input.GetKey(KeyCode.Space),Bomb=Input.GetKey(KeyCode.X)
            };
            int count=Input.touchCount;
            // Release before processing new presses, including a same-frame handoff.
            if(stickOwner.HasValue && !Held(stickOwner.Value,count)) stickOwner=null;
            for(int i=0;i<count;i++)
            {
                var t=Input.GetTouch(i);
                if(t.phase!=TouchPhase.Ended && t.phase!=TouchPhase.Canceled) Pointer(t.position,t.fingerId,t.phase==TouchPhase.Began);
            }
            if(count==0 && Input.GetMouseButton(0)) Pointer(Input.mousePosition,MousePointer,Input.GetMouseButtonDown(0));
            accumulator+=Mathf.Min(.15f,Time.unscaledDeltaTime);
            if(kung) { UpdateKung(); return; }
            while(accumulator>=1f/60)
            {
                game.Step(pad);
                ConversationTick();
                accumulator-=1f/60;
                if(Over){Record();break;}
            }
        }
        void Next()
        {
            if(testing && !previewIntro)
            {
                if(partner<0) { StartRound(); return; }
                PrepareTestOutfit();
                previewIntro=true;
                page=0;
                if(Application.isMobilePlatform) Screen.orientation=ScreenOrientation.Portrait;
                return;
            }
            if(page++==0) sound.Track(1);
            else StartRound();
        }
    }
}
