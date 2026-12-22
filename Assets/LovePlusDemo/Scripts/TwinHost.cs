using System;
using System.IO;
using System.Runtime.InteropServices;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.EventSystems;

namespace LovePlus.Demo.Bee
{
    public sealed partial class TwinHost : MonoBehaviour
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void lp_save_choose(string receiverObjectName, string destDirPath);
#endif

        Canvas canvas;
        EventSystem events;
        UnityScenarioAudioSink home;
        bool muted,changed,paused,picking,closed,roundRecorded;
        ScreenOrientation previous;
        bool prevAutoLeft, prevAutoRight, prevAutoPortrait, prevAutoPortraitDown;
        int lastScreenW, lastScreenH;
        float transitionFade=1f;
        bool floatingStick=true;
        Vector2 activeStickCenter;
        int initialCursorSlot;
        Font font;
        int partner, personality;
        bool testing, protect, previewIntro;
        int testLook=1;
        string testWarning;
        ScenarioGameState saveState;
        Action onSaveMutated;
        LovePlusCommittedFashionState initialOutfit;
        LovePlusPerformanceLibrary performance;
        LovePlusContentScanResult scan;
        ArcadeCompanion companion;

        bool InRound=>game!=null || duel!=null;
        bool PortraitIntro=>!InRound && partner>=0 && (!testing || previewIntro);
        bool Vertical=>kung ? duel!=null && partner>=0 : game!=null && game.Pair;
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
        int page, lastStage;
        const string TopKey="MiniGames.Twin.Top.";
        const int RankedPlaces=9;
        readonly int[] scores=new int[RankedPlaces+1];
        readonly string[] rankNames=new string[RankedPlaces+1];
        readonly char[] entryInitials={'Y','O','U'};
        int rank;
        bool ranking;

        internal void SetDateOutfit(LovePlusCommittedFashionState state,LovePlusPerformanceLibrary library,LovePlusContentScanResult resources)
        {
            initialOutfit=state; performance=library; scan=resources;
        }

        internal void BindSaveState(ScenarioGameState state,int partnerPersonality,string defaultInitials,Action onMutated)
        {
            saveState=state;
            personality=Mathf.Clamp(partnerPersonality,0,4);
            onSaveMutated=onMutated;
            var norm=LovePlusLoverMiniGameRecords.NormalizeInitials(defaultInitials);
            entryInitials[0]=norm[0]; entryInitials[1]=norm[1]; entryInitials[2]=norm[2];
        }

        string CurrentInitials=>new string(entryInitials);

        void CycleInitial(int slot,int delta)
        {
            const string alphabet="ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
            int idx=alphabet.IndexOf(entryInitials[slot]);
            if(idx<0) idx=0;
            entryInitials[slot]=alphabet[(idx+delta+alphabet.Length)%alphabet.Length];
            if(!testing && rank>0 && saveState!=null)
            {
                new LovePlusLoverMiniGameRecords(saveState).UpdateTopRankInitials(kung?2:1,rank,CurrentInitials);
                rankNames[rank-1]=CurrentInitials;
                onSaveMutated?.Invoke();
            }
        }

        // The last cell stores the displaced ninth score. Ties enter above the older score.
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

        void LoadRankBoard()
        {
            if(saveState!=null)
            {
                var rec=new LovePlusLoverMiniGameRecords(saveState);
                var list=kung?rec.ReadKungTop9():rec.ReadTwinTop9();
                for(int i=0;i<RankedPlaces;i++)
                {
                    scores[i]=list[i].Score;
                    rankNames[i]=list[i].Initials;
                }
                scores[RankedPlaces]=scores[RankedPlaces-1];
                rankNames[RankedPlaces]="AAA";
                if(kung) bestKungScore=Math.Max(bestKungScore,rec.KungHighScore);
                return;
            }
            for(int i=0;i<scores.Length;i++)
            {
                scores[i]=PlayerPrefs.GetInt((kung?"MiniGames.Kung.Top.":TopKey)+(i+1),(10-i)*1000);
                rankNames[i]="AAA";
            }
        }

        void Record(bool cancelled=false)
        {
            if(roundRecorded) return;
            roundRecorded=true;
            LoadRankBoard();
            int finalScore=kung ? (duel?.Score??0) : (game?.TeamScore??0);
            bool won=kung ? (duel!=null && duel.State==KungMatch.Phase.Won) : (game!=null && game.State==TwinFlight.Phase.Won);

            if(!testing && saveState!=null)
            {
                var rec=new LovePlusLoverMiniGameRecords(saveState);
                rank=kung
                    ? rec.RecordKungFuSession(cancelled,won,duel?.SyaorinDefeated==true,finalScore,CurrentInitials)
                    : rec.RecordTwinBeeSession(cancelled,won,finalScore,CurrentInitials);
                LoadRankBoard();
                onSaveMutated?.Invoke();
            }
            else if(!cancelled)
            {
                rank=InsertScore(scores,finalScore);
                if(rank>0) rankNames[rank-1]=CurrentInitials;
                if(!testing && rank>0)
                {
                    string keyPrefix=kung?"MiniGames.Kung.Top.":TopKey;
                    for(int i=rank-1;i<scores.Length;i++) PlayerPrefs.SetInt(keyPrefix+(i+1),scores[i]);
                    PlayerPrefs.Save();
                }
            }

            if(!cancelled)
            {
                companion?.FinishMatch(won,rank==1);
                if(!kung) sound.Track(rank==1?13:12);
            }
        }

        Vector2 stick=>Vertical?new Vector2(-90,512):new Vector2(-165,176);
        Vector2 fire=>Vertical?new Vector2(102,491):new Vector2(184,148);
        Vector2 bomb=>Vertical?new Vector2(48,525):new Vector2(147,197);

        static string FindIosDocumentsSupplement(string fileName)
        {
            try
            {
                var docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if(!string.IsNullOrEmpty(docs))
                {
                    var candidate=Path.Combine(docs,fileName);
                    if(File.Exists(candidate)) return candidate;
                }
            }
            catch { /* ignore sandbox lookup errors */ }
            return null;
        }

        internal void Open(Canvas owner,Font uiFont,UnityScenarioAudioSink audio,Vector3 volumes,int girl,bool testMode,bool kungFu=false)
        {
            kung=kungFu; partner=girl; testing=testMode; font=uiFont;
            previous=Screen.orientation;
            prevAutoLeft=Screen.autorotateToLandscapeLeft;
            prevAutoRight=Screen.autorotateToLandscapeRight;
            prevAutoPortrait=Screen.autorotateToPortrait;
            prevAutoPortraitDown=Screen.autorotateToPortraitUpsideDown;
            lastScreenW=Screen.width; lastScreenH=Screen.height;
            transitionFade=1f;
            floatingStick=PlayerPrefs.GetInt("MiniGames.FloatingStick",1)!=0;
            changed=true;
            if(owner && owner.enabled){canvas=owner;canvas.enabled=false;}
            var current=EventSystem.current;
            if(current && current.enabled){events=current;events.enabled=false;}
            if(audio)
            {
                home=audio; muted=home.IsModeMuted(ScenarioAudioBus.BackgroundMusic);
                home.SetModeMuted(ScenarioAudioBus.BackgroundMusic,true);
            }
            ApplyTargetOrientation(PortraitLayout);
            sound=new TwinSound(gameObject,volumes,kung);
            var voiceLoader=GetComponentInParent<LovePlusExternalScenarioVoiceLoader>();
            companion=new ArcadeCompanion(this,voiceLoader,volumes.z);
            companion.SetOutfit(initialOutfit,performance,scan);
            LoadRankBoard();
            if(kung) LoadKung();
            else TryLoadTwinAutomatically();
        }

        void ApplyTargetOrientation(bool portrait)
        {
            transitionFade=1f;
            if(!Application.isMobilePlatform) return;
            if(portrait)
            {
                Screen.autorotateToLandscapeLeft=false;
                Screen.autorotateToLandscapeRight=false;
                Screen.autorotateToPortrait=true;
                Screen.autorotateToPortraitUpsideDown=false;
                Screen.orientation=ScreenOrientation.Portrait;
            }
            else
            {
                Screen.autorotateToPortrait=false;
                Screen.autorotateToPortraitUpsideDown=false;
                Screen.autorotateToLandscapeLeft=true;
                Screen.autorotateToLandscapeRight=true;
                if(Screen.orientation!=ScreenOrientation.LandscapeLeft && Screen.orientation!=ScreenOrientation.LandscapeRight)
                    Screen.orientation=ScreenOrientation.LandscapeLeft;
                Screen.orientation=ScreenOrientation.AutoRotation;
            }
        }

        void ToggleFloatingStick()
        {
            floatingStick=!floatingStick;
            PlayerPrefs.SetInt("MiniGames.FloatingStick",floatingStick?1:0);
            ReleaseControls();
        }

        void TryLoadTwinAutomatically()
        {
            var mounted=new TwinArt();
            try
            {
                if(mounted.TryLoadFromMountedRom())
                {
                    art?.Dispose();
                    art=mounted;
                    mounted=null;
                    page=0;
                    error=null;
                    return;
                }
            }
            catch(Exception ex)
            {
                Debug.LogWarning("Mounted TwinBee load fallback: "+ex.Message);
            }
            finally { mounted?.Dispose(); }

            if(File.Exists(PathOnDevice)) { Load(PathOnDevice); return; }
            var iosDoc=FindIosDocumentsSupplement("TwinBee.zip");
            if(iosDoc!=null) Load(iosDoc);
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
#elif UNITY_IOS
            try
            {
                var docFile=FindIosDocumentsSupplement("TwinBee.zip");
                if(docFile!=null) { Load(docFile); return; }
                picking=true;
                lp_save_choose(gameObject.name,Application.temporaryCachePath);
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
            if(!file.Exists || file.Extension.ToLowerInvariant()!=".zip")
            {
                OnPackError("Unexpected temporary file");
                return;
            }
            try { Load(file.FullName); }
            finally
            {
                if(file.DirectoryName==Path.GetFullPath(Application.temporaryCachePath))
                    file.Delete();
            }
        }

        void StartRound()
        {
            ranking=false; rank=0; roundRecorded=false; lastStage=0;
            ReleaseControls();
            LoadRankBoard();
            if(kung)
            {
                duel=new KungMatch(firstStage,partner,protect,Environment.TickCount,personality:personality)
                {
                    Sound=sound.Cue,
                    Music=sound.Track,
                    Dialogue=OnKungDialogue,
                    MiracleCandidate=OnKungMiracleCandidate
                };
            }
            else
            {
                game=new TwinFlight(art.Stages,partner,Environment.TickCount,firstStage,protect);
                game.Sound=sound.Cue;
                game.Music=sound.Track;
                game.Reaction=OnTwinReaction;
                game.MiracleCandidate=OnTwinMiracleCandidate;
                sound.Track(game.StageMusic);
            }
            accumulator=0; paused=false;
            ApplyTargetOrientation(Vertical);
            if(Vertical)
            {
                companion.SetOutfit(testing ? testPreviewOutfit : initialOutfit,performance,scan);
                companion.StartSession(partner,personality,Environment.TickCount);
            }
            else companion?.StopModel();
        }

        LovePlusCommittedFashionState testPreviewOutfit;

        void OnTwinReaction(int selector)
        {
            if(!Vertical || companion?.State==null) return;
            if(selector>=241 && selector<=243)
            {
                companion.Speak(companion.State.TwinBorrowFromPartner(),force:true);
                return;
            }
            if(selector>=201 && selector<=214)
            {
                companion.React(companion.State.TwinPowerup(selector));
                return;
            }
            if(selector==171) { companion.React(companion.State.DangerWarning()); return; }
            companion.React(selector);
        }

        void OnTwinMiracleCandidate(int slot)
        {
            if(!Vertical || companion?.State==null || Over) return;
            int chant=companion.State.TryStartMiracle(slot);
            if(chant>0) companion.Speak(chant,force:true);
        }

        void ResolveTwinMiracle(int slot,bool isPrank)
        {
            if(game==null || companion?.State==null) return;
            var st=companion.State;
            if(!isPrank)
            {
                switch(slot)
                {
                    case 0:
                        game.ApplyMiracleAutoRevive();
                        st.NoteMiracleTitle("奇迹支援：自动复活！");
                        break;
                    case 1:
                        game.ApplyMiracleBellShower();
                        st.NoteMiracleTitle("奇迹支援：漫天铃铛！");
                        break;
                    default:
                        game.ApplyMiracleInvincibility(300);
                        st.NoteMiracleTitle("奇迹支援：无敌护盾！");
                        break;
                }
                return;
            }

            if(slot==0 || slot==3)
            {
                st.TriggerUnplug();
                sound.StopMusic();
                return;
            }
            if(slot==4)
            {
                game.ApplyMiracleRevengeExplosion();
                st.NoteMiracleTitle("赌气报复：击毁自机！");
                return;
            }
            switch(st.NextRandom(4))
            {
                case 0:
                    game.ApplyMiracleRevengeExplosion();
                    st.NoteMiracleTitle("赌气恶作剧：自机爆炸！");
                    break;
                case 1:
                    st.TriggerUnplug();
                    sound.StopMusic();
                    break;
                case 2:
                    st.TriggerBlackout();
                    break;
                default:
                    st.TriggerEnrage(450,"赌气恶作剧：敌机狂暴！");
                    break;
            }
        }

        void OnKungDialogue(int selector)
        {
            if(!Vertical || companion?.State==null) return;
            if(selector>=41 && selector<=45)
            {
                companion.Speak(companion.State.KungHandoffTimeout(),force:true);
                return;
            }
            companion.Speak(selector,force:selector>=261);
        }

        void OnKungMiracleCandidate(int slot)
        {
            if(!Vertical || companion?.State==null || Over) return;
            int chant=companion.State.TryStartMiracle(slot);
            if(chant>0) companion.Speak(chant,force:true);
        }

        void ResolveKungMiracle(int slot,bool isPrank)
        {
            if(duel==null || companion?.State==null) return;
            var st=companion.State;
            if(!isPrank)
            {
                switch(slot)
                {
                    case 0:
                        duel.ApplyMiracleRevive();
                        st.NoteMiracleTitle("奇迹支援：起死回生！");
                        break;
                    case 1:
                        duel.ApplyMiracleFireAura(38);
                        st.NoteMiracleTitle("奇迹支援：双倍烈焰拳！");
                        break;
                    default:
                        duel.ApplyMiracleBarrier(38);
                        st.NoteMiracleTitle("奇迹支援：无敌护体！");
                        break;
                }
                return;
            }
            if(slot==0)
            {
                st.TriggerUnplug();
                sound.StopMusic();
                return;
            }
            int choice=st.NextRandom(duel.Rival>=8?2:3);
            if(choice==0) st.TriggerBlackout();
            else if(choice==1) st.TriggerEnrage(150,"特殊状态：双倍得分时刻！");
            else { duel.ApplyMiracleHealEnemy(); st.NoteMiracleTitle("赌气恶作剧：对手体力全满！"); }
        }

        void GivePlane(bool accept)
        {
            bool hadLoan=game!=null && game.LoanTime>0;
            game?.Lend(accept);
            companion?.SetLendingPrompt(false,accept?1:0);
            if(hadLoan && companion?.State!=null)
            {
                companion.Speak(companion.State.TwinLoanReply(accept?1:0),force:true);
                if(!accept && game!=null && game.Players[0].Active)
                {
                    int chant=companion.State.TryStartMiracle(4,forcePrank:true);
                    if(chant>0) companion.Speak(chant,force:true);
                }
            }
        }

        void ContinueNextLoop()
        {
            ranking=false;
            roundRecorded=false; // Allow higher cumulative loop score to update rankings on finish
            ReleaseControls();
            if(kung && duel!=null && duel.State==KungMatch.Phase.Won) duel.StartNextLoop();
            else if(!kung && game!=null && game.State==TwinFlight.Phase.Won) game.StartNextLoop();
        }

        void ResetTest()
        {
            companion?.StopModel();
            previewIntro=false;
            page=0;
            testPreviewOutfit=null;
            testWarning=null;
            ApplyTargetOrientation(false);
            sound.Pause(false);
            sound.Track(1);
            game=null; duel=null;
            paused=false;
            ReleaseControls();
        }

        void Close()
        {
            if(closed) return;
            if(InRound && !Over && !roundRecorded) Record(cancelled:true);
            closed=true;
            if(changed)
            {
                if(home) home.SetModeMuted(ScenarioAudioBus.BackgroundMusic,muted);
                if(canvas) canvas.enabled=true;
                if(events) events.enabled=true;
                if(Application.isMobilePlatform)
                {
                    Screen.autorotateToLandscapeLeft=prevAutoLeft;
                    Screen.autorotateToLandscapeRight=prevAutoRight;
                    Screen.autorotateToPortrait=prevAutoPortrait;
                    Screen.autorotateToPortraitUpsideDown=prevAutoPortraitDown;
                    Screen.orientation=previous;
                }
            }
            companion?.Dispose();
            ReleaseKung(); art?.Dispose(); sound?.Dispose();
        }

        void Exit(){Close(); Destroy(gameObject);}
        void OnDestroy()=>Close();
        void OnDisable(){ if(changed && !closed) Exit(); }

        void Pause(bool active)
        {
            if(!InRound || Over) return;
            ReleaseControls();
            paused=active;
            sound.Pause(paused);
            companion?.SetPaused(paused);
            if(active && Vertical && companion?.State!=null)
                companion.Speak(companion.State.PauseQuitPrompt(),force:true);
        }

        void OnApplicationPause(bool value){ if(value) Pause(true); }
        void OnApplicationFocus(bool value){ if(!value) Pause(true); }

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
            activeStickCenter=stick;
            pad=default;
            buffered=default; takeBack=false; keepFighting=false;
        }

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

        static readonly Rect PortraitTouchArea=new Rect(-137,242,274,155);

        void Pointer(Vector2 pos,int id,bool began)
        {
            Frame(out float s,out var origin);
            var point=(new Vector2(pos.x,Screen.height-pos.y)-origin)/s;
            if(began && Vertical && kung && CanTakeBack && TakeBackArea.Contains(point))
            { takeBack=true; return; }
            if(began && Vertical && companion?.Chat?.Asking==true && game?.LoanTime==0 && companion.Speaking?.Options.Length==3)
                for(int i=0;i<3;i++)
                    if(AnswerRect(i).Contains(point)){companion.ReplyQuestion(i);return;}
            if(began && Vertical && PortraitTouchArea.Contains(point) && companion?.Chat?.Asking!=true)
            {
                if(companion!=null && companion.TryTouchPortrait(point) && kung && duel!=null)
                    duel.BoostHandoffFromTouch();
                return;
            }
            if((point-fire).magnitude<31) { pad.Shoot=true; return; }
            if((point-bomb).magnitude<26) { pad.Bomb=true; return; }

            bool inFloatingZone=floatingStick && point.x<12f && (Vertical ? point.y>=444f : point.y>=102f);
            if(!stickOwner.HasValue && began && (inFloatingZone || (point-stick).sqrMagnitude<68f*68f))
            {
                stickOwner=id;
                activeStickCenter=floatingStick ? point : stick;
            }
            if(stickOwner==id)
            {
                Vector2 center=stickOwner.HasValue && floatingStick ? activeStickCenter : stick;
                var delta=point-center;
                var v=delta.magnitude<3.5f ? Vector2.zero : Vector2.ClampMagnitude(delta/21f,1);
                if(kung && v.sqrMagnitude>.22f)
                {
                    // Widen diagonal jump cones (↖ / ↗) on touch screens so forward/back jumps trigger reliably
                    float ang=Mathf.Atan2(v.x,-v.y)*Mathf.Rad2Deg;
                    if(Mathf.Abs(Mathf.Abs(ang)-45f)<21f)
                        v=new Vector2(Mathf.Sign(v.x)*.7071f,-.7071f);
                }
                pad.X=v.x; pad.Y=v.y;
            }
        }

        static float ReadGamepadAxis(string axisName)
        {
            try { return Input.GetAxisRaw(axisName); }
            catch { return 0f; }
        }

        void Update()
        {
            if(closed || picking) return;
            if(Screen.width!=lastScreenW || Screen.height!=lastScreenH)
            {
                lastScreenW=Screen.width; lastScreenH=Screen.height;
                transitionFade=1f;
            }
            if(transitionFade>0f) transitionFade=Mathf.Max(0f,transitionFade-Time.unscaledDeltaTime/.22f);
            if(Input.GetKeyDown(KeyCode.Escape))
            {
                if(testing && PortraitIntro) ResetTest(); else if(!InRound || Over) Exit(); else Pause(!paused);
                return;
            }
            if(art==null) return;
            if(Over && ranking && rank>0)
            {
                if(Input.GetKeyDown(KeyCode.LeftArrow)) initialCursorSlot=(initialCursorSlot+2)%3;
                if(Input.GetKeyDown(KeyCode.RightArrow)) initialCursorSlot=(initialCursorSlot+1)%3;
                if(Input.GetKeyDown(KeyCode.UpArrow)) CycleInitial(initialCursorSlot,-1);
                if(Input.GetKeyDown(KeyCode.DownArrow)) CycleInitial(initialCursorSlot,1);
            }
            if(Input.GetKeyDown(KeyCode.Return) && !InRound && error==null){ Next(); return; }
            companion?.UpdateFrame();
            if(!InRound || paused || Over || (Vertical && companion?.Ready==false)) return;
            if(Vertical && companion?.State?.Unplugged==true) return;

            if(!kung && game!=null && game.Pair && game.Players[0].Stock<0 && game.Players[1].Stock>0 &&
               (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.JoystickButton7)))
            {
                game.Borrow(0);
            }

            float gx=ReadGamepadAxis("Horizontal"), gy=ReadGamepadAxis("Vertical");
            float kx=(Input.GetKey(KeyCode.RightArrow)?1:0)-(Input.GetKey(KeyCode.LeftArrow)?1:0);
            float ky=(Input.GetKey(KeyCode.DownArrow)?1:0)-(Input.GetKey(KeyCode.UpArrow)?1:0);
            pad=new TwinFlight.Pad{
                X=Mathf.Abs(kx)>.01f?kx:(Mathf.Abs(gx)>.2f?Mathf.Clamp(gx,-1f,1f):0f),
                Y=Mathf.Abs(ky)>.01f?ky:(Mathf.Abs(gy)>.2f?Mathf.Clamp(-gy,-1f,1f):0f),
                Shoot=Input.GetKey(KeyCode.Z) || Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.JoystickButton0) || Input.GetKey(KeyCode.JoystickButton2),
                Bomb=Input.GetKey(KeyCode.X) || Input.GetKey(KeyCode.JoystickButton1) || Input.GetKey(KeyCode.JoystickButton3)
            };
            int count=Input.touchCount;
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
                accumulator-=1f/60;
                if(Vertical && companion?.State!=null)
                {
                    if(companion.State.StepTimers(1,out int mSlot,out bool mPrank,out int mSpeech))
                    {
                        companion.Speak(mSpeech,force:true);
                        ResolveTwinMiracle(mSlot,mPrank);
                    }
                    game.Enraged=companion.State.EnrageTicks>0;
                    if(companion.State.Chanting || companion.State.Unplugged) continue;
                }

                bool wasLoan=game.LoanTime>0;
                game.Step(pad);
                if(Vertical && companion!=null)
                {
                    if(lastStage!=game.Stage.Number)
                    {
                        lastStage=game.Stage.Number;
                        companion.React(lastStage==firstStage?companion.State.PreStartGreeting():companion.State.IdleChatter());
                    }
                    if(game.LoanTime>0) companion.SetLendingPrompt(true);
                    else if(wasLoan && game.LoanTime==0)
                    {
                        companion.SetLendingPrompt(false);
                        companion.Speak(companion.State.TwinLoanReply(-1),force:true);
                    }
                    else
                    {
                        companion.StepQuestion60Hz(game.State==TwinFlight.Phase.Flying);
                    }
                }
                if(Over){Record();break;}
            }
        }

        void Next()
        {
            if(testing && !previewIntro)
            {
                if(partner<0) { StartRound(); return; }
                testPreviewOutfit=ArcadeCompanion.BuildTestOutfit(partner,testLook,performance,out testWarning);
                previewIntro=true;
                page=0;
                ApplyTargetOrientation(true);
                return;
            }
            if(page++==0) sound.Track(1);
            else StartRound();
        }
    }
}
