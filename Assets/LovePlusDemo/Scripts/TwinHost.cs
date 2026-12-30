using System;
using System.IO;
using System.Runtime.InteropServices;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Bee
{
    public sealed partial class TwinHost : MonoBehaviour
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void lp_save_choose(string receiverObjectName, string destDirPath);
#endif

        Canvas canvas;
        Canvas overlayCanvas;
        LovePlusTexturedButton exitButton, pauseButton;
        EventSystem createdEventSystem;
        Texture2D keyFrameTex;
        bool ownsKeyFrameTex, keyFrameLoaded;
        UnityScenarioAudioSink home;
        bool muted,changed,paused,picking,closed,roundRecorded;
        ScreenOrientation previous;
        bool prevAutoLeft, prevAutoRight, prevAutoPortrait, prevAutoPortraitDown;
        bool suppressEntryFade, managedByWhiteTransition, closingWithTransition;
        Func<Action, bool> customExitHandler;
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
        bool PortraitIntro=>false;
        bool Vertical=>kung ? duel!=null && partner>=0 : game!=null && game.Pair;
        bool PortraitLayout=>false;
        static bool IsPortraitWindow=>Screen.height>Screen.width;
        bool ShowPartnerPip=>partner>=0 && (!testing || previewIntro || InRound);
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
        int bestTwinScore=10000;
        float twinVisual30, twinOverTick60, twinLampPulse30;
        int prevTwinTotalStock, twinLoanCursor;
        TwinFlight.JoinFormation prevTwinFormation;
        bool twinGameOverJinglePlayed, twinRankingBgmPlayed;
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
                else if(scores.Length>0) bestTwinScore=Math.Max(bestTwinScore,scores[0]);
                return;
            }
            for(int i=0;i<scores.Length;i++)
            {
                scores[i]=PlayerPrefs.GetInt((kung?"MiniGames.Kung.Top.":TopKey)+(i+1),(10-i)*1000);
                rankNames[i]="AAA";
            }
            if(!kung && scores.Length>0) bestTwinScore=Math.Max(bestTwinScore,scores[0]);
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

            if(!testing && partner>=0 && LovePlusMiniGameControllerState.Application.Created)
            {
                int limit=partner==1?1:0;
                int stgZero=kung
                    ? (duel!=null ? (won?11:Mathf.Max(0,duel.Stage-1)) : 0)
                    : (game!=null ? (won?4:Mathf.Max(0,game.Stage.Number-1)) : 0);
                bool failedEarly=cancelled || (!won && stgZero<=limit);
                LovePlusMiniGameControllerState.Application.RecordOutcome(stgZero,failedEarly);
            }

            if(!cancelled)
            {
                companion?.FinishMatch(won,rank==1);
            }
        }

        void ResetTwinVisualState()
        {
            twinOverTick60=0f;
            twinLampPulse30=0f;
            twinLoanCursor=0;
            twinGameOverJinglePlayed=false;
            twinRankingBgmPlayed=false;
            prevTwinFormation=TwinFlight.JoinFormation.None;
            prevTwinTotalStock=game!=null ? (Mathf.Max(0,game.Players[0].Stock)+(game.Pair && game.Players.Length>1?Mathf.Max(0,game.Players[1].Stock):0)) : 2;
        }

        int TitlePageIndex => (art != null && art.HasAttentionStart) ? 2 : 1;

        void ReturnToTwinTitle()
        {
            ranking=false;
            paused=false;
            game=null;
            page=TitlePageIndex;
            ResetTwinVisualState();
            ReleaseControls();
            sound?.Track(1);
        }

        // FUN_0050225c (next_state = -1 at 0x4f3cf0 / 0x5315e8): post-game SCORE RANKING exits the minigame rather than looping back to Title.
        void FinishPostGameRanking()
        {
            if(testing)
            {
                if(kung) ReturnToKungTitle();
                else ReturnToTwinTitle();
                return;
            }
            Exit();
        }

        // FUN_005049d0 / FUN_00504eec / FUN_004f17bc: cabinet unplug prank commits session stats and exits back to the girlfriend after 60 frames (or A/tap).
        void CompleteUnpluggedRoundAndExit()
        {
            companion?.State?.SkipUnplugExit();
            if(!roundRecorded) Record(cancelled:false);
            if(testing)
            {
                companion?.State?.ResetSession();
                if(kung) ReturnToKungTitle();
                else ReturnToTwinTitle();
                return;
            }
            Exit();
        }

        void ResetPostGameRankingIdleTimer()
        {
            if(kung)
            {
                if(ranking) kungOverHold30 = Mathf.Min(kungOverHold30, 90f);
            }
            else
            {
                if(ranking) twinOverTick60 = Mathf.Min(twinOverTick60, 194f);
            }
        }

        void AdvanceTwinVisualClock()
        {
            if(paused) return;
            float dt=Mathf.Min(0.05f,Time.unscaledDeltaTime);
            float dt30=dt*30f;
            twinVisual30+=dt30;
            if(twinLampPulse30>0f) twinLampPulse30=Mathf.Max(0f,twinLampPulse30-dt30);
            if(game==null) return;

            int curStock=Mathf.Max(0,game.Players[0].Stock)+(game.Pair && game.Players.Length>1?Mathf.Max(0,game.Players[1].Stock):0);
            if(curStock>prevTwinTotalStock)
                twinLampPulse30=36f; // 1UP extend / Milk pickup lamp flash
            prevTwinTotalStock=curStock;

            if(game.Formation!=TwinFlight.JoinFormation.None && prevTwinFormation==TwinFlight.JoinFormation.None)
                twinLampPulse30=Mathf.Max(twinLampPulse30,27f);
            prevTwinFormation=game.Formation;

            if(Over)
            {
                twinOverTick60+=dt*60f;
                // Phase.Lost: [0..32) player Clip 1 electrocution -> [32..64) 16-tile spiral black wipe -> [64..184) Pic_GameOver + Track 11 -> >=184 SCORE RANKING + Track 12/13
                if(game.State==TwinFlight.Phase.Lost && !twinGameOverJinglePlayed && twinOverTick60>=64f)
                {
                    twinGameOverJinglePlayed=true;
                    sound?.Track(11);
                }
                if(!ranking && twinOverTick60>=184f)
                    ranking=true;
                if(ranking && !twinRankingBgmPlayed)
                {
                    twinRankingBgmPlayed=true;
                    sound?.Track(rank==1?13:12);
                }
                // FUN_00502908 / FUN_0050225c: 300 ticks @ 30 Hz (600 ticks @ 60 Hz = 10.0s) auto-exit on post-game SCORE RANKING.
                if(ranking && !testing && twinOverTick60>=184f+600f)
                {
                    FinishPostGameRanking();
                }
            }
        }

        bool ShowOverlayButtons => !closed && !picking && (!testing || previewIntro || InRound);
        bool ShowPauseOverlayButton => InRound && !Over && (!Vertical || companion?.State?.Unplugged != true);
        float LandscapeViewWidth240 => (!InRound && page == 0 && !(testing && !previewIntro)) ? 320f : 400f;
        static float LandscapeUiScale(float w, float h) => Mathf.Min(h / 240f, w / 400f);

        Texture2D GetKeyFrameTexture()
        {
            if (keyFrameLoaded) return keyFrameTex;
            keyFrameLoaded = true;
            try { keyFrameTex = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/Calendar/Scd_Calendar_T_Frame"); }
            catch { keyFrameTex = null; }
            if (keyFrameTex == null)
            {
                try
                {
                    string romRoot = LovePlusResources.ActiveRomDirectoryPath;
                    if (!string.IsNullOrEmpty(romRoot))
                    {
                        byte[] bytes = LovePlusInventoryPanelUi.ReadPicture(romRoot, "Package_05199/MeetingDate/timg/Scd_Calendar_T_Frame.png");
                        if (bytes != null)
                        {
                            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                            {
                                hideFlags = HideFlags.HideAndDontSave,
                                wrapMode = TextureWrapMode.Clamp,
                                filterMode = FilterMode.Bilinear
                            };
                            if (tex.LoadImage(bytes, markNonReadable: true))
                            {
                                keyFrameTex = tex;
                                ownsKeyFrameTex = true;
                            }
                            else Destroy(tex);
                        }
                    }
                }
                catch { /* fallback below */ }
            }
            return keyFrameTex;
        }

        void EnsureOverlayUi()
        {
            if (overlayCanvas != null) return;
            if (EventSystem.current == null)
            {
                createdEventSystem = new GameObject("Twin Overlay EventSystem", typeof(EventSystem), typeof(StandaloneInputModule))
                    .GetComponent<EventSystem>();
            }
            else
            {
                EventSystem.current.enabled = true;
            }
            // Keep overlayCanvas at scene root rather than under transform, because L+ mode reparents
            // TwinHost under lplusHomePanel.Root inside the disabled main Canvas.
            var canvasObj = new GameObject("Twin Overlay Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            overlayCanvas = canvasObj.GetComponent<Canvas>();
            overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            overlayCanvas.sortingOrder = 500;
            var scaler = canvasObj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(400f, 240f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;

            var bgObj = new GameObject("BlackBackdrop", typeof(RectTransform), typeof(Image));
            bgObj.transform.SetParent(canvasObj.transform, false);
            var bgRect = bgObj.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;
            var bgImg = bgObj.GetComponent<Image>();
            bgImg.color = Color.black;
            bgImg.raycastTarget = false;

            var compactSize = new Vector2(39f, 26f);
            var compactPadding = new RectOffset(1, 1, 1, 1);
            exitButton = LovePlusTexturedButton.Create(canvasObj.transform, font, "MiniGame Exit", "退出",
                Vector2.zero, compactSize, HandleOverlayExitClick, compactPadding, 12);
            exitButton.navigation = new Navigation { mode = Navigation.Mode.None };

            pauseButton = LovePlusTexturedButton.Create(canvasObj.transform, font, "MiniGame Pause", "暂停",
                Vector2.zero, compactSize, () => Pause(true), compactPadding, 12);
            pauseButton.navigation = new Navigation { mode = Navigation.Mode.None };

            exitButton.gameObject.SetActive(false);
            pauseButton.gameObject.SetActive(false);
        }

        void HandleOverlayExitClick()
        {
            if (testing && (InRound || previewIntro)) ResetTest();
            else Exit();
        }

        void UpdateOverlayUi()
        {
            // Exit and Pause buttons are rendered directly with translucent Scd_Calendar_T_Frame in DrawVirtualController.
            if (exitButton) exitButton.gameObject.SetActive(false);
            if (pauseButton) pauseButton.gameObject.SetActive(false);
        }

        static float ComputeSideCutoutMargin240(float sw, float sh, Rect safeArea)
        {
            float s = LandscapeUiScale(sw, sh);
            Rect sa = (safeArea.width >= 1f && safeArea.height >= 1f) ? safeArea : new Rect(0, 0, sw, sh);
            float cutoutPx = Mathf.Max(sa.xMin, sw - sa.xMax);
            return Mathf.Max(14f, cutoutPx / Mathf.Max(.01f, s) + 4f);
        }

        void GetTopLeftHudRects240(out Rect exitRect, out Rect pauseRect)
        {
            float sw = Mathf.Max(1f, Screen.width), sh = Mathf.Max(1f, Screen.height);
            float s = LandscapeUiScale(sw, sh);
            float halfW = (sw * 0.5f) / s;
            float sideMargin = ComputeSideCutoutMargin240(sw, sh, Screen.safeArea);
            // Match A/B button size (29x29) and place Pause on the same row to the right of Exit with a clean gap.
            const float btnSize = 29f, gapX = 7f;
            float leftX = -halfW + sideMargin;
            float topY = -111f;
            if (IsPortraitWindow)
                ArcadeCompanion.ComputePortraitFallbackLayout(sw, sh, Screen.safeArea, 1f, out topY, out _, out _, out _);
            exitRect = new Rect(leftX, topY, btnSize, btnSize);
            pauseRect = new Rect(leftX + btnSize + gapX, topY, btnSize, btnSize);
        }

        static bool IsPointerOverUgui(int pointerId)
        {
            var es = EventSystem.current;
            if (es == null) return false;
            return pointerId < 0 ? es.IsPointerOverGameObject() : es.IsPointerOverGameObject(pointerId);
        }

        void GetPadRects(out Rect rLeft, out Rect rRight, out Rect rUp, out Rect rDown, out Rect rA, out Rect rB, out Vector2 dCenter)
        {
            if (PortraitLayout)
            {
                const float dSize = 34f, dStep = 32f, abSize = 42f;
                dCenter = new Vector2(-90f, 508f);
                rLeft = new Rect(dCenter.x - dStep - dSize * .5f, dCenter.y - dSize * .5f, dSize, dSize);
                rRight = new Rect(dCenter.x + dStep - dSize * .5f, dCenter.y - dSize * .5f, dSize, dSize);
                rUp = new Rect(dCenter.x - dSize * .5f, dCenter.y - dStep - dSize * .5f, dSize, dSize);
                rDown = new Rect(dCenter.x - dSize * .5f, dCenter.y + dStep - dSize * .5f, dSize, dSize);
                rA = new Rect(98f - abSize * .5f, 486f - abSize * .5f, abSize, abSize);
                rB = new Rect(44f - abSize * .5f, 524f - abSize * .5f, abSize, abSize);
                return;
            }
            float sw = Mathf.Max(1f, Screen.width), sh = Mathf.Max(1f, Screen.height);
            float s = LandscapeUiScale(sw, sh);
            float halfW = (sw * 0.5f) / s;
            float sideMargin = ComputeSideCutoutMargin240(sw, sh, Screen.safeArea);

            const float ldSize = 29f, ldStep = 25f;
            float dHalfSpan = ldStep + ldSize * .5f; // 39.5u
            float dCx = -halfW + sideMargin + dHalfSpan;
            float centerY = 46f;
            if (IsPortraitWindow)
                ArcadeCompanion.ComputePortraitFallbackLayout(sw, sh, Screen.safeArea, 1f, out _, out _, out centerY, out _);
            dCenter = new Vector2(dCx, centerY);
            rLeft = new Rect(dCx - ldStep - ldSize * .5f, centerY - ldSize * .5f, ldSize, ldSize);
            rRight = new Rect(dCx + ldStep - ldSize * .5f, centerY - ldSize * .5f, ldSize, ldSize);
            rUp = new Rect(dCx - ldSize * .5f, centerY - ldStep - ldSize * .5f, ldSize, ldSize);
            rDown = new Rect(dCx - ldSize * .5f, centerY + ldStep - ldSize * .5f, ldSize, ldSize);

            const float labSize = 29f;
            float ax = halfW - sideMargin - labSize * .5f;
            float bx = ax - 31f;
            float ay = centerY - 17f;
            float by = centerY + 17f;
            rA = new Rect(ax - labSize * .5f, ay - labSize * .5f, labSize, labSize);
            rB = new Rect(bx - labSize * .5f, by - labSize * .5f, labSize, labSize);
        }

        Vector2 ScreenToPadUi(Vector2 screenPos)
        {
            screenPos.y = Screen.height - screenPos.y;
            if (PortraitLayout)
            {
                Frame(out float s, out var origin);
                return (screenPos - origin) / s;
            }
            var center = new Vector2(Screen.width * .5f, Screen.height * .5f);
            return (screenPos - center) / LandscapeUiScale(Screen.width, Screen.height);
        }

        bool IsPadRectHeld(Rect r)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) continue;
                if (r.Contains(ScreenToPadUi(t.position))) return true;
            }
            if (Input.touchCount == 0 && Input.GetMouseButton(0))
                return r.Contains(ScreenToPadUi(Input.mousePosition));
            return false;
        }

        Rect GetPartnerPipRect240()
        {
            float sw = Mathf.Max(1f, Screen.width), sh = Mathf.Max(1f, Screen.height);
            if (IsPortraitWindow)
            {
                ArcadeCompanion.ComputePortraitFallbackLayout(sw, sh, Screen.safeArea, 1f, out _, out _, out _, out var pip);
                return pip;
            }
            return ArcadeCompanion.ComputeTopRightPipRect(sw, sh, 1f, GetPartnerCompanionMaxBottom240());
        }

        float GetPartnerCompanionMaxBottom240()
        {
            GetPadRects(out _, out _, out var rUp, out _, out var rA, out _, out _);
            return IsPortraitWindow ? (Mathf.Min(rUp.yMin, rA.yMin) - 4f) : (rA.yMin - 3f);
        }

        Rect GetPartnerPipZone240()
        {
            var r = GetPartnerPipRect240();
            float maxBottom = GetPartnerCompanionMaxBottom240();
            return new Rect(r.x, r.y, r.width, Mathf.Max(r.height, maxBottom - r.y));
        }

        void StartPartnerSessionIfNeeded()
        {
            if (partner < 0 || companion == null) return;
            if (companion.Partner == partner && (companion.Ready || companion.HasActor)) return;
            companion.SetOutfit(testing ? testPreviewOutfit : initialOutfit, performance, scan);
            companion.StartSession(partner, personality, Environment.TickCount);
        }

        Vector2 stick=>new Vector2(-228,26);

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
            transitionFade=(suppressEntryFade || managedByWhiteTransition)?0f:1f;
            floatingStick=PlayerPrefs.GetInt("MiniGames.FloatingStick",1)!=0;
            changed=true;
            if(owner && owner.enabled){canvas=owner;canvas.enabled=false;}
            EnsureOverlayUi();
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
            if(ShowPartnerPip) StartPartnerSessionIfNeeded();
        }

        internal void SuppressEntryFade()
        {
            suppressEntryFade=true;
            transitionFade=0f;
        }

        internal void SetManagedByWhiteTransition()
        {
            managedByWhiteTransition=true;
            suppressEntryFade=true;
            transitionFade=0f;
        }

        internal void SetCustomExitHandler(Func<Action, bool> handler) => customExitHandler = handler;

        void ApplyTargetOrientation(bool portrait)
        {
            transitionFade=(suppressEntryFade || managedByWhiteTransition)?0f:1f;
            if(managedByWhiteTransition || !Application.isMobilePlatform) return;
            bool preferRight=Screen.orientation==ScreenOrientation.LandscapeRight ||
                             Input.deviceOrientation==DeviceOrientation.LandscapeRight;
            LovePlusDemoBootstrap.RequestMobileLandscapeOrientation(preferRight);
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
                ResetKungVisualState();
            }
            else
            {
                game=new TwinFlight(art.Stages,partner,Environment.TickCount,firstStage,protect);
                game.Sound=sound.Cue;
                game.Music=t=>
                {
                    // Defer Game Over jingle (Track 11) until after the 32-tick electrocution + 32-tick spiral wipe
                    if(t==11 && game!=null && game.State==TwinFlight.Phase.Lost)
                    {
                        sound.StopMusic();
                        return;
                    }
                    sound.Track(t);
                };
                game.Reaction=OnTwinReaction;
                game.MiracleCandidate=OnTwinMiracleCandidate;
                ResetTwinVisualState();
                sound.Track(game.StageMusic);
            }
            accumulator=0; paused=false;
            ApplyTargetOrientation(Vertical);
            if(Vertical)
            {
                StartPartnerSessionIfNeeded();
                if(kung && companion?.State!=null && companion.Ready)
                    companion.Speak(companion.State.PinchChatter(),force:true); // FUN_004f8d30:115 cat 0x12 on Kung-Fu PRESS START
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
            companion.Speak(selector,force:(selector>=261 && selector<=273) || (selector>=291 && selector<=293));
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
            else if(!roundRecorded && !testing && partner>=0 && LovePlusMiniGameControllerState.Application.Created)
                LovePlusMiniGameControllerState.Application.RecordOutcome(0,failedEarly:true);
            closed=true;
            if(changed)
            {
                if(home) home.SetModeMuted(ScenarioAudioBus.BackgroundMusic,muted);
                if(canvas) canvas.enabled=true;
                if(!managedByWhiteTransition && Application.isMobilePlatform)
                {
                    LovePlusDemoBootstrap.RequestMobilePortraitOrientation();
                    Screen.autorotateToLandscapeLeft=prevAutoLeft;
                    Screen.autorotateToLandscapeRight=prevAutoRight;
                    Screen.autorotateToPortrait=prevAutoPortrait;
                    Screen.autorotateToPortraitUpsideDown=prevAutoPortraitDown;
                    Screen.orientation=(previous==ScreenOrientation.AutoRotation && prevAutoPortrait && !prevAutoLeft)
                        ? ScreenOrientation.Portrait
                        : previous;
                }
            }
            if(overlayCanvas){Destroy(overlayCanvas.gameObject); overlayCanvas=null; exitButton=pauseButton=null;}
            if(createdEventSystem){Destroy(createdEventSystem.gameObject); createdEventSystem=null;}
            if(ownsKeyFrameTex && keyFrameTex){Destroy(keyFrameTex); keyFrameTex=null; ownsKeyFrameTex=false;}
            keyFrameLoaded=false;
            companion?.Dispose();
            ReleaseKung(); art?.Dispose(); sound?.Dispose();
        }

        void ExitImmediate(){Close(); Destroy(gameObject);}
        void Exit()
        {
            if(closingWithTransition || closed) return;
            if(customExitHandler != null)
            {
                closingWithTransition = true;
                if(customExitHandler(ExitImmediate)) return;
                closingWithTransition = false;
            }
            ExitImmediate();
        }
        void OnDestroy()=>Close();
        void OnDisable(){ if(changed && !closed) ExitImmediate(); }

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
            float h=PortraitLayout?578f:240f;
            float w=PortraitLayout?300f:424f;
            scale=Mathf.Min(Screen.height/h,Screen.width/w);
            origin=new Vector2(Screen.width*.5f,(Screen.height-h*scale)*.5f);
        }

        TwinFlight.Pad pad;
        const int MousePointer=-1;
        int? stickOwner;

        void ReleaseControls()
        {
            stickOwner=null;
            activeStickCenter=stick;
            pad=default;
            buffered=default; takeBack=false;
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
            if(IsPointerOverUgui(id)) return;
            var point=ScreenToPadUi(pos);
            GetTopLeftHudRects240(out var hudExit, out var hudPause);
            if(ShowOverlayButtons && (hudExit.Contains(point) || (ShowPauseOverlayButton && hudPause.Contains(point))))
                return;
            if(ShowPartnerPip && companion?.Ready==true && (GetPartnerPipRect240().Contains(point) ||
                ((companion?.Chat?.Asking==true || (!kung && game!=null && game.LoanTime>0) || (kung && CanTakeBack)) && GetPartnerPipZone240().Contains(point))))
                return;

            GetPadRects(out var rLeft, out var rRight, out var rUp, out var rDown, out var rA, out var rB, out var dCenter);
            if(rB.Contains(point)) { pad.Shoot=true; return; }
            if(rA.Contains(point)) { pad.Bomb=true; return; }

            bool hitCardinal = rLeft.Contains(point) || rRight.Contains(point) || rUp.Contains(point) || rDown.Contains(point);
            float dZoneRadius = PortraitLayout ? 66f : 48f;
            if(!stickOwner.HasValue && began && (hitCardinal || (point-dCenter).sqrMagnitude < dZoneRadius*dZoneRadius))
            {
                stickOwner=id;
                activeStickCenter=dCenter;
            }
            if(stickOwner==id)
            {
                if(rLeft.Contains(point) && !rUp.Contains(point) && !rDown.Contains(point)) { pad.X=-1f; pad.Y=0f; return; }
                if(rRight.Contains(point) && !rUp.Contains(point) && !rDown.Contains(point)) { pad.X=1f; pad.Y=0f; return; }
                if(rUp.Contains(point) && !rLeft.Contains(point) && !rRight.Contains(point)) { pad.X=0f; pad.Y=-1f; return; }
                if(rDown.Contains(point) && !rLeft.Contains(point) && !rRight.Contains(point)) { pad.X=0f; pad.Y=1f; return; }
                var delta=point-dCenter;
                float norm=PortraitLayout ? 24f : 16f;
                var v=delta.magnitude<3f ? Vector2.zero : Vector2.ClampMagnitude(delta/norm,1f);
                if(kung && v.sqrMagnitude>.20f)
                {
                    // Widen diagonal jump cones (↖ / ↗) on touch screens so forward/back jumps trigger reliably
                    float ang=Mathf.Atan2(v.x,-v.y)*Mathf.Rad2Deg;
                    if(Mathf.Abs(Mathf.Abs(ang)-45f)<22f)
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
            if(closed || picking || closingWithTransition) return;
            UpdateOverlayUi();
            if(Screen.width!=lastScreenW || Screen.height!=lastScreenH)
            {
                lastScreenW=Screen.width; lastScreenH=Screen.height;
                if(!suppressEntryFade && !managedByWhiteTransition) transitionFade=1f;
            }
            if(Screen.width>=Screen.height || !Application.isMobilePlatform) suppressEntryFade=false;
            if(managedByWhiteTransition) transitionFade=0f;
            else if(transitionFade>0f) transitionFade=Mathf.Max(0f,transitionFade-Mathf.Min(Time.unscaledDeltaTime,.033f)/.22f);
            if(Input.GetKeyDown(KeyCode.Escape))
            {
                if(testing && PortraitIntro) ResetTest(); else if(!InRound || Over) Exit(); else Pause(!paused);
                return;
            }
            if(art==null) return;
            if(Over && ranking && rank>0)
            {
                if(Input.GetKeyDown(KeyCode.LeftArrow)) { initialCursorSlot=(initialCursorSlot+2)%3; ResetPostGameRankingIdleTimer(); }
                if(Input.GetKeyDown(KeyCode.RightArrow)) { initialCursorSlot=(initialCursorSlot+1)%3; ResetPostGameRankingIdleTimer(); }
                if(Input.GetKeyDown(KeyCode.UpArrow)) { CycleInitial(initialCursorSlot,-1); ResetPostGameRankingIdleTimer(); }
                if(Input.GetKeyDown(KeyCode.DownArrow)) { CycleInitial(initialCursorSlot,1); ResetPostGameRankingIdleTimer(); }
            }
            if(Input.GetKeyDown(KeyCode.Return) && !InRound && error==null){ Next(); return; }
            companion?.UpdateFrame();
            if(kung) AdvanceKungVisualClock();
            else AdvanceTwinVisualClock();
            if(!InRound || paused || Over || (Vertical && companion?.Ready==false))
            {
                if(!kung && InRound && paused && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.Space)))
                    Pause(false);
                if(!kung && Over && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.X)))
                {
                    if(!ranking && twinOverTick60>=72f)
                    {
                        ranking=true;
                        twinOverTick60=Mathf.Max(twinOverTick60,188f);
                    }
                    else if(ranking && twinOverTick60>=194f)
                    {
                        FinishPostGameRanking();
                    }
                }
                else if(kung && Over && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.X)))
                {
                    if(!ranking)
                    {
                        ranking=true;
                        kungOverHold30=Mathf.Max(kungOverHold30,80f);
                    }
                    else if(kungOverHold30>=85f)
                    {
                        FinishPostGameRanking();
                    }
                }
                return;
            }
            if(Vertical && companion?.State?.Unplugged==true)
            {
                int dtTicks = Mathf.Max(1, Mathf.RoundToInt(Mathf.Min(0.05f, Time.unscaledDeltaTime) * 60f));
                if(Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.Space) ||
                   Input.GetKeyDown(KeyCode.X) || companion.State.StepUnplugExit(dtTicks))
                {
                    CompleteUnpluggedRoundAndExit();
                }
                return;
            }

            if(!kung && game!=null && game.LoanTime>0)
            {
                if(Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.DownArrow))
                    twinLoanCursor=1-twinLoanCursor;
                if(Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.Space))
                    GivePlane(twinLoanCursor==0);
                else if(Input.GetKeyDown(KeyCode.X))
                    GivePlane(false);
            }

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
                if(Over)
                {
                    // Phase.Won already performed the 16-tile spiral wipe during Stage 5 Phase.Clear (FUN_00537e18 case 2->5)
                    twinOverTick60 = game.State == TwinFlight.Phase.Won ? 64f : 0f;
                    twinGameOverJinglePlayed = game.State == TwinFlight.Phase.Won;
                    twinRankingBgmPlayed = false;
                    Record();
                    break;
                }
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
                StartPartnerSessionIfNeeded();
                return;
            }
            page++;
            if(page == TitlePageIndex) sound.Track(1);
            else if(page > TitlePageIndex) StartRound();
        }
    }
}
