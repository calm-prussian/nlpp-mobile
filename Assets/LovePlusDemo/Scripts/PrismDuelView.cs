using System.Collections.Generic;
using System.IO;
using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Experiments
{
    public sealed partial class PrismDuelView
    {
        internal PrismAudio Sound;
        internal Bee.ArcadeCompanion Companion;
        ScenarioGameState saveState;
        Action onSaveMutated;
        int activeHeroine;
        int partner = -1;
        int personality;
        bool testing, forceSecrets;
        int testStartStage = 1;
        uint unlockFlags;
        bool allStagesChain3 = true, anyWaveChain8, shioriQualified, pastelQualified, shioriDefeated, pastelDefeated;
        int stageClearBonusAwarded;
        bool stageBonusApplied;

        internal bool PartnerMode => partner >= 0;
        internal bool Testing => testing;

        int resultCue;
        PrismDuel player, rival;
        double accumulator, clock, lastTick;
        const double Step = 1.0 / PrismDuel.TickRate;
        int stage = 1;
        bool courseB, fifthBonus, started;
        const float Cell = 32, Top = 44, BoardWidth = Cell * PrismDuel.Width;
        static Vector2 Center(float left, int x, int y) =>
            new Vector2(left + 105 + (x+.5f)*Cell - BoardWidth/2, Top + (PrismDuel.VisibleHeight-y-.5f)*Cell);

        const float Flight = .52f, Burst = .36f;
        struct Shot
        {
            internal Vector2 from, to;
            internal double start;
            internal int count;
            internal Color color;
        }
        struct ChainPopup
        {
            internal bool mine;
            internal int chain;
            internal double start;
        }
        struct CutInEffect
        {
            internal bool mine;
            internal int chara;
            internal int chain;
            internal double start;
        }
        struct MiracleSpark
        {
            internal Vector2 pos;
            internal double start;
            internal bool prank;
        }
        readonly List<Shot> shots = new List<Shot>();
        readonly List<ChainPopup> chainPopups = new List<ChainPopup>();
        readonly List<CutInEffect> cutIns = new List<CutInEffect>();
        readonly List<MiracleSpark> miracleSparks = new List<MiracleSpark>();
        bool paused;
        int speedPercent=100;
        bool downHeld;
        bool cancelAttacks;
        static readonly Color[] Colors = {
            new Color(.45f,.51f,.6f), new Color(.12f,.17f,.24f),
            new Color(1,.35f,.42f), new Color(.19f,.8f,.92f),
            new Color(1,.78f,.18f), new Color(.26f,.84f,.50f)
        };

        Action repaint;
        Action<Vector2> resize;
        Func<double> editorTime;
        Func<bool> editorFocused;
        double Now => editorTime!=null ? editorTime() : Time.realtimeSinceStartupAsDouble;
        void Repaint() => repaint?.Invoke();

        static void Fill(Rect r,Color tint)
        {
            if(Event.current.type!=EventType.Repaint) return;
            var old=GUI.color;
            GUI.color=tint;
            GUI.DrawTexture(r,Texture2D.whiteTexture);
            GUI.color=old;
        }

        static void Release(Texture2D texture)
        {
            if(!texture) return;
            if(Application.isPlaying) UnityEngine.Object.Destroy(texture);
            else UnityEngine.Object.DestroyImmediate(texture);
        }

        enum Page { TestSetup, Instructions, Orientation, Title, Character, Pattern, Route, Duel }
        Page page;
        int cursor, hero, pattern;
        int secretOverride = -1; // -1 none, 9 Shiori (L on slot 0), 10 Pastel (R on slot 2)
        double remaining, menuTick, ringStart, titleStart;
        bool extra;
        static readonly string[] Names = { "爱花","凛子","宁宁","莎朗","咪咪","喵咪","迪克西","露琪亚","阿蜜","藤崎诗织","帕斯特尔" };
        static readonly int[] Faces = {17,20,23,26,29,32,35,38,41,44,47};
        static readonly int[] Labels = {138,143,140,145,139,141,137,144,147,146,142};
        static readonly int[] BaseRoster = {3,-1,7,4,0,5,8,6};
        static readonly int[] Extras = {1,-1,2,4,0,5,9,10};
        readonly int[] currentRoster = {3,-1,7,4,0,5,8,6};

        internal void ConfigureContext(ScenarioGameState state, int activeGirl, int partnerGirl,
            int partnerPersonality, string defaultInitials, bool testMode, Action onMutated)
        {
            saveState = state;
            activeHeroine = activeGirl >= 0 && activeGirl <= 2 ? activeGirl : 0;
            partner = partnerGirl;
            personality = Mathf.Clamp(partnerPersonality, 0, 4);
            testing = testMode;
            onSaveMutated = onMutated;
            fifthBonus = activeHeroine == 1; // FUN_00524260: Rinko gives Stage 5 CPU +1 level
            var norm = LovePlusLoverMiniGameRecords.NormalizeInitials(defaultInitials);
            entryInitials[0] = norm[0]; entryInitials[1] = norm[1]; entryInitials[2] = norm[2];
            RefreshRosterAndUnlocks();
        }

        void RefreshRosterAndUnlocks()
        {
            Array.Copy(BaseRoster, currentRoster, BaseRoster.Length);
            currentRoster[4] = activeHeroine;
            if (PartnerMode) currentRoster[1] = activeHeroine; // Random slot disabled in Partner VS (FUN_00517fdc)
            if (saveState != null)
                unlockFlags = new LovePlusLoverMiniGameRecords(saveState).PazzleUnlockFlags;
        }

        internal bool ShioriSelectable => forceSecrets || testing || editorTime != null ||
            (unlockFlags & LovePlusLoverMiniGameRecords.PazzleFlagShioriUnlocked) != 0;
        internal bool PastelSelectable => forceSecrets || testing || editorTime != null ||
            (unlockFlags & LovePlusLoverMiniGameRecords.PazzleFlagPastelUnlocked) != 0;
        bool HardPreviouslyCleared => forceSecrets ||
            (unlockFlags & LovePlusLoverMiniGameRecords.PazzleFlagHardCleared) != 0;

        // FUN_00518820: Course 0 (初級) = [3,5,4,girl,8]; Course 1 (上級) = [7,5,4,girl,6,9,10]
        int StageOpponent(int stg, bool hard)
        {
            if (PartnerMode) return partner;
            int idx = Mathf.Clamp(stg, 1, 7) - 1;
            if (!hard)
            {
                int[] easy = { 3, 5, 4, activeHeroine, 8, 9, 10 };
                return easy[idx];
            }
            int[] adv = { 7, 5, 4, activeHeroine, 6, 9, 10 };
            return adv[idx];
        }

        int Opponent => StageOpponent(stage, courseB);
        int[] Choices => extra ? Extras : currentRoster;
        int PreviewHero
        {
            get
            {
                if (secretOverride == 9 || secretOverride == 10) return secretOverride;
                int c = Choices[cursor];
                return c >= 0 ? c : (int)(Now * 8) % 9;
            }
        }

        internal static bool QualifiesForShiori(bool hard, bool hardClearedBefore, bool allChain3, bool anyChain8) =>
            hard && hardClearedBefore && (anyChain8 || allChain3);

        internal static bool QualifiesForPastel(bool vsShioriWon, int stage6MaxChain) =>
            vsShioriWon && stage6MaxChain >= 7;

        void Enter(Page next)
        {
            // FUN_00518540: Partner VS skips Route selection and enters Duel directly after Pattern
            if (next == Page.Route && PartnerMode) next = Page.Duel;
            page = next;
            if (next != Page.Character) secretOverride = -1;
            if (next == Page.Title) Sound?.Music("BGM2_014");
            else if (next == Page.Character) Sound?.Music("BGM2_015");
            else if (next < Page.Title) Sound?.Music(null);
            if (next != Page.Duel) remaining = 30;
            menuTick = Now;
            if (next == Page.Title) titleStart = menuTick;
            if (next == Page.Orientation) ringStart = menuTick;
            if (page == Page.Duel)
            {
                resize?.Invoke(new Vector2(660, 704));
                stage = testing ? Mathf.Clamp(testStartStage, 1, courseB ? 7 : 5) : 1;
                allStagesChain3 = true;
                anyWaveChain8 = false;
                shioriQualified = false;
                pastelQualified = false;
                shioriDefeated = false;
                pastelDefeated = false;
                StartRound();
            }
            else
            {
                paused = true;
                resize?.Invoke(new Vector2(480, 320));
            }
            Repaint();
        }

        void Confirm()
        {
            Sound?.Cue(5);
            if (page == Page.Character)
            {
                if (!extra && cursor == 0 && (Input.GetKey(KeyCode.L) || Input.GetKey(KeyCode.LeftShift)) && ShioriSelectable)
                    secretOverride = 9;
                else if (!extra && cursor == 2 && (Input.GetKey(KeyCode.R) || Input.GetKey(KeyCode.RightShift)) && PastelSelectable)
                    secretOverride = 10;
                hero = PreviewHero;
            }
            if (page < Page.Duel) Enter(page + 1);
            if (page == Page.Duel) BeginOpening(true);
        }

        void Tile(int key, int size, float down = 0f)
        {
            if (Event.current.type!=EventType.Repaint || !art.TryGetValue(key,out var tex)) return;
            GUI.DrawTextureWithTexCoords(new Rect(0,0,400,240),tex,
                new Rect(0,1+(down-240f)/size,400f/size,240f/size));
        }

        Color32[] ringSource, ringFrame;
        int ringTick=-1;

        static void RenderBand(Color32[] source, Color32[] frame, double radians)
        {
            float c=(float)System.Math.Cos(radians), s=(float)System.Math.Sin(radians);
            for (int y=59;y<=196;y++)
            for (int x=59;x<=196;x++)
            {
                float dx=x-127.5f, dy=y-127.5f;
                float radius2=dx*dx+dy*dy;
                if (radius2<54*54 || radius2>=69*69) continue;
                float u=127.5f+c*dx-s*dy, v=127.5f+s*dx+c*dy;
                int index=(int)v*256+(int)u;
                float tx=u-(int)u, ty=v-(int)v;
                frame[y*256+x]=Color32.Lerp(
                    Color32.Lerp(source[index],source[index+1],tx),
                    Color32.Lerp(source[index+256],source[index+257],tx),ty);
            }
        }

        void DrawRing()
        {
            if (Event.current.type!=EventType.Repaint || !art.TryGetValue(94004,out var tex)) return;
            int tick=(int)((Now-ringStart)*60)%300;
            if (ringSource!=null && tick!=ringTick)
            {
                RenderBand(ringSource,ringFrame,tick*System.Math.PI/150);
                tex.SetPixels32(ringFrame);
                tex.Apply(false,false);
                ringTick=tick;
            }
            Sprite(94004,new Rect(72,-8,256,256),0,0,256,256);
        }

        void Intro()
        {
            if (page==Page.Instructions)
            {
                Sprite(116000,new Rect(0,0,320,240),96,8,320,240);
                return;
            }
            if (page==Page.Orientation)
            {
                float down=(float)((Now-ringStart)*16 % 64);
                Tile(94000,64,down);
                DrawRing();
                Sprite(94003,new Rect(168,77,64,96),32,16,64,96);
                Sprite(94006,new Rect(70,13,262,24),128,5,262,24);
                Sprite(94005,new Rect(82,196,241,45),10,2,241,45);
                return;
            }
            DrawTitle((float)(Now-titleStart));
        }

        static Rect Zoom(Rect target, float scale)
        {
            var size=target.size*scale;
            return new Rect(target.center-size*.5f,size);
        }

        void TitleBall(int id, float x, float y, float age)
        {
            if (age<0) return;
            float progress=Mathf.Clamp01(age/.125f);
            float drop=Mathf.Lerp(-66,y,1-(1-progress)*(1-progress));
            if (age>.125f && age<.225f)
                drop-=3*Mathf.Sin((age-.125f)*Mathf.PI/.1f);
            Sprite(id,new Rect(x,drop,64,64),0,0,64,64);
        }

        void DrawTitle(float t)
        {
            Tile(124002,64);
            if (t>.99f)
            {
                float age=t-.99f;
                float scale=age<.13f ? Mathf.Lerp(.05f,1.23f,age/.13f)
                    : Mathf.Lerp(1.23f,1,(age-.13f)/.13f);
                Sprite(124010,Zoom(new Rect(27,19,128,128),scale),0,0,128,128);
            }
            if (t>.56f)
            {
                float age=t-.56f;
                float scale=age<.13f ? Mathf.Lerp(0,1.55f,age/.13f)
                    : Mathf.Lerp(1.55f,1,(age-.13f)/.12f);
                Sprite(124011,Zoom(new Rect(140,48,116,83),scale),46,4,166,119);
            }
            TitleBall(124007,124,9,t-.045f);
            TitleBall(124006,183,6,t-.115f);
            TitleBall(124008,231,22,t-.205f);
            TitleBall(124005,274,59,t-.275f);
            if (t>.65f)
            {
                float age=t-.65f;
                float y=age<.11f ? Mathf.Lerp(240,102,age/.11f)
                    : Mathf.Lerp(102,114,(age-.11f)/.1f);
                Sprite(124009,new Rect(64,y,277,84),118,22,277,84);
            }
            if (t>=1.2f) Sprite(124003,new Rect(143,216,256,32),0,0,256,32);
            if (t>=2)
            {
                var tint=GUI.color;
                try
                {
                    GUI.color=new Color(1,1,1,.54f+.46f*Mathf.Cos((t-2)*Mathf.PI*2));
                    Sprite(124004,new Rect(72,194,256,32),0,0,256,32);
                }
                finally { GUI.color=tint; }
            }
            if (t<1) Fill(new Rect(0,0,400,240),new Color(1,1,1,1-t));
        }

        void Side(int id,bool right,bool silhouette=false)
        {
            float cx=right ? 334 : 66;
            var clip=new Rect(right ? 261 : 0,0,139,219);
            GUI.BeginGroup(clip);
            float local=cx-clip.x;
            Sprite(right ? 119117 : 119116,new Rect(local-128,15,256,256),0,0,256,256);
            int portraitKey = (silhouette && art.ContainsKey(121000 + id)) ? 121000 + id : 120000 + id;
            if (Event.current.type==EventType.Repaint && art.TryGetValue(portraitKey,out var tex))
                GUI.DrawTextureWithTexCoords(new Rect(local-128+(right ? -15 : 15),-8,256,256),tex,
                    right ? new Rect(1,0,-1,1) : new Rect(0,0,1,1));
            int strip=right ? 119148 : 119136;
            Sprite(strip,new Rect(right ? 52 : -76,153,164,32),right ? 70 : 21,30,164,32);
            Sprite(strip,new Rect(right ? 2 : -78,186,214,32),21,64,214,32);
            Sprite(right ? 119162 : 119160,new Rect(right ? 35 : -22,152,128,32),0,0,128,32);
            Sprite(119000+Labels[id]+(right ? 12 : 0),new Rect(right ? 13 : 0,185,128,32),0,0,128,32);
            GUI.EndGroup();
        }

        void Countdown()
        {
            int seconds=Mathf.Clamp(Mathf.CeilToInt((float)remaining),0,30);
            if (Event.current.type==EventType.Repaint && art.TryGetValue(119125,out var timer))
                GUI.DrawTextureWithTexCoords(new Rect(136,-44,128,128),timer,new Rect(1,1,-1,-1));
            if (seconds>=10) Sprite(119126+seconds/10,new Rect(168,-12,32,64),0,0,32,64);
            Sprite(119126+seconds%10,new Rect(seconds>=10 ? 200 : 184,-12,32,64),0,0,32,64);
        }

        static bool Hit(Rect rect) => GUI.Button(rect,GUIContent.none,GUIStyle.none);

        void CharacterGrid(int dx,int dy)
        {
            if (dx!=0 || dy!=0) secretOverride=-1;
            if (dx!=0) cursor=(cursor+dx+8)%8;
            if (dy!=0)
            {
                if (cursor<3) cursor=dy>0 ? cursor+3 : 6+cursor/2;
                else if (cursor<6) cursor=dy<0 ? cursor-3 : 6+(cursor-3)/2;
                else cursor=(dy<0 ? 3 : 0)+(cursor-6)*2;
            }
            bool lockedPreview = (secretOverride == 9 && !ShioriSelectable) || (secretOverride == 10 && !PastelSelectable);
            Side(PreviewHero,false,lockedPreview);
            Side(PartnerMode ? partner : 3, true);
            Countdown();
            for (int i=0;i<8;i++)
            {
                int x=i<6 ? 125+i%3*50 : 150+(i-6)*50;
                int y=68+i/3*50;
                int id=Choices[i];
                Sprite(119000+(id<0 ? 54 : Faces[id]),new Rect(x,y,50,50),7,7,50,50);
                if (Hit(new Rect(x,y,50,50)))
                {
                    secretOverride=-1;
                    if (cursor==i) { Confirm(); return; }
                    cursor=i;
                }
            }
            int px=cursor<6 ? 125+cursor%3*50 : 150+(cursor-6)*50;
            int py=68+cursor/3*50;
            for (int i=0;i<4;i++)
                Sprite(119062+i,new Rect(px-6+(i%2)*30,py-6+(i/2)*30,32,32),0,0,32,32);
        }

        void Patterns(int dx)
        {
            Side(hero,false);
            Sprite(119015,new Rect(243,24,153,39),52,13,153,39);
            Sprite(119002,new Rect(256,74,128,128),0,0,128,128);
            Sprite(119003+pattern,new Rect(256,74,128,128),0,0,128,128);
            Sprite(119000,new Rect(225,105,32,64),0,0,32,64);
            Sprite(119001,new Rect(372,105,32,64),0,0,32,64);
            if (Hit(new Rect(206,75,55,131))) dx=-1;
            if (Hit(new Rect(370,75,30,131))) dx=1;
            pattern=(pattern+dx+12)%12;
            Countdown();
        }

        static readonly int[,] RouteFaces={{88,90,89,86,85},{84,82,81,79,78}};
        void RouteMap(int dx,bool interactive=true)
        {
            if (dx!=0) courseB=dx>0;
            for (int i=0;i<2;i++)
            {
                bool selected=courseB==(i==1);
                int x=i*248;
                float z=selected?1f:.88f;
                Sprite(119070+i,new Rect(x,0,149,37),54,14,149,37);
                Sprite(119076+i,new Rect(x+4,40,144,178),56,75,144,178);
                for (int j=0;j<5;j++)
                {
                    float cx=x+(j%2==0 ? 41 : 108);
                    float cy=186-29*j;
                    float size=64*z;
                    Sprite(119000+RouteFaces[i,j],new Rect(cx-size/2,cy-size/2,size,size),0,0,64,64);
                }
                Sprite(119072+i*2+(selected?0:1),new Rect(151+i*34,92,64,64),0,0,64,64);
                if (interactive && Hit(new Rect(i*200,0,200,218))) courseB=i==1;
            }
            Countdown();
        }

        void SelectionFooter()
        {
            Fill(new Rect(0,219,400,21),new Color(.55f,.87f,.12f));
            Sprite(119123,new Rect(80,212,64,32),0,0,64,32);
            Sprite(119122,new Rect(257,212,64,32),0,0,64,32);
        }

        void ApplyStage()
        {
            player.SetStage(stage, courseB, fifthBonus);
            if (PartnerMode)
            {
                rival.SetStage(1, true, false);
                rival.SetLevel(PrismDuel.PartnerLevel(partner));
                rival.SetIncoming(pattern);
                player.SetCpuIncoming(partner, personality);
            }
            else
            {
                rival.SetStage(stage, courseB, fifthBonus);
                rival.SetIncoming(pattern);
                player.SetCpuIncoming(Opponent, Opponent <= 2 ? personality : 0);
            }
        }

        int carriedScore;
        int PlayerTotal => PrismDuel.Rules.Total(carriedScore, PrismDuel.Rules.Total(player?.Score ?? 0, stageClearBonusAwarded));
        const double ResultDelay=3.5;

        bool dangerWarned;
        int armedMiracle1Timer;

        void StartRound(bool advance=false)
        {
            carriedScore = advance ? PlayerTotal : 0;
            stageClearBonusAwarded = 0;
            stageBonusApplied = false;
            dangerWarned = false;
            armedMiracle1Timer = PartnerMode ? 900 : 0;
            int seed = System.Environment.TickCount;
            player = new PrismDuel(seed, cancelAttacks) { AnimateClears=true };
            rival = new PrismDuel(seed, cancelAttacks) { AnimateClears=true };
            ApplyStage();
            openingTime=OpeningEnd;
            started = false;
            shots.Clear();
            chainPopups.Clear();
            cutIns.Clear();
            miracleSparks.Clear();
            resultAge=0;
            resultCue=0;
            Sound?.Music(null);
            recorded=false; place=-1;
            accumulator = clock = leftUntil = rightUntil = 0;
            player.AttackReceived += () => React(true,2,.68);
            rival.AttackReceived += () => React(false,2,.68);
            player.AttackSent += (x,y,n) => Launch(true, x, y, n);
            rival.AttackSent += (x,y,n) => Launch(false, x, y, n);
            paused = true;
        }

        bool Finished => player != null && rival != null && (player.Lost || rival.Lost);
        public void LostFocus() { downHeld=false; if (player!=null) player.SoftDrop=false; if (!Opening && (page!=Page.Duel || !Finished)) paused=true; }

        const float OpeningEnd = 4.2f;
        float openingTime = OpeningEnd;
        bool Opening => openingTime < OpeningEnd;
        Texture2D wipeTile;

        void BeginOpening(bool fromRoute)
        {
            openingTime = fromRoute ? 0 : .44f;
            Toggle();
        }

        void Wipe(float width, float height)
        {
            if (Event.current.type != EventType.Repaint || openingTime >= .82f) return;
            if (!wipeTile)
            {
                wipeTile = new Texture2D(16,16,TextureFormat.RGBA32,false) {
                    hideFlags=HideFlags.HideAndDontSave, wrapMode=TextureWrapMode.Repeat };
                for (int y=0;y<16;y++)
                for (int x=0;x<16;x++)
                    wipeTile.SetPixel(x,y,Mathf.Abs(x-7.5f)+Mathf.Abs(y-7.5f)<8
                        ? new Color(.08f,.52f,.88f) : new Color(.11f,.59f,.93f));
                wipeTile.Apply(false,true);
            }
            float amount = Mathf.Clamp01(openingTime/.32f)-Mathf.Clamp01((openingTime-.53f)/.29f);
            float w = width*amount;
            for (int i=0;i<8;i++)
            {
                bool left = (i%2==0) == (openingTime<.44f);
                GUI.DrawTextureWithTexCoords(new Rect(left?0:width-w,i*height/8,w,height/8+1),
                    wipeTile,new Rect(0,0,w/(height/24),3));
            }
        }

        void BannerArt(int id,float x,float y,float w,float h)
        {
            Sprite(115000+id,new Rect(x-w/2,y-h/2,w,h),0,0,w/1.5f,h/1.5f);
        }

        void DrawOpening(float t)
        {
            float outwards=Mathf.SmoothStep(0,280,(t-1.94f)/.29f);
            if (t<2.23f)
            {
                for (int i=0;i<2;i++)
                {
                    bool right=i==1;
                    GUI.BeginGroup(new Rect(right?430:0,0,226,480));
                    if (Event.current.type==EventType.Repaint && art.TryGetValue(125000+(right?Opponent:hero),out var tex))
                        GUI.DrawTextureWithTexCoords(new Rect(-79+(right?outwards:-outwards),40,384,384),
                            tex,right?new Rect(1,0,-1,1):new Rect(0,0,1,1));
                    GUI.EndGroup();
                }
            }
            if (t>=2.02f && t<2.67f && !DrawLayout(25,stage-1,(t-2.02f)*80/.65f,328,230,1.6f))
            {
                float x=328+Mathf.SmoothStep(480,0,(t-2.02f)/.21f)-Mathf.SmoothStep(0,530,(t-2.44f)/.23f);
                for (int i=2;i>0;i--) BannerArt(106,x+56*i,259+9*i,96,96);
                BannerArt(97,x,242,192,192);
                BannerArt(98,x,171,192,96);
                BannerArt(98+stage,x,253,48,96);
            }
            if (t>=2.56f && t<OpeningEnd && !DrawLayout(19,0,(t-2.56f)*ResourceHz,328,230,1.6f) && t<3.95f)
            {
                float x=328+Mathf.SmoothStep(490,0,(t-2.56f)/.21f);
                float radius=110+Mathf.SmoothStep(0,360,(t-3.53f)/.42f);
                for (int i=0;i<8;i++)
                {
                    float a=i*Mathf.PI/4+3*(t-2.56f);
                    BannerArt(79,x+Mathf.Cos(a)*radius,230+Mathf.Sin(a)*radius,96,96);
                }
                if (t<3.53f)
                {
                    BannerArt(78,x,230,192,192);
                    BannerArt(77,x,230,192,48);
                }
                else if (t<3.88f) BannerArt(81,x,230,192,96);
            }
        }

        void Toggle()
        {
            paused = !paused;
            Sound?.Pause(paused);
            Companion?.SetPaused(paused);
            if (paused && PartnerMode && Companion?.State != null)
                Companion.Speak(Companion.State.PauseQuitPrompt(), force: true);
            started = true;
            lastTick = Now;
        }

        void EvaluateStageProgressionOnFinish()
        {
            if (stageBonusApplied || player == null || rival == null) return;
            stageBonusApplied = true;
            if (!PartnerMode && !player.Lost && rival.Lost)
            {
                stageClearBonusAwarded = PrismDuel.Rules.StageClearBonus(player.StageTicks, player.MaxChain, rival.Pending);
                if (stage <= 5)
                {
                    if (player.MaxChain < 3) allStagesChain3 = false;
                    if (player.MaxChain >= 8) anyWaveChain8 = true;
                    if (stage == 5)
                        shioriQualified = forceSecrets || QualifiesForShiori(courseB, HardPreviouslyCleared, allStagesChain3, anyWaveChain8);
                }
                else if (stage == 6)
                {
                    shioriDefeated = true;
                    pastelQualified = forceSecrets || QualifiesForPastel(true, player.MaxChain);
                }
                else if (stage == 7)
                {
                    pastelDefeated = true;
                }
            }
            if (PartnerMode && Companion != null)
                Companion.FinishMatch(!player.Lost && rival.Lost, false);
        }

        internal void TriggerPartnerMiracle(int slot, bool forcePrank = false)
        {
            if (!PartnerMode || Companion?.State == null || Finished) return;
            int chant = Companion.State.TryStartMiracle(slot, forcePrank);
            if (chant > 0) Companion.Speak(chant, force: true);
        }

        void ResolvePartnerMiracle(int slot, bool isPrank)
        {
            if (player == null || rival == null || Companion?.State == null) return;
            var st = Companion.State;
            Sound?.Cue(isPrank ? 22 : 21);
            if (!isPrank)
            {
                switch (slot)
                {
                    case 0:
                        rival.Pending = Math.Min(255, rival.Pending + 40);
                        for (int i = 0; i < 6; i++)
                            miracleSparks.Add(new MiracleSpark { pos = Center(430, i, PrismDuel.VisibleHeight - 2), start = clock + i * .03, prank = false });
                        st.NoteMiracleTitle("奇迹支援：向对手投放 40 颗干扰球！");
                        break;
                    case 1:
                        var changed = new List<(int x, int y)>();
                        rival.ConvertAllToDormant(changed);
                        foreach (var c in changed)
                            if (c.y < PrismDuel.VisibleHeight)
                                miracleSparks.Add(new MiracleSpark { pos = Center(430, c.x, c.y), start = clock + (c.x + c.y) * .012, prank = false });
                        st.NoteMiracleTitle("奇迹支援：对手全盘变为小玉！");
                        break;
                    default:
                        player.CancelIncoming();
                        for (int i = 0; i < 6; i++)
                            miracleSparks.Add(new MiracleSpark { pos = Center(0, i, PrismDuel.VisibleHeight - 1), start = clock + i * .025, prank = false });
                        st.NoteMiracleTitle("奇迹支援：消除全部待落干扰球！");
                        break;
                }
                return;
            }

            int prank = (slot >= 3 && slot <= 6) ? (slot - 3) : st.NextRandom(4);
            switch (prank)
            {
                case 0:
                    rival.CancelIncoming();
                    for (int i = 0; i < 6; i++)
                        miracleSparks.Add(new MiracleSpark { pos = Center(430, i, PrismDuel.VisibleHeight - 1), start = clock + i * .025, prank = true });
                    st.NoteMiracleTitle("赌气恶作剧：清除了她自己的干扰球！");
                    break;
                case 1:
                    st.TriggerUnplug();
                    Sound?.Music(null);
                    break;
                case 2:
                    st.TriggerBlackout();
                    break;
                default:
                    rival.SetLevel(15);
                    for (int i = 0; i < 6; i++)
                        miracleSparks.Add(new MiracleSpark { pos = Center(430, i, 6), start = clock + i * .03, prank = true });
                    st.TriggerEnrage(600, "赌气认真模式：女友 AI 升至最高！");
                    break;
            }
        }

        public void Tick()
        {
            double now = Now;
            if (page != Page.Duel)
            {
                double dt = now-menuTick;
                menuTick = now;
                if (art.Count==0 || (editorFocused!=null && !editorFocused()) || page<Page.Orientation) return;
                if (page>=Page.Character)
                {
                    remaining-=2*System.Math.Min(dt,.25);
                    if (remaining<=0) Confirm();
                }
                Repaint();
                return;
            }
            if (paused) return;
            if (PartnerMode && Companion?.State?.Unplugged == true) return;
            if (Opening)
            {
                if ((editorFocused!=null && !editorFocused())) { lastTick=now; return; }
                float previous=openingTime;
                openingTime=Mathf.Min(OpeningEnd,openingTime+(float)(now-lastTick));
                if(previous<2.56f && openingTime>=2.56f) Sound?.Cue(6);
                if(previous<3.46f && openingTime>=3.46f) Sound?.Cue(8);
                if(!Opening) Sound?.Stage(Opponent);
                lastTick=Now;
                Repaint();
                return;
            }
            double wallDelta=System.Math.Min(.25, now-lastTick);
            double delta=wallDelta*speedPercent/100.0;
            if (!Finished) accumulator+=delta;
            clock+=delta;
            lastTick = now;
            if (shots.Count > 0 || chainPopups.Count > 0 || cutIns.Count > 0 || miracleSparks.Count > 0)
            {
                for (int i = shots.Count - 1; i >= 0; i--)
                    if (clock - shots[i].start >= Flight + Burst) shots.RemoveAt(i);
                for (int i = chainPopups.Count - 1; i >= 0; i--)
                    if (clock - chainPopups[i].start >= .78) chainPopups.RemoveAt(i);
                for (int i = cutIns.Count - 1; i >= 0; i--)
                    if (clock - cutIns[i].start >= .88) cutIns.RemoveAt(i);
                for (int i = miracleSparks.Count - 1; i >= 0; i--)
                    if (clock - miracleSparks[i].start >= .55) miracleSparks.RemoveAt(i);
                Repaint();
            }
            if (Finished)
            {
                EvaluateStageProgressionOnFinish();
                int cue=resultAge<ResultDelay?1:resultAge<ResultDelay+9.45?2:resultAge<ResultDelay+15.5?3:4;
                if(cue!=resultCue)
                {
                    resultCue=cue;
                    if(cue==1) { Sound?.Music(null); Sound?.Cue(player.Lost?16:15); }
                    else if(cue==2) Sound?.Music(player.Lost?"BGM2_022":"BGM2_021");
                    else if(!CanAdvance && !PartnerMode) Sound?.Music(cue==3?"BGM_004":"BGM2_031");
                    lastTick=Now;
                }
                if(!CanAdvance && !recorded) RecordResult(cancelled: false);
                if(resultAge<ResultDelay+20)
                {
                    resultAge+=wallDelta;
                    Repaint();
                }
                return;
            }
            if (accumulator < Step) return;
            while (accumulator >= Step && !Finished)
            {
                accumulator -= Step;
                if (PartnerMode && Companion?.State != null)
                {
                    if (Companion.State.StepTimers(1, out int mSlot, out bool mPrank, out int mSpeech))
                    {
                        Companion.Speak(mSpeech, force: true);
                        ResolvePartnerMiracle(mSlot, mPrank);
                    }
                    if (Companion.State.Chanting || Companion.State.Unplugged) continue;
                    Companion.StepQuestion60Hz(true);
                }

                StepMobileRepeatTick();
                int pairs=player.Pairs, otherPairs=rival.Pairs;
                player.Tick(rival,false);
                rival.Think(player);
                if(player.Pairs!=pairs || rival.Pairs!=otherPairs) Sound?.Cue(10);
                ClearSound(player,true);
                ClearSound(rival,false);

                if (PartnerMode && Companion?.State != null)
                {
                    if (player.InDanger && !dangerWarned)
                    {
                        dangerWarned = true;
                        Companion.React(Companion.State.DangerWarning());
                        TriggerPartnerMiracle(0);
                    }
                    else if (!player.InDanger) dangerWarned = false;

                    if (player.Pending > 0 && player.TotalBalls() > 40)
                        TriggerPartnerMiracle(2);
                    else if (rival.Pending > 24 && Companion.State.Stress >= 20)
                        TriggerPartnerMiracle(3 + Companion.State.NextRandom(4), forcePrank: true);
                    else if (armedMiracle1Timer > 0 && --armedMiracle1Timer == 0 && Companion.State.NextRandom(2) == 0)
                        TriggerPartnerMiracle(1);
                }

                if (Finished) EvaluateStageProgressionOnFinish();
            }
            Repaint();
        }

        partial void StepMobileRepeatTick();

        void ClearSound(PrismDuel board,bool mine)
        {
            var wave=board.CurrentWave;
            if(wave==null || wave.Age!=PrismDuel.Wave.Contact) return;
            int chara = mine ? hero : Opponent;
            if(Sound!=null)
            {
                Sound.Cue(Math.Min(13,8+wave.Number));
                if(wave.Number>=2) Sound.Voice(mine,chara,Math.Min(7,wave.Number)+1);
            }
            if(wave.Number>=2)
            {
                chainPopups.RemoveAll(p => p.mine == mine);
                chainPopups.Add(new ChainPopup { mine = mine, chain = wave.Number, start = clock });
            }
            if(wave.Number>=3)
            {
                cutIns.RemoveAll(c => c.mine == mine);
                cutIns.Add(new CutInEffect { mine = mine, chara = chara, chain = wave.Number, start = clock });
            }
            if(!mine && PartnerMode && wave.Number>=5 && Companion?.State!=null)
                Companion.React(Companion.State.PazzleBigChain());
        }

        void React(bool left,int pose,double duration)
        {
            if(pose==2)
            {
                Sound?.Cue(23);
                Sound?.Voice(left,left?hero:Opponent,13);
            }
            if(left) { leftPose=pose; leftUntil=clock+duration; }
            else { rightPose=pose; rightUntil=clock+duration; }
        }

        void Launch(bool mine, int x, int y, int count)
        {
            React(mine,1,.85);
            Sound?.Voice(mine,mine?hero:Opponent,count>12?11:10);
            shots.Add(new Shot {
                from = Center(mine ? 0 : 430, x, Mathf.Min(y, PrismDuel.VisibleHeight - 1)),
                to = new Vector2(mine ? 535 : 105, Top + 18),
                start = clock, count = count,
                color = mine ? Colors[3] : Colors[2]
            });
            Repaint();
        }

        static Vector2 Arc(Shot shot, float t)
        {
            Vector2 point = Vector2.Lerp(shot.from, shot.to, t);
            point.y -= 4*t*(1-t)*Mathf.Min(115, (shot.from.y-50)*.48f);
            return point;
        }

        void DrawShots(float left)
        {
            if (Event.current.type != EventType.Repaint) return;
            Vector2 offset = new Vector2(left,0);
            foreach (var shot in shots)
            {
                float age = (float)(clock-shot.start);
                float t = Mathf.Clamp01(age/Flight);
                Vector2 head = offset + Arc(shot,t);
                if (age < Flight)
                {
                    Vector2 tail = offset + Arc(shot, Mathf.Max(0,t-.45f));
                    for (int i = 1; i <= 20; i++)
                    {
                        float f = i/20f;
                        Vector2 next = offset + Arc(shot,Mathf.Max(0,t-.45f*(1-f)));
                        Color tint = shot.color;
                        tint.a = f;

                        var matrix=GUI.matrix;
                        var segment=next-tail;
                        GUI.matrix=matrix*Matrix4x4.TRS(tail,Quaternion.Euler(0,0,Mathf.Atan2(segment.y,segment.x)*Mathf.Rad2Deg),Vector3.one);
                        Fill(new Rect(0,-2*f,segment.magnitude+1,1+4*f),tint);
                        GUI.matrix=matrix;
                        tail = next;
                    }

                    Fill(new Rect(head.x-7,head.y-7,14,14),shot.color);
                    Fill(new Rect(head.x-4,head.y-4,8,8),Color.white);
                }
                else
                {
                    float f = (age-Flight)/Burst;
                    Color tint = shot.color;
                    tint.a = 1-f;

                    for(int n=0;n<32;n++)
                    {
                        float a=n*Mathf.PI/16;
                        var p=head+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*(10+42*f);
                        Fill(new Rect(p.x-2,p.y-2,4,4),tint);
                    }
                    head.y -= 27*f;
                }
                var label = new Rect(head.x+12,head.y-11,52,22);
                Fill(label,new Color(.04f,.08f,.14f,.94f));
                Fill(new Rect(label.x,label.y,3,22),shot.color);
                Text(label,"+"+shot.count,Color.white);
            }

            // Miracle board sparkles (GameMain.l2rg 28 / 30 or star fallback)
            foreach (var sp in miracleSparks)
            {
                float age = (float)(clock - sp.start);
                if (age < 0f || age >= .55f) continue;
                float tick = age * ResourceHz;
                var pt = offset + sp.pos;
                if (!DrawLayout(sp.prank ? 30 : 28, 0, tick, pt.x, pt.y, 1.35f))
                {
                    float r = 5f + age * 26f;
                    var c = sp.prank ? new Color(1f, .35f, .55f, 1f - age / .55f) : new Color(.45f, 1f, .88f, 1f - age / .55f);
                    Fill(new Rect(pt.x - r, pt.y - 2f, r * 2f, 4f), c);
                    Fill(new Rect(pt.x - 2f, pt.y - r, 4f, r * 2f), c);
                }
            }

            // Character Big-Chain Cut-in (Package_00125 full portrait + Package_00109/Common.l2rg speed-line bars)
            foreach (var ci in cutIns)
            {
                float age = (float)(clock - ci.start);
                if (age < 0f || age >= .88f) continue;
                float fieldX = left + (ci.mine ? 105f : 535f) - BoardWidth / 2f;
                var clipRect = new Rect(fieldX, Top, BoardWidth, Cell * PrismDuel.VisibleHeight);
                float enter = Mathf.Clamp01(age / .14f);
                float exit = Mathf.Clamp01((age - .66f) / .22f);
                float alpha = (ci.chain >= 5 ? .88f : .72f) * enter * (1f - exit);
                GUI.BeginGroup(clipRect);
                var oldColor = GUI.color;
                try
                {
                    DrawLayout(109002, ci.mine ? 1 : 3, age * ResourceHz, BoardWidth * .5f, clipRect.height * .46f, 1.05f);
                    if (art.TryGetValue(125000 + Mathf.Clamp(ci.chara, 0, Names.Length - 1), out var portrait))
                    {
                        float slide = (ci.mine ? -1f : 1f) * ((1f - enter) * 90f - exit * 70f);
                        GUI.color = new Color(1f, 1f, 1f, alpha);
                        GUI.DrawTextureWithTexCoords(
                            new Rect(BoardWidth * .5f - 118f + slide, clipRect.height * .5f - 130f, 236f, 236f),
                            portrait,
                            ci.mine ? new Rect(0, 0, 1, 1) : new Rect(1, 0, -1, 1));
                    }
                }
                finally
                {
                    GUI.color = oldColor;
                    GUI.EndGroup();
                }
            }

            // Original GameMain.l2rg Chain Popups (obj 8/10 blue, obj 9/11 red)
            foreach (var cp in chainPopups)
            {
                float age = (float)(clock - cp.start);
                if (age < 0f || age >= .78f) continue;
                float cx = left + (cp.mine ? 105f : 535f);
                float cy = Top + 128f - age * 22f;
                int clip = Mathf.Clamp(cp.chain - 1, 0, 9);
                float ticks = age * ResourceHz;
                bool drawn = DrawLayout(cp.mine ? 10 : 11, 0, ticks, cx + 22f, cy + 16f, 1.35f)
                           & DrawLayout(cp.mine ? 8 : 9, clip, ticks, cx - 26f, cy, 1.45f);
                if (!drawn)
                {
                    var pill = new Rect(cx - 58f, cy - 16f, 116f, 32f);
                    Fill(pill, new Color(.05f, .09f, .18f, .9f * (1f - age / .78f)));
                    Text(pill, cp.chain + " CHAIN!", cp.mine ? Colors[3] : Colors[2], 20);
                }
            }
        }

        const string ArtKey = "PrismDuel.LocalArtFolder";
        readonly Dictionary<int, Texture2D> art = new Dictionary<int, Texture2D>();
        int leftPose, rightPose;
        double leftUntil, rightUntil;
        GUIStyle caption, heading, buttonText;

        readonly Dictionary<int,PrismLayout> layouts=new Dictionary<int,PrismLayout>();
        double resultAge;
        const float ResourceHz=120f;

        void LoadLayouts()
        {
            LoadGroup(115,"GameMain",8,9,10,11,12,17,18,19,25,28,30,32);
            LoadGroup(109,"Common",2,7,8);
            LoadGroup(110,"Emphasize_AllStageClear",0,1,2);
            LoadGroup(111,"Emphasize_GameOver",0,1,2);
            LoadGroup(112,"Emphasize_SpecialClear",0,1,2,3);
            LoadGroup(113,"Emphasize_SpecialClear_Pastel",0,1,2,3);
            LoadGroup(114,"Emphasize_StageClear",0,1,2,3);
            LoadGroup(118,"Result",0,1,2,3,4,5);
            LoadGroup(117,"Ranking",2,3,4,5,6,7,8,9,10);
        }

        void LoadGroup(int group,string name,params int[] ids)
        {
            byte[] bytes=layoutReader(group,name);
            if(bytes==null) return;
            foreach(int id in ids)
            {
                try
                {
                    var layout=PrismLayout.Parse(bytes,id);
                    if(group==115 && layout.Starts.Length<(id==25?7:id==19?1:2)) throw new InvalidDataException("缺少动画片段");
                    foreach(int tex in layout.Textures)
                        if(!art.ContainsKey(group*1000+tex)) ReadArt(group,tex);
                    layouts.Add(group==115?id:group*1000+id,layout);
                }
                catch(Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
                {
                    Debug.LogWarning($"对战布局 {group}/{id} 使用备用显示，{ex.Message}");
                }
            }
        }

        bool DrawLayout(int id,int clip,float ticks,float x,float y,float scale)
        {
            if(!layouts.TryGetValue(id,out var layout) || clip>=layout.Starts.Length) return false;
            int groupOffset = id < 1000 ? 115000 : (id / 1000) * 1000;
            return layout.Draw(clip, ticks, x, y, scale,
                texIdx => art.TryGetValue(groupOffset + texIdx, out var tex) ? tex : null,
                repeatUv: id == 111000);
        }

        bool DrawResult(bool won,Rect field)
        {
            int id=won?32:12;
            if(!layouts.TryGetValue(id,out var layout)) return false;
            float ticks=(float)resultAge*ResourceHz;
            float intro=layout.Ends[0]-layout.Starts[0];
            return DrawLayout(id,ticks<intro?0:1,ticks<intro?ticks:ticks-intro,
                field.center.x,field.y+field.height*.81f,Cell/16);
        }

        public void Dispose()
        {
            if (page == Page.Duel && started && !Finished && !recorded)
                RecordResult(cancelled: true);
            foreach (var texture in art.Values) Release(texture);
            art.Clear();
            layouts.Clear();
            if (wipeTile) Release(wipeTile);
            wipeTile=null;
            ringSource=ringFrame=null;
            ringTick=-1;
        }

        Func<int,string,byte[]> layoutReader;
        void Populate(Func<int,int,Texture2D> textures,Func<int,string,byte[]> layoutsSource,bool fallbackSprites=false)
        {
            layoutReader=layoutsSource;
            textureReader=textures;
            try
            {
                foreach (int id in new[] {0,3,4,5,6}) ReadArt(94,id);
                ReadArt(116,0);
                for (int i=2;i<=11;i++) ReadArt(124,i);
                for (int i=62;i<=65;i++) ReadArt(119,i);
                for (int i=70;i<=91;i++) ReadArt(119,i);
                for (int i=125;i<=163;i++) ReadArt(119,i);
                foreach (int id in new[] {0,1,15,116,117,118,122,123}) ReadArt(119,id);
                foreach (int id in new[] { 0,1,4,20,45,46,82,85,86,87,88,89,90,91,92,93,94,96 }) ReadArt(115,id);
                for (int id=0; id<Names.Length; id++) ReadArt(120,id);
                for (int id=0; id<Names.Length; id++) TryReadOptionalArt(121,id); // Silhouette_White
                for (int id=2; id<=14; id++) ReadArt(119,id);
                foreach (int id in Faces) ReadArt(119,id);
                ReadArt(119,54);
                foreach (int id in new[]{77,78,79,81,97,98,99,100,101,102,103,104,105,106})
                    ReadArt(115,id);
                for (int i=0;i<Names.Length;i++) ReadArt(125,i);
                for (int i=72;i<=107;i++) TryReadOptionalArt(117,i); // pzl_R_Font 0..9, A..Z
                for (int group=98; group<=108; group++)
                    foreach (int id in new[] {0,1,2,4,6,7}) ReadArt(group,id);
                LoadLayouts();
                if(fallbackSprites && !HasEnding)
                {
                    void Ensure(int group,int first,int last)
                    {
                        for(int i=first;i<=last;i++)
                            if(!art.ContainsKey(group*1000+i)) ReadArt(group,i);
                    }
                    if(!HasGroup(111000,0,2))
                    {
                        Ensure(111,0,4);
                        Ensure(111,8,14);
                    }
                    Ensure(118,0,23);
                    Ensure(117,71,71);
                    foreach(int id in new[]{83,87,96,108}) Ensure(117,id,id);
                    Ensure(117,113,182);
                }
            }
            finally { layoutReader=null; textureReader=null; }
        }

        Func<int,int,Texture2D> textureReader;
        void TryReadOptionalArt(int group, int id)
        {
            try
            {
                var tex = textureReader(group, id);
                if (tex) art[group * 1000 + id] = tex;
            }
            catch { /* optional texture */ }
        }

        void ReadArt(int group,int id)
        {
            var tex=textureReader(group,id);
            if(!tex) throw new InvalidDataException($"Missing texture {group}/{id}");
            bool ring=group==94 && id==4;
            art.Add(group*1000+id,tex);
            if (ring && tex.width==256 && tex.height==256)
            {
                ringSource=tex.GetPixels32();
                ringFrame=(Color32[])ringSource.Clone();
            }
            if (group==111 || (group==117 && id==71) || (group==94 && id==0) || (group==119 && id==118) || (group==124 && id==2))
                tex.wrapMode=TextureWrapMode.Repeat;
        }

        void Sprite(int key, Rect dst, float x, float y, float w, float h)
        {
            if (Event.current.type != EventType.Repaint || !art.TryGetValue(key,out var tex)) return;
            GUI.DrawTextureWithTexCoords(dst,tex,new Rect((x+.5f)/tex.width,
                (tex.height-y-h+.5f)/tex.height,(w-1)/tex.width,(h-1)/tex.height));
        }

        static readonly Color Ink = new Color(.19f,.23f,.36f);
        static readonly Color Blue = new Color(.08f,.45f,.79f);
        static readonly Color Pink = new Color(.88f,.24f,.41f);
        void Text(Rect rect, string text, Color color, int size = 14)
        {
            var style = size > 16 ? heading : caption;
            style.fontSize = size;
            style.normal.textColor = color;
            GUI.Label(rect,text,style);
        }

        void Ball(Vector2 c, int value, float diameter, int frame=0, int row=-1)
        {
            if (Event.current.type != EventType.Repaint) return;
            int index = Mathf.Abs(value)-1;
            var rect = new Rect(c.x-diameter/2,c.y-diameter/2,diameter,diameter);
            if (art.Count != 0)
            {
                Sprite(115004,rect,(index%2)*64+16*frame,(index/2)*64+16*(row>=0 ? row : value<0 ? 1 : 0),16,16);
                return;
            }
            Fill(rect,Colors[index+2]);
        }

        static readonly int[] GrowKeys={0,6,14,18,22,24,26,28,32,34,36,38,40,42};
        static readonly int[] GrowTiles={7,8,7,9,10,11,12,13,14,15,2,0,1,0};

        void DrawCell(PrismDuel board,float left,int x,int y)
        {
            var wave=Finished ? null : board.CurrentWave;
            int value=wave==null ? board.Cells[x,y] : wave.Before[x,y];
            if(value==0) return;
            var center=Center(left,x,y);
            if(wave==null || wave.Age<PrismDuel.Wave.Contact)
            {
                Ball(center,value,Cell,board.LandingFrame(x,y));
                return;
            }
            int age=wave.Age-PrismDuel.Wave.Contact;
            if(wave.Removed[x,y])
            {
                if(age>=PrismDuel.Wave.Shrink) return;
                float size=age<4 ? 16+.5f*age : 3*(10-age);
                Ball(center,value,Cell*size/16,age<4 ? 2 : 1);
                return;
            }
            float fall=Mathf.Clamp01((wave.Age-wave.FallStart)/(float)PrismDuel.Wave.Gravity);
            center.y+=wave.Fall[x,y]*Cell*fall*fall;
            if(wave.Grow[x,y])
            {
                int k=0;
                while(k+1<GrowKeys.Length && GrowKeys[k+1]<=age*2) k++;
                int tile=GrowTiles[k];
                Ball(center,-value,Cell,tile%4,tile/4);
                return;
            }
            Ball(center,value,Cell);
        }

        void DrawBoard(PrismDuel board, float left, bool mine)
        {
            Color accent = mine ? Blue : Pink;
            bool won = Finished && !board.Lost;
            int pose = Finished ? (won ? 6 : 4) :
                clock < (mine ? leftUntil : rightUntil) ? (mine ? leftPose : rightPose) :
                board.InDanger ? 7 : 0;
            Rect field = new Rect(left+105-BoardWidth/2,Top,BoardWidth,Cell*PrismDuel.VisibleHeight);
            Sprite(mine ? 115000 : 115001,new Rect(field.x-30,Top-48,256,512),0,0,128,256);
            Fill(field,Ink);
            Sprite((98+(mine ? hero : Opponent))*1000+pose,field,16,24,96,208);
            Fill(field,new Color(.03f,.05f,.16f,.09f));
            if (Opening) return;
            int score=mine ? PlayerTotal : board.Score;
            if(art.ContainsKey(115082))
            {
                Sprite(115082,new Rect(left+2,0,72,30),0,48,36,16);
                for(int i=6;i>=0;i--,score/=10)
                {
                    int digit=score%10;
                    Sprite(115082,new Rect(left+72+i*19,0,22,30),digit%4*16,digit/4*16,16,16);
                }
            }
            else Text(new Rect(left,0,210,28),$"SCORE {score:D7}",accent,18);
            if (Finished && DrawResult(won,field)) return;
            for (int x = 0; x < PrismDuel.Width; x++)
            for (int y = 0; y < PrismDuel.VisibleHeight; y++)
                DrawCell(board,left,x,y);
            if (!Finished && !board.Settling)
            {
                float angle=board.DisplayTurn*Mathf.PI*.5f;
                float y=board.Y-(board.HalfRow ? .5f : 0);
                EntryBall(left,board.DisplayX,y,board.A,board.MovingFrame);
                EntryBall(left,board.DisplayX+Mathf.Sin(angle),y+Mathf.Cos(angle),board.B,board.MovingFrame);
            }
            if (Finished)
            {
                var stripe = new Rect(field.x,field.center.y-21,field.width,42);
                Fill(stripe,new Color(1,1,1,.93f));
                Text(stripe,won ? "WIN" : "LOSE",accent,24);
            }
        }

        void EntryBall(float left,float x,float y,int color,int frame)
        {
            float cx=left+105+(x+.5f)*Cell-BoardWidth/2;
            float above=y-PrismDuel.VisibleHeight;
            float cy=Top-(above+.5f)*Cell;
            if(above>-.5f) cy=Top-7;
            Ball(new Vector2(cx,cy),color,Mathf.Lerp(Cell,14,(above+.5f)*2),frame);
        }

        const float PanelScale = 1.5f;
        void PreviewPair(float center, float top, float offset, float y, float size, int a, int b)
        {
            float x = center + offset * PanelScale;
            float mid = top + (y - 8) * PanelScale;
            float diameter = size * PanelScale;
            Ball(new Vector2(x,mid - diameter/2),b,diameter);
            Ball(new Vector2(x,mid + diameter/2),a,diameter);
        }

        void PanelNumber(float center, float y, int value, int places, float size, Color color)
        {
            if (art.Count == 0)
            {
                Text(new Rect(center-40,y-size/2,80,size),value.ToString("D"+places),color,18);
                return;
            }
            for (int i = 0; i < places; i++)
            {
                int digit = value % 10;
                value /= 10;
                float x = center + ((places-1)*.5f-i)*size*.72f;
                Sprite(115096,new Rect(x-size/2,y-size/2,size,size),
                    digit%4*32,digit/4*32,32,32);
            }
        }

        void DrawPanel(float x)
        {
            const float top = 56;
            float center = x+320;
            Sprite(115020,new Rect(center-102,top,204,360),60,8,136,240);
            if (art.Count == 0)
            {
                Text(new Rect(x+220,top,200,28),"NEXT",Ink);
                Text(new Rect(x+220,top+161,200,24),"待落",Ink);
                Text(new Rect(x+220,top+246,200,32),"STAGE",Ink);
            }
            for (int i=0; i<2; i++)
            {
                var b = i == 0 ? player : rival;
                float sign = i == 0 ? -1 : 1;
                int outgoing=(i==0 ? rival : player).Pending;
                float pulse=outgoing>0 ? 1+.08f*Mathf.Sin((float)clock*12) : 1;
                for(int j=2;j>=0;j--,outgoing/=10)
                {
                    int digit=outgoing%10;
                    float px=center+sign*61+(j-1)*22, py=top+213;
                    var rect=Zoom(new Rect(px-16,py-16,32,32),pulse);
                    if(i==0) Sprite(115085+digit,rect,0,0,32,32);
                    else Sprite(115096,rect,digit%4*32,digit/4*32,32,32);
                }
                Text(new Rect(center+sign*17-14,top+196,28,34),i==0?"▶":"◀",i==0?Blue:Pink,18);
                if (openingTime<2.56f) continue;
                PreviewPair(center,top,sign*44,44,20,b.NextA,b.NextB);
                PreviewPair(center,top,sign*20,54,14,b.LaterA,b.LaterB);
                PreviewPair(center,top,sign*12,82,14,b.ThirdA,b.ThirdB);
            }
            PanelNumber(center,top+300,stage,1,48,Ink);
            int seconds = player.GameSeconds;
            if (art.Count == 0)
                Text(new Rect(center-60,top+322,120,28),$"{seconds/60:00}:{seconds%60:00}",Ink,17);
            else
            {
                PanelNumber(center-36,top+336,seconds/60,2,32,Ink);
                PanelNumber(center+36,top+336,seconds%60,2,32,Ink);
                Sprite(115096,new Rect(center-16,top+320,32,32),64,64,32,32);
            }
        }

        string BestKey => "PrismDuel.Editor.ClearRanking.v1.";
        struct Record { internal string initials; internal int points, level, chara; internal bool hard; }
        readonly List<Record> ranks=new List<Record>();
        readonly char[] entryInitials = { 'Y', 'O', 'U' };
        bool recorded;
        int place;

        string CurrentInitials => new string(entryInitials);

        void CycleInitial(int slot, int delta)
        {
            const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
            int idx = alphabet.IndexOf(entryInitials[slot]);
            if (idx < 0) idx = 0;
            entryInitials[slot] = alphabet[(idx + delta + alphabet.Length) % alphabet.Length];
            if (!testing && place >= 0 && place < ranks.Count)
            {
                var r = ranks[place];
                r.initials = CurrentInitials;
                ranks[place] = r;
                if (saveState != null)
                {
                    new LovePlusLoverMiniGameRecords(saveState).UpdateTopRankInitials(0, place + 1, CurrentInitials);
                    onSaveMutated?.Invoke();
                }
            }
        }

        void LoadRanksFromSaveOrPrefs()
        {
            ranks.Clear();
            if (saveState != null)
            {
                var rec = new LovePlusLoverMiniGameRecords(saveState);
                foreach (var entry in rec.ReadPazzleTop5())
                    ranks.Add(new Record
                    {
                        initials = entry.Initials,
                        points = entry.Score,
                        level = Mathf.Clamp(entry.StageNumber, 1, 7),
                        hard = entry.Hard,
                        chara = entry.Chara
                    });
                unlockFlags = rec.PazzleUnlockFlags;
                return;
            }
            string[] konami = { "KON", "ONA", "NAM", "AMI", "MIK" };
            int[] defScores = { 2865, 2292, 1719, 1146, 573 };
            for (int i = 0; i < 5; i++)
            {
                int packed = PlayerPrefs.GetInt(BestKey + i, -1);
                if (packed >= 0 && (packed & 7) != 0 && (packed >> 4) <= PrismDuel.Rules.ScoreLimit)
                    ranks.Add(new Record { initials = "YOU", points = packed >> 4, level = packed & 7, hard = (packed & 8) != 0, chara = hero });
            }
            if (ranks.Count == 0)
            {
                for (int i = 0; i < 5; i++)
                    ranks.Add(new Record { initials = konami[i], points = defScores[i], level = 5 - i, hard = false, chara = i });
            }
        }

        void RecordResult(bool cancelled)
        {
            if (recorded) return;
            recorded = true;
            bool cleared = !PartnerMode && player != null && !player.Lost && rival != null && rival.Lost && !CanAdvance;
            int maxChain = player?.MaxChain ?? 0;

            if (!testing && saveState != null)
            {
                var rec = new LovePlusLoverMiniGameRecords(saveState);
                int r = rec.RecordPazzleSession(!PartnerMode, courseB, cancelled, cleared,
                    stage, PlayerTotal, maxChain, hero, shioriDefeated, pastelDefeated, CurrentInitials);
                place = r > 0 ? r - 1 : -1;
                LoadRanksFromSaveOrPrefs();
                onSaveMutated?.Invoke();
                return;
            }

            LoadRanksFromSaveOrPrefs();
            if (cancelled || PartnerMode) { place = -1; return; }
            place = ranks.FindIndex(r => r.points <= PlayerTotal);
            if (place < 0) place = ranks.Count;
            if (place >= 5) { place = -1; return; }
            ranks.Insert(place, new Record { initials = CurrentInitials, points = PlayerTotal, level = stage, hard = courseB, chara = hero });
            if (ranks.Count > 5) ranks.RemoveAt(5);
            if (!testing && editorTime != null)
            {
                for (int i = 0; i < ranks.Count; i++)
                {
                    var r = ranks[i];
                    PlayerPrefs.SetInt(BestKey + i, (r.points << 4) | r.level | (r.hard ? 8 : 0));
                }
            }
        }

        const float Unit=1.64f;
        void Plate(int key,float x,float y,float width,float height,bool flip=false)
        {
            if(Event.current.type!=EventType.Repaint || !art.TryGetValue(key,out var tex)) return;
            GUI.DrawTextureWithTexCoords(new Rect((x-width/2)*Unit,(y-height/2)*Unit,width*Unit,height*Unit),
                tex,flip?new Rect(1,0,-1,1):new Rect(0,0,1,1));
        }

        void ScoreDigits(int value,int key,float x,float y,float step,float size)
        {
            for(int i=6;i>=0;i--)
            {
                Plate(key+value%10,x+i*step,y,size,size);
                value/=10;
            }
        }

        void TotalPage(float t)
        {
            Plate(118005,200,120,512,256);
            float y=144-250*(1-Mathf.SmoothStep(0,1,(t-.26f)/.47f));
            Plate(118016,200,y,512,128);
            Plate(courseB?118001:118000,80,y-14,32,32);
            ScoreDigits(PlayerTotal,118006,105,y-15,30,64);
            Plate(118016+stage,200,y+37,256,32);
            if(stageClearBonusAwarded>0)
                Text(new Rect(140, (y+56)*Unit, 376, 26), $"通关奖励 +{stageClearBonusAwarded}（最大连锁 {player?.MaxChain??0}）", Color.yellow, 15);
            if(recorded && place==0 && t>.84f)
            {
                float z=1+.15f*Mathf.Sin(Mathf.Clamp01((t-.84f)/.3f)*Mathf.PI);
                Plate(118004,200,53,256*z,64*z);
                Plate(118002,60,56,64*z,64*z);
                Plate(118003,340,56,64*z,64*z);
            }
        }

        void RankingInitials(string initials, float x, float y)
        {
            string norm = LovePlusLoverMiniGameRecords.NormalizeInitials(initials);
            bool hasGlyphs = art.ContainsKey(117072) && art.ContainsKey(117082);
            if (!hasGlyphs)
            {
                Text(new Rect((x - 24) * Unit, (y - 14) * Unit, 56 * Unit, 28 * Unit), norm, Ink, 16);
                return;
            }
            for (int c = 0; c < 3; c++)
            {
                char ch = norm[c];
                int glyph = ch >= '0' && ch <= '9' ? 117072 + (ch - '0')
                          : ch >= 'A' && ch <= 'Z' ? 117082 + (ch - 'A')
                          : 117082;
                Plate(glyph, x - 17 + c * 17, y, 24, 24);
            }
        }

        void RankingPage(float t)
        {
            if(ranks.Count==0) LoadRanksFromSaveOrPrefs();
            if(art.TryGetValue(117071,out var bg))
                GUI.DrawTextureWithTexCoords(new Rect(0,0,656,240*Unit),bg,new Rect(0,0,12.5f,7.5f));
            Plate(117108,200,20,256,64);
            for(int i=0;i<ranks.Count;i++)
            {
                var row=ranks[i];
                float arrival=.7f+.48f*(ranks.Count-1-i);
                if(t<arrival) continue;
                float y=60+40*i+40*(1-Mathf.Clamp01((t-arrival)/.35f));
                if(y>262) continue;
                float x=180+10*i;
                int frame=i==place && t>3.4f && (int)(t*3)%2==0 ? 117115 : 117113;
                Plate(frame,x-175,y,32,64);
                Plate(frame,x+175,y,32,64,true);
                Plate(frame+1,x,y,318,64);
                Plate(117117+i,x-158,y,64,32);
                int charaIdx = Mathf.Clamp(row.chara, 0, Faces.Length - 1);
                if (art.ContainsKey(119000 + Faces[charaIdx]))
                    Sprite(119000 + Faces[charaIdx], new Rect((x - 140) * Unit, (y - 14) * Unit, 28 * Unit, 28 * Unit), 7, 7, 50, 50);
                RankingInitials(row.initials ?? "KON", x - 96, y);
                ScoreDigits(row.points,117122+10*i,x-58,y,17,30);
                Plate(row.hard?117182:117181,x+64,y,32,32);
                Plate(117171+Mathf.Clamp(row.level,1,7),x+132,y,128,32);
            }
        }

        // FUN_0052082c: Partner VS ends after 1 match; Easy ends at Stage 5;
        // Hard ends at Stage 5 unless Shiori qualified (Stage 6), and Stage 6 ends unless Pastel qualified (Stage 7).
        bool CanAdvance
        {
            get
            {
                if (PartnerMode || player == null || rival == null || player.Lost || !rival.Lost) return false;
                if (stage < 5) return true;
                if (!courseB) return false;
                if (stage == 5) return shioriQualified;
                if (stage == 6) return pastelQualified;
                return false;
            }
        }

        bool HasEnding => layouts.ContainsKey(111000) && layouts.ContainsKey(111001)
            && layouts.ContainsKey(111002) && HasGroup(118000,0,5) && HasGroup(117000,2,10);

        bool HasGroup(int group,int first,int last)
        {
            for(int i=first;i<=last;i++) if(!layouts.ContainsKey(group+i)) return false;
            return true;
        }

        void DrawGameOverFallback(float tick)
        {
            GUI.DrawTextureWithTexCoords(new Rect(0,0,400*Unit,240*Unit),
                art[111000],new Rect(0,0,25,15));
            float edge=Mathf.SmoothStep(0,1,(tick-72)/44);
            if(tick<72)
                GUI.DrawTextureWithTexCoords(new Rect(0,(4*tick-48)*Unit,400*Unit,64*Unit),
                    art[111001],new Rect(0,0,12.5f,1));
            void Border(int id,float y)
            {
                GUI.DrawTextureWithTexCoords(new Rect(-56*Unit,y*Unit,512*Unit,128*Unit),
                    art[111000+id],new Rect(0,0,16,1));
            }
            Border(3,Mathf.Lerp(-128,0,edge));
            Border(4,Mathf.Lerp(240,112,edge));
            float height=64*Mathf.Clamp01((tick-72)/30);
            if(height>0)
                foreach(var glyph in GameOverGlyphs)
                    Plate(111000+glyph.id,200+glyph.x,112,64,height);
            if(tick>=102)
            {
                Fill(new Rect(215,246,226,38),new Color(0,0,0,.7f));
                Text(new Rect(215,246,226,38),$"SCORE  {PlayerTotal:D7}",Color.white,22);
            }
        }

        static readonly (int id,int x)[] GameOverGlyphs =
            {(10,-97),(8,-64),(11,-39),(9,-11),(12,15),(14,43),(9,71),(13,97)};

        void DrawSpecialOrStageClear(float tick)
        {
            if (!CanAdvance)
            {
                if (stage == 7 && HasGroup(113000, 0, 2))
                {
                    for (int i = 0; i < 4; i++) DrawLayout(113000 + i, 0, tick, 328, 120 * Unit, Unit);
                    return;
                }
                if (stage == 6 && HasGroup(112000, 0, 2))
                {
                    for (int i = 0; i < 4; i++) DrawLayout(112000 + i, 0, tick, 328, 120 * Unit, Unit);
                    return;
                }
                if (stage >= 5 && HasGroup(110000, 0, 2))
                {
                    for (int i = 0; i < 3; i++) DrawLayout(110000 + i, 0, tick, 328, 120 * Unit, Unit);
                    return;
                }
            }
            DrawLayout(114000,0,tick,328,120*Unit,Unit);
            DrawLayout(114001,0,tick,328,120*Unit,Unit);
            DrawLayout(114002,0,tick,328,120*Unit,Unit);
            DrawLayout(114003,stage-1,tick,328,120*Unit,Unit);
        }

        void DrawEnding(float age)
        {
            const float totalAt=9.45f,rankAt=15.5f;
            if(Event.current.type!=EventType.Repaint) return;
            var matte=new Color(.075f,.095f,.15f);
            Fill(new Rect(0,0,656,44),matte);
            Fill(new Rect(0,436,656,44),matte);
            GUI.BeginGroup(new Rect(0,43.2f,656,240*Unit));
            try
            {
                float tick=age*ResourceHz;
                if (PartnerMode)
                {
                    Fill(new Rect(0,0,656,240*Unit),matte);
                    bool won = !player.Lost && rival.Lost;
                    Sprite((98 + hero) * 1000 + (won ? 6 : 4), new Rect(22, 16, 176, 360), 16, 24, 96, 208);
                    Sprite((98 + Opponent) * 1000 + (won ? 4 : 6), new Rect(458, 16, 176, 360), 16, 24, 96, 208);
                    DrawLayout(109008, 0, tick, 328, 118, 1.45f);
                    bool p1Emblem = DrawLayout(won ? 32 : 12, tick < 100 ? 0 : 1, tick < 100 ? tick : tick - 100, 148, 224, 1.7f);
                    bool p2Emblem = DrawLayout(won ? 12 : 32, tick < 100 ? 0 : 1, tick < 100 ? tick : tick - 100, 508, 224, 1.7f);
                    if (!p1Emblem || !p2Emblem)
                        Text(new Rect(0,85,656,64),won ? "YOU  WIN!" : "YOU  LOSE",won ? Color.yellow : Pink,36);
                    Fill(new Rect(156, 286, 344, 86), new Color(.03f, .07f, .15f, .92f));
                    Text(new Rect(156, 294, 344, 36), $"SCORE  {PlayerTotal:D7}   最大连锁 {player.MaxChain}", Color.white, 21);
                    Text(new Rect(156, 332, 344, 30), "点击 A / 画面结束本局对战", new Color(.6f, .95f, .85f), 17);
                    return;
                }
                if(player.Lost && age<totalAt && !HasGroup(111000,0,2) && art.ContainsKey(111000))
                {
                    DrawGameOverFallback(tick);
                    return;
                }
                if(age<(player.Lost?totalAt:3.5f) &&
                    !(player.Lost?HasGroup(111000,0,2):HasGroup(114000,0,3)))
                {
                    Fill(new Rect(0,0,656,240*Unit),matte);
                    string banner = player.Lost ? "GAME OVER" : (!CanAdvance && stage >= 5 ? "ALL STAGE CLEAR!" : $"STAGE {stage} CLEAR");
                    Text(new Rect(0,110,656,80),banner,Color.white,36);
                    Text(new Rect(0,202,656,60),$"SCORE  {PlayerTotal:D7}",Color.yellow,28);
                    return;
                }
                if(!player.Lost && age<3.5f)
                {
                    DrawSpecialOrStageClear(tick);
                    return;
                }
                if(CanAdvance)
                {
                    TotalPage(1.5f);
                    return;
                }
                if(!player.Lost) age=Mathf.Max(totalAt,age+totalAt-3.5f);
                if(age<totalAt)
                {
                    DrawLayout(111000,0,tick,328,120*Unit,Unit);
                    if(tick>72)
                    {
                        float text=tick-72;
                        DrawLayout(111002,text<51?0:1,text<51?text:text-51,328,120*Unit,Unit);
                        DrawLayout(111001,0,text,328,120*Unit,Unit);
                    }
                }
                else if(age<rankAt) TotalPage(age-totalAt);
                else RankingPage(age-rankAt);
                float fade=1-Mathf.Min(Mathf.Abs(age-totalAt),Mathf.Abs(age-rankAt))/.38f;
                if(fade>0) Fill(new Rect(0,0,656,240*Unit),new Color(1,1,1,fade));
            }
            finally { GUI.EndGroup(); }
        }

        bool Button(Rect r,string label,Color color)
        {
            bool hover = GUI.enabled && r.Contains(Event.current.mousePosition);
            Fill(r,Color.Lerp(color,Color.white,hover ? .22f : .05f));
            var inner = new Rect(r.x+2,r.y+2,r.width-4,r.height-5);
            Fill(inner,Color.Lerp(color,Color.white,hover ? .81f : .96f));
            buttonText.normal.textColor = color;
            GUI.Label(inner,label,buttonText);
            return GUI.Button(r,GUIContent.none,GUIStyle.none);
        }
    }
}
