using UnityEngine;

namespace LovePlus.Demo.Experiments
{
    public sealed partial class PrismDuelView
    {
        internal bool RequestPack;
        internal bool RequestTestReload;
        internal bool AtStart => page==Page.Instructions || page==Page.TestSetup;
        Font mobileFont;
        int dx,dy;
        bool quit;
        int holdDir, holdFrames;
        const int DasFrames = 12, ArrFrames = 3;
        bool boardTouchActive, boardSwiped, boardSoftDropping;
        int boardTouchId = -99;
        Vector2 boardTouchStartUi;
        int boardAnchorCol;
        int initialCursorSlot;
        const float Height=240*Unit, Rail=150;
        static readonly Rect Left=new Rect(-470,0,66,70), Right=new Rect(-400,0,66,70),
            Down=new Rect(-436,76,68,68), Up=new Rect(-436,-76,68,68),
            A=new Rect(395,-26,76,78), B=new Rect(338,64,76,78);

        // Portrait Partner VS button positions (300 x 578 logical frame, matching TwinBee/Kung-Fu)
        static readonly Rect PLeft=new Rect(-140,486,44,44), PRight=new Rect(-52,486,44,44),
            PUp=new Rect(-96,448,44,38), PDown=new Rect(-96,530,44,38),
            PA=new Rect(92,474,50,50), PB=new Rect(34,512,50,50);

        internal void OpenMobile(PrismMobileArt source,Font font)
        {
            mobileFont=font;
            Populate(source.LoadTexture,source.LoadLayout,source.AllowFallback);
            if(!source.AllowFallback && (!layouts.ContainsKey(12) || !layouts.ContainsKey(19) || !layouts.ContainsKey(25) || !layouts.ContainsKey(32) || !HasEnding || !HasGroup(114000,0,3) || !layouts.ContainsKey(17) || !layouts.ContainsKey(18)))
                throw new System.IO.InvalidDataException("Missing duel layouts");
            Enter(testing ? Page.TestSetup : Page.Instructions);
        }

        internal static Rect Safe(float w,float h,Rect area)
        {
            float x=Mathf.Max(area.xMin,w-area.xMax);
            float y=Mathf.Max(area.yMin,h-area.yMax);
            return new Rect(x,y,w-2*x,h-2*y);
        }

        static float Scale(Rect safe) => Mathf.Min(safe.width/(656+2*Rail),safe.height/480);
        static float PortraitScale(Rect safe) => Mathf.Min(safe.width/300f,safe.height/578f);
        bool Playing => page==Page.Duel && !Finished && !paused && !Opening && Companion?.State?.Unplugged != true && Companion?.State?.Chanting != true;

        Rect ActiveLeft => PartnerMode ? PLeft : Left;
        Rect ActiveRight => PartnerMode ? PRight : Right;
        Rect ActiveDown => PartnerMode ? PDown : Down;
        Rect ActiveUp => PartnerMode ? PUp : Up;
        Rect ActiveA => PartnerMode ? PA : A;
        Rect ActiveB => PartnerMode ? PB : B;

        Vector2 ScreenToUi(Vector2 screenPos, Rect safe)
        {
            screenPos.y = Screen.height - screenPos.y;
            if (!PartnerMode) return (screenPos - safe.center) / Scale(safe);
            float s = PortraitScale(safe);
            var origin = new Vector2(safe.center.x, safe.center.y - 289f * s);
            return (screenPos - origin) / s;
        }

        bool IsRectHeld(Rect r, Rect safe)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) continue;
                if (r.Contains(ScreenToUi(t.position, safe))) return true;
            }
            if (Input.touchCount == 0 && Input.GetMouseButton(0))
                return r.Contains(ScreenToUi(Input.mousePosition, safe));
            return false;
        }

        static float GamepadAxisX()
        {
            try { return Input.GetAxisRaw("Horizontal"); }
            catch { return 0f; }
        }

        static float GamepadAxisY()
        {
            try { return Input.GetAxisRaw("Vertical"); }
            catch { return 0f; }
        }

        partial void StepMobileRepeatTick()
        {
            if (player == null || !Playing || player.Settling)
            {
                holdDir = 0; holdFrames = 0; boardSoftDropping = false;
                if (player != null) player.SoftDrop = false;
                return;
            }
            var safe = Safe(Screen.width, Screen.height, Screen.safeArea);
            float gx = GamepadAxisX(), gy = GamepadAxisY();
            bool leftHeld = IsRectHeld(ActiveLeft, safe) || Input.GetKey(KeyCode.LeftArrow) || gx < -.5f;
            bool rightHeld = !leftHeld && (IsRectHeld(ActiveRight, safe) || Input.GetKey(KeyCode.RightArrow) || gx > .5f);
            player.SoftDrop = boardSoftDropping || IsRectHeld(ActiveDown, safe) || Input.GetKey(KeyCode.DownArrow) || gy < -.5f;

            int dir = leftHeld ? -1 : rightHeld ? 1 : 0;
            if (dir == 0 || dir != holdDir)
            {
                holdDir = dir;
                holdFrames = 0;
                return;
            }
            holdFrames++;
            if (holdFrames == 1 && (gx < -.5f || gx > .5f))
            {
                int px = player.X;
                if (player.Move(dir, 0, 0) && player.X != px) Sound?.Cue(2);
                return;
            }
            if (holdFrames >= DasFrames && (holdFrames - DasFrames) % ArrFrames == 0)
            {
                int prevX = player.X;
                if (player.Move(dir, 0, 0) && player.X != prevX) Sound?.Cue(2);
            }
        }

        static Rect PartnerAnswerRect(int i) => new Rect(-120, 294 + 34 * i, 240, 28);
        static readonly Rect PartnerPortraitTouch = new Rect(-137, 250, 274, 150);

        Rect PlayerBoardUiRect => PartnerMode
            ? new Rect(-150f + 17f * (300f / 656f), 18f + 44f * (300f / 656f), 192f * (300f / 656f), 384f * (300f / 656f))
            : new Rect(-328f + 17f, -240f + 44f, 192f, 384f);

        void HandleBoardGesture(Vector2 uiPoint, int pointerId, TouchPhase phase)
        {
            var boardRect = PlayerBoardUiRect;
            float colW = boardRect.width / PrismDuel.Width;
            if (phase == TouchPhase.Began)
            {
                if (!boardTouchActive && boardRect.Contains(uiPoint))
                {
                    boardTouchActive = true;
                    boardTouchId = pointerId;
                    boardTouchStartUi = uiPoint;
                    boardAnchorCol = player.X;
                    boardSwiped = false;
                    boardSoftDropping = false;
                }
                return;
            }
            if (!boardTouchActive || pointerId != boardTouchId) return;
            if (phase == TouchPhase.Moved || phase == TouchPhase.Stationary)
            {
                Vector2 delta = uiPoint - boardTouchStartUi;
                int colOffset = Mathf.RoundToInt(delta.x / Mathf.Max(8f, colW));
                int targetCol = Mathf.Clamp(boardAnchorCol + colOffset, 0, PrismDuel.Width - 1);
                while (player.X != targetCol)
                {
                    int step = targetCol > player.X ? 1 : -1;
                    if (!player.Move(step, 0, 0)) break;
                    Sound?.Cue(2);
                    boardSwiped = true;
                }
                if (delta.y > colW * 1.15f)
                {
                    boardSoftDropping = true;
                    boardSwiped = true;
                }
                else
                {
                    boardSoftDropping = false;
                }
                return;
            }
            if (phase == TouchPhase.Ended || phase == TouchPhase.Canceled)
            {
                Vector2 delta = uiPoint - boardTouchStartUi;
                boardSoftDropping = false;
                boardTouchActive = false;
                boardTouchId = -99;
                if (phase == TouchPhase.Canceled) return;
                if (!boardSwiped && delta.y < -colW * 1.35f)
                {
                    player.QuickDrop();
                    return;
                }
                if (!boardSwiped && delta.magnitude < colW * .8f)
                {
                    int prevR = player.Rotation;
                    int turn = uiPoint.x >= boardRect.center.x ? 1 : -1;
                    if (player.Move(0, 0, turn) && player.Rotation != prevR) Sound?.Cue(3);
                }
            }
        }

        internal void Touch()
        {
            var safe = Safe(Screen.width, Screen.height, Screen.safeArea);
            float sc = PartnerMode ? PortraitScale(safe) : Scale(safe);
            if (sc <= 0) return;

            if (Finished && !CanAdvance && place >= 0 && resultAge >= ResultDelay + 15.5)
            {
                if (Input.GetKeyDown(KeyCode.LeftArrow)) initialCursorSlot = (initialCursorSlot + 2) % 3;
                if (Input.GetKeyDown(KeyCode.RightArrow)) initialCursorSlot = (initialCursorSlot + 1) % 3;
                if (Input.GetKeyDown(KeyCode.UpArrow)) CycleInitial(initialCursorSlot, -1);
                if (Input.GetKeyDown(KeyCode.DownArrow)) CycleInitial(initialCursorSlot, 1);
            }

            if (PartnerMode && page == Page.Duel && !paused && !Finished)
            {
                if (Input.touchCount == 0 && Input.GetMouseButtonDown(0))
                    CheckPartnerTouch(ScreenToUi(Input.mousePosition, safe));
                for (int i = 0; i < Input.touchCount; i++)
                {
                    var t = Input.GetTouch(i);
                    if (t.phase == TouchPhase.Began) CheckPartnerTouch(ScreenToUi(t.position, safe));
                }
            }

            if (!Playing || player.Settling) { boardTouchActive = false; boardSoftDropping = false; return; }

            // Hardware Bluetooth Gamepad buttons
            if (Input.GetKeyDown(KeyCode.JoystickButton1) || Input.GetKeyDown(KeyCode.Z))
            {
                int r = player.Rotation;
                if (player.Move(0, 0, 1) && player.Rotation != r) Sound?.Cue(3);
            }
            if (Input.GetKeyDown(KeyCode.JoystickButton0) || Input.GetKeyDown(KeyCode.X))
            {
                int r = player.Rotation;
                if (player.Move(0, 0, -1) && player.Rotation != r) Sound?.Cue(3);
            }
            if (Input.GetKeyDown(KeyCode.JoystickButton3) || Input.GetKeyDown(KeyCode.UpArrow))
                player.QuickDrop();

            if (Input.touchCount == 0)
            {
                var mp = ScreenToUi(Input.mousePosition, safe);
                if (Input.GetMouseButtonDown(0))
                {
                    if (!Press(mp)) HandleBoardGesture(mp, -1, TouchPhase.Began);
                }
                else if (Input.GetMouseButton(0))
                {
                    HandleBoardGesture(mp, -1, TouchPhase.Moved);
                }
                else if (Input.GetMouseButtonUp(0))
                {
                    HandleBoardGesture(mp, -1, TouchPhase.Ended);
                }
            }
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                var tp = ScreenToUi(t.position, safe);
                if (t.phase == TouchPhase.Began)
                {
                    if (!Press(tp)) HandleBoardGesture(tp, t.fingerId, TouchPhase.Began);
                }
                else
                {
                    HandleBoardGesture(tp, t.fingerId, t.phase);
                }
            }
        }

        void CheckPartnerTouch(Vector2 point)
        {
            if (Companion == null) return;
            if (Companion.Chat?.Asking == true && Companion.Speaking?.Options.Length == 3)
            {
                for (int i = 0; i < 3; i++)
                    if (PartnerAnswerRect(i).Contains(point)) { Companion.ReplyQuestion(i); return; }
                return;
            }
            if (PartnerPortraitTouch.Contains(point)) Companion.TryTouchPortrait(point);
        }

        bool Press(Vector2 point)
        {
            if (player.Settling) return false;
            int x = player.X, r = player.Rotation;
            bool hitButton = true;
            if (ActiveLeft.Contains(point)) { player.Move(-1, 0, 0); holdDir = -1; holdFrames = 0; }
            else if (ActiveRight.Contains(point)) { player.Move(1, 0, 0); holdDir = 1; holdFrames = 0; }
            else if (ActiveA.Contains(point)) player.Move(0, 0, 1);
            else if (ActiveB.Contains(point)) player.Move(0, 0, -1);
            else if (ActiveUp.Contains(point)) player.QuickDrop();
            else if (ActiveDown.Contains(point)) player.SoftDrop = true;
            else hitButton = false;
            if (x != player.X) Sound?.Cue(2);
            if (r != player.Rotation) Sound?.Cue(3);
            return hitButton;
        }

        internal void Suspend()
        {
            if (page == Page.Duel && !Finished && !paused) { quit = false; Toggle(); }
        }

        internal bool Back()
        {
            Sound?.Cue(5);
            if (page == Page.TestSetup || page == Page.Instructions) return true;
            dx = dy = 0;
            if (page == Page.Orientation && testing) { Enter(Page.TestSetup); return false; }
            if (page != Page.Duel) Enter(page - 1);
            else if (Finished) return true;
            else if (paused) Toggle();
            else Suspend();
            return false;
        }

        bool Advance()
        {
            if (page != Page.Duel) Confirm();
            else if (Finished)
            {
                if (resultAge < ResultDelay) resultAge = ResultDelay;
                else if (CanAdvance) { stage++; StartRound(true); BeginOpening(false); }
                else if (PartnerMode) return true;
                else if (resultAge < ResultDelay + 9.45) resultAge = ResultDelay + 10.3;
                else if (resultAge < ResultDelay + 15.5) resultAge = ResultDelay + 16.5;
                else Enter(Page.Character);
            }
            else if (paused)
            {
                if (quit) return true;
                Toggle();
            }
            return false;
        }

        static readonly Color KeyShadow=new Color(.02f,.15f,.34f);
        static readonly Color KeyBlue=new Color(.03f,.48f,.90f);
        static readonly Color KeySky=new Color(.27f,.80f,1f);
        static readonly Color KeyGold=new Color(1f,.61f,.12f);
        static void Round(Rect r,Color color,float radius)
        {
            GUI.DrawTexture(r,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,color,0,radius);
        }

        bool Held(Rect r)
        {
            var safe=Safe(Screen.width,Screen.height,Screen.safeArea);
            return IsRectHeld(r, safe);
        }

        bool KeyCap(Rect hit,string label)
        {
            if(Event.current.type==EventType.Repaint)
            {
                bool down=Held(hit);
                bool round=hit==A || hit==B || hit==PA || hit==PB;
                float height=round ? hit.width-6 : hit.height-7;
                float radius=round ? height/2 : Mathf.Min(19,height/2);
                var r=new Rect(hit.x+2,hit.y+(down?4:0),hit.width-4,height);
                if(!down) Round(new Rect(r.x,r.y+4,r.width,r.height),KeyShadow,radius);
                Round(r,Color.white,radius);
                r=Zoom(r,.94f);
                Round(r,round?KeyGold:KeyBlue,radius*.94f);
                r=Zoom(r,round?.89f:.92f);
                Round(r,round?(down?new Color(1,.87f,.58f):Color.white):(down?KeyBlue:KeySky),radius*.84f);
                if(!round && !down)
                    Round(new Rect(r.x,r.y+r.height*.21f,r.width,r.height*.79f),new Color(.06f,.58f,.95f),radius*.68f);
                bool rotation=label=="A" || label=="B";
                int size=rotation?(hit.width<60?22:32):label.Length==1?22:label.Length>=5?13:16;
                if(rotation) r.y-=4;
                var textColor=round?KeyShadow:Color.white;
                if(!round) Text(new Rect(r.x,r.y+2,r.width,r.height),label,KeyBlue,size);
                Text(r,label,textColor,size);
                if(rotation && hit.width>=60) Text(new Rect(r.x,r.center.y+15,r.width,16),label=="A"?"右转":"左转",KeyBlue,12);
            }
            return Hit(hit);
        }

        static readonly string[] TestPartners = { "单人闯关", "爱花对战", "凛子对战", "宁宁对战" };

        bool DrawTestSetup(Rect safe)
        {
            float scale = Scale(safe);
            GUI.matrix = Matrix4x4.TRS(safe.center, Quaternion.identity, new Vector3(scale, scale, 1));
            Fill(new Rect(-340, -210, 680, 420), new Color(.05f, .10f, .20f, .96f));
            Text(new Rect(-300, -196, 600, 36), "对战方块测试（不影响恋爱存档和排行榜）", Color.yellow, 22);

            Text(new Rect(-310, -138, 120, 34), "模式 / 搭档", Color.white, 17);
            for (int i = 0; i < 4; i++)
            {
                bool sel = partner == i - 1;
                if (Button(new Rect(-175 + i * 122, -140, 114, 38), TestPartners[i], sel ? KeyGold : Blue))
                {
                    partner = i - 1;
                    RefreshRosterAndUnlocks();
                    RequestTestReload = true;
                }
            }

            if (!PartnerMode)
            {
                Text(new Rect(-310, -82, 120, 34), "路线难度", Color.white, 17);
                if (Button(new Rect(-175, -84, 114, 38), "初级 (5关)", !courseB ? KeyGold : Blue)) { courseB = false; if (testStartStage > 5) testStartStage = 5; }
                if (Button(new Rect(-53, -84, 150, 38), "上级 (含隐藏7关)", courseB ? KeyGold : Blue)) courseB = true;
                if (Button(new Rect(109, -84, 200, 38), forceSecrets ? "隐藏条件：强制开启" : "隐藏条件：按原版连锁", forceSecrets ? KeyGold : Blue))
                    forceSecrets = !forceSecrets;

                Text(new Rect(-310, -26, 120, 34), "起始关卡", Color.white, 17);
                int maxStg = courseB ? 7 : 5;
                for (int s = 1; s <= maxStg; s++)
                    if (Button(new Rect(-175 + (s - 1) * 68, -28, 60, 38), "S" + s, testStartStage == s ? KeyGold : Blue))
                        testStartStage = s;
            }
            else
            {
                Text(new Rect(-310, -68, 120, 34), "女友性格", Color.white, 17);
                for (int p = 0; p < 5; p++)
                    if (Button(new Rect(-175 + p * 96, -70, 88, 38), "性格 " + (p + 1), personality == p ? KeyGold : Blue))
                        personality = p;
            }

            if (Button(new Rect(-220, 134, 180, 44), "退出测试", Pink)) return true;
            if (Button(new Rect(40, 134, 200, 44), "进入选人 / 开始", KeyGold)) Enter(Page.Character);
            return false;
        }

        bool DrawPortraitPartnerMobile(Rect safe)
        {
            float s = PortraitScale(safe);
            var origin = new Vector2(safe.center.x, safe.center.y - 289f * s);
            var root = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(s, s, 1));
            GUI.matrix = root;
            Fill(new Rect(-150, 0, 300, 578), new Color(.05f, .09f, .17f));

            bool menu = page != Page.Duel;
            if (menu || openingTime < .44f)
            {
                Text(new Rect(-150, 8, 300, 24), "与" + (Companion?.Name ?? Names[partner]) + "对战方块", new Color(.4f, .95f, .82f), 15);
                float w = page == Page.Instructions ? 320f : 400f;
                float ms = 292f / w;
                GUI.matrix = root * Matrix4x4.TRS(new Vector3(-w * ms * .5f, 38f, 0), Quaternion.identity, new Vector3(ms, ms, 1));
                GUI.BeginGroup(new Rect(0, 0, w, 240));
                bool menuOk = false;
                if (page <= Page.Title) { Intro(); menuOk |= Hit(new Rect(0, 0, w, 240)); }
                else
                {
                    Tile(119118, 32);
                    if (page == Page.Character) CharacterGrid(dx, dy);
                    else Patterns(dx);
                    SelectionFooter();
                    if (menu) menuOk |= Hit(new Rect(202, 219, 198, 21));
                    else Wipe(400, 240);
                }
                GUI.EndGroup();
                dx = dy = 0;

                GUI.matrix = root;
                Companion?.DrawPortraitBox(new Rect(-150, 232, 300, 196), mobileFont);
                if (KeyCap(new Rect(-144, 438, 86, 36), "退出")) return true;
                if (page == Page.Character)
                {
                    if (ShioriSelectable && KeyCap(new Rect(-50, 438, 92, 36), "L 诗织")) { cursor = 0; secretOverride = secretOverride == 9 ? -1 : 9; }
                    if (PastelSelectable && KeyCap(new Rect(48, 438, 96, 36), "R 帕斯特尔")) { cursor = 2; secretOverride = secretOverride == 10 ? -1 : 10; }
                }
                if (KeyCap(PLeft, "←")) dx = -1;
                if (KeyCap(PRight, "→")) dx = 1;
                if (page == Page.Character)
                {
                    if (KeyCap(PUp, "↑")) dy = -1;
                    if (KeyCap(PDown, "↓")) dy = 1;
                }
                bool pressOk = KeyCap(PA, "A") || menuOk;
                bool pressBack = KeyCap(PB, "B");
                if (pressBack) return Back();
                return pressOk && Advance();
            }

            // Active Duel in Portrait Partner VS: top 244px = 656x480 scaled by 0.457
            const float boardScale = 300f / 656f;
            float boardH = 480f * boardScale;
            bool ending = Finished && resultAge >= ResultDelay;
            GUI.matrix = root * Matrix4x4.TRS(new Vector3(-150f, 18f, 0), Quaternion.identity, new Vector3(boardScale, boardScale, 1));
            GUI.BeginGroup(new Rect(0, 0, 656, 480));
            if (ending) DrawEnding((float)(resultAge - ResultDelay));
            else
            {
                Sprite(115045, new Rect(0, 0, 328, 480), 0, 0, 128, 256);
                Sprite(115046, new Rect(328, 0, 328, 480), 0, 0, 128, 256);
                Fill(new Rect(0, 0, 656, 480), new Color(1, 1, 1, .62f));
                float slide = Mathf.SmoothStep(226, 0, (openingTime - 2.21f) / .32f);
                DrawBoard(player, 8 - slide, true);
                DrawBoard(rival, 438 + slide, false);
                DrawPanel(8);
                DrawShots(8);
                if (Opening) DrawOpening(openingTime);
                Wipe(656, 480);
            }
            GUI.EndGroup();

            GUI.matrix = root;
            var playRect = new Rect(-150f, 18f, 300f, boardH);
            Companion?.DrawMiracleOverlay(playRect, mobileFont);
            if (Companion?.State?.Unplugged == true)
            {
                Fill(playRect, Color.black);
                Text(new Rect(-140, 80, 280, 32), "NO SIGNAL", Pink, 22);
                Text(new Rect(-140, 114, 280, 28), Companion.Name + "赌气关掉了街机电源…", Color.white, 13);
                if (Button(new Rect(-110, 158, 100, 34), "重新开始", KeyGold)) { Companion.State.ResetSession(); StartRound(); BeginOpening(false); }
                if (Button(new Rect(10, 158, 100, 34), "离开机台", Pink)) return true;
            }

            float pTop = 18f + boardH + 2f;
            Companion?.DrawPortraitBox(new Rect(-150, pTop, 300, 200), mobileFont);
            if (Companion != null && !paused && !Finished)
            {
                if (Button(new Rect(84, pTop + 4, 62, 22), Companion.FocusPartner ? "回看棋盘" : "转头看她", Blue))
                    Companion.ToggleFocusPartner();
                if (SystemInfo.supportsGyroscope && Button(new Rect(84, pTop + 28, 62, 22), Companion.GyroEnabled ? "陀螺仪:开" : "陀螺仪:关", Blue))
                    Companion.ToggleGyro();
                if (SystemInfo.supportsGyroscope && Companion.GyroEnabled && Button(new Rect(84, pTop + 52, 62, 20), "视角归零", Blue))
                    Companion.RecenterGyro();
                if (testing && Companion.Ready && !Companion.Chat.Asking)
                {
                    if (Button(new Rect(-146, pTop + 4, 64, 22), "问答测试", Blue)) Companion.TryAskQuestion(true);
                    if (Button(new Rect(-146, pTop + 28, 64, 22), "奇迹测试", Blue)) TriggerPartnerMiracle(0);
                }
            }
            var sp = Companion?.Speaking;
            if (!string.IsNullOrEmpty(sp?.Text))
            {
                Fill(new Rect(-148, pTop + 156, 296, 42), new Color(.04f, .09f, .18f, .88f));
                Text(new Rect(-140, pTop + 158, 280, 38), Companion.Name + "：" + sp.Text, Color.white, 12);
            }
            if (!paused && !Finished && Companion?.Chat?.Asking == true && sp?.Options.Length == 3)
            {
                for (int i = 0; i < 3; i++)
                {
                    var r = PartnerAnswerRect(i);
                    Companion.DrawChoicePlate(r, i == 0);
                    Text(r, (i + 1) + ". " + sp.Options[i], Color.white, 12);
                    if (Hit(r)) { Companion.ReplyQuestion(i); break; }
                }
                Fill(new Rect(-120, 398, 240f * Companion.Chat.AnswerTicks / 135f, 3), KeySky);
            }

            if (KeyCap(new Rect(-32, 448, 64, 34), paused ? "继续" : "暂停"))
            {
                if (paused) Toggle(); else Suspend();
            }
            KeyCap(PLeft, "←");
            KeyCap(PRight, "→");
            KeyCap(PUp, "快落");
            KeyCap(PDown, "软降");
            bool pOk = KeyCap(PA, Finished ? "结束" : "A");
            bool pBack = KeyCap(PB, "B");

            if (paused)
            {
                Fill(playRect, new Color(0, 0, 0, .65f));
                if (Button(new Rect(-80, 96, 160, 36), "继续对战", KeyGold)) Toggle();
                if (Button(new Rect(-80, 142, 160, 36), "退出对战", Pink)) return true;
            }
            if (Finished && (pOk || pBack || Hit(playRect))) return true;
            return false;
        }

        internal bool DrawMobile(Rect safe)
        {
            if(caption==null)
            {
                caption=new GUIStyle(GUI.skin.label){font=mobileFont,alignment=TextAnchor.MiddleCenter};
                heading=new GUIStyle(caption);
                buttonText=new GUIStyle(caption){fontSize=19};
            }
            if (page == Page.TestSetup) return DrawTestSetup(safe);
            if (PartnerMode) return DrawPortraitPartnerMobile(safe);

            float scale=Scale(safe);
            var root=Matrix4x4.TRS(safe.center,Quaternion.identity,new Vector3(scale,scale,1));
            GUI.matrix=root;
            if(page==Page.Instructions && KeyCap(new Rect(339,-180,124,54),"备用资源"))
                RequestPack=true;
            int previousCursor=cursor, previousPattern=pattern;
            bool previousCourse=courseB;
            var before=page;
            bool ok=false,back=false;
            bool menu=page!=Page.Duel;
            if(KeyCap(new Rect(-463,-180,122,54),testing?"选关/退出":"退出"))
            {
                if (testing && page != Page.TestSetup) { Enter(Page.TestSetup); return false; }
                return true;
            }
            if(menu || Finished || paused)
            {
                if((menu && page>=Page.Character) || (!menu && paused))
                {
                    if(KeyCap(Left,"←")) dx=-1;
                    if(KeyCap(Right,"→")) dx=1;
                }
                if(page==Page.Character || (!menu && paused))
                {
                    if(KeyCap(Up,"↑")) dy=-1;
                    if(KeyCap(Down,"↓")) dy=1;
                }
                if(page==Page.Character)
                {
                    if(ShioriSelectable && KeyCap(new Rect(339,-188,132,44),"L 藤崎诗织"))
                    { cursor=0; secretOverride=secretOverride==9?-1:9; }
                    if(PastelSelectable && KeyCap(new Rect(339,-138,132,44),"R 帕斯特尔"))
                    { cursor=2; secretOverride=secretOverride==10?-1:10; }
                    if(testing && KeyCap(new Rect(339,-88,132,44),"切换阵容")) { secretOverride=-1; extra=!extra; }
                }
                if (Finished && !CanAdvance && place >= 0 && resultAge >= ResultDelay + 15.5)
                {
                    for (int c = 0; c < 3; c++)
                    {
                        float bx = 338 + c * 46;
                        if (KeyCap(new Rect(bx, -192, 44, 34), "▲")) { initialCursorSlot = c; CycleInitial(c, -1); }
                        if (KeyCap(new Rect(bx, -154, 44, 48), entryInitials[c].ToString())) { initialCursorSlot = c; CycleInitial(c, 1); }
                        if (KeyCap(new Rect(bx, -102, 44, 34), "▼")) { initialCursorSlot = c; CycleInitial(c, 1); }
                    }
                }
                ok=KeyCap(A,menu?"A 确定":paused?"确定":CanAdvance?"下一关":resultAge>=ResultDelay+15.5?"选人":"继续");
                back=KeyCap(B,"B 返回");
            }
            else
            {
                if(KeyCap(new Rect(339,-180,124,54),"暂停")) Suspend();
                KeyCap(Left,"←");
                KeyCap(Right,"→");
                KeyCap(Up,"快落");
                KeyCap(Down,"软降");
                KeyCap(A,"A");
                KeyCap(B,"B");
            }

            if(menu || openingTime<.44f)
            {
                float w=page==Page.Instructions?320:400;
                GUI.matrix=root*Matrix4x4.Scale(new Vector3(Unit,Unit,1));
                GUI.BeginGroup(new Rect(-w/2,-120,w,240));
                if(page<=Page.Title) { Intro(); ok|=Hit(new Rect(0,0,w,240)); }
                else
                {
                    Tile(119118,32);
                    if(page==Page.Character) CharacterGrid(dx,dy);
                    else if(page==Page.Pattern) Patterns(dx);
                    else RouteMap(dx,menu);
                    SelectionFooter();
                    if(menu) ok|=Hit(new Rect(202,219,198,21));
                    else Wipe(400,240);
                }
                GUI.EndGroup();
                dx=dy=0;
            }
            else
            {
                bool ending=Finished && resultAge>=ResultDelay;
                GUI.matrix=root;
                GUI.BeginGroup(new Rect(-328,ending?-Height/2:-240,656,ending?Height:480));
                if(ending)
                {
                    GUI.BeginGroup(new Rect(0,-43.2f,656,480));
                    DrawEnding((float)(resultAge-ResultDelay));
                    GUI.EndGroup();
                }
                else
                {
                    Sprite(115045,new Rect(0,0,328,480),0,0,128,256);
                    Sprite(115046,new Rect(328,0,328,480),0,0,128,256);
                    Fill(new Rect(0,0,656,480),new Color(1,1,1,.62f));
                    float slide=Mathf.SmoothStep(226,0,(openingTime-2.21f)/.32f);
                    DrawBoard(player,8-slide,true);
                    DrawBoard(rival,438+slide,false);
                    DrawPanel(8);
                    DrawShots(8);
                    if(Opening) DrawOpening(openingTime);
                    Wipe(656,480);
                }
                GUI.EndGroup();
            }
            if(!menu && paused)
            {
                GUI.matrix=root*Matrix4x4.Scale(new Vector3(Unit,Unit,1));
                Fill(new Rect(-200,-120,400,240),new Color(0,0,0,.55f));
                if(dy!=0 || dx!=0) quit=!quit;
                dx=dy=0;
                if(layouts.ContainsKey(17) && layouts.ContainsKey(18))
                {
                    DrawLayout(17,0,0,0,0,1);
                    DrawLayout(18,0,(float)(Now*60%60),0,quit?32:0,1);
                }
                else
                {
                    Text(new Rect(-80,-16,160,32),"继续游戏",quit?Color.white:Color.yellow,18);
                    Text(new Rect(-80,16,160,35),"退出对战",quit?Color.yellow:Color.white,18);
                }
                if(Hit(new Rect(-80,-16,160,32))) { quit=false; ok=true; }
                if(Hit(new Rect(-80,16,160,35))) return true;
            }
            if(before!=page) return false;
            if(previousCursor!=cursor || previousPattern!=pattern || previousCourse!=courseB) Sound?.Cue(3);
            if(back) return Back();
            return ok && Advance();
        }
    }
}
