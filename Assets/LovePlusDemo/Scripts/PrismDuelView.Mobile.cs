using LovePlus.Content;
using UnityEngine;
using UnityEngine.EventSystems;

namespace LovePlus.Demo.Experiments
{
    public sealed partial class PrismDuelView
    {
        internal bool RequestPack;
        internal bool RequestTestReload;
        internal bool AtStart => page == Page.Instructions || page == Page.TestSetup;
        internal bool IsLandscapePlayView => page != Page.TestSetup;
        internal bool ShowTopExitButton => page != Page.TestSetup;
        internal string TopExitLabel => testing ? "选关" : "退出";
        internal bool ShowSwitchRosterButton => page == Page.Character && !PartnerMode && testing;
        internal bool ShowShioriButton => page == Page.Character && ShioriSelectable;
        internal bool ShowPastelButton => page == Page.Character && PastelSelectable;
        internal bool ShowPauseButton => page == Page.Duel && !Finished && !paused && Companion?.State?.Unplugged != true;
        internal bool ShioriSelected => secretOverride == 9;
        internal bool PastelSelected => secretOverride == 10;

        /// <summary>Width of the active landscape game viewport in 240-tall logical units.</summary>
        internal float LandscapeViewWidth240 => page == Page.Instructions ? 320f : 400f;

        Font mobileFont;
        Texture2D keyFrameTex;
        bool ownsKeyFrameTex;
        bool keyFrameLoaded;
        int dx, dy;
        bool quit;
        int holdDir, holdFrames;
        const int DasFrames = 12, ArrFrames = 3;
        bool boardTouchActive, boardSwiped, boardSoftDropping;
        int boardTouchId = -99;
        Vector2 boardTouchStartUi;
        int boardAnchorCol;
        int initialCursorSlot;

        // Portrait Partner VS button positions (300 x 578 logical frame, matching TwinBee/Kung-Fu)
        static readonly Rect PLeft = new Rect(-136, 488, 38, 38), PRight = new Rect(-56, 488, 38, 38),
            PUp = new Rect(-96, 448, 38, 38), PDown = new Rect(-96, 528, 38, 38),
            PA = new Rect(92, 466, 48, 48), PB = new Rect(36, 514, 48, 48);

        internal void OpenMobile(PrismMobileArt source, Font font)
        {
            mobileFont = font;
            Populate(source.LoadTexture, source.LoadLayout, source.AllowFallback);
            if (!source.AllowFallback && (!layouts.ContainsKey(12) || !layouts.ContainsKey(19) || !layouts.ContainsKey(25) || !layouts.ContainsKey(32) || !HasEnding || !HasGroup(114000, 0, 3) || !layouts.ContainsKey(17) || !layouts.ContainsKey(18)))
                throw new System.IO.InvalidDataException("Missing duel layouts");
            Enter(testing ? Page.TestSetup : Page.Instructions);
        }

        partial void DisposeMobileResources()
        {
            if (ownsKeyFrameTex && keyFrameTex != null) Release(keyFrameTex);
            keyFrameTex = null;
            ownsKeyFrameTex = false;
            keyFrameLoaded = false;
        }

        Texture2D GetKeyFrameTexture()
        {
            if (keyFrameLoaded) return keyFrameTex;
            keyFrameLoaded = true;
            try
            {
                keyFrameTex = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/Calendar/Scd_Calendar_T_Frame");
            }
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
                            else Release(tex);
                        }
                    }
                }
                catch { /* fallback below */ }
            }
            return keyFrameTex;
        }

        internal static Rect Safe(float w, float h, Rect area)
        {
            if (area.width < 1f || area.height < 1f) return new Rect(0, 0, w, h);
            float x = Mathf.Max(area.xMin, w - area.xMax);
            float y = Mathf.Max(area.yMin, h - area.yMax);
            return new Rect(x, y, Mathf.Max(1f, w - 2 * x), Mathf.Max(1f, h - 2 * y));
        }

        static float LandscapeUiScale(float w, float h) => Mathf.Min(h / 480f, w / 800f);
        bool Playing => page == Page.Duel && !Finished && !paused && !Opening && Companion?.State?.Unplugged != true && Companion?.State?.Chanting != true;

        static Rect GetPartnerPipRect480(float w, float h, Rect safeArea)
        {
            float s = LandscapeUiScale(w, h);
            float halfW = (w * 0.5f) / s;
            Rect sa = (safeArea.width >= 1f && safeArea.height >= 1f) ? safeArea : new Rect(0, 0, w, h);
            float safeRight = Mathf.Min(halfW, (sa.xMax - w * 0.5f) / s);
            const float pipW = 148f, pipH = 111f; // 4:3 HD live streamer PiP in top-right corner
            return new Rect(safeRight - 8f - pipW, -232f, pipW, pipH);
        }

        static Rect GetPartnerPipZone480(float w, float h, Rect safeArea)
        {
            var r = GetPartnerPipRect480(w, h, safeArea);
            return new Rect(r.x - 56f, r.y, r.width + 56f, r.height + 160f);
        }

        void GetLandscapePadRects(float w, float h, Rect safeArea,
            out Rect left, out Rect right, out Rect up, out Rect down, out Rect btnA, out Rect btnB)
        {
            float s = LandscapeUiScale(w, h);
            float halfW = (w * 0.5f) / s;
            Rect sa = (safeArea.width >= 1f && safeArea.height >= 1f) ? safeArea : new Rect(0, 0, w, h);
            float safeLeft = Mathf.Max(-halfW, (sa.xMin - w * 0.5f) / s);
            float safeRight = Mathf.Min(halfW, (sa.xMax - w * 0.5f) / s);

            // Controller-style cross D-pad with comfortable separation between arrows (48x48 buttons, 42u arm offset -> 36u center gap).
            const float dSize = 48f, dStep = 42f;
            float dHalfSpan = dStep + dSize * 0.5f; // 66u
            float railCenterL = (safeLeft + (-400f)) * 0.5f;
            float dCx = Mathf.Max(safeLeft + 6f + dHalfSpan, railCenterL);
            float dCy = 52f;
            left = new Rect(dCx - dStep - dSize * 0.5f, dCy - dSize * 0.5f, dSize, dSize);
            right = new Rect(dCx + dStep - dSize * 0.5f, dCy - dSize * 0.5f, dSize, dSize);
            up = new Rect(dCx - dSize * 0.5f, dCy - dStep - dSize * 0.5f, dSize, dSize);
            down = new Rect(dCx - dSize * 0.5f, dCy + dStep - dSize * 0.5f, dSize, dSize);

            // Classic handheld A (upper-right) / B (lower-left) diagonal placement.
            const float abSize = 58f;
            float ax = safeRight - 10f - abSize * 0.5f;
            float bx = ax - 54f;
            float ay = 18f;
            float by = 86f;
            btnA = new Rect(ax - abSize * 0.5f, ay - abSize * 0.5f, abSize, abSize);
            btnB = new Rect(bx - abSize * 0.5f, by - abSize * 0.5f, abSize, abSize);
        }

        void GetActivePadRects(out Rect left, out Rect right, out Rect up, out Rect down, out Rect btnA, out Rect btnB)
        {
            GetLandscapePadRects(Screen.width, Screen.height, Screen.safeArea,
                out left, out right, out up, out down, out btnA, out btnB);
        }

        Vector2 ScreenToUi(Vector2 screenPos)
        {
            screenPos.y = Screen.height - screenPos.y;
            var center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            return (screenPos - center) / LandscapeUiScale(Screen.width, Screen.height);
        }

        bool IsRectHeld(Rect r)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) continue;
                if (r.Contains(ScreenToUi(t.position))) return true;
            }
            if (Input.touchCount == 0 && Input.GetMouseButton(0))
                return r.Contains(ScreenToUi(Input.mousePosition));
            return false;
        }

        static bool IsPointerOverUgui(int pointerId)
        {
            var es = EventSystem.current;
            if (es == null) return false;
            return pointerId < 0 ? es.IsPointerOverGameObject() : es.IsPointerOverGameObject(pointerId);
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

        internal bool HandleTopExitClick()
        {
            Sound?.Cue(5);
            if (testing && page != Page.TestSetup) { Enter(Page.TestSetup); return false; }
            return true;
        }

        internal void HandleSwitchRosterClick()
        {
            if (page != Page.Character) return;
            secretOverride = -1;
            extra = !extra;
            Sound?.Cue(3);
        }

        internal void HandleShioriClick()
        {
            if (page != Page.Character || !ShioriSelectable) return;
            cursor = 0;
            secretOverride = secretOverride == 9 ? -1 : 9;
            Sound?.Cue(3);
        }

        internal void HandlePastelClick()
        {
            if (page != Page.Character || !PastelSelectable) return;
            cursor = 2;
            secretOverride = secretOverride == 10 ? -1 : 10;
            Sound?.Cue(3);
        }

        internal void HandlePauseClick()
        {
            if (page == Page.Duel && !Finished && !paused) Suspend();
        }

        partial void StepMobileRepeatTick()
        {
            if (player == null || !Playing || player.Settling)
            {
                holdDir = 0; holdFrames = 0; boardSoftDropping = false;
                if (player != null) player.SoftDrop = false;
                return;
            }
            GetActivePadRects(out var rLeft, out var rRight, out _, out var rDown, out _, out _);
            float gx = GamepadAxisX(), gy = GamepadAxisY();
            bool leftHeld = IsRectHeld(rLeft) || Input.GetKey(KeyCode.LeftArrow) || gx < -.5f;
            bool rightHeld = !leftHeld && (IsRectHeld(rRight) || Input.GetKey(KeyCode.RightArrow) || gx > .5f);
            player.SoftDrop = boardSoftDropping || IsRectHeld(rDown) || Input.GetKey(KeyCode.DownArrow) || gy < -.5f;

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

        Rect PlayerBoardUiRect => new Rect(-400f + 32f, -240f + FieldTop, BoardWidth, FieldHeight);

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
            float sc = LandscapeUiScale(Screen.width, Screen.height);
            if (sc <= 0) return;

            if (Finished && !CanAdvance && place >= 0 && resultAge >= ResultDelay + 15.5)
            {
                if (Input.GetKeyDown(KeyCode.LeftArrow)) initialCursorSlot = (initialCursorSlot + 2) % 3;
                if (Input.GetKeyDown(KeyCode.RightArrow)) initialCursorSlot = (initialCursorSlot + 1) % 3;
                if (Input.GetKeyDown(KeyCode.UpArrow)) CycleInitial(initialCursorSlot, -1);
                if (Input.GetKeyDown(KeyCode.DownArrow)) CycleInitial(initialCursorSlot, 1);
            }

            if (!Playing || player.Settling) { boardTouchActive = false; boardSoftDropping = false; return; }

            var pipZone = PartnerMode ? GetPartnerPipZone480(Screen.width, Screen.height, Screen.safeArea) : default;
            bool OnPip(Vector2 pt) => PartnerMode && (GetPartnerPipRect480(Screen.width, Screen.height, Screen.safeArea).Contains(pt) ||
                (Companion?.Chat?.Asking == true && pipZone.Contains(pt)));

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
                var mp = ScreenToUi(Input.mousePosition);
                if (Input.GetMouseButtonDown(0))
                {
                    if (!IsPointerOverUgui(-1) && !OnPip(mp) && !Press(mp)) HandleBoardGesture(mp, -1, TouchPhase.Began);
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
                var tp = ScreenToUi(t.position);
                if (t.phase == TouchPhase.Began)
                {
                    if (!IsPointerOverUgui(t.fingerId) && !OnPip(tp) && !Press(tp)) HandleBoardGesture(tp, t.fingerId, TouchPhase.Began);
                }
                else
                {
                    HandleBoardGesture(tp, t.fingerId, t.phase);
                }
            }
        }

        bool Press(Vector2 point)
        {
            if (player.Settling) return false;
            GetActivePadRects(out var rLeft, out var rRight, out var rUp, out var rDown, out var rA, out var rB);
            int x = player.X, r = player.Rotation;
            bool hitButton = true;
            if (rLeft.Contains(point)) { player.Move(-1, 0, 0); holdDir = -1; holdFrames = 0; }
            else if (rRight.Contains(point)) { player.Move(1, 0, 0); holdDir = 1; holdFrames = 0; }
            else if (rA.Contains(point)) player.Move(0, 0, 1);
            else if (rB.Contains(point)) player.Move(0, 0, -1);
            else if (rUp.Contains(point)) player.QuickDrop();
            else if (rDown.Contains(point)) player.SoftDrop = true;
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

        static readonly Color KeyShadow = new Color(.02f, .15f, .34f);
        static readonly Color KeyBlue = new Color(.03f, .48f, .90f);
        static readonly Color KeySky = new Color(.27f, .80f, 1f);
        static readonly Color KeyGold = new Color(1f, .61f, .12f);
        static void Round(Rect r, Color color, float radius)
        {
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, radius);
        }

        bool FramePadButton(Rect hit, string symbol)
        {
            if (Event.current.type == EventType.Repaint)
            {
                bool down = IsRectHeld(hit);
                var drawRect = down ? Zoom(hit, .93f) : hit;
                var tex = GetKeyFrameTexture();
                if (tex != null)
                {
                    var old = GUI.color;
                    GUI.color = down ? new Color(1.38f, 1.38f, 1.38f, 1f) : Color.white;
                    GUI.DrawTexture(drawRect, tex, ScaleMode.StretchToFill, true);
                    GUI.color = old;
                }
                else
                {
                    Round(drawRect, down ? new Color(.50f, .50f, .50f, 1f) : new Color(.35f, .35f, .35f, 1f), Mathf.Min(drawRect.width, drawRect.height) * .5f);
                }
                int fontSize = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(hit.width, hit.height) * .48f), 16, 30);
                Text(drawRect, symbol, Color.white, fontSize);
            }
            return Hit(hit);
        }

        bool KeyCap(Rect hit, string label)
        {
            if (Event.current.type == EventType.Repaint)
            {
                bool down = IsRectHeld(hit);
                float height = hit.height - 6;
                float radius = Mathf.Min(16, height * .5f);
                var r = new Rect(hit.x + 2, hit.y + (down ? 3 : 0), hit.width - 4, height);
                if (!down) Round(new Rect(r.x, r.y + 3, r.width, r.height), KeyShadow, radius);
                Round(r, Color.white, radius);
                r = Zoom(r, .94f);
                Round(r, KeyBlue, radius * .94f);
                r = Zoom(r, .92f);
                Round(r, down ? KeyBlue : KeySky, radius * .84f);
                if (!down)
                    Round(new Rect(r.x, r.y + r.height * .21f, r.width, r.height * .79f), new Color(.06f, .58f, .95f), radius * .68f);
                int size = label.Length == 1 ? 22 : label.Length >= 5 ? 13 : 16;
                Text(new Rect(r.x, r.y + 2, r.width, r.height), label, KeyBlue, size);
                Text(r, label, Color.white, size);
            }
            return Hit(hit);
        }

        static readonly string[] TestPartners = { "单人闯关", "爱花对战", "凛子对战", "宁宁对战" };

        bool DrawTestSetup(Rect safe)
        {
            float scale = Mathf.Min(safe.width / 720f, safe.height / 440f);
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

        internal bool DrawMobile(Rect safe)
        {
            if (caption == null)
            {
                caption = new GUIStyle(GUI.skin.label) { font = mobileFont, alignment = TextAnchor.MiddleCenter };
                heading = new GUIStyle(caption);
                buttonText = new GUIStyle(caption) { fontSize = 19 };
            }
            if (page == Page.TestSetup) return DrawTestSetup(safe);

            float sw = Screen.width, sh = Screen.height;
            var screenCenter = new Vector2(sw * 0.5f, sh * 0.5f);
            float uiScale = LandscapeUiScale(sw, sh);
            var uiRoot = Matrix4x4.TRS(screenCenter, Quaternion.identity, new Vector3(uiScale, uiScale, 1));

            int previousCursor = cursor, previousPattern = pattern;
            bool previousCourse = courseB;
            var before = page;
            bool ok = false, back = false;
            bool menu = page != Page.Duel;

            GetLandscapePadRects(sw, sh, Screen.safeArea,
                out var rLeft, out var rRight, out var rUp, out var rDown, out var rA, out var rB);
            Rect pipRect = PartnerMode ? GetPartnerPipRect480(sw, sh, Screen.safeArea) : default;
            Rect pipZone = PartnerMode ? GetPartnerPipZone480(sw, sh, Screen.safeArea) : default;
            bool pointerOnPad = false;
            if (Event.current.type == EventType.MouseDown || Event.current.type == EventType.MouseUp)
            {
                Vector2 uiPt = (Event.current.mousePosition - screenCenter) / uiScale;
                pointerOnPad = rLeft.Contains(uiPt) || rRight.Contains(uiPt) || rUp.Contains(uiPt) ||
                               rDown.Contains(uiPt) || rA.Contains(uiPt) || rB.Contains(uiPt) ||
                               (PartnerMode && (pipRect.Contains(uiPt) || (Companion?.Chat?.Asking == true && pipZone.Contains(uiPt))));
            }

            // 1. Center game viewport strictly scaled by full Screen.height (zero top/bottom black bars).
            if (menu || openingTime < .44f)
            {
                float w = page == Page.Instructions ? 320f : 400f;
                float viewScale = Mathf.Min(sh / 240f, sw / w);
                GUI.matrix = Matrix4x4.TRS(screenCenter, Quaternion.identity, new Vector3(viewScale, viewScale, 1));
                GUI.BeginGroup(new Rect(-w * .5f, -120f, w, 240f));
                if (page <= Page.Title) { Intro(); if (!pointerOnPad && !IsPointerOverUgui(-1)) ok |= Hit(new Rect(0, 0, w, 240)); }
                else
                {
                    Tile(119118, 32);
                    if (page == Page.Character) CharacterGrid(dx, dy);
                    else if (page == Page.Pattern) Patterns(dx);
                    else RouteMap(dx, menu);
                    SelectionFooter();
                    if (menu) ok |= Hit(new Rect(202, 219, 198, 21));
                    else Wipe(400, 240);
                }
                if (menu) DrawMenuWipe(w, 240f);
                GUI.EndGroup();
                dx = dy = 0;
            }
            else
            {
                bool ending = Finished && resultAge >= ResultDelay;
                float duelScale = Mathf.Min(sh / 480f, sw / 800f);
                GUI.matrix = Matrix4x4.TRS(screenCenter, Quaternion.identity, new Vector3(duelScale, duelScale, 1));
                GUI.BeginGroup(new Rect(-400f, -240f, 800f, 480f));
                if (ending)
                {
                    DrawEnding((float)(resultAge - ResultDelay));
                }
                else
                {
                    DrawDuelBackground();
                    float slide = Mathf.SmoothStep(260, 0, (openingTime - 2.21f) / .32f);
                    DrawBoard(player, BoardLeft1P - slide, true);
                    DrawBoard(rival, BoardLeft2P + slide, false);
                    DrawPanel(PanelCenterX);
                    DrawShots(0);
                    if (Opening) DrawOpening(openingTime);
                    Wipe(800, 480);
                    if (PartnerMode)
                    {
                        Companion?.DrawMiracleOverlay(new Rect(0, 0, 800, 480), mobileFont);
                        if (Companion?.State?.Unplugged == true)
                        {
                            Fill(new Rect(0, 0, 800, 480), Color.black);
                            Text(new Rect(180, 140, 440, 48), "NO SIGNAL", Pink, 34);
                            Text(new Rect(180, 196, 440, 36), Companion.Name + "赌气关掉了街机电源…", Color.white, 20);
                            if (Button(new Rect(220, 268, 160, 46), "重新开始", KeyGold)) { Companion.State.ResetSession(); StartRound(); BeginOpening(false); }
                            if (Button(new Rect(420, 268, 160, 46), "离开机台", Pink)) { GUI.EndGroup(); return true; }
                        }
                    }
                }
                GUI.EndGroup();
            }

            if (!menu && paused)
            {
                float pauseScale = Mathf.Min(sh / 240f, sw / 400f);
                GUI.matrix = Matrix4x4.TRS(screenCenter, Quaternion.identity, new Vector3(pauseScale, pauseScale, 1));
                Fill(new Rect(-200, -120, 400, 240), new Color(0, 0, 0, .55f));
                if (dy != 0 || dx != 0) quit = !quit;
                dx = dy = 0;
                if (layouts.ContainsKey(17) && layouts.ContainsKey(18))
                {
                    DrawLayout(17, 0, 0, 0, 0, 1);
                    DrawLayout(18, 0, (float)(Now * 60 % 60), 0, quit ? 32 : 0, 1);
                }
                else
                {
                    Text(new Rect(-80, -16, 160, 32), "继续游戏", quit ? Color.white : Color.yellow, 18);
                    Text(new Rect(-80, 16, 160, 35), "退出对战", quit ? Color.yellow : Color.white, 18);
                }
                if (Hit(new Rect(-80, -16, 160, 32))) { quit = false; ok = true; }
                if (Hit(new Rect(-80, 16, 160, 35))) return true;
            }

            // 2. Always-visible Scd_Calendar_T_Frame D-pad (↑↓←→), A/B buttons, and Top-Right Girlfriend Live PiP Window.
            GUI.matrix = uiRoot;

            bool navLeft = FramePadButton(rLeft, "←");
            bool navRight = FramePadButton(rRight, "→");
            bool navUp = FramePadButton(rUp, "↑");
            bool navDown = FramePadButton(rDown, "↓");
            bool pressA = FramePadButton(rA, "A");
            bool pressB = FramePadButton(rB, "B");

            if (PartnerMode && Companion != null)
            {
                Companion.DrawStreamerPip(pipRect, mobileFont, !paused && !Finished);
                if (testing && !menu && !paused && !Finished && Companion.Ready && !Companion.Chat.Asking)
                {
                    float halfW = (sw * 0.5f) / uiScale;
                    Rect sa = (Screen.safeArea.width >= 1f && Screen.safeArea.height >= 1f) ? Screen.safeArea : new Rect(0, 0, sw, sh);
                    float safeLeft = Mathf.Max(-halfW, (sa.xMin - sw * 0.5f) / uiScale);
                    if (Button(new Rect(safeLeft + 6f, -96f, 76f, 28f), "问答测试", Blue)) Companion.TryAskQuestion(true);
                    if (Button(new Rect(safeLeft + 6f, -64f, 76f, 28f), "奇迹测试", Blue)) TriggerPartnerMiracle(0);
                }
            }

            if (menu || Finished || paused)
            {
                if ((menu && page >= Page.Character) || (!menu && paused))
                {
                    if (navLeft) dx = -1;
                    if (navRight) dx = 1;
                }
                if (page == Page.Character || (!menu && paused))
                {
                    if (navUp) dy = -1;
                    if (navDown) dy = 1;
                }
                if (Finished && !CanAdvance && place >= 0 && resultAge >= ResultDelay + 15.5)
                {
                    float halfW = (sw * 0.5f) / uiScale;
                    Rect sa = (Screen.safeArea.width >= 1f && Screen.safeArea.height >= 1f) ? Screen.safeArea : new Rect(0, 0, sw, sh);
                    float safeRight = Mathf.Min(halfW, (sa.xMax - sw * 0.5f) / uiScale);
                    float startX = safeRight - 146f;
                    for (int c = 0; c < 3; c++)
                    {
                        float bx = startX + c * 46f;
                        if (KeyCap(new Rect(bx, -160, 42, 32), "▲")) { initialCursorSlot = c; CycleInitial(c, -1); }
                        if (KeyCap(new Rect(bx, -124, 42, 44), entryInitials[c].ToString())) { initialCursorSlot = c; CycleInitial(c, 1); }
                        if (KeyCap(new Rect(bx, -76, 42, 32), "▼")) { initialCursorSlot = c; CycleInitial(c, 1); }
                    }
                }
                ok |= pressA;
                back |= pressB;
            }

            if (before != page) return false;
            if (previousCursor != cursor || previousPattern != pattern || previousCourse != courseB) Sound?.Cue(3);
            if (back) return Back();
            return ok && Advance();
        }
    }
}
