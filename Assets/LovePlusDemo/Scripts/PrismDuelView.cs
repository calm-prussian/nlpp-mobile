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
        int stageBonusStarsLaunched;
        bool stageBonusApplied;
        double pauseOpenedAt;

        internal bool PartnerMode => partner >= 0;
        internal bool Testing => testing;

        int resultCue;
        PrismDuel player, rival;
        double accumulator, clock, lastTick;
        const double Step = 1.0 / PrismDuel.TickRate;
        int stage = 1;
        bool courseB, fifthBonus, started;
        const float Cell = 32, FieldTop = 44, FieldHeight = Cell * PrismDuel.VisibleHeight, BoardTop = FieldTop, BoardWidth = Cell * PrismDuel.Width;
        const float BoardLeft1P = 0, BoardLeft2P = 544, PanelCenterX = 400;
        static Vector2 Center(float left, int x, int y) =>
            new Vector2(left + 32f + (x + .5f) * Cell, BoardTop + (PrismDuel.VisibleHeight - y - .5f) * Cell);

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
        struct ClearSpark
        {
            internal Vector2 pos;
            internal double start;
            internal int colorIndex;
        }
        struct ScatterBall
        {
            internal Vector2 pos, vel;
            internal int value;
            internal float diameter;
        }
        readonly List<Shot> shots = new List<Shot>();
        readonly List<ChainPopup> chainPopups = new List<ChainPopup>();
        readonly List<CutInEffect> cutIns = new List<CutInEffect>();
        readonly List<MiracleSpark> miracleSparks = new List<MiracleSpark>();
        readonly List<ClearSpark> clearSparks = new List<ClearSpark>();
        readonly List<ScatterBall> scatterBalls = new List<ScatterBall>();
        bool scatterSpawned;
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
        const float MenuWipeDuration = .58f;
        float menuWipe = MenuWipeDuration;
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
            var prev = page;
            // FUN_00518540: Partner VS skips Route selection and enters Duel directly after Pattern
            if (next == Page.Route && PartnerMode) next = Page.Duel;
            page = next;
            if (prev == Page.Title && next == Page.Character) menuWipe = 0f;
            else menuWipe = MenuWipeDuration;
            if (next != Page.Character) secretOverride = -1;
            if (next == Page.Title) Sound?.Music("BGM2_014");
            else if (next == Page.Character) Sound?.Music("BGM2_015");
            else if (next < Page.Title) Sound?.Music(null);
            if (next != Page.Duel) remaining = 30;
            menuTick = Now;
            pageEnterTime = menuTick;
            patternArrowKickDir = 0;
            patternArrowKickTime = -10.0;
            if (next == Page.Title) titleStart = menuTick;
            if (next == Page.Orientation) ringStart = menuTick;
            if (page == Page.Duel)
            {
                resize?.Invoke(new Vector2(804, 704));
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
            float ticks = t * 60f;
            bool hasNativeTitle = layouts.ContainsKey(124002) && layouts.ContainsKey(124004) && layouts.ContainsKey(124005);
            if (hasNativeTitle)
            {
                Tile(124002, 64);
                DrawLayout(124002, 0, 0f, 200f, 120f, 1f);
                int phaseClip = ticks < 147f ? 0 : 1;
                float phaseTicks = ticks < 147f ? ticks : (ticks - 147f);
                DrawLayout(124005, phaseClip, phaseTicks, 200f, 120f, 1f);
                DrawLayout(124004, phaseClip, phaseTicks, 200f, 120f, 1f);
                if (ticks < 147f)
                {
                    DrawLayout(124003, 0, ticks, 200f, 120f, 1f);
                }
                else if (t >= 1.2f)
                {
                    var tint = GUI.color;
                    try
                    {
                        float alpha = .54f + .46f * Mathf.Cos((t - 1.2f) * Mathf.PI * 2f);
                        GUI.color = new Color(1f, 1f, 1f, alpha);
                        if (!DrawLayout(124003, 1, 0f, 200f, 120f, 1f))
                            Sprite(124004, new Rect(72, 194, 256, 32), 0, 0, 256, 32);
                    }
                    finally { GUI.color = tint; }
                }
                if (t < .45f) Fill(new Rect(0, 0, 400, 240), new Color(1, 1, 1, 1f - t / .45f));
                return;
            }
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

        double pageEnterTime;
        int patternArrowKickDir;
        double patternArrowKickTime = -10.0;

        void Side(int id, bool right, bool silhouette = false, bool clipToColumn = true)
        {
            float cx = right ? 337 : 63;
            float cy = 147;
            var clip = clipToColumn
                ? new Rect(right ? 200 : 0, 0, 200, 219)
                : new Rect(0, 0, 232, 219);
            GUI.BeginGroup(clip);
            float local = cx - clip.x;
            float animTicks = (float)((Now - titleStart) * 60.0);
            Sprite(right ? 119117 : 119116, new Rect(local - 128, cy - 128, 256, 256), 0, 0, 256, 256);
            // Rotating curved English name + stars ring from Select.l2rg[23/24] (FUN_0051a610 VFP pivot: x = ±146 -> 54 / 346, y = -36 -> 156) & orbiting stars [28/29]
            int safeId = Mathf.Clamp(id, 0, Names.Length - 1);
            float ringPivotX = (right ? 346f : 54f) - clip.x;
            const float ringPivotY = 156f;
            DrawLayout(right ? 119024 : 119023, safeId, animTicks, ringPivotX, ringPivotY, 1f);
            DrawLayout(right ? 119029 : 119028, 0, animTicks, 200f - clip.x, 120f, 1f);
            int portraitKey = (silhouette && art.ContainsKey(121000 + safeId)) ? 121000 + safeId : 120000 + safeId;
            if (Event.current.type == EventType.Repaint && art.TryGetValue(portraitKey, out var tex))
                GUI.DrawTextureWithTexCoords(new Rect(local - 128 + (right ? -14 : 14), -8, 256, 256), tex,
                    right ? new Rect(1, 0, -1, 1) : new Rect(0, 0, 1, 1));
            int strip = right ? 119148 : 119136;
            Sprite(strip, new Rect(right ? 57 : -76, 153, 164, 32), right ? 70 : 21, 30, 164, 32);
            Sprite(strip, new Rect(right ? 7 : -78, 186, 214, 32), 21, 64, 214, 32);
            Sprite(right ? 119162 : 119160, new Rect(right ? 40 : -22, 152, 128, 32), 0, 0, 128, 32);
            Sprite(119000 + Labels[safeId] + (right ? 12 : 0), new Rect(right ? 18 : 0, 185, 128, 32), 0, 0, 128, 32);
            GUI.EndGroup();
        }

        void Countdown(float cx = 200f)
        {
            // Select.l2rg[31] + [32]:
            // 1. Node 0 (119/125 Pic_plateRCY00): solid cream disc with "++ TIME LIMIT ++" rim rotating clockwise at 120 deg/s (bottom).
            // 2. Nodes 1..4 (119/124 Pic_plateDCY01..04): 4 mirrored 64x64 orange polka-dot quadrants covering the cream center (middle).
            // 3. Layout 32 (119/126..135 Pic_num00_txt): countdown digits on top.
            const float cy = 21f;
            int seconds = Mathf.Clamp(Mathf.CeilToInt((float)remaining), 0, 30);
            if (Event.current.type == EventType.Repaint)
            {
                if (art.TryGetValue(119125, out var timer))
                {
                    float angle = (float)((Now - titleStart) * 120.0 % 360.0);
                    PrismLayout.DrawRotatedQuad(GUI.matrix, timer, new Vector2(cx, cy), 128f, 128f,
                        angle, new Rect(0f, 0f, 1f, 1f), GUI.color);
                }
                if (art.TryGetValue(119124, out var dotQuad) && dotQuad)
                {
                    float uIn = 1f - 0.5f / Mathf.Max(1f, dotQuad.width);
                    float vIn = 0.5f / Mathf.Max(1f, dotQuad.height);
                    float vSpan = 1f - vIn;
                    const float seamOverlap = 0.4f;
                    float qSize = 64f + seamOverlap;
                    GUI.DrawTextureWithTexCoords(new Rect(cx - 64f, cy - 64f, qSize, qSize), dotQuad, new Rect(0f, vIn, uIn, vSpan));
                    GUI.DrawTextureWithTexCoords(new Rect(cx - seamOverlap, cy - 64f, qSize, qSize), dotQuad, new Rect(uIn, vIn, -uIn, vSpan));
                    GUI.DrawTextureWithTexCoords(new Rect(cx - 64f, cy - seamOverlap, qSize, qSize), dotQuad, new Rect(0f, 1f, uIn, -vSpan));
                    GUI.DrawTextureWithTexCoords(new Rect(cx - seamOverlap, cy - seamOverlap, qSize, qSize), dotQuad, new Rect(uIn, 1f, -uIn, -vSpan));
                }
            }
            if (seconds >= 10) Sprite(119126 + seconds / 10, new Rect(cx - 29f, -10f, 32f, 64f), 0, 0, 32, 64);
            Sprite(119126 + seconds % 10, new Rect(seconds >= 10 ? cx - 3f : cx - 16f, -10f, 32f, 64f), 0, 0, 32, 64);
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
            Side(PreviewHero, false, lockedPreview, true);
            Side(PartnerMode ? partner : 3, true, false, true);
            Countdown(200f);
            // Authentic white+blue T-shaped grid backing frame (Select.l2rg[16], 119/66 mirrored without center seam)
            if (Event.current.type == EventType.Repaint && art.TryGetValue(119066, out var frameTex) && frameTex)
            {
                float uIn = 1f - 0.5f / Mathf.Max(1f, frameTex.width);
                const float seamOverlap = 0.4f;
                GUI.DrawTextureWithTexCoords(new Rect(72f, 14f, 128f + seamOverlap, 256f), frameTex, new Rect(0f, 0f, uIn, 1f));
                GUI.DrawTextureWithTexCoords(new Rect(200f - seamOverlap, 14f, 128f + seamOverlap, 256f), frameTex, new Rect(uIn, 0f, -uIn, 1f));
            }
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
            Side(hero, false, false, false);
            float pageTicks = Mathf.Max(0f, (float)((Now - pageEnterTime) * 60.0));
            // Select.l2rg[2] (FUN_00518700): Clip 0 (0..30) entry drop-in bounce -> Clip 1 (40..92, 52-tick loop) continuous bobbing
            bool drewPrompt = pageTicks < 30f
                ? DrawLayout(119002, 0, pageTicks, 218f, 113f, 1f)
                : DrawLayout(119002, 1, pageTicks - 30f, 218f, 113f, 1f);
            if (!drewPrompt)
            {
                float bob = pageTicks < 30f
                    ? (pageTicks < 10f ? Mathf.Lerp(-68f, -7f, pageTicks / 10f)
                        : pageTicks < 20f ? Mathf.Lerp(-7f, -10f, (pageTicks - 10f) / 10f)
                        : Mathf.Lerp(-10f, 0f, (pageTicks - 20f) / 10f))
                    : 3f * Mathf.Sin(((pageTicks - 30f) / 52f) * Mathf.PI * 2f);
                Sprite(119015, new Rect(243f, 24f + bob, 153f, 39f), 52, 13, 153, 39);
            }
            if (Hit(new Rect(206, 75, 55, 131))) dx = -1;
            if (Hit(new Rect(370, 75, 30, 131))) dx = 1;
            if (dx != 0)
            {
                patternArrowKickDir = dx < 0 ? -1 : 1;
                patternArrowKickTime = Now;
            }
            float kickTicks = (float)((Now - patternArrowKickTime) * 60.0);
            float kickShift = (kickTicks >= 0f && kickTicks < 13f) ? 4f * Mathf.Sin((kickTicks / 13f) * Mathf.PI) : 0f;
            float leftArrowX = 225f - (patternArrowKickDir < 0 ? kickShift : 0f);
            float rightArrowX = 372f + (patternArrowKickDir > 0 ? kickShift : 0f);
            Sprite(119002, new Rect(256, 74, 128, 128), 0, 0, 128, 128);
            Sprite(119003 + pattern, new Rect(256, 74, 128, 128), 0, 0, 128, 128);
            Sprite(119000, new Rect(leftArrowX, 105, 32, 64), 0, 0, 32, 64);
            Sprite(119001, new Rect(rightArrowX, 105, 32, 64), 0, 0, 32, 64);
            pattern = (pattern + dx + 12) % 12;
            Countdown(196f);
        }

        // Exact Select.l2rg[22] course layouts: Easy (L-R-L-R-L) and Hard (mirrored R-L-R-L-R),
        // with active heroine silhouette in Stage 4 (Easy: 85..87, Hard: 78..80) and Stage 5 boss (Easy: 91, Hard: 83).
        static readonly float[] RouteNodeDx = { -32f, 32f, -18f, 32f, -32f };
        static readonly float[] RouteNodeY = { 188f, 160f, 128f, 94f, 68f };
        int RouteFaceId(int course, int j)
        {
            if (course == 0)
            {
                switch (j)
                {
                    case 0: return 88;
                    case 1: return 90;
                    case 2: return 89;
                    case 3: return 85 + activeHeroine;
                    default: return 91;
                }
            }
            switch (j)
            {
                case 0: return 84;
                case 1: return 82;
                case 2: return 81;
                case 3: return 78 + activeHeroine;
                default: return 83;
            }
        }

        void RouteMap(int dx,bool interactive=true)
        {
            if (dx!=0) courseB=dx>0;
            float pulse = 1f + .06f * Mathf.Sin((float)((Now - titleStart) * 8.0));
            for (int i=0;i<2;i++)
            {
                bool selected=courseB==(i==1);
                float cardX = i == 0 ? 2f : 244f;
                float cardCenterX = cardX + 77f;
                float z = selected ? 1.06f : .92f;
                Sprite(119070+i, new Rect(i == 0 ? 0 : 251, 0, 149, 37), 54, 14, 149, 37);
                Sprite(119076+i, new Rect(cardX, 38, 154, 182), 56, 75, 144, 178);
                for (int j=0;j<5;j++)
                {
                    float cx = cardCenterX + (i == 0 ? RouteNodeDx[j] : -RouteNodeDx[j]);
                    float cy = RouteNodeY[j];
                    float size = 64f * z;
                    Sprite(119000 + RouteFaceId(i, j), new Rect(cx - size * .5f, cy - size * .5f, size, size), 0, 0, 64, 64);
                }
                float arrowSize = selected ? 64f * pulse : 64f;
                float arrowCx = i == 0 ? 176f : 224f;
                Sprite(119072 + i * 2 + (selected ? 0 : 1),
                    new Rect(arrowCx - arrowSize * .5f, 124f - arrowSize * .5f, arrowSize, arrowSize), 0, 0, 64, 64);
                if (interactive && Hit(new Rect(i*200,0,200,218))) courseB=i==1;
            }
            Countdown(200f);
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
        internal int PlayerBaseTotal => PrismDuel.Rules.Total(carriedScore, player?.Score ?? 0);
        int PlayerTotal => PrismDuel.Rules.Total(PlayerBaseTotal, stageClearBonusAwarded);
        // FUN_005265a0 / FUN_00525d0c / FUN_00529cf0: 1P's top-left SCORE counter holds the pre-bonus total
        // while the STAGE BONUS card tallies, then rolls up to PlayerTotal as the 8 stars arrive (bonusAge 3.55..3.95s).
        internal int DisplayedPlayerBoardScore
        {
            get
            {
                if (stageClearBonusAwarded <= 0 || !Finished) return PlayerBaseTotal;
                if (!CanAdvance) return resultAge < ResultDelay ? PlayerBaseTotal : PlayerTotal;
                double bonusAge = resultAge - ResultDelay;
                if (bonusAge <= 3.55) return PlayerBaseTotal;
                if (bonusAge >= 3.95) return PlayerTotal;
                float t = Mathf.Clamp01((float)((bonusAge - 3.55) / 0.40));
                int added = Mathf.RoundToInt(stageClearBonusAwarded * t);
                return PrismDuel.Rules.Total(PlayerBaseTotal, added);
            }
        }
        const double ResultDelay=3.5;

        bool dangerWarned;
        int armedMiracle1Timer;

        void StartRound(bool advance=false)
        {
            ShouldAutoExit = false;
            carriedScore = advance ? PlayerTotal : 0;
            stageClearBonusAwarded = 0;
            stageBonusStarsLaunched = 0;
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
            clearSparks.Clear();
            scatterBalls.Clear();
            scatterSpawned = false;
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

        void EnsureWipeTile()
        {
            if (wipeTile) return;
            wipeTile = new Texture2D(16, 16, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Repeat
            };
            for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
                wipeTile.SetPixel(x, y, Mathf.Abs(x - 7.5f) + Mathf.Abs(y - 7.5f) < 8
                    ? new Color(.08f, .52f, .88f) : new Color(.11f, .59f, .93f));
            wipeTile.Apply(false, true);
        }

        void DrawWipeBands(float width, float height, float amount, bool enterPhase)
        {
            if (Event.current.type != EventType.Repaint || amount <= 0f) return;
            float clamped = Mathf.Clamp01(amount);
            float scale = width / 400f;
            float cx = width * .5f, cy = height * .5f;
            bool stageIntrusionWipe = page == Page.Duel && Opening;

            // FUN_0050b878: Package_00109/Common.l2rg native transitions:
            // Mode 1 (Stage 6 Shiori bubbles: Layout 6), Mode 2 (Stage 7 Pastel bells + WinBee: Layouts 3+4+5), Mode 0 (Shutter: Layout 2).
            if (stageIntrusionWipe && stage == 6 && layouts.ContainsKey(109006))
            {
                int clip = clamped >= .98f ? 2 : (enterPhase ? 1 : 3);
                float ticks = clip == 2 ? 0f : (enterPhase ? clamped * 30f : (1f - clamped) * 30f);
                GUI.BeginGroup(new Rect(0, 0, width, height));
                try
                {
                    if (layouts.ContainsKey(109002))
                        DrawLayout(109002, clamped >= .98f ? 2 : (enterPhase ? 1 : 3),
                            clamped >= .98f ? 0f : (enterPhase ? clamped * 28f : (1f - clamped) * 28f), cx, cy, scale);
                    DrawLayout(109006, clip, ticks, cx, cy, scale);
                }
                finally { GUI.EndGroup(); }
                return;
            }
            if (stageIntrusionWipe && stage == 7 && layouts.ContainsKey(109003) && layouts.ContainsKey(109004))
            {
                float p = enterPhase ? clamped * .5f : (.5f + (1f - clamped) * .5f);
                GUI.BeginGroup(new Rect(0, 0, width, height));
                try
                {
                    if (layouts.ContainsKey(109002))
                        DrawLayout(109002, clamped >= .98f ? 2 : (enterPhase ? 1 : 3),
                            clamped >= .98f ? 0f : (enterPhase ? clamped * 28f : (1f - clamped) * 28f), cx, cy, scale);
                    DrawLayout(109003, 1, p * 98f, cx, cy, scale);
                    DrawLayout(109004, 0, p * 113f, cx, cy, scale);
                    if (p > .55f && layouts.ContainsKey(109005))
                        DrawLayout(109005, 0, (p - .55f) / .45f * 30f, cx, cy, scale);
                }
                finally { GUI.EndGroup(); }
                return;
            }
            if (layouts.ContainsKey(109002))
            {
                int clip = clamped >= .98f ? 2 : (enterPhase ? 1 : 3);
                float ticks = clip == 2 ? 0f : (enterPhase ? clamped * 28f : (1f - clamped) * 28f);
                GUI.BeginGroup(new Rect(0, 0, width, height));
                try
                {
                    if (DrawLayout(109002, clip, ticks, cx, cy, scale)) return;
                }
                finally { GUI.EndGroup(); }
            }

            EnsureWipeTile();
            float w = width * clamped;
            for (int i = 0; i < 8; i++)
            {
                bool left = (i % 2 == 0) == enterPhase;
                GUI.DrawTextureWithTexCoords(new Rect(left ? 0 : width - w, i * height / 8, w, height / 8 + 1),
                    wipeTile, new Rect(0, 0, w / (height / 24), 3));
            }
        }

        void Wipe(float width, float height)
        {
            if (openingTime >= .82f) return;
            float amount = Mathf.Clamp01(openingTime / .32f) - Mathf.Clamp01((openingTime - .53f) / .29f);
            DrawWipeBands(width, height, amount, openingTime < .44f);
        }

        void DrawMenuWipe(float width, float height)
        {
            if (menuWipe >= MenuWipeDuration) return;
            float amount = Mathf.Clamp01(1f - menuWipe / MenuWipeDuration);
            DrawWipeBands(width, height, amount, false);
        }

        void BannerArt(int id,float x,float y,float w,float h)
        {
            Sprite(115000+id,new Rect(x-w/2,y-h/2,w,h),0,0,w/2f,h/2f);
        }

        void DrawOpening(float t)
        {
            float outwards=Mathf.SmoothStep(0,280,(t-1.94f)/.29f);
            if (t<2.23f)
            {
                for (int i=0;i<2;i++)
                {
                    bool right=i==1;
                    GUI.BeginGroup(new Rect(right ? BoardLeft2P : BoardLeft1P, 0, 256, 480));
                    if (Event.current.type==EventType.Repaint && art.TryGetValue(125000+(right?Opponent:hero),out var tex))
                        GUI.DrawTextureWithTexCoords(new Rect(-64+(right?outwards:-outwards),40,384,384),
                            tex,right?new Rect(1,0,-1,1):new Rect(0,0,1,1));
                    GUI.EndGroup();
                }
            }
            if (t>=2.02f && t<2.67f && !DrawLayout(25,stage-1,(t-2.02f)*80/.65f,PanelCenterX,240,2f))
            {
                float x=PanelCenterX+Mathf.SmoothStep(540,0,(t-2.02f)/.21f)-Mathf.SmoothStep(0,580,(t-2.44f)/.23f);
                for (int i=2;i>0;i--) BannerArt(106,x+64*i,264+10*i,128,128);
                BannerArt(97,x,240,256,256);
                BannerArt(98,x,156,256,128);
                BannerArt(98+stage,x,256,64,128);
            }
            if (t>=2.56f && t<OpeningEnd && !DrawLayout(19,0,(t-2.56f)*ResourceHz,PanelCenterX,240,2f) && t<3.95f)
            {
                float x=PanelCenterX+Mathf.SmoothStep(540,0,(t-2.56f)/.21f);
                float radius=124+Mathf.SmoothStep(0,400,(t-3.53f)/.42f);
                for (int i=0;i<8;i++)
                {
                    float a=i*Mathf.PI/4+3*(t-2.56f);
                    BannerArt(79,x+Mathf.Cos(a)*radius,240+Mathf.Sin(a)*radius,128,128);
                }
                if (t<3.53f)
                {
                    BannerArt(78,x,240,256,256);
                    BannerArt(77,x,240,256,64);
                }
                else if (t<3.88f) BannerArt(81,x,240,256,128);
            }
        }

        void Toggle()
        {
            paused = !paused;
            if (paused) pauseOpenedAt = Now;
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
                            miracleSparks.Add(new MiracleSpark { pos = Center(BoardLeft2P, i, PrismDuel.VisibleHeight - 2), start = clock + i * .03, prank = false });
                        st.NoteMiracleTitle("奇迹支援：向对手投放 40 颗干扰球！");
                        break;
                    case 1:
                        var changed = new List<(int x, int y)>();
                        rival.ConvertAllToDormant(changed);
                        foreach (var c in changed)
                            if (c.y < PrismDuel.VisibleHeight)
                                miracleSparks.Add(new MiracleSpark { pos = Center(BoardLeft2P, c.x, c.y), start = clock + (c.x + c.y) * .012, prank = false });
                        st.NoteMiracleTitle("奇迹支援：对手全盘变为小玉！");
                        break;
                    default:
                        player.CancelIncoming();
                        for (int i = 0; i < 6; i++)
                            miracleSparks.Add(new MiracleSpark { pos = Center(BoardLeft1P, i, PrismDuel.VisibleHeight - 1), start = clock + i * .025, prank = false });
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
                        miracleSparks.Add(new MiracleSpark { pos = Center(BoardLeft2P, i, PrismDuel.VisibleHeight - 1), start = clock + i * .025, prank = true });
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
                        miracleSparks.Add(new MiracleSpark { pos = Center(BoardLeft2P, i, 6), start = clock + i * .03, prank = true });
                    st.TriggerEnrage(600, "赌气认真模式：女友 AI 升至最高！");
                    break;
            }
        }

        void SpawnScatterBalls()
        {
            if (scatterSpawned || player == null || rival == null) return;
            scatterSpawned = true;
            scatterBalls.Clear();
            var rng = new System.Random((player.Score ^ (rival.Score << 3) ^ 0x5A3C1) & 0x7FFFFFFF);
            void EmitBoard(PrismDuel board, float boardLeft, float dirSign)
            {
                for (int x = 0; x < PrismDuel.Width; x++)
                for (int y = 0; y < PrismDuel.VisibleHeight; y++)
                {
                    int v = board.Cells[x, y];
                    if (v == 0) continue;
                    var pos = Center(boardLeft, x, y);
                    float spread = (x - 2.5f) * 28f + dirSign * 18f + (float)(rng.NextDouble() * 64 - 32);
                    float vy = -(120f + y * 14f + (float)(rng.NextDouble() * 110));
                    scatterBalls.Add(new ScatterBall { pos = pos, vel = new Vector2(spread, vy), value = v, diameter = Cell });
                }
                if (!board.Settling && board.A != 0 && board.B != 0)
                {
                    float angle = board.DisplayTurn * Mathf.PI * .5f;
                    float py = board.Y - (board.HalfRow ? .5f : 0);
                    void EmitActive(float bx, float by, int val)
                    {
                        var p = new Vector2(boardLeft + 32f + (bx + .5f) * Cell, BoardTop + (PrismDuel.VisibleHeight - by - .5f) * Cell);
                        scatterBalls.Add(new ScatterBall
                        {
                            pos = p,
                            vel = new Vector2((float)(rng.NextDouble() * 260 - 130), -(320f + (float)(rng.NextDouble() * 220))),
                            value = val,
                            diameter = Cell
                        });
                    }
                    EmitActive(board.DisplayX, py, board.A);
                    EmitActive(board.DisplayX + Mathf.Sin(angle), py + Mathf.Cos(angle), board.B);
                }
            }
            void EmitPreview(float sign, float offset, float y, float size, int a, int b)
            {
                float px = PanelCenterX + sign * offset * PanelScale;
                float mid = (y - 8f) * PanelScale;
                float d = size * PanelScale;
                if (b != 0)
                    scatterBalls.Add(new ScatterBall { pos = new Vector2(px, mid - d * .5f), vel = new Vector2(sign * (120f + (float)rng.NextDouble() * 140f), -(240f + (float)rng.NextDouble() * 180f)), value = b, diameter = d });
                if (a != 0)
                    scatterBalls.Add(new ScatterBall { pos = new Vector2(px, mid + d * .5f), vel = new Vector2(sign * (90f + (float)rng.NextDouble() * 140f), -(200f + (float)rng.NextDouble() * 180f)), value = a, diameter = d });
            }
            EmitBoard(player, BoardLeft1P, -1f);
            EmitBoard(rival, BoardLeft2P, 1f);
            for (int i = 0; i < 2; i++)
            {
                var b = i == 0 ? player : rival;
                float sign = i == 0 ? -1f : 1f;
                EmitPreview(sign, 44, 44, 20, b.NextA, b.NextB);
                EmitPreview(sign, 20, 54, 14, b.LaterA, b.LaterB);
                EmitPreview(sign, 12, 82, 14, b.ThirdA, b.ThirdB);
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
                if (menuWipe < MenuWipeDuration)
                    menuWipe = Mathf.Min(MenuWipeDuration, menuWipe + (float)System.Math.Min(dt, .1));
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
            if (shots.Count > 0 || chainPopups.Count > 0 || cutIns.Count > 0 || miracleSparks.Count > 0 || clearSparks.Count > 0)
            {
                for (int i = shots.Count - 1; i >= 0; i--)
                    if (clock - shots[i].start >= Flight + Burst) shots.RemoveAt(i);
                for (int i = chainPopups.Count - 1; i >= 0; i--)
                    if (clock - chainPopups[i].start >= .78) chainPopups.RemoveAt(i);
                for (int i = cutIns.Count - 1; i >= 0; i--)
                    if (clock - cutIns[i].start >= (cutIns[i].chara == 10 ? 1.05 : .88)) cutIns.RemoveAt(i);
                for (int i = miracleSparks.Count - 1; i >= 0; i--)
                    if (clock - miracleSparks[i].start >= .55) miracleSparks.RemoveAt(i);
                for (int i = clearSparks.Count - 1; i >= 0; i--)
                    if (clock - clearSparks[i].start >= .30) clearSparks.RemoveAt(i);
                Repaint();
            }
            if (Finished)
            {
                if (!scatterSpawned && resultAge >= .22) SpawnScatterBalls();
                if (scatterBalls.Count > 0)
                {
                    float dt = (float)wallDelta;
                    for (int i = scatterBalls.Count - 1; i >= 0; i--)
                    {
                        var sb = scatterBalls[i];
                        sb.vel.y += 1550f * dt;
                        sb.pos += sb.vel * dt;
                        if (sb.pos.y > 560f || sb.pos.x < -80f || sb.pos.x > 880f) scatterBalls.RemoveAt(i);
                        else scatterBalls[i] = sb;
                    }
                }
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
                if(CanAdvance && resultAge >= ResultDelay)
                {
                    double bonusAge = resultAge - ResultDelay;
                    while(stageBonusStarsLaunched < 8 && bonusAge >= 3.0 + stageBonusStarsLaunched * .055)
                    {
                        stageBonusStarsLaunched++;
                        Sound?.Cue(11); // FUN_00525d0c: play star launch SE 0xb as each of the 8 stars departs
                    }
                }
                if(CanAdvance && resultAge >= ResultDelay + 8.1)
                {
                    stage++;
                    StartRound(true);
                    BeginOpening(false);
                    Repaint();
                    return;
                }
                if(resultAge<ResultDelay+30)
                {
                    resultAge+=wallDelta;
                    Repaint();
                }
                // FUN_005209b8 case 4: Partner VS mode auto-exits 210 frames (3.5s) after YOU WIN / YOU LOSE banner;
                // FUN_0051c11c case 4: Solo mode auto-exits after RankingPage hold (10.0s past ResultDelay + 15.5).
                if(!CanAdvance && !testing)
                {
                    if(PartnerMode && resultAge >= ResultDelay + 3.5)
                        ShouldAutoExit = true;
                    else if(!PartnerMode && resultAge >= ResultDelay + 25.5)
                        ShouldAutoExit = true;
                }
                return;
            }
            if (PartnerMode && Companion?.State?.Unplugged == true)
            {
                int dtTicks = Mathf.Max(1, Mathf.RoundToInt((float)Math.Min(0.05, wallDelta) * 60f));
                if (Companion.State.StepUnplugExit(dtTicks))
                    CompleteUnpluggedRound();
                Repaint();
                return;
            }
            if (player != null && rival != null && !(PartnerMode && Companion?.State?.Unplugged == true))
            {
                // FUN_00508edc & FUN_00525800: switch to Pinch BGM (BGM_MG1_002) while either board is in danger.
                Sound?.Stage((player.InDanger || rival.InDanger) ? 10 : Opponent);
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
            float boardLeft = mine ? BoardLeft1P : BoardLeft2P;
            for (int x = 0; x < PrismDuel.Width; x++)
            for (int y = 0; y < PrismDuel.VisibleHeight; y++)
                if (wave.Removed[x, y])
                {
                    int rawVal = Mathf.Abs(wave.Before[x, y]);
                    clearSparks.Add(new ClearSpark
                    {
                        pos = Center(boardLeft, x, y),
                        start = clock,
                        colorIndex = Mathf.Clamp(rawVal - 1, 0, 3)
                    });
                }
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
                React(mine, 5, 1.05);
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
            int curPose = mine ? leftPose : rightPose;
            double curUntil = mine ? leftUntil : rightUntil;
            if (curPose != 5 || clock >= curUntil) React(mine, 1, .85);
            Sound?.Voice(mine,mine?hero:Opponent,count>12?11:10);
            shots.Add(new Shot {
                from = Center(mine ? BoardLeft1P : BoardLeft2P, x, Mathf.Min(y, PrismDuel.VisibleHeight - 1)),
                to = new Vector2(mine ? BoardLeft2P + 128f : BoardLeft1P + 128f, FieldTop + 18f),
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

            // Authentic 3DS ball-clear bursts (GameMain.l2rg[30] Null_star_hajike + [31] colored star pop)
            foreach (var cs in clearSparks)
            {
                float age = (float)(clock - cs.start);
                if (age < 0f || age >= .30f) continue;
                var pt = offset + cs.pos;
                float resTicks = age * ResourceHz;
                if (age < .12f)
                {
                    var oldC = GUI.color;
                    GUI.color = new Color(1f, 1f, 1f, 1f - age / .12f);
                    DrawLayout(31, cs.colorIndex, 0f, pt.x, pt.y, Unit * (1f + age * 2.5f));
                    GUI.color = oldC;
                }
                if (!DrawLayout(30, 0, resTicks, pt.x, pt.y, Unit))
                {
                    float r = 8f + age * 44f;
                    var c = new Color(1f, .96f, .55f, 1f - age / .30f);
                    Fill(new Rect(pt.x - r, pt.y - 2f, r * 2f, 4f), c);
                    Fill(new Rect(pt.x - 2f, pt.y - r, 4f, r * 2f), c);
                }
            }

            // Win/Lose ball-scatter explosion
            foreach (var sb in scatterBalls)
                Ball(offset + sb.pos, sb.value, sb.diameter);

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

            //Character Big-Chain Cut-in (Package_00125 full portrait + Package_00109/Common.l2rg speed-line & Shiori/Pastel special animations)
            foreach (var ci in cutIns)
            {
                float duration = ci.chara == 10 ? 1.05f : .88f;
                float age = (float)(clock - ci.start);
                if (age < 0f || age >= duration) continue;
                float fieldX = left + (ci.mine ? BoardLeft1P + 32f : BoardLeft2P + 32f);
                var clipRect = new Rect(fieldX, FieldTop, BoardWidth, FieldHeight);
                float enter = Mathf.Clamp01(age / .14f);
                float exit = Mathf.Clamp01((age - (duration - .22f)) / .22f);
                float alpha = (ci.chain >= 5 ? .88f : .74f) * enter * (1f - exit);
                float resTicks = age * ResourceHz;
                GUI.BeginGroup(clipRect);
                var oldColor = GUI.color;
                try
                {
                    DrawLayout(109002, ci.mine ? 1 : 3, resTicks, BoardWidth * .5f, clipRect.height * .46f, 1.05f);
                    if (ci.chara == 9)
                    {
                        // Shiori secret bubble aura (Common.l2rg[6], clip 1 left / clip 3 right)
                        DrawLayout(109006, ci.mine ? 1 : 3, resTicks * .8f, BoardWidth * .5f, clipRect.height * .52f, 1.15f);
                    }
                    else if (ci.chara == 10)
                    {
                        // Pastel 26-bell shower (Common.l2rg[3]) + WinBee fire flyby (Common.l2rg[4] + [5])
                        DrawLayout(109003, 1, resTicks, BoardWidth * .5f, clipRect.height * .50f, 1.10f);
                        DrawLayout(109004, 0, resTicks, BoardWidth * .5f, clipRect.height * .46f, 1.10f);
                        if (resTicks > 80f)
                            DrawLayout(109005, 0, resTicks - 80f, BoardWidth * .5f, clipRect.height * .46f, 1.10f);
                    }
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

            // Authentic flying garbage-attack star arc (GameMain.l2rg[29] Pic_star_LL + trail) & impact burst (GameMain.l2rg[28])
            foreach (var shot in shots)
            {
                float age = (float)(clock - shot.start);
                if (age < 0f || age >= Flight + Burst) continue;
                var oldColor = GUI.color;
                try
                {
                    if (age < Flight)
                    {
                        float t = Mathf.Clamp01(age / Flight);
                        float starScale = Mathf.Clamp(1.05f + shot.count * 0.035f, 1.05f, 1.85f);
                        // Trailing star echoes along the parabolic arc
                        for (int tr = 3; tr >= 1; tr--)
                        {
                            float tt = Mathf.Max(0f, t - tr * 0.065f);
                            if (tt <= 0f) continue;
                            var tp = offset + Arc(shot, tt);
                            float ta = (1f - tr * 0.24f) * 0.72f;
                            GUI.color = new Color(shot.color.r, shot.color.g, shot.color.b, ta);
                            int colorClip = shot.color == Colors[3] ? 1 : 0;
                            if (!DrawLayout(31, colorClip, 0f, tp.x, tp.y, Unit * starScale * (1f - tr * 0.20f)))
                                Fill(new Rect(tp.x - 6f, tp.y - 6f, 12f, 12f), GUI.color);
                        }
                        var head = offset + Arc(shot, t);
                        GUI.color = Color.white;
                        if (layouts.TryGetValue(29, out var starLyt) && starLyt.Textures.Length > 0 &&
                            art.TryGetValue(115000 + starLyt.Textures[0], out var starTex) && starTex != null)
                        {
                            float sz = 42f * starScale;
                            PrismLayout.DrawRotatedQuad(GUI.matrix, starTex, head, sz, sz,
                                age * 540f, new Rect(0f, 0f, 1f, 1f), new Color(1f, .98f, .86f, .96f));
                        }
                        else if (!DrawLayout(29, 0, 0f, head.x, head.y, Unit * starScale))
                        {
                            Fill(new Rect(head.x - 10f, head.y - 10f, 20f, 20f), shot.color);
                        }
                    }
                    else
                    {
                        float burstAge = age - Flight;
                        var dst = offset + shot.to;
                        GUI.color = Color.white;
                        if (!DrawLayout(28, 0, burstAge * ResourceHz, dst.x, dst.y, 1.55f))
                        {
                            float r = 10f + burstAge * 48f;
                            var c = new Color(shot.color.r, shot.color.g, shot.color.b, 1f - burstAge / Burst);
                            Fill(new Rect(dst.x - r, dst.y - 3f, r * 2f, 6f), c);
                            Fill(new Rect(dst.x - 3f, dst.y - r, 6f, r * 2f), c);
                        }
                    }
                }
                finally { GUI.color = oldColor; }
            }

            // Original GameMain.l2rg Chain Popups (obj 8/10 blue, obj 9/11 red)
            foreach (var cp in chainPopups)
            {
                float age = (float)(clock - cp.start);
                if (age < 0f || age >= .78f) continue;
                float cx = left + (cp.mine ? BoardLeft1P + 128f : BoardLeft2P + 128f);
                float cy = BoardTop + 128f - age * 22f;
                int clip = Mathf.Clamp(cp.chain - 1, 0, 9);
                float ticks = age * ResourceHz;
                bool drawn = DrawLayout(cp.mine ? 10 : 11, 0, ticks, cx + 22f, cy + 16f, 1.45f)
                           & DrawLayout(cp.mine ? 8 : 9, clip, ticks, cx - 26f, cy, 1.55f);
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
            LoadGroup(115,"GameMain",8,9,10,11,12,14,17,18,19,25,28,29,30,31,32);
            LoadGroup(109,"Common",2,3,4,5,6,7,8);
            LoadGroup(110,"Emphasize_AllStageClear",0,1,2);
            LoadGroup(111,"Emphasize_GameOver",0,1,2,3);
            LoadGroup(112,"Emphasize_SpecialClear",0,1,2,3);
            LoadGroup(113,"Emphasize_SpecialClear_Pastel",0,1,2,3);
            LoadGroup(114,"Emphasize_StageClear",0,1,2,3);
            LoadGroup(118,"Result",0,1,2,3,4,5);
            LoadGroup(117,"Ranking",2,3,4,5,6,7,8,9,10);
            LoadGroup(119,"Select",2,23,24,28,29);
            LoadGroup(124,"Title",0,1,2,3,4,5,6,7);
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
                    if(group==115 && layout.Starts.Length<(id==25?7:id==31?4:(id==19 || id==28 || id==29 || id==30)?1:2)) throw new InvalidDataException("缺少动画片段");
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
            else if (!recorded && !testing && PartnerMode && LovePlusMiniGameControllerState.Application.Created)
                LovePlusMiniGameControllerState.Application.RecordOutcome(0, failedEarly: true);
            foreach (var texture in art.Values) Release(texture);
            art.Clear();
            layouts.Clear();
            if (wipeTile) Release(wipeTile);
            wipeTile=null;
            DisposeMobileResources();
            ringSource=ringFrame=null;
            ringTick=-1;
        }

        partial void DisposeMobileResources();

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
                TryReadOptionalArt(119,66);
                TryReadOptionalArt(119,124);
                foreach (int id in new[] { 0,1,4,20,45,46,82,85,86,87,88,89,90,91,92,93,94,96 }) ReadArt(115,id);
                foreach (int id in new[] { 2,3,47,84,95,107,108,109,110,111,112,113,114,115,116,117 }) TryReadOptionalArt(115,id);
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
                {
                    foreach (int id in new[] {0,1,2,4,6,7}) ReadArt(group,id);
                    foreach (int id in new[] {3,5,8}) TryReadOptionalArt(group,id);
                }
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
            if (group==111 || (group==115 && id==47) || (group==117 && id==71) || (group==94 && id==0) || (group==119 && id==118) || (group==124 && id==2))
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

        void DrawCell(PrismDuel board,float left,int x,int y,float yOffset=0f)
        {
            var wave=Finished ? null : board.CurrentWave;
            int value=wave==null ? board.Cells[x,y] : wave.Before[x,y];
            if(value==0) return;
            var center=Center(left,x,y);
            center.y += yOffset;
            if(wave==null || wave.Age<PrismDuel.Wave.Contact)
            {
                if(wave!=null && wave.Removed[x,y])
                {
                    // Pre-pop surprised face ("O" mouth) + rapid shiver before bursting into stars (3DS parity).
                    center.x += ((wave.Age >> 1) & 1) == 0 ? -1.5f : 1.5f;
                    Ball(center, value, Cell, 2);
                    return;
                }
                int landFrame = board.LandingFrame(x, y);
                if (landFrame == 1) center.y += 2.5f;
                else if (landFrame == 2) center.y -= 3.5f;
                Ball(center,value,Cell,landFrame);
                return;
            }
            int age=wave.Age-PrismDuel.Wave.Contact;
            if(wave.Removed[x,y])
            {
                // GameMain.l2rg[4] clip 6: quick 4-tick swell & flash right as Null_star_hajike ignites, then disappears into star particles.
                if(age>=5) return;
                float size = age < 3 ? 16f + 1.2f * age : 19.6f * (5 - age) * 0.45f;
                Ball(center, value, Cell * size / 16f, 3, age < 2 ? 2 : 0);
                return;
            }
            float fall=Mathf.Clamp01((wave.Age-wave.FallStart)/(float)PrismDuel.Wave.Gravity);
            center.y+=wave.Fall[x,y]*Cell*fall*fall;
            if(wave.Grow[x,y])
            {
                int k=0;
                while(k+1<GrowKeys.Length && GrowKeys[k+1]<=age*2) k++;
                int tile=GrowTiles[k];
                // GameMain.l2rg[4] clip 7: dormant ball hops upward slightly when popping out of its shell (ticks 328..348 -> age 9..19).
                if (age >= 9 && age <= 19)
                    center.y -= 7f * Mathf.Sin((age - 9) / 10f * Mathf.PI);
                Ball(center,-value,Cell,tile%4,tile/4);
                return;
            }
            Ball(center,value,Cell);
        }

        void DrawDuelBackground()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (art.TryGetValue(115047, out var midBg))
            {
                Sprite(115045, new Rect(0, 0, 256, 480), 0, 8, 128, 240);
                GUI.DrawTextureWithTexCoords(new Rect(256, 0, 288, 480), midBg, new Rect(0, 0, 9f, 15f));
                Sprite(115046, new Rect(544, 0, 256, 480), 0, 8, 128, 240);
            }
            else
            {
                Sprite(115045, new Rect(0, 0, 400, 480), 0, 0, 128, 256);
                Sprite(115046, new Rect(400, 0, 400, 480), 0, 0, 128, 256);
                Fill(new Rect(0, 0, 800, 480), new Color(1, 1, 1, .62f));
            }
        }

        void DrawBoard(PrismDuel board, float left, bool mine)
        {
            Color accent = mine ? Blue : Pink;
            var other = mine ? rival : player;
            int charaBase = (98 + (mine ? hero : Opponent)) * 1000;
            bool won = Finished && !board.Lost;
            int pose;
            if (Finished)
                pose = won ? (art.ContainsKey(charaBase + 3) ? 3 : 6) : 4;
            else if (clock < (mine ? leftUntil : rightUntil))
            {
                int timed = mine ? leftPose : rightPose;
                pose = art.ContainsKey(charaBase + timed) ? timed : (timed == 5 ? 1 : 0);
            }
            else if (board.Pending >= 12 && art.ContainsKey(charaBase + 8))
                pose = 8;
            else if (board.InDanger)
                pose = 7;
            else if (other != null && other.InDanger)
                pose = 6;
            else
                pose = 0;

            float bounceY = (!Finished && !Opening && board != null) ? board.BoardBounceOffset240 * 2f : 0f;
            Rect field = new Rect(left + 32f, FieldTop + bounceY, BoardWidth, FieldHeight);
            if (Mathf.Abs(bounceY) > .01f)
                Sprite(mine ? 115000 : 115001, new Rect(left, -16f + bounceY, 256, 512), 0, 0, 128, 256);
            else
                Sprite(mine ? 115000 : 115001, new Rect(left, 0, 256, 480), 0, 8, 128, 240);
            Fill(field, Ink);
            Sprite(charaBase + pose, field, 16, 24, 96, 208);
            Fill(field, new Color(.03f, .05f, .16f, .06f));
            if (!Finished && board.InDanger)
            {
                float dangerPulse = .08f + .07f * Mathf.Sin((float)clock * 11f);
                Fill(field, new Color(1f, .16f, .22f, dangerPulse));
            }
            if (Opening) return;
            int score = mine ? DisplayedPlayerBoardScore : board.Score;
            if (art.ContainsKey(115082))
            {
                float sx = mine ? left + 2f : left - 14f;
                Sprite(115082, new Rect(sx, 2, 68, 28), 0, 48, 36, 16);
                for (int i = 7; i >= 0; i--, score /= 10)
                {
                    int digit = score % 10;
                    Sprite(115082, new Rect(sx + 70f + i * 24f, 2, 26, 28), digit % 4 * 16, digit / 4 * 16, 16, 16);
                }
            }
            else Text(new Rect(left, 0, 256, 28), $"SCORE {score:D8}", accent, 18);
            if (Finished)
            {
                if (resultAge < .22)
                {
                    for (int x = 0; x < PrismDuel.Width; x++)
                    for (int y = 0; y < PrismDuel.VisibleHeight; y++)
                        DrawCell(board, left, x, y);
                }
                if (!DrawResult(won, field))
                {
                    var stripe = new Rect(field.x, field.center.y - 21, field.width, 42);
                    Fill(stripe, new Color(1, 1, 1, .93f));
                    Text(stripe, won ? "WIN" : "LOSE", accent, 24);
                }
                return;
            }
            for (int x = 0; x < PrismDuel.Width; x++)
            for (int y = 0; y < PrismDuel.VisibleHeight; y++)
                DrawCell(board, left, x, y, bounceY);
            if (!board.Settling)
            {
                float angle = board.DisplayTurn * Mathf.PI * .5f;
                float y = board.Y - (board.HalfRow ? .5f : 0);
                EntryBall(left, board.DisplayX, y, board.A, board.MovingFrame, bounceY);
                EntryBall(left, board.DisplayX + Mathf.Sin(angle), y + Mathf.Cos(angle), board.B, board.MovingFrame, bounceY);
            }
        }

        void EntryBall(float left, float x, float y, int color, int frame, float yOffset = 0f)
        {
            float cx = left + 32f + (x + .5f) * Cell;
            float above = y - PrismDuel.VisibleHeight;
            float cy = BoardTop - (above + .5f) * Cell;
            if (above > -.5f) cy = FieldTop - 7f;
            Ball(new Vector2(cx, cy + yOffset), color, Mathf.Lerp(Cell, 14f, (above + .5f) * 2f), frame);
        }

        const float PanelScale = 2f;
        void PreviewPair(float center, float top, float offset, float y, float size, int a, int b)
        {
            float x = center + offset * PanelScale;
            float mid = top + (y - 8) * PanelScale;
            float diameter = size * PanelScale;
            Ball(new Vector2(x, mid - diameter / 2), b, diameter);
            Ball(new Vector2(x, mid + diameter / 2), a, diameter);
        }

        void PanelNumber(float center, float y, int value, int places, float size, Color color)
        {
            if (art.Count == 0)
            {
                Text(new Rect(center - 40, y - size / 2, 80, size), value.ToString("D" + places), color, 18);
                return;
            }
            for (int i = 0; i < places; i++)
            {
                int digit = value % 10;
                value /= 10;
                float x = center + ((places - 1) * .5f - i) * size * .72f;
                Sprite(115096, new Rect(x - size / 2, y - size / 2, size, size),
                    digit % 4 * 32, digit / 4 * 32, 32, 32);
            }
        }

        void TimerDigit(float cx, float cy, int digit, float size)
        {
            if (art.ContainsKey(115107))
                Sprite(115107, new Rect(cx - size * .5f, cy - size * .5f, size, size),
                    digit % 4 * 16, digit / 4 * 16, 16, 16);
            else
                Sprite(115096, new Rect(cx - size * .5f, cy - size * .5f, size, size),
                    digit % 4 * 32, digit / 4 * 32, 32, 32);
        }

        void DrawPanel(float center = PanelCenterX)
        {
            const float top = 0f;
            Sprite(115020, new Rect(center - 138f, top, 276f, 480f), 59, 8, 138, 240);
            if (art.Count == 0)
            {
                Text(new Rect(center - 100, 12, 200, 28), "NEXT", Ink);
                Text(new Rect(center - 100, 224, 200, 24), "待落", Ink);
                Text(new Rect(center - 100, 336, 200, 32), "STAGE", Ink);
            }
            bool useAttackSheet = art.ContainsKey(115002) && art.ContainsKey(115003);
            for (int i = 0; i < 2; i++)
            {
                var b = i == 0 ? player : rival;
                float sign = i == 0 ? -1 : 1;
                int outgoing = (i == 0 ? rival : player).Pending;
                float pulse = outgoing > 0 ? 1 + .08f * Mathf.Sin((float)clock * 12) : 1;
                float py = 286f;
                if (useAttackSheet)
                {
                    int sheet = i == 0 ? 115002 : 115003;
                    for (int j = 2; j >= 0; j--, outgoing /= 10)
                    {
                        int digit = outgoing % 10;
                        float px = i == 0 ? (center - 106f + j * 28f) : (center + 50f + j * 28f);
                        var rect = Zoom(new Rect(px - 15f, py - 16f, 30f, 32f), pulse);
                        Sprite(sheet, rect, digit % 4 * 16, digit / 4 * 16, 16, 16);
                    }
                    float arrowX = i == 0 ? (center - 18f) : (center + 18f);
                    var arrowRect = Zoom(new Rect(arrowX - 14f, py - 15f, 28f, 30f), pulse);
                    Sprite(sheet, arrowRect, 32, 32, 16, 16);
                }
                else
                {
                    for (int j = 2; j >= 0; j--, outgoing /= 10)
                    {
                        int digit = outgoing % 10;
                        float px = center + sign * 80f + (j - 1) * 28f;
                        var rect = Zoom(new Rect(px - 18f, py - 18f, 36f, 36f), pulse);
                        if (i == 0) Sprite(115085 + digit, rect, 0, 0, 32, 32);
                        else Sprite(115096, rect, digit % 4 * 32, digit / 4 * 32, 32, 32);
                    }
                    Text(new Rect(center + sign * 22f - 14f, py - 17f, 28f, 34f), i == 0 ? "▶" : "◀", i == 0 ? Blue : Pink, 20);
                }
                if (openingTime < 2.56f || Finished) continue;
                PreviewPair(center, top, sign * 44, 44, 20, b.NextA, b.NextB);
                PreviewPair(center, top, sign * 20, 54, 14, b.LaterA, b.LaterB);
                PreviewPair(center, top, sign * 12, 82, 14, b.ThirdA, b.ThirdB);
            }
            PanelNumber(center, 400f, stage, 1, 62f, Ink);
            int seconds = player.GameSeconds;
            if (art.Count == 0)
                Text(new Rect(center - 60, 434, 120, 28), $"{seconds / 60:00}:{seconds % 60:00}", Ink, 20);
            else
            {
                int mins = seconds / 60, secs = seconds % 60;
                const float ty = 446f, ts = 30f;
                TimerDigit(center - 72f, ty, (mins / 10) % 10, ts);
                TimerDigit(center - 37f, ty, mins % 10, ts);
                TimerDigit(center + 37f, ty, (secs / 10) % 10, ts);
                TimerDigit(center + 72f, ty, secs % 10, ts);
            }
        }

        string BestKey => "PrismDuel.Editor.ClearRanking.v1.";
        struct Record { internal string initials; internal int points, level, chara; internal bool hard; }
        readonly List<Record> ranks=new List<Record>();
        readonly char[] entryInitials = { 'Y', 'O', 'U' };
        bool recorded;
        int place;

        internal bool ShouldAutoExit { get; private set; }

        bool CompleteUnpluggedRound()
        {
            Companion?.State?.SkipUnplugExit();
            if (!recorded) RecordResult(cancelled: false);
            if (testing)
            {
                Companion?.State?.ResetSession();
                Enter(Page.Character);
                return false;
            }
            ShouldAutoExit = true;
            return true;
        }

        string CurrentInitials => new string(entryInitials);

        void CycleInitial(int slot, int delta)
        {
            if (Finished && !CanAdvance && !PartnerMode && resultAge >= ResultDelay + 15.5)
                resultAge = Math.Min(resultAge, ResultDelay + 16.5);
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
            bool matchWon = !cancelled && player != null && !player.Lost && rival != null && rival.Lost;
            bool cleared = !PartnerMode && matchWon && !CanAdvance;
            int maxChain = player?.MaxChain ?? 0;

            if (!testing && PartnerMode && LovePlusMiniGameControllerState.Application.Created)
                LovePlusMiniGameControllerState.Application.RecordOutcome(matchWon ? 5 : 1, failedEarly: !matchWon);

            if (!testing && saveState != null)
            {
                var rec = new LovePlusLoverMiniGameRecords(saveState);
                int r = rec.RecordPazzleSession(!PartnerMode, courseB, cancelled, PartnerMode ? matchWon : cleared,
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

        const float Unit = 2f;
        void Plate(int key,float x,float y,float width,float height,bool flip=false)
        {
            if(Event.current.type!=EventType.Repaint || !art.TryGetValue(key,out var tex)) return;
            GUI.DrawTextureWithTexCoords(new Rect((x-width/2)*Unit,(y-height/2)*Unit,width*Unit,height*Unit),
                tex,flip?new Rect(1,0,-1,1):new Rect(0,0,1,1));
        }

        void ScoreDigits(int value,int key,float x,float y,float step,float size,int places=8)
        {
            for(int i=places-1;i>=0;i--)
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
            Plate(courseB?118001:118000,74,y-14,32,32);
            ScoreDigits(PlayerTotal,118006,102,y-15,29,60,8);
            Plate(118016+stage,200,y+37,256,32);
            if(recorded && place==0 && t>.84f)
            {
                float z=1+.15f*Mathf.Sin(Mathf.Clamp01((t-.84f)/.3f)*Mathf.PI);
                Plate(118004,200,53,256*z,64*z);
                Plate(118002,60,56,64*z,64*z);
                Plate(118003,340,56,64*z,64*z);
            }
        }

        void RankingInitials(string initials, float x, float y, int activeSlot = -1, bool blinkOn = true)
        {
            string norm = LovePlusLoverMiniGameRecords.NormalizeInitials(initials);
            bool hasGlyphs = art.ContainsKey(117072) && art.ContainsKey(117082);
            if (!hasGlyphs)
            {
                Text(new Rect((x - 24) * Unit, (y - 14) * Unit, 56 * Unit, 28 * Unit), norm, Ink, 18);
                return;
            }
            for (int c = 0; c < 3; c++)
            {
                if (c == activeSlot && !blinkOn) continue;
                char ch = norm[c];
                int glyph = ch >= '0' && ch <= '9' ? 117072 + (ch - '0')
                          : ch >= 'A' && ch <= 'Z' ? 117082 + (ch - 'A')
                          : 117082;
                float gx = x - 16 + c * 16;
                Plate(glyph, gx, y, 24, 24);
                if (c == activeSlot)
                    Fill(new Rect((gx - 9f) * Unit, (y + 11f) * Unit, 18f * Unit, 2.5f * Unit), new Color(1f, .42f, .18f, .95f));
            }
        }

        void RankingPage(float t)
        {
            if(ranks.Count==0) LoadRanksFromSaveOrPrefs();
            if(art.TryGetValue(117071,out var bg))
                GUI.DrawTextureWithTexCoords(new Rect(0,0,400*Unit,240*Unit),bg,new Rect(0,0,12.5f,7.5f));
            if(!DrawLayout(117004,0,t*ResourceHz,200*Unit,20*Unit,Unit))
                Plate(117108,200,20,256,64);
            bool blinkLetter = ((int)(t * 5f) & 1) == 0;
            for(int i=0;i<ranks.Count;i++)
            {
                var row=ranks[i];
                float arrival=.7f+.48f*(ranks.Count-1-i);
                if(t<arrival) continue;
                float y=60+40*i+40*(1-Mathf.Clamp01((t-arrival)/.35f));
                if(y>262) continue;
                float x=180+8*i;
                int frame=i==place && t>3.4f && (int)(t*3)%2==0 ? 117115 : 117113;
                Plate(frame,x-175,y,32,64);
                Plate(frame,x+175,y,32,64,true);
                Plate(frame+1,x,y,318,64);
                Plate(117117+i,x-150,y,64,32);
                RankingInitials(row.initials ?? "KON", x - 105, y, i == place ? initialCursorSlot : -1, blinkLetter);
                ScoreDigits(row.points,117122+10*i,x-65,y,15.5f,28,8);
                Plate(row.hard?117182:117181,x+64,y,30,30);
                // 117/172..180 are 128x32 plates with STAGE N + balls left-aligned at x=2..80 (..114 for Stage 7).
                Plate(117171+Mathf.Clamp(row.level,1,7),x+142,y,128,32);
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
                Fill(new Rect(275,300,250,42),new Color(0,0,0,.7f));
                Text(new Rect(275,300,250,42),$"SCORE  {PlayerTotal:D8}",Color.white,24);
            }
        }

        static readonly int[] StageBonusTimeX = { 27, 43, 54, 67, 83 };
        static readonly int[] StageBonusChainX = { 67, 83 };
        static readonly int[] StageBonusPendingX = { 51, 67, 83 };
        static readonly int[] StageBonusTotalX = { -70, -50, -30, -10, 10, 30, 50, 70 };

        void DrawStageBonusPage(float bonusAge)
        {
            // FUN_00525afc / FUN_005265a0..FUN_00527020: 1P Solo Stage Bonus breakdown over the duel stage.
            DrawDuelBackground();
            DrawBoard(player, BoardLeft1P, true);
            DrawBoard(rival, BoardLeft2P, false);
            DrawPanel(PanelCenterX);
            Fill(new Rect(0, 0, 400f * Unit, 240f * Unit), new Color(0f, 0f, .06f, .36f));

            int rawElapsedSec = Math.Min(3599, Math.Max(0, player?.StageTicks ?? 0) / 60);
            int rawChain = Math.Max(0, player?.MaxChain ?? 0);
            int rawPending = Math.Max(0, rival?.Pending ?? 0);
            int timeBonus = Math.Max(1, 3600 - rawElapsedSec);
            int chainBonus = 10 * rawChain;
            int pendingBonus = 10 * rawPending;

            // 3-phase tally animation (time -> max chain -> remaining garbage -> star fly-up into 1P score)
            float p1 = Mathf.Clamp01((bonusAge - .35f) / .85f);
            float p2 = Mathf.Clamp01((bonusAge - 1.35f) / .70f);
            float p3 = Mathf.Clamp01((bonusAge - 2.20f) / .70f);

            int shownSec = Mathf.RoundToInt(Mathf.Lerp(rawElapsedSec, 0f, p1));
            int shownChain = Mathf.RoundToInt(Mathf.Lerp(rawChain, 0f, p2));
            int shownPending = Mathf.RoundToInt(Mathf.Lerp(rawPending, 0f, p3));
            int shownTotal = Mathf.RoundToInt(timeBonus * p1 + chainBonus * p2 + pendingBonus * p3);

            float dropIn = 1f - Mathf.SmoothStep(0f, 1f, bonusAge / .28f);
            float cardY = 120f - dropIn * 140f;

            if (art.ContainsKey(115084))
            {
                Plate(115084, 200f, cardY, 256f, 256f);
            }
            else
            {
                Fill(new Rect((200f - 102f) * Unit, (cardY - 108f) * Unit, 204f * Unit, 216f * Unit), new Color(1f, .97f, .84f, .96f));
                Text(new Rect((200f - 96f) * Unit, (cardY - 96f) * Unit, 192f * Unit, 32f * Unit), "STAGE BONUS", Pink, 26);
            }

            // Row 1: CLEAR TIME (MM:SS) at y = cardY - 38 (DAT_00800ce0)
            int mm = Mathf.Clamp(shownSec / 60, 0, 59), ss = Mathf.Clamp(shownSec % 60, 0, 59);
            float rowTimeY = cardY - 38f;
            Plate(115085 + mm / 10, 200f + StageBonusTimeX[0], rowTimeY, 24f, 24f);
            Plate(115085 + mm % 10, 200f + StageBonusTimeX[1], rowTimeY, 24f, 24f);
            if (art.ContainsKey(115095))
                Plate(115095, 200f + StageBonusTimeX[2], rowTimeY, 24f, 24f);
            else
                Text(new Rect((200f + StageBonusTimeX[2] - 8f) * Unit, (rowTimeY - 12f) * Unit, 16f * Unit, 24f * Unit), ":", Blue, 22);
            Plate(115085 + ss / 10, 200f + StageBonusTimeX[3], rowTimeY, 24f, 24f);
            Plate(115085 + ss % 10, 200f + StageBonusTimeX[4], rowTimeY, 24f, 24f);

            // Row 2: MAX CHAIN (2 digits, leading zero suppressed) at y = cardY - 13 (DAT_00800cbc)
            float rowChainY = cardY - 13f;
            int clampedChain = Mathf.Clamp(shownChain, 0, 99);
            if (clampedChain >= 10)
                Plate(115085 + clampedChain / 10, 200f + StageBonusChainX[0], rowChainY, 24f, 24f);
            Plate(115085 + clampedChain % 10, 200f + StageBonusChainX[1], rowChainY, 24f, 24f);

            // Row 3: REMAINING GARBAGE (3 digits, leading zeros suppressed) at y = cardY + 12 (DAT_00800cf4)
            float rowPendingY = cardY + 12f;
            int clampedPending = Mathf.Clamp(shownPending, 0, 999);
            if (clampedPending >= 100)
                Plate(115085 + clampedPending / 100, 200f + StageBonusPendingX[0], rowPendingY, 24f, 24f);
            if (clampedPending >= 10)
                Plate(115085 + (clampedPending / 10) % 10, 200f + StageBonusPendingX[1], rowPendingY, 24f, 24f);
            Plate(115085 + clampedPending % 10, 200f + StageBonusPendingX[2], rowPendingY, 24f, 24f);

            // Row 4: TOTAL STAGE BONUS (8 gold digits 115/108..117) at y = cardY + 78 (DAT_00800d00)
            float rowTotalY = cardY + 78f;
            int totalDigitsKey = art.ContainsKey(115108) ? 115108 : 115085;
            int remTotal = Mathf.Clamp(shownTotal, 0, 99999999);
            for (int d = 7; d >= 0; d--, remTotal /= 10)
                Plate(totalDigitsKey + remTotal % 10, 200f + StageBonusTotalX[d], rowTotalY, 28f, 28f);

            // Phase 4 (FUN_00525d0c / FUN_00529cf0): 8 bonus stars fly up into 1P's top-left SCORE counter
            if (bonusAge >= 3.0f && bonusAge < 4.2f)
            {
                Vector2 scoreTarget = new Vector2(180f, 16f);
                for (int i = 0; i < 8; i++)
                {
                    float st = (bonusAge - 3.0f - i * .055f) / .55f;
                    if (st <= 0f || st >= 1.25f) continue;
                    Vector2 startPt = new Vector2((200f + StageBonusTotalX[i]) * Unit, rowTotalY * Unit);
                    if (st < 1f)
                    {
                        float u = st * st * (3f - 2f * st);
                        Vector2 cur = Vector2.Lerp(startPt, scoreTarget, u);
                        cur.y -= 36f * Mathf.Sin(u * Mathf.PI);
                        DrawLayout(31, i & 3, 0f, cur.x, cur.y, Unit * 1.15f);
                    }
                    else
                    {
                        DrawLayout(28, 0, (st - 1f) * 4f * ResourceHz, scoreTarget.x, scoreTarget.y, 1.15f);
                    }
                }
            }
        }

        static readonly (int id,int x)[] GameOverGlyphs =
            {(10,-97),(8,-64),(11,-39),(9,-11),(12,15),(14,43),(9,71),(13,97)};

        void DrawSpecialOrStageClear(float tick)
        {
            const float cx = 200f * Unit, cy = 120f * Unit;
            if (!CanAdvance)
            {
                if (stage == 7 && HasGroup(113000, 0, 2))
                {
                    for (int i = 0; i < 4; i++) DrawLayout(113000 + i, 0, tick, cx, cy, Unit);
                    return;
                }
                if (stage == 6 && HasGroup(112000, 0, 2))
                {
                    for (int i = 0; i < 4; i++) DrawLayout(112000 + i, 0, tick, cx, cy, Unit);
                    return;
                }
                if (stage >= 5 && HasGroup(110000, 0, 2))
                {
                    for (int i = 0; i < 3; i++) DrawLayout(110000 + i, 0, tick, cx, cy, Unit);
                    return;
                }
            }
            DrawLayout(114000,0,tick,cx,cy,Unit);
            DrawLayout(114001,0,tick,cx,cy,Unit);
            DrawLayout(114002,0,tick,cx,cy,Unit);
            DrawLayout(114003,stage-1,tick,cx,cy,Unit);
        }

        void DrawEnding(float age)
        {
            const float totalAt=9.45f,rankAt=15.5f;
            const float endW = 400f * Unit, endH = 240f * Unit, cx = 200f * Unit, cy = 120f * Unit;
            if(Event.current.type!=EventType.Repaint) return;
            var matte=new Color(.075f,.095f,.15f);
            GUI.BeginGroup(new Rect(0,0,endW,endH));
            try
            {
                float tick=age*ResourceHz;
                if (PartnerMode)
                {
                    if (!DrawLayout(14, 0, Mathf.Min(34f, tick), cx, cy, Unit))
                    {
                        if (art.ContainsKey(118005)) Plate(118005, 200, 120, 512, 256);
                        else Fill(new Rect(0, 0, endW, endH), matte);
                    }
                    bool won = !player.Lost && rival.Lost;
                    int p1Pose = won ? (art.ContainsKey((98 + hero) * 1000 + 3) ? 3 : 6) : 4;
                    int p2Pose = won ? 4 : (art.ContainsKey((98 + Opponent) * 1000 + 3) ? 3 : 6);
                    Sprite((98 + hero) * 1000 + p1Pose, new Rect(32, 32, 192, 416), 16, 24, 96, 208);
                    Sprite((98 + Opponent) * 1000 + p2Pose, new Rect(576, 32, 192, 416), 16, 24, 96, 208);
                    DrawLayout(109007, tick < 10f ? 0 : 1, tick < 10f ? tick : 0f, cx, 110f, 1.75f);
                    DrawLayout(109008, 0, tick, cx, 210f, 1.8f);
                    bool p1Emblem = DrawLayout(won ? 32 : 12, tick < 100 ? 0 : 1, tick < 100 ? tick : tick - 100, 128, 300, 2f);
                    bool p2Emblem = DrawLayout(won ? 12 : 32, tick < 100 ? 0 : 1, tick < 100 ? tick : tick - 100, 672, 300, 2f);
                    if (!p1Emblem || !p2Emblem)
                        Text(new Rect(0, 95, endW, 72), won ? "YOU  WIN!" : "YOU  LOSE", won ? Color.yellow : Pink, 42);
                    if (art.ContainsKey(118016) && art.ContainsKey(118006))
                    {
                        Plate(118016, 200, 196, 320, 68);
                        ScoreDigits(PlayerTotal, 118006, 128, 195, 20.5f, 40f, 8);
                    }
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
                    Fill(new Rect(0,0,endW,endH),matte);
                    string banner = player.Lost ? "GAME OVER" : (!CanAdvance && stage >= 5 ? "ALL STAGE CLEAR!" : $"STAGE {stage} CLEAR");
                    Text(new Rect(0,130,endW,90),banner,Color.white,42);
                    Text(new Rect(0,240,endW,70),$"SCORE  {PlayerTotal:D8}",Color.yellow,32);
                    return;
                }
                if(!player.Lost && age<3.5f)
                {
                    DrawSpecialOrStageClear(tick);
                    return;
                }
                if(CanAdvance)
                {
                    DrawStageBonusPage(age - 3.5f);
                    return;
                }
                if(!player.Lost) age=Mathf.Max(totalAt,age+totalAt-3.5f);
                if(age<totalAt)
                {
                    // Keep the finished duel board visible underneath while the green curtain (ticks 0..72) slides down.
                    if (tick < 72f)
                    {
                        DrawDuelBackground();
                        DrawBoard(player, BoardLeft1P, true);
                        DrawBoard(rival, BoardLeft2P, false);
                        DrawPanel(PanelCenterX);
                    }
                    DrawLayout(111000,0,tick,cx,cy,Unit);
                    if(tick>72)
                    {
                        float text=tick-72;
                        DrawLayout(111002,text<51?0:1,text<51?text:text-51,cx,cy,Unit);
                        DrawLayout(111001,0,text,cx,cy,Unit);
                        for(int k=0;k<3;k++) DrawLayout(111003,k,text,cx,cy,Unit);
                    }
                }
                else if(age<rankAt) TotalPage(age-totalAt);
                else RankingPage(age-rankAt);
                float fade=1-Mathf.Min(Mathf.Abs(age-totalAt),Mathf.Abs(age-rankAt))/.38f;
                if(fade>0) Fill(new Rect(0,0,endW,endH),new Color(1,1,1,fade));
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
