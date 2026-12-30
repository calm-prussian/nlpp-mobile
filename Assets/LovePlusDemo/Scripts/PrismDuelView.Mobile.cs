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
        internal bool ShowSwitchRosterButton => page == Page.Character && !PartnerMode;
        internal bool ShowShioriButton => page == Page.Character && !extra && cursor == 0 && ShioriSelectable;
        internal bool ShowPastelButton => page == Page.Character && !extra && cursor == 2 && PastelSelectable;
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

        static float ComputeSideCutoutMargin480(float w, float h, Rect safeArea)
        {
            float s = LandscapeUiScale(w, h);
            Rect sa = (safeArea.width >= 1f && safeArea.height >= 1f) ? safeArea : new Rect(0, 0, w, h);
            float cutoutPx = Mathf.Max(sa.xMin, w - sa.xMax);
            // Guarantee at least 28u (~71px on 1216p) away from screen edges even on full-screen devices,
            // and expand automatically for punch-hole / notched heteromorphic screens.
            return Mathf.Max(28f, cutoutPx / Mathf.Max(.01f, s) + 8f);
        }

        float GetPartnerCompanionMaxBottom480(float w, float h, Rect safeArea)
        {
            GetLandscapePadRects(w, h, safeArea, out _, out _, out var btnUp, out _, out var btnA, out _);
            return h > w ? (Mathf.Min(btnUp.yMin, btnA.yMin) - 8f) : (btnA.yMin - 6f);
        }

        Rect GetPartnerPipRect480(float w, float h, Rect safeArea)
        {
            if (h > w)
            {
                Bee.ArcadeCompanion.ComputePortraitFallbackLayout(
                    Mathf.Max(1f, w), Mathf.Max(1f, h), safeArea, 2f,
                    out _, out _, out _, out var pip);
                return pip;
            }
            return Bee.ArcadeCompanion.ComputeTopRightPipRect(
                Mathf.Max(1f, w), Mathf.Max(1f, h), 2f, GetPartnerCompanionMaxBottom480(w, h, safeArea));
        }

        Rect GetPartnerPipZone480(float w, float h, Rect safeArea)
        {
            var r = GetPartnerPipRect480(w, h, safeArea);
            float maxBottom = GetPartnerCompanionMaxBottom480(w, h, safeArea);
            return new Rect(r.x, r.y, r.width, Mathf.Max(r.height, maxBottom - r.y));
        }

        void GetTopLeftHudRects(float w, float h, Rect safeArea,
            out Rect exitRect, out Rect secondRect, out Rect thirdRect, out Rect fourthRect)
        {
            float s = LandscapeUiScale(w, h);
            float halfW = (w * 0.5f) / s;
            float sideMargin = ComputeSideCutoutMargin480(w, h, safeArea);
            // Match A/B button size (58x58) and place Switch / Pause on the same row to the right of Exit with a clean gap.
            const float btnSize = 58f, gapX = 14f, stepY = 68f;
            float leftX = -halfW + sideMargin;
            if (h > w)
            {
                Bee.ArcadeCompanion.ComputePortraitFallbackLayout(
                    Mathf.Max(1f, w), Mathf.Max(1f, h), safeArea, 2f,
                    out float portraitTopY, out _, out _, out _);
                exitRect = new Rect(leftX, portraitTopY, btnSize, btnSize);
                secondRect = new Rect(leftX + (btnSize + gapX), portraitTopY, btnSize, btnSize);
                thirdRect = new Rect(leftX + 2f * (btnSize + gapX), portraitTopY, btnSize, btnSize);
                fourthRect = new Rect(leftX + 3f * (btnSize + gapX), portraitTopY, btnSize, btnSize);
                return;
            }
            const float topY = -222f;
            exitRect = new Rect(leftX, topY, btnSize, btnSize);
            secondRect = new Rect(leftX + btnSize + gapX, topY, btnSize, btnSize);
            thirdRect = new Rect(leftX, topY + stepY, btnSize, btnSize);
            fourthRect = new Rect(leftX + btnSize + gapX, topY + stepY, btnSize, btnSize);
        }

        void GetLandscapePadRects(float w, float h, Rect safeArea,
            out Rect left, out Rect right, out Rect up, out Rect down, out Rect btnA, out Rect btnB)
        {
            float s = LandscapeUiScale(w, h);
            float halfW = (w * 0.5f) / s;
            float sideMargin = ComputeSideCutoutMargin480(w, h, safeArea);

            // Controller-style cross D-pad aligned to safe left margin, lowered so its center Y (92f)
            // aligns strictly with the midpoint between A (58f) and B (126f).
            const float dSize = 58f, dStep = 50f;
            float dHalfSpan = dStep + dSize * 0.5f; // 79u
            float dCx = -halfW + sideMargin + dHalfSpan;
            float centerY = 92f;
            if (h > w)
            {
                Bee.ArcadeCompanion.ComputePortraitFallbackLayout(
                    Mathf.Max(1f, w), Mathf.Max(1f, h), safeArea, 2f,
                    out _, out _, out centerY, out _);
            }
            left = new Rect(dCx - dStep - dSize * 0.5f, centerY - dSize * 0.5f, dSize, dSize);
            right = new Rect(dCx + dStep - dSize * 0.5f, centerY - dSize * 0.5f, dSize, dSize);
            up = new Rect(dCx - dSize * 0.5f, centerY - dStep - dSize * 0.5f, dSize, dSize);
            down = new Rect(dCx - dSize * 0.5f, centerY + dStep - dSize * 0.5f, dSize, dSize);

            // Classic handheld A (upper-right) / B (lower-left) diagonal placement centered on centerY (92f).
            const float abSize = 58f;
            float ax = halfW - sideMargin - abSize * 0.5f;
            float bx = ax - 62f;
            float ay = centerY - 34f;
            float by = centerY + 34f;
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

        float ActiveGameCenterY480
        {
            get
            {
                if (Screen.height <= Screen.width) return 0f;
                Bee.ArcadeCompanion.ComputePortraitFallbackLayout(
                    Mathf.Max(1f, Screen.width), Mathf.Max(1f, Screen.height), Screen.safeArea, 2f,
                    out _, out float gameCenterY, out _, out _);
                return gameCenterY;
            }
        }

        Rect PlayerBoardUiRect => new Rect(-400f + 32f, ActiveGameCenterY480 - 240f + FieldTop, BoardWidth, FieldHeight);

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

            if (page == Page.Character && !extra)
            {
                if ((Input.GetKeyDown(KeyCode.JoystickButton4) || Input.GetKeyDown(KeyCode.Q)) && cursor == 0 && ShioriSelectable)
                    HandleShioriClick();
                if ((Input.GetKeyDown(KeyCode.JoystickButton5) || Input.GetKeyDown(KeyCode.E)) && cursor == 2 && PastelSelectable)
                    HandlePastelClick();
            }

            if (Finished && !CanAdvance && place >= 0 && resultAge >= ResultDelay + 15.5)
            {
                if (Input.GetKeyDown(KeyCode.LeftArrow)) { initialCursorSlot = (initialCursorSlot + 2) % 3; Sound?.Cue(2); }
                if (Input.GetKeyDown(KeyCode.RightArrow)) { initialCursorSlot = (initialCursorSlot + 1) % 3; Sound?.Cue(2); }
                if (Input.GetKeyDown(KeyCode.UpArrow)) { CycleInitial(initialCursorSlot, -1); Sound?.Cue(3); }
                if (Input.GetKeyDown(KeyCode.DownArrow)) { CycleInitial(initialCursorSlot, 1); Sound?.Cue(3); }
            }

            if (!Playing || player.Settling) { boardTouchActive = false; boardSoftDropping = false; return; }

            var pipZone = PartnerMode ? GetPartnerPipZone480(Screen.width, Screen.height, Screen.safeArea) : default;
            GetTopLeftHudRects(Screen.width, Screen.height, Screen.safeArea, out var hudExit, out var hudPause, out _, out _);
            bool OnPip(Vector2 pt) =>
                (ShowTopExitButton && hudExit.Contains(pt)) ||
                (ShowPauseButton && hudPause.Contains(pt)) ||
                (PartnerMode && Companion?.Ready == true && (GetPartnerPipRect480(Screen.width, Screen.height, Screen.safeArea).Contains(pt) ||
                (Companion?.Chat?.Asking == true && pipZone.Contains(pt))));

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
                else if (CanAdvance)
                {
                    if (resultAge < ResultDelay + 4.0)
                    {
                        // FUN_005269f4: pressing A during STAGE BONUS skips tally & snaps 8 stars to 1P score
                        resultAge = ResultDelay + 4.0;
                        if (stageBonusStarsLaunched < 8)
                        {
                            stageBonusStarsLaunched = 8;
                            Sound?.Cue(11);
                        }
                    }
                    else
                    {
                        stage++;
                        StartRound(true);
                        BeginOpening(false);
                    }
                }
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

        bool FramePadButton(Rect hit, string symbol, bool selected = false)
        {
            if (Event.current.type == EventType.Repaint)
            {
                bool down = IsRectHeld(hit);
                var drawRect = down ? Zoom(hit, .93f) : hit;
                var tex = GetKeyFrameTexture();
                if (tex != null)
                {
                    var old = GUI.color;
                    GUI.color = down
                        ? new Color(1.25f, 1.25f, 1.25f, .86f)
                        : selected
                            ? new Color(1.05f, 1.22f, 1.35f, .80f)
                            : new Color(1f, 1f, 1f, .54f);
                    GUI.DrawTexture(drawRect, tex, ScaleMode.StretchToFill, true);
                    GUI.color = old;
                }
                else
                {
                    Round(drawRect, down ? new Color(.50f, .50f, .50f, .86f) : new Color(.35f, .35f, .35f, .54f),
                        Mathf.Min(drawRect.width, drawRect.height) * .5f);
                }
                float minDim = Mathf.Min(hit.width, hit.height);
                int fontSize = symbol.Length <= 1
                    ? Mathf.Clamp(Mathf.RoundToInt(minDim * .46f), 16, 28)
                    : symbol.Length == 2
                        ? Mathf.Clamp(Mathf.RoundToInt(minDim * .31f), 14, 20)
                        : Mathf.Clamp(Mathf.RoundToInt(minDim * .22f), 11, 15);
                var textColor = (down || selected) ? Color.white : new Color(1f, 1f, 1f, .84f);
                Text(drawRect, symbol, textColor, fontSize);
            }
            return Hit(hit);
        }

        static void MaskOutsideViewport(float sw, float sh, Vector2 viewCenterPx, float viewPxW, float viewPxH)
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.matrix = Matrix4x4.identity;
            float leftW = Mathf.Floor(viewCenterPx.x - viewPxW * 0.5f);
            if (leftW > 0.5f)
                Fill(new Rect(0f, 0f, leftW, sh), Color.black);
            float rightX = Mathf.Ceil(viewCenterPx.x + viewPxW * 0.5f);
            if (sw - rightX > 0.5f)
                Fill(new Rect(rightX, 0f, sw - rightX + 2f, sh), Color.black);
            float topH = Mathf.Floor(viewCenterPx.y - viewPxH * 0.5f);
            if (topH > 0.5f)
                Fill(new Rect(0f, 0f, sw, topH), Color.black);
            float bottomY = Mathf.Ceil(viewCenterPx.y + viewPxH * 0.5f);
            if (sh - bottomY > 0.5f)
                Fill(new Rect(0f, bottomY, sw, sh - bottomY + 2f), Color.black);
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
            GetTopLeftHudRects(sw, sh, Screen.safeArea,
                out var rHudExit, out var rHud2, out var rHud3, out var rHud4);
            Rect pipRect = PartnerMode ? GetPartnerPipRect480(sw, sh, Screen.safeArea) : default;
            Rect pipZone = PartnerMode ? GetPartnerPipZone480(sw, sh, Screen.safeArea) : default;
            bool pointerOnPad = false;
            if (Event.current.type == EventType.MouseDown || Event.current.type == EventType.MouseUp)
            {
                Vector2 uiPt = (Event.current.mousePosition - screenCenter) / uiScale;
                pointerOnPad = rLeft.Contains(uiPt) || rRight.Contains(uiPt) || rUp.Contains(uiPt) ||
                               rDown.Contains(uiPt) || rA.Contains(uiPt) || rB.Contains(uiPt) ||
                               (ShowTopExitButton && rHudExit.Contains(uiPt)) ||
                               ((ShowSwitchRosterButton || ShowPauseButton) && rHud2.Contains(uiPt)) ||
                               ((ShowShioriButton || ShowPastelButton) && (rHud2.Contains(uiPt) || rHud3.Contains(uiPt) || rHud4.Contains(uiPt))) ||
                               (PartnerMode && (pipRect.Contains(uiPt) || (Companion?.Chat?.Asking == true && pipZone.Contains(uiPt))));
            }

            // 1. Game viewport: full Screen.height in Landscape; clean upper-band stack in Portrait fallback.
            bool portraitWindow = sh > sw;
            float gameCenterY480 = 0f;
            if (portraitWindow)
            {
                Bee.ArcadeCompanion.ComputePortraitFallbackLayout(
                    Mathf.Max(1f, sw), Mathf.Max(1f, sh), Screen.safeArea, 2f,
                    out _, out gameCenterY480, out _, out _);
            }
            var gameCenterPx = new Vector2(sw * 0.5f, sh * 0.5f + gameCenterY480 * uiScale);

            float activeViewPxW, activeViewPxH;
            if (menu || openingTime < .44f)
            {
                float w = page == Page.Instructions ? 320f : 400f;
                float viewScale = portraitWindow ? Mathf.Min(uiScale * 2f, sw / w) : Mathf.Min(sh / 240f, sw / w);
                activeViewPxW = w * viewScale;
                activeViewPxH = 240f * viewScale;
                GUI.matrix = Matrix4x4.TRS(gameCenterPx, Quaternion.identity, new Vector3(viewScale, viewScale, 1));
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
                float duelScale = portraitWindow ? Mathf.Min(uiScale, sw / 800f) : Mathf.Min(sh / 480f, sw / 800f);
                activeViewPxW = 800f * duelScale;
                activeViewPxH = 480f * duelScale;
                GUI.matrix = Matrix4x4.TRS(gameCenterPx, Quaternion.identity, new Vector3(duelScale, duelScale, 1));
                GUI.BeginGroup(new Rect(-400f, -240f, 800f, 480f));
                if (ending)
                {
                    DrawEnding((float)(resultAge - ResultDelay));
                    bool enteringName = !CanAdvance && place >= 0 && resultAge >= ResultDelay + 15.5;
                    if (!enteringName && !pointerOnPad && !IsPointerOverUgui(-1))
                        ok |= Hit(new Rect(0, 0, 800, 480));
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
                            if (!pointerOnPad && Hit(new Rect(0, 0, 800, 480)))
                            {
                                Companion.State.ResetSession();
                                StartRound();
                                BeginOpening(false);
                            }
                        }
                    }
                }
                GUI.EndGroup();
            }

            // Strictly mask outside the active game viewport so rotated leaves/rings/particles never bleed onto black rails.
            MaskOutsideViewport(sw, sh, gameCenterPx, activeViewPxW, activeViewPxH);

            if (!menu && paused)
            {
                float pauseScale = portraitWindow ? Mathf.Min(uiScale * 2f, sw / 400f) : Mathf.Min(sh / 240f, sw / 400f);
                GUI.matrix = Matrix4x4.TRS(gameCenterPx, Quaternion.identity, new Vector3(pauseScale, pauseScale, 1));
                Fill(new Rect(-200, -120, 400, 240), new Color(0, 0, 0, .55f));
                if (dy != 0 || dx != 0) quit = !quit;
                dx = dy = 0;
                if (layouts.ContainsKey(17) && layouts.ContainsKey(18))
                {
                    // FUN_005110f4 / FUN_00508184 / FUN_005080b8: Layout 17 Clip 1 (34 ticks) bounce-in,
                    // Layout 18 parented to plate Y with exact 34px option spacing (0 vs +34).
                    float pauseTicks = Mathf.Max(0f, (float)((Now - pauseOpenedAt) * ResourceHz));
                    if (pauseTicks < 34f)
                        DrawLayout(17, 1, pauseTicks, 0, 0, 1);
                    else
                        DrawLayout(17, 0, 0, 0, 0, 1);
                    float plateOffsetY = (pauseTicks < 34f && layouts.TryGetValue(17, out var pausePlate) && pausePlate.Nodes.Length > 0)
                        ? -pausePlate.Nodes[0].State[1]
                        : 0f;
                    DrawLayout(18, 0, (float)(Now * ResourceHz), 0, plateOffsetY + (quit ? 34f : 0f), 1);
                }
                else
                {
                    Text(new Rect(-80, -17, 160, 34), "继续游戏", quit ? Color.white : Color.yellow, 18);
                    Text(new Rect(-80, 17, 160, 34), "退出对战", quit ? Color.yellow : Color.white, 18);
                }
                if (Hit(new Rect(-88, -17, 176, 34))) { quit = false; ok = true; }
                if (Hit(new Rect(-88, 17, 176, 34))) return true;
            }

            // 2. Always-visible translucent Scd_Calendar_T_Frame buttons: Top-Left (退出 / 切换 / 暂停), D-pad (↑↓←→), A/B, and Top-Right Girlfriend Live PiP.
            GUI.matrix = uiRoot;

            if (ShowTopExitButton && FramePadButton(rHudExit, TopExitLabel))
            {
                if (HandleTopExitClick()) return true;
                return false;
            }
            int nextSlot = 1;
            Rect SlotRect(int slot) => slot == 1 ? rHud2 : slot == 2 ? rHud3 : rHud4;
            if (ShowSwitchRosterButton)
            {
                if (FramePadButton(SlotRect(nextSlot++), "切换", extra))
                    HandleSwitchRosterClick();
            }
            if (ShowPauseButton)
            {
                if (FramePadButton(SlotRect(nextSlot++), "暂停"))
                    HandlePauseClick();
            }
            if (ShowShioriButton && nextSlot <= 3)
            {
                if (FramePadButton(rHud3, "L", ShioriSelected))
                    HandleShioriClick();
            }
            if (ShowPastelButton && nextSlot <= 3)
            {
                if (FramePadButton(rHud3, "R", PastelSelected))
                    HandlePastelClick();
            }

            bool navLeft = FramePadButton(rLeft, "←");
            bool navRight = FramePadButton(rRight, "→");
            bool navUp = FramePadButton(rUp, "↑");
            bool navDown = FramePadButton(rDown, "↓");
            bool pressA = FramePadButton(rA, "A");
            bool pressB = FramePadButton(rB, "B");

            if (PartnerMode && Companion != null)
            {
                Companion.DrawStreamerPip(pipRect, mobileFont, !paused && !Finished,
                    maxBottomY: GetPartnerCompanionMaxBottom480(sw, sh, Screen.safeArea));
                if (testing && !menu && !paused && !Finished && Companion.Ready && !Companion.Chat.Asking)
                {
                    float halfW = (sw * 0.5f) / uiScale;
                    Rect sa = (Screen.safeArea.width >= 1f && Screen.safeArea.height >= 1f) ? Screen.safeArea : new Rect(0, 0, sw, sh);
                    float safeLeft = Mathf.Max(-halfW, (sa.xMin - sw * 0.5f) / uiScale);
                    if (Button(new Rect(safeLeft + 6f, -96f, 76f, 28f), "问答测试", Blue)) Companion.TryAskQuestion(true);
                    if (Button(new Rect(safeLeft + 6f, -64f, 76f, 28f), "奇迹测试", Blue)) TriggerPartnerMiracle(0);
                }
            }

            if (PartnerMode && Companion?.State?.Unplugged == true)
            {
                if (pressA) { Companion.State.ResetSession(); StartRound(); BeginOpening(false); return false; }
                if (pressB) return true;
                return false;
            }

            if (menu || Finished || paused)
            {
                bool enteringRankName = Finished && !CanAdvance && place >= 0 && resultAge >= ResultDelay + 15.5;
                if (enteringRankName)
                {
                    if (navLeft) { initialCursorSlot = (initialCursorSlot + 2) % 3; Sound?.Cue(2); }
                    if (navRight) { initialCursorSlot = (initialCursorSlot + 1) % 3; Sound?.Cue(2); }
                    if (navUp) { CycleInitial(initialCursorSlot, -1); Sound?.Cue(3); }
                    if (navDown) { CycleInitial(initialCursorSlot, 1); Sound?.Cue(3); }
                }
                else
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
