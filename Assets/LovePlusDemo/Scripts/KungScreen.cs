using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Demo.Bee
{
    public sealed partial class TwinHost
    {
        bool kung, takeBack;
        int bestKungScore = 10000;
        KungMatch duel;
        TwinFlight.Pad buffered;
        readonly Dictionary<int, Texture2D> kungImages = new Dictionary<int, Texture2D>();
        readonly Texture2D[] kungCabinetTextures = new Texture2D[11];
        readonly Texture2D[] kungHudExtras = new Texture2D[9]; // 0=139/005 Name, 1=139/050 Stock, 2=139/051 GageFrame, 3=139/053 Miracle, 4=139/052 HpGauge, 5=139/000 Arrow, 6=139/082 Question, 7=139/084 Obj, 8=154/000 Copyright
        readonly Texture2D[] kungPunctuation = new Texture2D[8]; // 139/042..049: . = ! [] - * # %
        readonly Texture2D[] kungCommonTextures = new Texture2D[50]; // Package_00138/Common.l2rg handoff UI plates & countdown ring
        readonly TwinLayout[] kungCommonLayouts = new TwinLayout[9]; // Package_00138/Common.l2rg layouts 2, 4, 5, 6, 7, 8
        TwinLayout kungCabinetLayout;
        TwinLayout kungWaterfallLayout;

        static readonly string[] KungEnemyNames = { "BUCHU", "STAR", "NUNCHA", "POLE", "FEEDLE", "CHAIN", "CLUB", "FAN", "SWORD", "TONFUN", "BLUES", "SYAORIN" };
        static readonly int[] StageSizes = { 9, 17, 16, 12, 9, 9, 8, 14, 15, 8, 11, 11 };
        // Authentic downed sprite index per stage (verified from Stage01..12.l2rg + FUN_004f7c74 + DAT_007fe6d0)
        static readonly int[] KungEnemyDownPoses = { 8, 12, 15, 11, 6, 7, 7, 8, 14, 7, 9, 10 };
        // Authentic martial-arts intro stance slices (pbVar4[2]..pbVar4[3]-1 from FUN_004f7268 & DAT_007fd97c..DAT_007fe5c4)
        // used on HOT FIGHTING HISTORY / MASTERHAND HISTORY (verified against 3DS code.bin & capcap-rec-261223-221149.mp4)
        static readonly int[][] KungHistoryPoses = {
            new[] { 4, 2 },
            new[] { 6, 2, 7, 3, 8, 4 },
            new[] { 8, 6, 5, 4, 2, 3, 7 },
            new[] { 0, 2, 1 },
            new[] { 0, 3, 2 },
            new[] { 1, 5, 6 },
            new[] { 1, 4, 0, 2, 5 },
            new[] { 0, 1 },
            new[] { 0, 1 },
            new[] { 0, 4, 1, 3, 2 },
            new[] { 6, 8, 7, 8 },
            new[] { 3, 7, 3, 6, 3, 5 }
        };
        static readonly string[] KungRankLabels = { "1ST", "2ND", "3RD", "4TH", "5TH", "6TH", "7TH", "8TH", "9TH", "10TH" };

        const float KungHistoryHold30 = 135f;     // 4.50s HOT/MASTERHAND HISTORY jingle hold
        const float KungHistoryWipe30 = 15f;      // 0.40s 6-step right-to-left wipe + 0.10s black hold
        const float KungStageBannerHold30 = 90f;  // 3.00s "STAGE N" fanfare hold
        const float KungStageBannerWipe30 = 18f;  // 0.40s 12-step right-to-left wipe + 0.20s black hold
        const float KungReadyTotal30 = KungHistoryHold30 + KungHistoryWipe30 + KungStageBannerHold30 + KungStageBannerWipe30; // 258 ticks @ 30 Hz (8.60s)
        const float KungRevealTotal30 = 18f;      // 3 ticks black settle + 15 ticks (0.50s) 12-step left-to-right stage reveal
        const float KungPostKoWipeTotal30 = 21f;  // 13 ticks (0.43s) 6-step right-to-left wipe + 8 ticks (0.27s) black hold

        bool CanTakeBack => duel != null && duel.IsHandoffCountingDown && duel.Assisted;
        float kungQnaAccumulator;
        float kungVisual30;      // 30 Hz L2RG & HUD blink clock (matches 0x42055556 = 33.333ms in FUN_004f193c)
        float kungReadyElapsed30;
        float kungRevealLeft30;  // Left-to-right curtain reveal at fight start
        float kungPostKoWipe30;  // Right-to-left curtain wipe + black hold at end of KO / Intrusion
        bool kungPostKoWipeDoneForRound;
        float kungOverHold30;    // Post-GAME OVER hold before auto-entering CRT SCORE RANKING (FUN_004fc9dc:782)
        float kungLampPulse30;   // Event-driven Cabinet.l2rg Clip 2 pulse timer
        // 30 Hz Package_00138/Common.l2rg animation state (FUN_004f0bf8 / FUN_004f06c4)
        bool prevHandoffCountingDown;
        bool lastHandoffWasAssisted;
        float kungHandoffEnter30;
        float kungHandoffExit30;
        bool prevActivePartnerBadge;
        float kungActiveBadgeEnter30;
        float kungActiveBadgeExit30;
        bool kungTakeBackPressedAnim;
        KungMatch.Phase prevKungState;
        int prevKungStock;

        void ResetKungVisualState()
        {
            kungReadyElapsed30 = 0f;
            kungRevealLeft30 = 0f;
            kungPostKoWipe30 = 0f;
            kungPostKoWipeDoneForRound = false;
            kungOverHold30 = 0f;
            kungLampPulse30 = 0f;
            prevHandoffCountingDown = false;
            lastHandoffWasAssisted = false;
            kungHandoffEnter30 = 0f;
            kungHandoffExit30 = 0f;
            prevActivePartnerBadge = false;
            kungActiveBadgeEnter30 = 0f;
            kungActiveBadgeExit30 = 0f;
            kungTakeBackPressedAnim = false;
            companion?.SetForcedPlayerFacing(false);
            prevKungState = KungMatch.Phase.Ready;
            prevKungStock = duel != null ? duel.Stock : 2;
        }

        void ReturnToKungTitle()
        {
            ranking = false;
            paused = false;
            duel = null;
            page = TitlePageIndex;
            ResetKungVisualState();
            ReleaseControls();
            sound?.Track(1);
        }

        void AdvanceKungVisualClock()
        {
            if (paused) return;
            float dt30 = Mathf.Min(1f / 30f, Time.unscaledDeltaTime) * 30f;
            kungVisual30 += dt30;
            if (kungLampPulse30 > 0f) kungLampPulse30 = Mathf.Max(0f, kungLampPulse30 - dt30);
            if (duel == null) return;

            if (duel.Stock > prevKungStock)
                kungLampPulse30 = 36f; // 1UP extend lamp flash
            prevKungStock = duel.Stock;

            if (duel.IntrusionFlash > 0)
                kungLampPulse30 = Mathf.Max(kungLampPulse30, 27f);

            if (duel.State == KungMatch.Phase.Ready && prevKungState != KungMatch.Phase.Ready)
            {
                kungReadyElapsed30 = 0f;
                kungPostKoWipe30 = 0f;
                kungPostKoWipeDoneForRound = false;
            }
            if (prevKungState == KungMatch.Phase.Ready && duel.State == KungMatch.Phase.Fight)
            {
                kungRevealLeft30 = KungRevealTotal30;
                kungPostKoWipe30 = 0f;
                kungPostKoWipeDoneForRound = false;
            }
            if (duel.State != KungMatch.Phase.Knockout && duel.State != KungMatch.Phase.Intrusion)
                kungPostKoWipeDoneForRound = false;
            prevKungState = duel.State;

            if (kungRevealLeft30 > 0f)
                kungRevealLeft30 = Mathf.Max(0f, kungRevealLeft30 - dt30);

            // Advance 30 Hz Package_00138/Common.l2rg partner handoff animations (FUN_004f0bf8 / FUN_004f06c4)
            bool counting = Vertical && !duel.Over && duel.IsHandoffCountingDown;
            if (counting && !prevHandoffCountingDown)
            {
                lastHandoffWasAssisted = duel.Assisted;
                kungHandoffEnter30 = 0f;
                kungHandoffExit30 = 0f;
                kungTakeBackPressedAnim = false;
                sound?.Cue(6); // FUN_004f0bf8: SE 0x1000354 prompt chime
            }
            else if (!counting && prevHandoffCountingDown)
            {
                kungHandoffExit30 = 30f; // 30 frames @ 30 Hz slide/pop out (clips 2/5/3/6/11)
            }
            prevHandoffCountingDown = counting;
            if (counting) kungHandoffEnter30 += dt30;
            else if (kungHandoffExit30 > 0f) kungHandoffExit30 = Mathf.Max(0f, kungHandoffExit30 - dt30);

            // FUN_004e9d74:47 & FUN_004f06c4:95: "交代中" badge (Common.l2rg[7]) shows while Assisted && !counting
            bool wantActiveBadge = Vertical && !duel.Over && duel.State == KungMatch.Phase.Fight && duel.Assisted && !counting;
            if (wantActiveBadge && !prevActivePartnerBadge)
            {
                kungActiveBadgeEnter30 = 0f;
                kungActiveBadgeExit30 = 0f;
            }
            else if (!wantActiveBadge && prevActivePartnerBadge)
            {
                kungActiveBadgeExit30 = 30f;
            }
            prevActivePartnerBadge = wantActiveBadge;
            if (wantActiveBadge) kungActiveBadgeEnter30 += dt30;
            else if (kungActiveBadgeExit30 > 0f) kungActiveBadgeExit30 = Mathf.Max(0f, kungActiveBadgeExit30 - dt30);

            // Keep Girlfriend turned toward player throughout the 4.0s "カノジョと交代する？" prompt (Image 4 / FUN_004eb088 state 7)
            companion?.SetForcedPlayerFacing(counting && duel.Assisted);

            if (duel.Over)
            {
                kungOverHold30 += dt30;
                if (!ranking && kungOverHold30 >= 75f)
                    ranking = true;
                // FUN_00502908 / FUN_0050225c: 300 ticks @ 30 Hz (10.0s) auto-exit on post-game SCORE RANKING.
                if (ranking && !testing && kungOverHold30 >= 75f + 300f)
                    FinishPostGameRanking();
            }
        }

        void LoadKung()
        {
            art = new TwinArt();
            art.LoadDisc();
            art.LoadCompanionSharedAssets();
            try
            {
                using (var reader = new Experiments.PrismMobileArt(null, false))
                {
                    void LoadImage(int group, int id)
                    {
                        var texture = reader.LoadTexture(group, id);
                        if (!texture) throw new InvalidDataException($"Missing image {group}/{id}");
                        texture.filterMode = FilterMode.Point;
                        kungImages.Add(group * 1000 + id, texture);
                    }
                    LoadImage(140, 0);
                    LoadImage(154, 1);
                    for (int i = 1; i <= 41; i++) if (i != 5) LoadImage(139, i);
                    LoadImage(139, 83);
                    LoadImage(139, 85);
                    for (int i = 54; i <= 81; i++) LoadImage(139, i);
                    for (int j = 0; j < StageSizes.Length; j++)
                        for (int i = 0; i < StageSizes[j]; i++) LoadImage(141 + j, i);

                    // Optional Package_00137 Cabinet.l2rg bezel (kept separate from kungImages.Count == 211)
                    try
                    {
                        var cabBytes = reader.LoadLayout(137, "Cabinet");
                        if (cabBytes != null)
                        {
                            for (int i = 0; i < 11; i++)
                            {
                                kungCabinetTextures[i] = reader.LoadTexture(137, i);
                                if (kungCabinetTextures[i]) kungCabinetTextures[i].filterMode = FilterMode.Point;
                            }
                            kungCabinetLayout = TwinLayout.Parse(cabBytes, 0);
                        }
                    }
                    catch { kungCabinetLayout = null; }

                    // Optional Package_00139 HUD plates, punctuation glyphs, and Layout 10 animated waterfall
                    try
                    {
                        int[] extraGroups = { 139, 139, 139, 139, 139, 139, 139, 139, 154 };
                        int[] extraIds = { 5, 50, 51, 53, 52, 0, 82, 84, 0 };
                        for (int i = 0; i < extraIds.Length; i++)
                        {
                            try
                            {
                                kungHudExtras[i] = reader.LoadTexture(extraGroups[i], extraIds[i]);
                                if (kungHudExtras[i]) kungHudExtras[i].filterMode = FilterMode.Point;
                            }
                            catch { kungHudExtras[i] = null; }
                        }
                        for (int i = 0; i < 8; i++)
                        {
                            try
                            {
                                kungPunctuation[i] = reader.LoadTexture(139, 42 + i);
                                if (kungPunctuation[i]) kungPunctuation[i].filterMode = FilterMode.Point;
                            }
                            catch { kungPunctuation[i] = null; }
                        }
                        var gmBytes = reader.LoadLayout(139, "GameMain");
                        if (gmBytes != null)
                            kungWaterfallLayout = TwinLayout.Parse(gmBytes, 10);
                    }
                    catch { kungWaterfallLayout = null; }

                    // Optional Package_00138 Common.l2rg partner handoff banners & circular countdown ring (FUN_004f0434)
                    try
                    {
                        int[] commonIds = { 11, 23, 24, 25, 26, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48, 49 };
                        foreach (int id in commonIds)
                        {
                            try
                            {
                                kungCommonTextures[id] = reader.LoadTexture(138, id);
                                if (kungCommonTextures[id]) kungCommonTextures[id].filterMode = FilterMode.Bilinear;
                            }
                            catch { kungCommonTextures[id] = null; }
                        }
                        var commonBytes = reader.LoadLayout(138, "Common");
                        if (commonBytes != null)
                        {
                            foreach (int layIdx in new[] { 2, 4, 5, 6, 7, 8 })
                            {
                                try { kungCommonLayouts[layIdx] = TwinLayout.Parse(commonBytes, layIdx); }
                                catch { kungCommonLayouts[layIdx] = null; }
                            }
                        }
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                ReleaseKung();
                error = "当前资源缺少功夫图像，请检查导入的 LPK。";
                Debug.LogWarning("Kung Fu: " + ex.Message);
            }
        }

        static void DestroyKungTexArray(Texture2D[] arr)
        {
            for (int i = 0; i < arr.Length; i++)
            {
                if (!arr[i]) continue;
                if (Application.isPlaying) Destroy(arr[i]);
                else DestroyImmediate(arr[i]);
                arr[i] = null;
            }
        }

        void ReleaseKung()
        {
            foreach (var image in kungImages.Values)
            {
                if (!image) continue;
                if (Application.isPlaying) Destroy(image);
                else DestroyImmediate(image);
            }
            kungImages.Clear();
            DestroyKungTexArray(kungCabinetTextures);
            DestroyKungTexArray(kungHudExtras);
            DestroyKungTexArray(kungPunctuation);
            DestroyKungTexArray(kungCommonTextures);
            Array.Clear(kungCommonLayouts, 0, kungCommonLayouts.Length);
            kungCabinetLayout = null;
            kungWaterfallLayout = null;
        }

        void UpdateKung()
        {
            if (pad.Shoot || pad.Bomb) buffered = pad;
            // Companion Q&A and Miracle timers run at 60 Hz even while Kung-Fu combat steps at 15 Hz.
            kungQnaAccumulator += Mathf.Min(.15f, Time.unscaledDeltaTime);
            while (kungQnaAccumulator >= 1f / 60f)
            {
                kungQnaAccumulator -= 1f / 60f;
                if (Vertical && companion?.State != null && duel != null && !duel.Over)
                {
                    if (companion.State.StepTimers(1, out int mSlot, out bool mPrank, out int mSpeech))
                    {
                        companion.Speak(mSpeech, force: true);
                        ResolveKungMiracle(mSlot, mPrank);
                    }
                    duel.ScoreShift = companion.State.EnrageTicks > 0 ? 2 : 1;
                    if (!companion.State.Chanting && !companion.State.Unplugged)
                    {
                        if (duel.HasHandedOff)
                            companion.Chat.RepeatInterval = duel.Assisted ? 100 : 80;
                        // Suspend Q&A checks during an active 4.0s handoff countdown (FUN_004eb088 stack suspension)
                        bool allowWatchQna = duel.State == KungMatch.Phase.Fight && kungRevealLeft30 <= 0f && !duel.IsHandoffCountingDown;
                        companion.StepQuestion60Hz(allowWatchQna, kungWatching: !duel.Assisted, kungPlayerHp: duel.Health);
                    }
                }
            }

            if (Vertical && companion?.State != null && (companion.State.Chanting || companion.State.Unplugged))
            {
                accumulator = 0;
                return;
            }

            // Pace Phase.Ready on the authentic 3DS 30 Hz clock (~8.6s = 4.5s History + 0.5s wipe + 3.0s STAGE N + 0.6s wipe)
            // independent of high-refresh-rate phone screens.
            if (duel != null && duel.State == KungMatch.Phase.Ready)
            {
                float dt30 = Mathf.Min(1f / 30f, Time.unscaledDeltaTime) * 30f;
                kungReadyElapsed30 = Mathf.Min(KungReadyTotal30, kungReadyElapsed30 + dt30);
                int targetTimeLeft = Mathf.Clamp(30 - Mathf.FloorToInt((kungReadyElapsed30 / KungReadyTotal30) * 30f), 0, 30);
                while (duel.State == KungMatch.Phase.Ready && duel.TimeLeft > targetTimeLeft)
                {
                    duel.Step(default);
                }
                buffered = default;
                accumulator = 0f;
                return;
            }

            // Hold combat ticks during the left-to-right stage reveal curtain (FUN_004fc9dc case 1)
            if (duel != null && duel.State == KungMatch.Phase.Fight && kungRevealLeft30 > 0f)
            {
                accumulator = 0;
                return;
            }

            // Hold the final step of non-GameOver Knockout / Intrusion so the 6-step right-to-left black curtain wipe
            // + solid black hold plays at authentic 3DS speed (0.70s @ 30 Hz) before jumping to BeginRound().
            bool needsEndOfRoundWipe = duel != null && !kungPostKoWipeDoneForRound && (
                (duel.State == KungMatch.Phase.Intrusion && duel.TimeLeft == 1) ||
                (duel.State == KungMatch.Phase.Knockout && duel.TimeLeft == 1 &&
                 ((duel.Health == 0 && duel.Stock > 0) || (duel.Health > 0 && duel.Stage < 11))));
            if (needsEndOfRoundWipe)
            {
                float dt30 = Mathf.Min(1f / 30f, Time.unscaledDeltaTime) * 30f;
                kungPostKoWipe30 += dt30;
                if (kungPostKoWipe30 < KungPostKoWipeTotal30)
                {
                    accumulator = 0f;
                    return;
                }
                kungPostKoWipe30 = 0f;
                kungPostKoWipeDoneForRound = true;
            }

            const float step = 1f / 15f;
            while (accumulator >= step && !duel.Over)
            {
                bool canTriggerHandoff = companion == null ||
                    (companion.Chat?.Asking != true && companion.State?.Chanting != true && companion.State?.Unplugged != true);
                bool distracted = companion != null && companion.IsDistractedByTouchTalk;
                if (takeBack) kungTakeBackPressedAnim = true;
                duel.Step(buffered.Shoot || buffered.Bomb ? buffered : pad, takeBack, canTriggerHandoff, distracted);
                takeBack = false;
                buffered = default;
                accumulator -= step;
                if (duel.Over)
                {
                    kungOverHold30 = 0f;
                    Record();
                    break;
                }
            }
        }

        int GetKungCabinetClip()
        {
            if (companion?.State != null && (companion.State.Chanting || companion.State.BannerTicks > 0))
                return 2;
            if (duel != null && (duel.FireAuraTicks > 0 || duel.BarrierTicks > 0 || duel.ScoreShift > 1 || duel.IsHandoffCountingDown))
                return 2;
            if (kungLampPulse30 > 0f)
                return 2;
            return 0; // Clip 0 renders Pic_gradation01 CRT bezel shadow + steady red tubes (FUN_004f1398)
        }

        void DrawKungCabinetFrame()
        {
            if (kungCabinetLayout != null)
                kungCabinetLayout.Draw(GetKungCabinetClip(), kungVisual30, 0f, 120f, 1f,
                    idx => idx >= 0 && idx < 11 ? kungCabinetTextures[idx] : null);
        }

        Texture2D ResolveKungGlyph(char c)
        {
            if (!kung && art != null)
            {
                var twinGlyph = art.ResolveArcadeGlyph(c);
                if (twinGlyph) return twinGlyph;
            }
            if (c >= '0' && c <= '9') return kungImages.TryGetValue(139006 + (c - '0'), out var dTex) ? dTex : null;
            if (c >= 'A' && c <= 'Z') return kungImages.TryGetValue(139016 + (c - 'A'), out var uTex) ? uTex : null;
            if (c >= 'a' && c <= 'z') return kungImages.TryGetValue(139016 + (c - 'a'), out var lTex) ? lTex : null;
            int pIdx = c == '.' ? 0 : c == '=' ? 1 : c == '!' ? 2 : c == '-' ? 4 : c == '*' ? 5 : c == '#' ? 6 : c == '%' ? 7 : -1;
            return pIdx >= 0 ? kungPunctuation[pIdx] : null;
        }

        // Exact implementation of 3DS FUN_004ee3ec in [0..240, 0..240] CRT coordinates:
        // align 0 = left-aligned from x; align 2 = right-aligned so last glyph occupies [x .. x+8]; y is vertical center.
        void ArcadeTextCrt(float x, float centerY, string value, int align = 0)
        {
            if (string.IsNullOrEmpty(value)) return;
            if (!kung && (art == null || !art.HasArcadeFont) && kungImages.Count == 0)
            {
                float approxW = value.Length * 8f;
                float cx = align == 2 ? (x + 8f - approxW * .5f) : (x + approxW * .5f);
                Text(cx, centerY, value, 9, GUI.color, Mathf.Max(64f, approxW + 16f));
                return;
            }
            int len = value.Length;
            for (int i = 0; i < len; i++)
            {
                var tex = ResolveKungGlyph(value[i]);
                if (!tex) continue;
                float cx = align == 2 ? (x - (len - 1 - i) * 8f + 4f) : (x + i * 8f + 4f);
                GUI.DrawTexture(new Rect(cx - 8f, centerY - 8f, 16f, 16f), tex);
            }
        }

        void KungIntro()
        {
            if (testing && !previewIntro) { TestSetup(); return; }
            if (page == 0)
            {
                var cardRect = new Rect(-160, 0, 320, 240);
                GUI.DrawTextureWithTexCoords(cardRect, kungImages[140000],
                    new Rect(96f / 512f, 8f / 256f, 320f / 512f, 240f / 256f));
                if (GUI.Button(cardRect, GUIContent.none, GUIStyle.none) && !IsPointerOverUgui(-1))
                    Next();
                return;
            }
            if (page < TitlePageIndex)
            {
                DrawAttentionStartPage();
                return;
            }

            // Title screen inside 240x240 CRT (FUN_004f8d30)
            Box(new Rect(-120, 0, 240, 240), Color.black);
            GUI.BeginGroup(new Rect(-120, 0, 240, 240));
            try
            {
                GUI.DrawTexture(new Rect(5f, 66f, 230f, 29f), kungImages[154001]);
                // FUN_004ee350(..., 1, 15): 15 ticks ON / 15 ticks OFF @ 30 Hz
                if ((((int)kungVisual30 / 15) & 1) == 0)
                    ArcadeTextCrt(48f, 144f, "PRESS START BUTTON");
                if (kungHudExtras[8])
                    GUI.DrawTexture(new Rect(8f, 186f, 224f, 14f), kungHudExtras[8], ScaleMode.ScaleToFit);
                ArcadeTextCrt(173f, 216f, "CREDIT01");
            }
            finally { GUI.EndGroup(); }

            DrawKungCabinetFrame();
            if (Vertical && !Over)
                DrawKungHandoffMain400();
            if (GUI.Button(new Rect(-120, 0, 240, 240), GUIContent.none, GUIStyle.none) && !IsPointerOverUgui(-1))
                Next();
        }

        void DrawKungEnemyNamePlateCrt(int stageIdx, float leftX, float topY)
        {
            int idx = Mathf.Clamp(stageIdx, 0, 11);
            if (kungHudExtras[0] != null)
            {
                int col = idx / 4, row = idx % 4;
                float u = col * 64f / 256f;
                float v = 1f - (row + 1) * 8f / 32f;
                GUI.DrawTextureWithTexCoords(new Rect(leftX, topY, 64f, 8f), kungHudExtras[0], new Rect(u, v, 64f / 256f, 8f / 32f));
                return;
            }
            ArcadeTextCrt(leftX, topY + 4f, KungEnemyNames[idx]);
        }

        void DrawKungCombatEnemyNameCrt(int stageIdx)
        {
            int idx = Mathf.Clamp(stageIdx, 0, 11);
            string foeTitle = KungEnemyNames[idx];
            float drawX = 232f - foeTitle.Length * 8f;
            DrawKungEnemyNamePlateCrt(idx, drawX, 32f);
        }

        void DrawKungMeterCrt(float halfUnits, bool leftSide)
        {
            int clampedHalf = Mathf.Clamp(Mathf.RoundToInt(halfUnits), 0, 16);
            // Left bar sits at crt_x = 48..112 (between OOLONG and KO); right bar sits at crt_x = 128..192 (between KO and enemy name)
            float barX = leftSide ? 48f : 128f;
            const float barY = 40f;
            if (kungHudExtras[2] != null)
            {
                // FUN_006af7d4 flips the left gauge frame horizontally so outer end-ticks mirror symmetrically around "KO"
                var uv = leftSide ? new Rect(1f, 0f, -1f, 1f) : new Rect(0f, 0f, 1f, 1f);
                GUI.DrawTextureWithTexCoords(new Rect(barX, barY, 64f, 8f), kungHudExtras[2], uv);
            }
            else
            {
                Box(new Rect(barX, barY, 64f, 2f), Color.white);
            }
            if (clampedHalf > 0)
            {
                float w = clampedHalf * 4f;
                float fillX = leftSide ? (barX + 64f - w) : barX;
                if (kungHudExtras[4] != null)
                    GUI.DrawTexture(new Rect(fillX, barY + 2f, w, 6f), kungHudExtras[4]);
                else
                    Box(new Rect(fillX, barY + 2f, w, 6f), new Color(1f, .48f, .05f, 1f));
            }
        }

        void DrawKungPlayerArrowCrt()
        {
            var arrowTex = kungHudExtras[5];
            if (!arrowTex || duel?.Player == null) return;
            int idx;
            if (duel.Assisted)
            {
                // Reflect Girlfriend AI's live 8-way control octant (1=Up .. 8=UpBack relative to facing)
                int oct = duel.LastControlOctant;
                if (oct >= 1 && oct <= 8 && duel.State == KungMatch.Phase.Fight)
                {
                    int rel = oct - 1;
                    idx = duel.Player.Facing >= 0 ? rel : ((8 - rel) % 8);
                }
                else idx = duel.Player.Facing >= 0 ? 2 : 6;
            }
            else
            {
                float ax = pad.X, ay = pad.Y;
                if (ax * ax + ay * ay > .16f && duel.State == KungMatch.Phase.Fight)
                {
                    float ang = Mathf.Atan2(ax, -ay) * Mathf.Rad2Deg;
                    if (ang < 0f) ang += 360f;
                    idx = Mathf.RoundToInt(ang / 45f) % 8;
                }
                else idx = duel.Player.Facing >= 0 ? 2 : 6;
            }
            int col = idx % 4, row = idx / 4;
            float u = col * .25f;
            float v = 1f - (row + 1) * .25f;
            GUI.DrawTextureWithTexCoords(new Rect(duel.Player.X - 8f, 217f, 16f, 16f), arrowTex, new Rect(u, v, .25f, .25f));
        }

        void DrawKungStageBackgroundCrt()
        {
            if (duel.Stage <= 5)
            {
                if (kungWaterfallLayout != null &&
                    kungWaterfallLayout.Draw(1, kungVisual30, 120f, 128f, 1f,
                        idx => idx == 83 ? kungImages[139083] : idx == 84 ? kungHudExtras[7] : null))
                {
                    return;
                }
                GUI.DrawTextureWithTexCoords(new Rect(0, 0, 240, 240), kungImages[139083],
                    new Rect(8f / 256f, 16f / 256f, 240f / 256f, 240f / 256f));
                if (kungHudExtras[7] != null)
                {
                    float t = 10f + (kungVisual30 % 15f);
                    bool vis = (t >= 10f && t < 13f) || (t >= 16f && t < 19f) || (t >= 22f && t < 25f);
                    if (vis)
                    {
                        float u = (t - 10f) / 15f;
                        float py = Mathf.Lerp(106f, 126f, u * u * (3f - 2f * u));
                        GUI.DrawTexture(new Rect(58f - 8f, py - 8f, 16f, 16f), kungHudExtras[7]);
                    }
                }
                return;
            }
            GUI.DrawTextureWithTexCoords(new Rect(0, 0, 240, 240), kungImages[139085],
                new Rect(8f / 256f, 16f / 256f, 240f / 256f, 240f / 256f));
        }

        void DrawKungStage5PortalsCrt()
        {
            if (duel.Stage != 5 || !kungImages.TryGetValue(145008, out var portalTex) || !portalTex) return;
            // FUN_004f6bd4:55-64 + FUN_004f4f30: Stage 5 spawns Feedle from swirling blue portals at arena edges
            foreach (var foe in duel.Enemies)
            {
                if (foe.Wait > 0 || (foe.RespawnTicks > 0 && foe.RespawnTicks <= 3) || foe.X <= 46 || foe.X >= 194)
                {
                    if (((int)kungVisual30 & 1) == 0)
                    {
                        float px = (foe.RespawnTicks > 0 && foe.RespawnTicks <= 3 ? foe.RespawnSide < 0 : foe.X < 120) ? 24f : 216f;
                        GUI.DrawTexture(new Rect(px - 16f, 208f - 16f, 32f, 32f), portalTex);
                    }
                }
            }
        }

        void DrawFighterSpriteCrt(KungMatch.Fighter f, bool player, int stageOverride = 0)
        {
            // Barrier invincibility (FUN_004f1688) and Fire Aura (FUN_004f1410) blink every 2 frames;
            // normal hit stun does NOT hide fighters—it shudders ±1px horizontally (FUN_004fb8dc:149-155).
            if (player && duel.BarrierTicks > 0 && ((int)kungVisual30 & 2) != 0 && duel.State == KungMatch.Phase.Fight)
                return;

            int stg = stageOverride > 0 ? stageOverride : duel.Stage;
            bool down = player ? duel.Health == 0 : (stageOverride == 0 && duel.Rival == 0);
            int frame = f.Pose;
            if (down)
            {
                if (player)
                {
                    // Authentic 2-frame KO impact & twitch between 139/079 (25) and 139/080 (26)
                    bool twitch = duel.State == KungMatch.Phase.Knockout &&
                                  (duel.TimeLeft >= 34 || (duel.TimeLeft >= 25 && duel.TimeLeft <= 28));
                    frame = twitch ? 25 : 26;
                }
                else
                {
                    int downPose = KungEnemyDownPoses[Mathf.Clamp(stg - 1, 0, KungEnemyDownPoses.Length - 1)];
                    if (kungImages.ContainsKey((140 + stg) * 1000 + downPose))
                        frame = downPose;
                }
            }

            if (!kungImages.TryGetValue(player ? 139054 + frame : (140 + stg) * 1000 + frame, out var image) || !image)
                return;

            bool flip = player ? f.Facing < 0 : f.Facing > 0;
            float y = player || stg != 1 ? 208f : 204f;
            float shudderX = (f.Stun > 0 && duel.State == KungMatch.Phase.Fight) ? (((duel.Tick & 1) == 0) ? 1f : -1f) : 0f;
            var rect = new Rect(f.X + shudderX - image.width * .5f, y - f.Lift - image.height * .5f, image.width, image.height);
            var old = GUI.color;
            if (player && duel.FireAuraTicks > 0)
                GUI.color = (((int)kungVisual30 & 2) == 0) ? new Color(1f, .28f, .08f, 1f) : Color.white;
            GUI.DrawTextureWithTexCoords(rect, image, flip ? new Rect(1, 0, -1, 1) : new Rect(0, 0, 1, 1));
            GUI.color = old;
        }

        void DrawKungHitSparkCrt()
        {
            if (duel == null || duel.SparkTicks <= 0) return;
            // GameMain.l2rg[1] Pic_Efe: 0 -> 139/001 (Red), 1 -> 139/002 (Blue), 2 -> 139/003 (White), 3 -> 139/004 (Yellow)
            int texKey = 139001 + Mathf.Clamp(duel.SparkClip, 0, 3);
            if (kungImages.TryGetValue(texKey, out var sparkTex) && sparkTex)
                GUI.DrawTexture(new Rect(duel.SparkX - 8f, duel.SparkY - 8f, 16f, 16f), sparkTex);
        }

        // Authentic black curtain wipe from RIGHT to LEFT across the 240x240 CRT (FUN_004fec38 / FUN_004f7c74 / FUN_004f8944)
        static void DrawRightToLeftBlackCurtainCrt(float progress01, int quantizedSteps)
        {
            float p = Mathf.Clamp01(progress01);
            if (p <= 0f) return;
            if (quantizedSteps > 0)
                p = Mathf.Ceil(p * quantizedSteps) / quantizedSteps;
            float w = Mathf.Clamp(Mathf.Round(p * 240f), 0f, 240f);
            if (w > 0f)
                Box(new Rect(240f - w, 0f, w, 240f), Color.black);
        }

        void DrawKungReadyScreenCrt()
        {
            Box(new Rect(0, 0, 240, 240), Color.black);
            float t30 = kungReadyElapsed30;
            const float stageStart30 = KungHistoryHold30 + KungHistoryWipe30; // 150f

            // Second half of Ready (150..258 ticks @ 30 Hz): "STAGE N" (3.0s) + 12-step right-to-left black wipe (0.40s) + 0.20s black hold
            if (t30 >= stageStart30)
            {
                float stageLocal30 = t30 - stageStart30;
                ArcadeTextCrt(80f, 128f, $"STAGE {duel.Stage}");
                if (stageLocal30 >= KungStageBannerHold30)
                {
                    float wipeProgress = Mathf.Clamp01((stageLocal30 - KungStageBannerHold30) / 12f);
                    DrawRightToLeftBlackCurtainCrt(wipeProgress, 12);
                }
                return;
            }

            // First half of Ready (0..150 ticks @ 30 Hz): HOT FIGHTING HISTORY (Stages 1-5) / MASTERHAND HISTORY (Stages 6-12)
            // Exact positions, blinking current name, authentic pbVar4[2..3] stance pose table, and downed defeated sprites
            bool masterhand = duel.Stage >= 6;
            ArcadeTextCrt(40f, 20f, masterhand ? "MASTERHAND HISTORY" : "HOT FIGHTING HISTORY");
            ArcadeTextCrt(64f, 44f, "NEXT OPPONENT");

            int tick30 = (int)kungVisual30;
            bool blinkCurrentNameOn = ((tick30 / 5) % 2) == 0; // FUN_005032e8(..., 1, 5)

            if (!masterhand)
            {
                float[] spX = { 48f, 120f, 184f, 88f, 152f };
                float[] spY = { 96f, 104f, 104f, 184f, 184f };
                float[] nmX = { 52f - 20f, 160f - 56f, 248f - 84f, 112f - 36f, 200f - 68f };
                float[] nmY = { 72f, 72f, 72f, 152f, 152f };

                for (int i = 0; i < 5; i++)
                {
                    int s = i + 1;
                    if (s != duel.Stage || blinkCurrentNameOn)
                        DrawKungEnemyNamePlateCrt(s - 1, nmX[i], nmY[i]);

                    int pose = -1;
                    if (s == duel.Stage)
                    {
                        var seq = KungHistoryPoses[s - 1];
                        int rate = s == 3 ? 2 : 4; // ~133ms per stance pose (verified from 3DS video & FUN_004f7c74)
                        pose = seq[(tick30 / rate) % seq.Length];
                    }
                    else if (s < duel.Stage)
                    {
                        pose = KungEnemyDownPoses[s - 1];
                    }
                    else if (s == 2)
                    {
                        pose = 6; // FUN_004f7c74 case 0: STAR preview pose 6
                    }
                    else if (s == 3)
                    {
                        pose = 8; // FUN_004f7c74 case 0/1: NUNCHA preview pose 8
                    }

                    DrawKungHistorySlotSpriteCrt(s, pose, spX[i], spY[i]);
                }
            }
            else
            {
                float[] spX = { 44f, 100f, 152f, 208f, 88f, 152f };
                float[] spY = { 104f, 104f, 104f, 104f, 184f, 184f };
                float[] nmX = { 20f, 84f, 140f, 184f, 64f, 132f };
                float[] nmY = { 72f, 72f, 72f, 72f, 152f, 152f };

                for (int i = 0; i < 6; i++)
                {
                    int s = (i == 5 && duel.Stage == 12) ? 12 : (6 + i);
                    if (s != duel.Stage || blinkCurrentNameOn)
                        DrawKungEnemyNamePlateCrt(s - 1, nmX[i], nmY[i]);

                    int pose = -1;
                    if (s == duel.Stage)
                    {
                        var seq = KungHistoryPoses[s - 1];
                        pose = seq[(tick30 / 4) % seq.Length];
                    }
                    else if (s < duel.Stage)
                    {
                        pose = KungEnemyDownPoses[s - 1];
                    }

                    DrawKungHistorySlotSpriteCrt(s, pose, spX[i], spY[i]);
                }
            }

            // End of History (135..150 ticks @ 30 Hz): 6-step right-to-left black wipe (0.40s) + 0.10s black hold (FUN_004f7c74:172-195)
            if (t30 >= KungHistoryHold30)
            {
                float wipeProgress = Mathf.Clamp01((t30 - KungHistoryHold30) / 12f);
                DrawRightToLeftBlackCurtainCrt(wipeProgress, 6);
            }
        }

        void DrawKungHistorySlotSpriteCrt(int stage, int pose, float cx, float cy)
        {
            if (pose >= 0 && kungImages.TryGetValue((140 + stage) * 1000 + pose, out var foeTex) && foeTex)
            {
                GUI.DrawTexture(new Rect(cx - foeTex.width * .5f, cy - foeTex.height * .5f, foeTex.width, foeTex.height), foeTex);
                return;
            }
            if (kungHudExtras[6] != null)
                GUI.DrawTexture(new Rect(cx - 16f, cy - 16f, 32f, 32f), kungHudExtras[6]);
        }

        Texture2D ResolveKungCommonTex(int idx) => idx >= 0 && idx < kungCommonTextures.Length ? kungCommonTextures[idx] : null;

        // Authentic 3DS main-screen handoff overlays (FUN_004f0434 / FUN_004f0bf8 / FUN_004f06c4)
        // rendered in 400x240 [-200..+200, 0..240] cabinet space using Package_00138/Common.l2rg[2, 5, 6, 7]:
        // - Common.l2rg[7] ("交代中", pos=(-161, 89)): slides onto the left arcade cabinet bezel (never blocks the 240x240 CRT!).
        // - Common.l2rg[6] ("カノジョと交代まで" / "カノジョと交代する？", pos=(0, 99)): slides flush onto the top of the CRT (y=21).
        // - Common.l2rg[5] (128x128 red disc) + Common.l2rg[2] ("3"->"2"->"1"->"交代"): CRT center (0, 120) for Player -> Girlfriend.
        void DrawKungHandoffMain400()
        {
            if (duel == null || Over) return;
            int tick30 = (int)kungVisual30;
            bool alt = ((tick30 / 10) & 1) != 0;

            // 1. Common.l2rg[7]: "交代中" badge on the left arcade cabinet frame (avoiding top-left Pause button on narrow 16:9 screens)
            bool showActiveBadge = duel.State == KungMatch.Phase.Fight && duel.Assisted && !duel.IsHandoffCountingDown;
            if (showActiveBadge || kungActiveBadgeExit30 > 0f)
            {
                GetTopLeftHudRects240(out _, out var rPause);
                float badgeRootY = rPause.xMax > -198f ? 152f : 120f;
                int bClip = showActiveBadge ? (kungActiveBadgeEnter30 < 30f ? 0 : 1) : 2;
                float bElapsed = showActiveBadge
                    ? (bClip == 0 ? kungActiveBadgeEnter30 : (kungActiveBadgeEnter30 - 30f))
                    : (30f - kungActiveBadgeExit30);
                if (kungCommonLayouts[7] == null ||
                    !kungCommonLayouts[7].Draw(bClip, bElapsed, 0f, badgeRootY, 1f, ResolveKungCommonTex))
                {
                    var activeTex = kungCommonTextures[alt ? 39 : 38] ?? kungCommonTextures[38];
                    if (activeTex)
                        GUI.DrawTexture(new Rect(-195f, badgeRootY - 105f, 68f, 34f), activeTex, ScaleMode.ScaleToFit);
                }
            }

            bool counting = duel.IsHandoffCountingDown;
            bool exiting = !counting && kungHandoffExit30 > 0f && duel.State == KungMatch.Phase.Fight;
            if (!counting && !exiting) return;

            bool assistedMode = counting ? duel.Assisted : lastHandoffWasAssisted;

            // 2. Common.l2rg[6]: Top banner ("カノジョと交代まで" clips 0/1/2 vs "カノジョと交代する？" clips 3/4/5)
            int topClip = assistedMode
                ? (counting ? (kungHandoffEnter30 < 30f ? 3 : 4) : 5)
                : (counting ? (kungHandoffEnter30 < 30f ? 0 : 1) : 2);
            float topElapsed = counting
                ? (kungHandoffEnter30 < 30f ? kungHandoffEnter30 : (kungHandoffEnter30 - 30f))
                : (30f - kungHandoffExit30);
            if (kungCommonLayouts[6] == null ||
                !kungCommonLayouts[6].Draw(topClip, topElapsed, 0f, 120f, 1f, ResolveKungCommonTex))
            {
                int bannerIdx = assistedMode ? (alt ? 37 : 36) : (alt ? 35 : 34);
                var bannerTex = kungCommonTextures[bannerIdx] ?? kungCommonTextures[assistedMode ? 36 : 34];
                if (bannerTex)
                    GUI.DrawTexture(new Rect(-98f, 2f, 196f, 44f), bannerTex, ScaleMode.ScaleToFit);
            }

            // When Assisted == true ("カノジョと交代する？", Image 4), CRT center stays completely clear!
            if (assistedMode) return;

            // 3. Player -> Girlfriend ("カノジョと交代まで", Image 3): Common.l2rg[5] 128x128 red disc + Common.l2rg[2] "3->2->1->交代"
            if (exiting && kungHandoffExit30 <= 15f) return; // Clips 3 & 6 finish in 15 frames @ 30 Hz
            float exit15 = 30f - kungHandoffExit30;
            int plateClip = counting ? (kungHandoffEnter30 < 15f ? 0 : 1) : 3;
            float plateElapsed = counting ? (plateClip == 0 ? kungHandoffEnter30 : 0f) : exit15;
            if (kungCommonLayouts[5] == null ||
                !kungCommonLayouts[5].Draw(plateClip, plateElapsed, 0f, 120f, 1f, ResolveKungCommonTex))
            {
                var redDisc = kungCommonTextures[33] ?? kungCommonTextures[31];
                if (redDisc)
                    GUI.DrawTexture(new Rect(-62f, 58f, 124f, 124f), redDisc, ScaleMode.ScaleToFit);
            }

            // FUN_004f06c4:140-146: clip 0 (pop-in '3') -> clip 1 ('3') -> clip 2 ('2') -> clip 3 ('1') -> clip 4 ('交代') -> clip 6 (pop-out)
            int txtClip;
            float txtElapsed = 0f;
            if (!counting)
            {
                txtClip = 6;
                txtElapsed = exit15;
            }
            else if (kungHandoffEnter30 < 15f)
            {
                txtClip = 0;
                txtElapsed = kungHandoffEnter30;
            }
            else
            {
                txtClip = duel.ChangeTicks > 45 ? 1 : duel.ChangeTicks > 30 ? 2 : duel.ChangeTicks > 15 ? 3 : 4;
            }

            if (kungCommonLayouts[2] == null ||
                !kungCommonLayouts[2].Draw(txtClip, txtElapsed, 0f, 120f, 1f, ResolveKungCommonTex))
            {
                int numIdx = !counting ? 23 : (duel.ChangeTicks > 45 ? 26 : duel.ChangeTicks > 30 ? 25 : duel.ChangeTicks > 15 ? 24 : 23);
                var numTex = kungCommonTextures[numIdx];
                if (numTex)
                    GUI.DrawTexture(new Rect(-32f, 88f, 64f, 64f), numTex, ScaleMode.ScaleToFit);
            }
        }

        internal bool HasKungPartnerTakeBackOverlay =>
            kung && !paused && !Over && duel != null &&
            (CanTakeBack || (lastHandoffWasAssisted && kungHandoffExit30 > 15f && duel.State == KungMatch.Phase.Fight));

        internal Rect GetKungTakeBackButtonRect240(Rect pipRect, float maxBottomY)
        {
            bool hasSubtitle = !string.IsNullOrEmpty(companion?.Speaking?.Text);
            float topY = pipRect.yMax + (hasSubtitle ? 15.5f : 2.5f);
            float availH = Mathf.Max(26f, maxBottomY - topY);
            float size = Mathf.Clamp(availH - 1f, 27f, 46f);
            float cx = pipRect.center.x;
            float cy = topY + availH * 0.5f;
            return new Rect(cx - size * 0.5f, cy - size * 0.5f, size, size);
        }

        // Authentic 3DS Sub-screen circular blue "交代" touch button (FUN_004f0bf8 / FUN_004f06c4):
        // Common.l2rg[4] (blue dial) + Common.l2rg[8] (10-segment shrinking red ring) + Common.l2rg[2] (pulsing "交代" text)
        void DrawKungPartnerTakeBackButton240(Rect pipRect, float maxBottomY)
        {
            if (!HasKungPartnerTakeBackOverlay) return;
            var r = GetKungTakeBackButtonRect240(pipRect, maxBottomY);
            bool counting = CanTakeBack;
            float exit15 = Mathf.Clamp(30f - kungHandoffExit30, 0f, 15f);
            float layoutScale = r.width / 116f;

            if (Event.current.type == EventType.Repaint)
            {
                int dialClip = !counting ? 3 : (kungTakeBackPressedAnim ? 2 : (kungHandoffEnter30 < 15f ? 0 : 1));
                float dialElapsed = !counting ? exit15 : (dialClip == 0 ? kungHandoffEnter30 : 0f);
                bool drewDial = kungCommonLayouts[4] != null &&
                    kungCommonLayouts[4].Draw(dialClip, dialElapsed, r.center.x, r.center.y, layoutScale, ResolveKungCommonTex);
                if (!drewDial)
                {
                    var dialTex = kungCommonTextures[kungTakeBackPressedAnim ? 32 : 31] ?? kungCommonTextures[31];
                    if (dialTex) GUI.DrawTexture(r, dialTex, ScaleMode.ScaleToFit);
                }

                // FUN_004f06c4:159 -> iVar1 = 11 - framesLeft / 12 (clips 1..10 across 120 frames = 60 steps, clip 0 pop-in, clip 11 fade-out)
                int framesLeft30 = counting ? Mathf.Clamp(duel.ChangeTicks * 2, 1, 120) : 0;
                int ringClip = !counting ? 11 : (kungHandoffEnter30 < 15f ? 0 : Mathf.Clamp(11 - framesLeft30 / 12, 1, 10));
                float ringElapsed = !counting ? exit15 : (ringClip == 0 ? kungHandoffEnter30 : 0f);
                bool drewRing = kungCommonLayouts[8] != null &&
                    kungCommonLayouts[8].Draw(ringClip, ringElapsed, r.center.x, r.center.y, layoutScale, ResolveKungCommonTex);
                if (!drewRing && counting)
                {
                    float ratio = Mathf.Clamp01(duel.ChangeTicks / 60f);
                    int segIdx = Mathf.Clamp(40 + Mathf.FloorToInt(ratio * 9.99f), 40, 49);
                    var ringTex = kungCommonTextures[segIdx];
                    if (ringTex) GUI.DrawTexture(r, ringTex, ScaleMode.ScaleToFit);
                }

                int txtClip = !counting ? 6 : (kungHandoffEnter30 < 15f ? 7 : 8);
                float txtElapsed = !counting ? exit15 : (txtClip == 7 ? kungHandoffEnter30 : (kungHandoffEnter30 - 15f));
                bool drewTxt = kungCommonLayouts[2] != null &&
                    kungCommonLayouts[2].Draw(txtClip, txtElapsed, r.center.x, r.center.y, layoutScale, ResolveKungCommonTex);
                if (!drewTxt)
                {
                    var txtTex = kungCommonTextures[23];
                    if (txtTex)
                    {
                        float tw = r.width * 0.62f;
                        GUI.DrawTexture(new Rect(r.center.x - tw * 0.5f, r.center.y - tw * 0.5f, tw, tw), txtTex, ScaleMode.ScaleToFit);
                    }
                }
            }
            if (counting && GUI.Button(r, GUIContent.none, GUIStyle.none))
            {
                sound?.Cue(5); // FUN_004f06c4:162 SE 0x100031a confirm chime
                kungTakeBackPressedAnim = true;
                takeBack = true;
            }
        }

        // Authentic CRT SCORE RANKING screen (FUN_0050225c): pure 8x8 arcade pixel font inside the 240x240 CRT bezel
        void DrawKungRankingScreenCrt()
        {
            Box(new Rect(0, 0, 240, 240), Color.black);
            ArcadeTextCrt(68f, 32f, "SCORE RANKING");
            ArcadeTextCrt(37f, 48f, "RANK");
            ArcadeTextCrt(136f, 48f, "SCORE");

            int tick30 = (int)(kung ? kungVisual30 : twinVisual30);
            bool highlightOn = ((tick30 / 6) % 2) == 0; // FUN_004ee350(..., 1, 6)
            var old = GUI.color;
            int count = Mathf.Min(10, scores.Length);
            for (int i = 0; i < count; i++)
            {
                float rowY = 64f + i * 16f;
                bool mine = rank > 0 && (i + 1 == rank);
                GUI.color = mine ? new Color(1f, .35f, 1f, 1f) : Color.white;

                if (!mine || highlightOn)
                {
                    ArcadeTextCrt(37f, rowY, KungRankLabels[i]);
                    ArcadeTextCrt(152f, rowY, scores[i].ToString(), align: 2);
                }

                string initials = mine ? CurrentInitials : (rankNames[i] ?? "AAA");
                if (string.IsNullOrEmpty(initials) || initials.Length < 3) initials = "AAA";
                for (int c = 0; c < 3; c++)
                {
                    bool cursorBlinkOff = mine && c == initialCursorSlot && !highlightOn;
                    if (!cursorBlinkOff)
                        ArcadeTextCrt(184f + c * 8f, rowY, initials[c].ToString());
                }
            }
            GUI.color = old;
        }

        void DrawKung()
        {
            if (error != null)
            {
                Text(0, 95, error, 11, Color.white);
                if (Button(0, 142, 100, "返回")) Exit();
                return;
            }
            if (duel == null) { KungIntro(); return; }

            // Authentic CRT SCORE RANKING screen after GAME OVER hold (FUN_0050225c)
            if (Over && ranking)
            {
                Box(new Rect(-120, 0, 240, 240), Color.black);
                GUI.BeginGroup(new Rect(-120, 0, 240, 240));
                try { DrawKungRankingScreenCrt(); }
                finally { GUI.EndGroup(); }
                DrawKungCabinetFrame();
                if (kungOverHold30 >= 90f && GUI.Button(new Rect(-120, 0, 240, 240), GUIContent.none, GUIStyle.none) && !IsPointerOverUgui(-1))
                    FinishPostGameRanking();
                return;
            }

            if (duel.State == KungMatch.Phase.Ready && !paused && !Over)
            {
                Box(new Rect(-120, 0, 240, 240), Color.black);
                GUI.BeginGroup(new Rect(-120, 0, 240, 240));
                try { DrawKungReadyScreenCrt(); }
                finally { GUI.EndGroup(); }
                DrawKungCabinetFrame();
                return;
            }

            Box(new Rect(-120, 0, 240, 240), Color.black);
            GUI.BeginGroup(new Rect(-120, 0, 240, 240));
            try
            {
                DrawKungStageBackgroundCrt();
                bestKungScore = Math.Max(bestKungScore, duel.Score);

                // FUN_004fc9dc:338 & 721 -> "1UP" blinks 10 ticks ON / 10 ticks OFF @ 30 Hz, solid ON during enemy KO score tally
                bool solid1Up = (duel.State == KungMatch.Phase.Knockout && duel.Health > 0) || Over;
                if (solid1Up || (((int)kungVisual30 / 10) & 1) == 0)
                    ArcadeTextCrt(0f, 12f, "1UP");

                ArcadeTextCrt(48f, 20f, duel.Score.ToString(), align: 2);
                ArcadeTextCrt(144f, 20f, bestKungScore.ToString(), align: 2);

                if (kungHudExtras[1])
                {
                    int shownLives = Mathf.Clamp(duel.Stock, 0, 12);
                    for (int s = 0; s < shownLives; s++)
                        GUI.DrawTexture(new Rect(s * 8f - 4f, 16f, 16f, 16f), kungHudExtras[1]);
                }

                DrawKungCombatEnemyNameCrt(duel.Stage - 1);

                // FUN_004fc9dc:635-642 & 723-726 -> During win KO, Oolong's HP gauge drains into score;
                // on PERFECT (full 8 HP), left HP gauge hides and "PERFECT <bonus>" appears in that HUD slot!
                bool showPerfectInHud = (duel.State == KungMatch.Phase.Knockout || duel.State == KungMatch.Phase.Won) &&
                                        duel.Health == 8 && duel.TimeLeft <= 8;
                if (showPerfectInHud)
                {
                    int perfectBonus = (duel.Stage * 5000) << duel.ScoreShift;
                    ArcadeTextCrt(0f, 44f, "PERFECT");
                    ArcadeTextCrt(96f, 44f, perfectBonus.ToString(), align: 2);
                }
                else
                {
                    float shownPlayerHalfHp = duel.Health * 2f;
                    if (duel.State == KungMatch.Phase.Knockout && duel.Health > 0)
                    {
                        int drained = Mathf.Clamp(24 - duel.TimeLeft, 0, duel.Health * 2);
                        shownPlayerHalfHp = Mathf.Max(0, duel.Health * 2 - drained);
                    }
                    else if (duel.State == KungMatch.Phase.Won)
                    {
                        shownPlayerHalfHp = 0f;
                    }
                    DrawKungMeterCrt(shownPlayerHalfHp, true);
                }
                DrawKungMeterCrt(duel.Rival * 2f, false);

                DrawKungStage5PortalsCrt();
                foreach (var foe in duel.Enemies) DrawFighterSpriteCrt(foe, false);
                if (duel.AmbushSyaorin != null) DrawFighterSpriteCrt(duel.AmbushSyaorin, false, stageOverride: 12);
                DrawFighterSpriteCrt(duel.Player, true);
                // Miracle buff emblem Pic_Miracle_Obj (GameMain.l2rg[7], 139/053) above Oolong (FUN_004f1410 / FUN_004f1688)
                bool showKungMiracleObj = duel.FireAuraTicks > 0 || duel.BarrierTicks > 0 || duel.ScoreShift > 1 ||
                    (companion?.State != null && companion.State.BannerTicks > 0 && !companion.State.LastMiracleWasPrank);
                if (showKungMiracleObj && kungHudExtras[3] != null && duel.Player != null && duel.Health > 0)
                {
                    float bob = (((int)kungVisual30 / 6) & 1) == 0 ? 0f : -2f;
                    GUI.DrawTexture(new Rect(duel.Player.X - 8f, 208f - duel.Player.Lift - 30f + bob, 16f, 16f), kungHudExtras[3]);
                }
                DrawKungHitSparkCrt();
                DrawKungPlayerArrowCrt();

                if (duel.IntrusionFlash > 0)
                    Box(new Rect(0, 48, 240, 192), new Color(1f, 1f, .92f, duel.IntrusionFlash * .28f));

                foreach (var shot in duel.Shots)
                {
                    if (duel.Stage == 6 && duel.Enemies.Count > 0 && kungImages.TryGetValue(146008, out var linkTex) && linkTex)
                    {
                        // FUN_004fc9dc:245-258: 8 interpolated Stage06.l2rg Layout 1 (146/008) chain-link beads
                        float handX = duel.Enemies[0].X + duel.Enemies[0].Facing * 10f;
                        const float handY = 198f;
                        float tipX = shot.X;
                        float tipY = 224f - shot.Height;
                        for (int b = 1; b <= 7; b++)
                        {
                            float u = b / 8f;
                            float lx = Mathf.Lerp(handX, tipX, u);
                            float ly = Mathf.Lerp(handY, tipY, u);
                            GUI.DrawTexture(new Rect(lx - 5f, ly - 5f, 10f, 10f), linkTex);
                        }
                    }
                    var tex = kungImages[duel.Stage == 2 ? 142013 + shot.Age % 4 :
                        duel.Stage == 6 ? 146008 : 148009 + shot.Age % 5];
                    GUI.DrawTexture(new Rect(shot.X - 8f, 216f - shot.Height, 16f, 16f), tex);
                }

                if (Vertical)
                    companion?.DrawMiracleOverlay(new Rect(0, 0, 240, 240), font);

                // FUN_004fc9dc:648-651 & 780-781 -> Authentic black playfield panel + "GAME  OVER" (no custom mobile button menu)
                bool showGameOverOnPlayfield = Over ||
                    (duel.State == KungMatch.Phase.Knockout && duel.Health == 0 && duel.Stock == 0 && duel.TimeLeft <= 31) ||
                    (duel.State == KungMatch.Phase.Knockout && duel.Health > 0 && duel.Stage >= 11 && duel.TimeLeft <= 4);
                if (showGameOverOnPlayfield)
                {
                    Box(new Rect(0, 48, 240, 192), Color.black);
                    ArcadeTextCrt(72f, 132f, "GAME  OVER");
                }
                else
                {
                    // Fight start left-to-right black curtain reveal (FUN_004fc9dc case 1: 3 ticks settle + 15 ticks across 12 * 20px = 240px)
                    if (duel.State == KungMatch.Phase.Fight && kungRevealLeft30 > 0f)
                    {
                        float revealRatio = Mathf.Clamp01(kungRevealLeft30 / 15f);
                        int step12 = Mathf.Clamp(Mathf.CeilToInt(revealRatio * 12f), 0, 12);
                        float w = step12 * 20f;
                        if (w > 0f) Box(new Rect(240f - w, 0f, w, 240f), Color.black);
                    }
                    // End-of-KO / End-of-Intrusion right-to-left black curtain wipe (FUN_004fc9dc: 13 ticks across 6 * 40px + 8 ticks black hold)
                    else if (kungPostKoWipe30 > 0f)
                    {
                        DrawRightToLeftBlackCurtainCrt(Mathf.Clamp01(kungPostKoWipe30 / 13f), 6);
                    }
                }

                if (paused && !Over)
                {
                    Box(new Rect(0, 48, 240, 192), new Color(0f, 0f, 0f, .55f));
                    if ((((int)(Time.realtimeSinceStartup * 3f)) & 1) == 0)
                        ArcadeTextCrt(100f, 128f, "PAUSE");
                }
            }
            finally { GUI.EndGroup(); }

            if (Vertical && companion?.State?.Unplugged == true)
            {
                Box(new Rect(-120, 0, 240, 240), Color.black);
                DrawKungCabinetFrame();
                if (GUI.Button(new Rect(-120, 0, 240, 240), GUIContent.none, GUIStyle.none) && !IsPointerOverUgui(-1))
                    CompleteUnpluggedRoundAndExit();
                return;
            }

            DrawKungCabinetFrame();
            if (Vertical && !Over)
                DrawKungHandoffMain400();

            if (paused && !Over && GUI.Button(new Rect(-120, 0, 240, 240), GUIContent.none, GUIStyle.none) && !IsPointerOverUgui(-1))
                Pause(false);
            else if (Over && !ranking && kungOverHold30 >= 15f && GUI.Button(new Rect(-120, 0, 240, 240), GUIContent.none, GUIStyle.none) && !IsPointerOverUgui(-1))
            {
                ranking = true;
                kungOverHold30 = Mathf.Max(kungOverHold30, 80f);
            }
        }
    }
}
