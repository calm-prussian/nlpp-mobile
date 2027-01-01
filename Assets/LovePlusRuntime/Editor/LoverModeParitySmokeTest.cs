using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Demo;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Scenario.Editor
{
    public static class LoverModeParitySmokeTest
    {
        public static void RunAllLoverParityFromCommandLine()
        {
            RunSectionARegressionSuiteFromCommandLine();
            RunLoverSectionBFromCommandLine();
            LegacySkinshipSessionSmokeTest.RunFromCommandLine();
            FriendModeParitySmokeTest.RunFromCommandLine();
            NaturalDreamSmokeTest.RunAll();
            Debug.Log("LOVEPLUS_LOVER_ALL_PARITY_PASS");
        }

        public static void RunSectionARegressionSuiteFromCommandLine()
        {
            RunLoverSectionAFromCommandLine();
            LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusLoverFoodMenuPanelSmokeTest", "RunFromCommandLine");
            NativeBackgroundMusicSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_LOVER_SECTION_A_SUITE_PASS");
        }

        public static void RunLoverSectionBFromCommandLine()
        {
            VerifyB1SpecialItemAndTodoStatus();
            VerifyB2InventoryCategoriesAndGivenGifts();
            VerifyB3TownMapAtmosphere();
            VerifyB4DiaryLockAndResetProtection();
            VerifyB5PhotoMailMarkAndFilter();
            VerifyB6PhoneDatePrepD6AndFoodFeedback();
            VerifyB7Original3dsLoverSectionsImport();
            Debug.Log("LOVEPLUS_LOVER_SECTION_B_PARITY_OK");
        }

        public static void RunLoverSectionAFromCommandLine()
        {
            VerifyA2CalendarNewBitFlag();
            VerifyA3ImportedClockAndZeroElapsedDays();
            VerifyA4SynchronizeLoverClockRollover();
            VerifyA7RomanticStrokeHighRefreshRate();
            VerifyA9RenewalEnvironmentProgrammes();
            VerifyA11FoodMenuCancelWhenUnaffordable();
            VerifyA12ItemSessionAllCategories();
            VerifyA13ShopOwnedGuardAndNewFlags();
            VerifyA15PhotoAlbumCacheInvalidation();
            Debug.Log("LOVEPLUS_LOVER_SECTION_A_PARITY_OK");
        }

        private static void VerifyA2CalendarNewBitFlag()
        {
            var state = new ScenarioGameState();
            state.WriteBitFlag(0x04000695, 1);
            Need(state.ReadBitFlag(0x04000695) == 1u, "A2: bit flag 0x04000695 did not persist.");
            state.WriteBitFlag(0x04000695, 0);
            Need(state.ReadBitFlag(0x04000695) == 0u, "A2: bit flag 0x04000695 did not clear.");
        }

        private static void VerifyA3ImportedClockAndZeroElapsedDays()
        {
            var observed = new DateTime(2026, 11, 10, 14, 30, 0);
            var calendarObserved = new DateTime(2026, 11, 9, 20, 0, 0);
            var day = LovePlusLoverDayState.CreateImportedClock(observed, calendarObserved, elapsedDays: 0);
            Need(day.ObservedAt == observed &&
                day.CalendarObservedAt == calendarObserved &&
                day.ElapsedDays == 0,
                "A3: CreateImportedClock lost elapsedDays=0 or distinct calendarObservedAt.");
            var snap = day.CaptureSnapshot();
            var restored = LovePlusLoverDayState.Restore(snap);
            Need(restored.ObservedAt == observed && restored.CalendarObservedAt == calendarObserved && restored.ElapsedDays == 0,
                "A3: LoverDayState snapshot round-trip did not preserve elapsedDays=0 / calendarObservedAt.");
        }

        private static void VerifyA4SynchronizeLoverClockRollover()
        {
            var dir = Path.Combine(Path.GetTempPath(), "lp-a4-sync-" + Guid.NewGuid().ToString("N"));
            try
            {
                var evening = new DateTime(2026, 11, 9, 20, 0, 0);
                var before = new DateTime(2026, 11, 10, 4, 0, 0);
                var after = new DateTime(2026, 11, 10, 6, 0, 0);
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(dir));
                persistent.StartNewGame();
                persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(0);
                persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                    persistent.Progression.Calendar.OriginalDate);
                persistent.StoryMode.CompleteFriendMode();
                var host = new LovePlusStoryModeSession(
                    persistent.Progression, persistent.ScenarioState, persistent.StoryMode, LovePlusStoryModeDemoContent.Create());
                host.InitializeLoverHome(observedTime: evening);
                var planner = new LovePlusLoverSchedulePlanningSession(persistent.Progression, persistent.ScenarioState,
                    host.LoverCurrentDay, (state, plan) =>
                    {
                        var rows = new System.Collections.Generic.IReadOnlyList<LovePlusLoverScheduleCandidate>[4];
                        for (var slot = 0; slot < 4; slot++) rows[slot] = new[] { new LovePlusLoverScheduleCandidate((byte)(3 + slot)) };
                        return rows;
                    });
                Need(planner.TryCommit(null, null, out _), "A4: schedule plan commit failed.");
                // Late-night state: live day & summary head are Nov 9, observed clock is Nov 10 04:00.
                // Explicit clock sync to Nov 10 06:00 hits days=1 && rawDays<=0 with a non-empty Nov 9 plan.
                persistent.StoryMode.LoverDiary.Current.RecordEvent(
                    evening, 10, 100,
                    LovePlusLoverDiaryContextSnapshot.Capture(persistent.StoryMode.Profile, persistent.Progression, persistent.ScenarioState),
                    host.LoverCurrentDay.Plan.CaptureSnapshot());
                var doc = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1,
                    DateTimeOffset.UnixEpoch, persistent.StoryMode);
                doc.story_mode.lover_current_day.observed_at = before.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
                var restored = LovePlusSaveCodec.Restore(doc);
                host = new LovePlusStoryModeSession(
                    restored.Progression, restored.ScenarioState, restored.StoryMode, LovePlusStoryModeDemoContent.Create());
                var homeFashion = new LovePlusLoverHomeFashionState(0);
                var picked = 0;
                host.SynchronizeLoverClock(after, homeFashion, (prog, st, day, slot, time, recent) =>
                {
                    picked++;
                    return new LovePlusLoverScheduleEvent(3, 10, 100, time);
                });
                Need(host.LoverCurrentDay.ObservedAt == after && picked > 0 &&
                    restored.ScenarioState.ReadBitFlag(0x04000695) == 1u,
                    $"A4/A2: SynchronizeLoverClock failed (obs={host.LoverCurrentDay.ObservedAt}, picked={picked}, bit695={restored.ScenarioState.ReadBitFlag(0x04000695)}).");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        private static void VerifyA7RomanticStrokeHighRefreshRate()
        {
            var go = new GameObject("A7 Romantic Input Test");
            try
            {
                var input = go.AddComponent<UnityRenewalSkinshipInput>();
                input.Begin(_ => 1, _ => { }, () => { });
                input.SetEditorSamples(true);
                var viewport = new Rect(0, 0, 1080, 1440); // 4.5x scale over 240x320

                // Constant 75 3DS-px/sec (= 2.5 3DS-px per 30 Hz frame -> sqrMag = 6.25 >= 4).
                // Must trigger >= 4 at 30 Hz, 60 Hz, and 120 Hz.
                foreach (var hz in new[] { 30f, 60f, 120f })
                {
                    var dt = 1f / hz;
                    var x = 100f;
                    input.FeedEditorSample(false, true, new Vector2(x, 720f));
                    input.RomanticMovementSquared(viewport, dt);
                    input.FeedEditorSample(true, false, new Vector2(x, 720f));
                    var first = input.RomanticMovementSquared(viewport, dt);
                    Need(first == 0f, "A7: initial press frame should report 0 movement.");
                    var movingFrames = 0;
                    var totalFrames = Mathf.RoundToInt(hz * 0.2f);
                    for (var i = 0; i < totalFrames; i++)
                    {
                        x += 75f * (viewport.width / 240f) * dt;
                        input.FeedEditorSample(true, false, new Vector2(x, 720f));
                        var sq = input.RomanticMovementSquared(viewport, dt);
                        if (sq >= 4f) movingFrames++;
                    }
                    Need(movingFrames >= totalFrames - 1,
                        $"A7: 75px/s stroke failed at {hz}Hz (movingFrames={movingFrames}/{totalFrames}).");
                }

                // Tall 9:20 mobile screen (1080x2400) with PortableVerticalFieldOfView (0.8x framing):
                // ProjectedOriginalCharacterViewport must recover isotropic 3:4 virtual pixels (864x1152)
                // so a 75 character-px/s vertical stroke scores identically to a horizontal stroke.
                var phoneRect = new Rect(0, 0, 1080, 2400);
                var phoneAspect = phoneRect.width / phoneRect.height;
                const float romanticCameraOriginalFov = 17.6f;
                var phoneActiveFov = LovePlusCameraPresentationController.PortableVerticalFieldOfView(
                    romanticCameraOriginalFov, phoneAspect);
                var projected = LovePlusCameraPresentationController.ProjectedOriginalCharacterViewport(
                    phoneRect, romanticCameraOriginalFov, phoneActiveFov, phoneAspect);
                Need(Mathf.Abs(projected.width - 864f) < 0.5f &&
                    Mathf.Abs(projected.height - 1152f) < 0.5f &&
                    Mathf.Abs(projected.width / 240f - projected.height / 320f) < 0.001f,
                    $"A7: 9:20 projected character viewport expected ~864x1152 isotropic, got {projected.width}x{projected.height}.");

                foreach (var hz in new[] { 30f, 60f, 120f })
                {
                    var dt = 1f / hz;
                    var y = 1200f;
                    input.FeedEditorSample(false, true, new Vector2(540f, y));
                    input.RomanticMovementSquared(projected, dt);
                    input.FeedEditorSample(true, false, new Vector2(540f, y));
                    Need(input.RomanticMovementSquared(projected, dt) == 0f,
                        "A7: 9:20 initial vertical press frame should report 0 movement.");
                    var movingFrames = 0;
                    var totalFrames = Mathf.RoundToInt(hz * 0.2f);
                    var screenPixelsPerCharacterPixelY = projected.height / 320f;
                    for (var i = 0; i < totalFrames; i++)
                    {
                        y += 75f * screenPixelsPerCharacterPixelY * dt;
                        input.FeedEditorSample(true, false, new Vector2(540f, y));
                        var sq = input.RomanticMovementSquared(projected, dt);
                        if (sq >= 4f) movingFrames++;
                    }
                    Need(movingFrames >= totalFrames - 1,
                        $"A7: 9:20 vertical 75px/s stroke failed at {hz}Hz (movingFrames={movingFrames}/{totalFrames}).");
                }

                // Stationary finger must report 0 movement even if the viewport rectangle changes.
                input.FeedEditorSample(false, true, new Vector2(200f, 300f));
                input.RomanticMovementSquared(projected, 1f / 60f);
                input.FeedEditorSample(true, false, new Vector2(200f, 300f));
                input.RomanticMovementSquared(projected, 1f / 60f);
                input.FeedEditorSample(true, false, new Vector2(200f, 300f));
                var resizedViewport = new Rect(0, 0, 900f, 1200f);
                Need(input.RomanticMovementSquared(resizedViewport, 1f / 60f) == 0f,
                    "A7: stationary touch synthesized phantom movement on viewport change.");

                // Rapid short back-and-forth rub within one 30 Hz window must accumulate path length
                // rather than cancelling out when the finger returns to its anchor coordinate.
                var pixelsPerVirtualX = projected.width / 240f;
                input.FeedEditorSample(false, true, new Vector2(540f, 1200f));
                input.RomanticMovementSquared(projected, 1f / 120f);
                input.FeedEditorSample(true, false, new Vector2(540f, 1200f));
                input.RomanticMovementSquared(projected, 1f / 120f);
                input.FeedEditorSample(true, false, new Vector2(540f + 1.5f * pixelsPerVirtualX, 1200f));
                input.RomanticMovementSquared(projected, 1f / 120f);
                input.FeedEditorSample(true, false, new Vector2(540f + 3.0f * pixelsPerVirtualX, 1200f));
                input.RomanticMovementSquared(projected, 1f / 120f);
                input.FeedEditorSample(true, false, new Vector2(540f + 1.5f * pixelsPerVirtualX, 1200f));
                input.RomanticMovementSquared(projected, 1f / 120f);
                input.FeedEditorSample(true, false, new Vector2(540f, 1200f));
                var oscillatorySq = input.RomanticMovementSquared(projected, 1f / 120f);
                Need(oscillatorySq >= 4f,
                    $"A7: short back-and-forth rub cancelled out (oscillatorySq={oscillatorySq}).");

                // MobileEasy Stage-2 tuning: 4/6 good regions, gentle movement threshold, immediate
                // region unlock on release, widened Golden Time release window, and comfortable 5-heart collection.
                var voices = new LovePlusRenewalVoiceCatalog(LovePlusRenewalVoiceCatalog.OriginalInitialRandomState);
                var easy = new LovePlusRenewalOrdinaryRomanticSession(
                    0, 0, 3, voices, LovePlusRenewalRomanticTuning.MobileEasy);
                var bonusSeconds = 0;
                easy.TimeBonusRequested += s => bonusSeconds += s;
                easy.Step(0, false, 0, 0, true, false);
                var representativeRegions = new byte[] { 1, 2, 12, 9, 3, 6 };
                var goodRegions = representativeRegions.Where(r => easy.StrokeGainPreview(r, 0.1f) == 2).ToArray();
                var normalRegions = representativeRegions.Where(r => easy.StrokeGainPreview(r, 0.1f) == 1).ToArray();
                Need(goodRegions.Length == 4 && normalRegions.Length == 2,
                    $"A7: MobileEasy expected 4 good and 2 normal regions, got good={goodRegions.Length}, normal={normalRegions.Length}.");

                // Gentle stroke (movementSquared=1.5 < 4) scores under MobileEasy and unlocks immediately on release.
                easy.Step(0.05, true, goodRegions[0], 1.5f, true, false);
                var gaugeBeforeGentle = easy.Gauge;
                easy.Step(0.25, true, goodRegions[0], 1.5f, true, false);
                Need(easy.Gauge > gaugeBeforeGentle && easy.HitRegion == goodRegions[0],
                    "A7: MobileEasy rejected a gentle stroke.");
                easy.Step(0.05, false, 0, 0f, true, false);
                Need(easy.HitRegion == 0, "A7: MobileEasy retained region lock after finger release.");

                // Simulate attentive player switching parts over <58s and verify all 5 hearts + Golden Time bonus are earned.
                var regionCursor = 0;
                for (var t = 0; t < 580 && easy.Kisses < LovePlusRenewalTutorialRomanticSession.MaxKisses; t++)
                {
                    var activeRegion = representativeRegions[regionCursor % representativeRegions.Length];
                    if (easy.StrokeGainPreview(activeRegion, 0.1f) != 2)
                    {
                        var nextGood = representativeRegions.FirstOrDefault(r => easy.StrokeGainPreview(r, 0.1f) == 2);
                        if (nextGood != 0) activeRegion = nextGood;
                    }
                    easy.Step(0.1, true, activeRegion, 2.0f, true, false);
                    var cap = ((float[])typeof(LovePlusRenewalTutorialRomanticSession)
                        .GetField("capacity", BindingFlags.Instance | BindingFlags.NonPublic)
                        .GetValue(easy));
                    var mask = LovePlusRenewalParameters.HitMask(activeRegion);
                    var part = Enumerable.Range(1, 6).Single(idx => mask == (1u << idx));
                    if (cap[part] < 3.0f) // inside widened [0, 5) Golden Time window (would fail native [4, 5)!)
                    {
                        easy.Step(0.05, false, 0, 0f, true, false);
                        regionCursor++;
                    }
                }
                Need(easy.Kisses == LovePlusRenewalTutorialRomanticSession.MaxKisses && bonusSeconds >= 5,
                    $"A7: MobileEasy failed to comfortably collect 5 hearts (kisses={easy.Kisses}, gauge={easy.Gauge}, bonus={bonusSeconds}).");
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        private static void VerifyA9RenewalEnvironmentProgrammes()
        {
            var clock = new DateTime(2026, 7, 18, 14, 0, 0);
            foreach (var selector in new[] { 20, 55, 100 })
            {
                var value = LovePlusRenewalEnvironment.ResolveWithoutReputation(selector, clock, _ => false, false);
                Need(value.PersonEyeLevel >= 0 && value.PersonEyeLevel <= 4,
                    "A9: unexpected PersonEyeLevel for selector " + selector);
            }
        }

        private static void VerifyA11FoodMenuCancelWhenUnaffordable()
        {
            var state = new ScenarioGameState();
            LovePlusLoverCouponInventory.InitializeNewPlayer(state);
            var wallet = new LovePlusLoverWallet { balance = 0 };
            LovePlusLoverFoodMenuSession opened = null;
            var session = new LovePlusLoverFoodMenuSession(state, wallet, new DateTime(2026, 7, 18, 12, 0, 0), _ => 0, s => opened = s);
            var rawBg = -1;
            for (var bg = 0; bg < 600; bg++)
            {
                var cat = LovePlusMapBackgroundRules.MainMap((uint)bg);
                if (cat >= 0 && LovePlusLoverFoodMenuCatalog.CanOpen(cat)) { rawBg = bg; break; }
            }
            Need(rawBg >= 0, "A11: no openable food menu background found.");
            uint menuId = 0;
            for (uint m = 1; m <= 28; m++)
            {
                var foods = LovePlusLoverFoodMenuCatalog.Foods(m, 7);
                if (foods.Count > 0 && foods.Any(f => LovePlusLoverFoodMenuCatalog.BasePrice(f) > 0)) { menuId = m; break; }
            }
            Need(menuId != 0, "A11: no priced food menu found.");
            session.Begin(rawBg, menuId);
            Need(opened != null && session.PendingTicket != null && session.Candidates.Count > 0,
                "A11: food menu did not open.");
            Need(session.Candidates.Where(f => session.Price(f) > 0).All(f => !session.CanPurchase(f)),
                "A11: expected priced dishes unaffordable with balance=0.");
            var parent = new GameObject("A11 Food Cancel Test", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            LovePlusLoverFoodMenuPanel panel = null;
            try
            {
                var cancelled = false;
                var ticket = session.PendingTicket;
                panel = new LovePlusLoverFoodMenuPanel(parent.transform,
                    Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"), session.Candidates,
                    id => "餐" + id, session.Price, session.CanPurchase, id => session.TryComplete(ticket, id),
                    () => session.Balance, _ => "", session.Category, cancel: () =>
                    {
                        cancelled = session.TryCancel(ticket);
                        panel?.Dispose();
                    });
                var cancelButton = panel.Root.GetComponentsInChildren<Button>().Single(b => b.name == "Food Cancel");
                cancelButton.onClick.Invoke();
                Need(cancelled && session.PendingTicket == null && session.SelectedFood == 0,
                    "A11: unaffordable food menu cancel did not cleanly release the pending ticket.");
            }
            finally
            {
                panel?.Dispose();
                UnityEngine.Object.DestroyImmediate(parent);
            }
            session.Dispose();
        }

        private static void VerifyA12ItemSessionAllCategories()
        {
            var state = new ScenarioGameState();
            LovePlusLoverCouponInventory.InitializeNewPlayer(state);
            LovePlusLoverSharedStock.InitializeNewPlayer(state);
            LovePlusLoverPledgeState.InitializeNewPlayer(state);
            var inventory = LovePlusLoverItemInventory.CreateNew();
            var stock = new LovePlusLoverSharedStock(state, inventory);
            stock.Acquire(0, 5, new DateTime(2026, 7, 18));
            stock.Acquire(1, 3, new DateTime(2026, 7, 18));
            stock.Acquire(2, 4, new DateTime(2026, 7, 18));
            new LovePlusLoverCouponInventory(state).Acquire(10, new DateTime(2026, 7, 18));
            new LovePlusLoverPledgeState(state).Acquire(2);

            var commands = LovePlusNativeCommands.CreateDefault(null);
            LovePlusLoverItemSession.Register(commands);
            var runtime = new ScenarioRuntime(state, commands);
            var itemSession = new LovePlusLoverItemSession(inventory);
            LovePlusLoverItemSession.Attach(runtime, itemSession);

            uint Eval(uint func, uint item, uint cat)
            {
                uint observed = uint.MaxValue;
                void Handler(NativeCommandContext ctx, ScenarioCommandResult res)
                {
                    if (ctx.Operation.function_id == func) observed = res.ReturnValue;
                }
                runtime.NativeCommandExecuted += Handler;
                try
                {
                    var status = runtime.Start(NativeAsyncRegistrationSmokeTest.Program(
                        LoverDateScriptSmokeTest.Call((int)func, item, cat)));
                    Need(status == ScenarioRuntimeStatus.Completed,
                        $"A12: native {func} cat={cat} failed: {runtime.Error}");
                    return observed;
                }
                finally { runtime.NativeCommandExecuted -= Handler; }
            }

            Need(Eval(911, 5, 0) == 1 && Eval(911, 6, 0) == 0, "A12: 911 cat0 mismatch.");
            Need(Eval(911, 3, 1) == 1 && Eval(911, 4, 1) == 0, "A12: 911 cat1 mismatch.");
            Need(Eval(911, 4, 2) == 1 && Eval(911, 5, 2) == 0, "A12: 911 cat2 mismatch.");
            Need(Eval(911, 10, 4) == 1 && Eval(911, 11, 4) == 0, "A12: 911 cat4 mismatch.");
            Need(Eval(911, 2, 5) == 1 && Eval(911, 3, 5) == 0, "A12: 911 cat5 mismatch.");
            Eval(914, 4, 2); // Consumes category 2 event ticket
            Need(Eval(911, 4, 2) == 0, "A12: 914 cat2 did not consume event ticket.");
            Eval(914, 10, 4); // Applies category 4 effect without throwing
            Eval(914, 2, 5);  // No-op without throwing
        }

        private static void VerifyA13ShopOwnedGuardAndNewFlags()
        {
            var state = new ScenarioGameState();
            LovePlusLoverCouponInventory.InitializeNewPlayer(state);
            LovePlusLoverSharedStock.InitializeNewPlayer(state);
            var inventory = LovePlusLoverItemInventory.CreateNew();
            var stock = new LovePlusLoverSharedStock(state, inventory);
            var coupons = new LovePlusLoverCouponInventory(state);
            Need(!stock.HasAnyNew() && !coupons.HasAnyNew(), "A13: fresh stock/coupons should not report NEW.");

            var commands = LovePlusNativeCommands.CreateDefault(null);
            LovePlusLoverShopSession.Register(commands);
            var runtime = new ScenarioRuntime(state, commands);
            var balance = 999999;
            // Shop 18 sells camera/media items (category 0/1) in daytime.
            var shop = new LovePlusLoverShopSession(inventory, new DateTime(2026, 7, 18, 12, 0, 0), 0, _ => 3, 20, 1f,
                cost => { if (balance < cost) return false; balance -= cost; return true; }, _ => { }, stock);
            LovePlusLoverShopSession.Attach(runtime, shop);
            // Find any shop containing category 0 or 1 offers
            int foundShop = -1, offerIndex = -1;
            for (var s = 0; s < 25; s++)
            {
                var offers = LovePlusLoverShopCatalog.BuildOffers(s, new DateTime(2026, 7, 18, 12, 0, 0), 0, 3, 20,
                    inventory, i => stock.IsOwned(2, i), state.NextRandom);
                for (var i = 0; i < offers.Count; i++)
                {
                    if (offers[i].Category == 0 || offers[i].Category == 1)
                    {
                        foundShop = s; offerIndex = i; break;
                    }
                }
                if (foundShop >= 0) break;
            }
            Need(foundShop >= 0, "A13: could not locate a category 0/1 shop.");
            // Pre-own that item and open shop via native 908
            var previewOffers = LovePlusLoverShopCatalog.BuildOffers(foundShop, new DateTime(2026, 7, 18, 12, 0, 0), 0, 3, 20,
                inventory, i => stock.IsOwned(2, i), new ScenarioGameState().NextRandom);
            var target = previewOffers[offerIndex];
            stock.Acquire(target.Category, target.ItemId, new DateTime(2026, 7, 18));
            Need(stock.HasAnyNew(target.Category), "A13: acquired shared stock did not report NEW.");
            var status = runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(908, (uint)foundShop)));
            Need(status == ScenarioRuntimeStatus.Suspended && shop.IsPending, "A13: shop 908 did not open.");
            var liveIndex = -1;
            for (var i = 0; i < shop.Offers.Count; i++)
                if (shop.Offers[i].Category == target.Category && shop.Offers[i].ItemId == target.ItemId) { liveIndex = i; break; }
            Need(liveIndex >= 0 && shop.IsOfferOwned(liveIndex), "A13: IsOfferOwned did not detect owned cat 0/1 item.");
            var beforeBalance = balance;
            Need(!shop.Purchase(liveIndex) && balance == beforeBalance, "A13: shop allowed repurchasing already-owned cat 0/1 item.");
            shop.Cancel();

            coupons.Acquire(48, new DateTime(2026, 7, 18));
            Need(coupons.HasAnyNew() && coupons.IsNew(48), "A13: coupon NEW flag missing.");
            coupons.MarkViewed(48);
            Need(!coupons.HasAnyNew() && !coupons.IsNew(48), "A13: coupon MarkViewed did not clear NEW.");

            // Consumed category-2 event tickets retain raw NEW bit (0x2000000) while unowned; HasAnyNew must ignore unowned rows.
            stock.Acquire(2, 0, new DateTime(2026, 7, 18));
            Need(stock.HasAnyNew(2), "A13: acquired cat 2 event ticket should report NEW.");
            stock.ConsumeEventTicket(0);
            Need(!stock.IsOwned(2, 0) && stock.IsNew(2, 0) && !stock.HasAnyNew(2),
                "A13: consumed cat 2 event ticket with retained fresh bit must not report HasAnyNew.");

            // Unowned coupon with retained fresh bit must not report HasAnyNew.
            state.WriteNativeValue(LovePlusLoverCouponInventory.KnownKey + 0x10u + 10u, 0x02010118u);
            Need(!coupons.IsOwned(10) && coupons.IsNew(10) && !coupons.HasAnyNew(),
                "A13: unowned coupon with fresh bit must not report HasAnyNew.");

            // Already-imported 3DS saves prior to KnownKey write remain readable without re-importing.
            var legacyImported = new ScenarioGameState();
            for (uint i = 0; i < 17; i++)
                legacyImported.WriteNativeValue(LovePlusLoverCouponInventory.KnownKey + 0x80u + i, 0x10000u);
            legacyImported.WriteNativeValue(LovePlusLoverCouponInventory.KnownKey + 0x10u + 54u, 0x030f0518u);
            var legacyCoupons = new LovePlusLoverCouponInventory(legacyImported);
            Need(legacyCoupons.IsKnown && legacyCoupons.IsOwned(54) && !legacyCoupons.IsOwned(0) &&
                 legacyCoupons.IsNew(54) && legacyCoupons.HasAnyNew(),
                "A13: legacy imported coupon bank without KnownKey was not recognized.");
            legacyCoupons.MarkViewed(54);
            Need(!legacyCoupons.IsNew(54) && !legacyCoupons.HasAnyNew(),
                "A13: legacy imported coupon MarkViewed did not clear NEW.");

            // Verify LovePlusLoverDiaryArchive Copy-on-Write isolation across historical days.
            var diaryA = new LovePlusLoverDiaryArchive();
            diaryA.BeginCurrentDay(new DateTime(2026, 7, 17));
            diaryA.Current.RecordOutcome(0, 3, 2);
            diaryA.ArchiveCurrentDay();
            diaryA.BeginCurrentDay(new DateTime(2026, 7, 18));
            var diaryB = diaryA.Copy();
            diaryB.ToggleDayLock(new DateTime(2026, 7, 17));
            diaryB.GetOrCreate(new DateTime(2026, 7, 17)).RecordOutcome(0, 4, 5);
            Need(!diaryA.IsDayLocked(new DateTime(2026, 7, 17)) && diaryB.IsDayLocked(new DateTime(2026, 7, 17)) &&
                 diaryA.FindArchivedDay(new DateTime(2026, 7, 17)).slots[0].category == 3 &&
                 diaryB.FindArchivedDay(new DateTime(2026, 7, 17)).slots[0].category == 4,
                "A13: diary Copy-on-Write leaked archived day mutations across copies.");

            // Verify ScenarioGameState order-independent in-memory fingerprint.
            var fp1 = new ScenarioGameState();
            fp1.WriteBitFlag(10, 1); fp1.WriteBitFlag(20, 1);
            fp1.WriteU8Flag(30, 7); fp1.WriteU8Flag(40, 9);
            fp1.WriteNativeValue(50, 100); fp1.WriteNativeValue(60, 200);
            var fp2 = new ScenarioGameState();
            fp2.WriteNativeValue(60, 200); fp2.WriteNativeValue(50, 100);
            fp2.WriteU8Flag(40, 9); fp2.WriteU8Flag(30, 7);
            fp2.WriteBitFlag(20, 1); fp2.WriteBitFlag(10, 1);
            Need(fp1.ComputeInMemoryFingerprint() == fp2.ComputeInMemoryFingerprint(),
                "A13: ComputeInMemoryFingerprint depended on dictionary insertion order.");
            fp2.WriteNativeValue(60, 201);
            Need(fp1.ComputeInMemoryFingerprint() != fp2.ComputeInMemoryFingerprint(),
                "A13: ComputeInMemoryFingerprint missed a native value mutation.");
        }

        private static void VerifyA15PhotoAlbumCacheInvalidation()
        {
            var dir = Path.Combine(Path.GetTempPath(), "lp-a15-album-" + Guid.NewGuid().ToString("N"));
            try
            {
                var album = new LovePlusPhotoAlbum(dir);
                // Minimal valid 24-byte PNG header
                var png = new byte[24];
                png[0] = 137; png[1] = 80; png[2] = 78; png[3] = 71; png[4] = 13; png[5] = 10; png[6] = 26; png[7] = 10;
                var saved = album.Save(png, new DateTime(2026, 7, 18, 12, 0, 0), 0, 100, 100, "test");
                var first = album.Read();
                Need(first.Count == 1 && first[0].Record.is_new == true && !first[0].Record.favorite, "A15: initial photo read mismatch.");
                album.MarkViewed(saved.id);
                album.Update(saved.id, "夏日纪念", true);
                var second = album.Read();
                Need(second.Count == 1 && first[0].Record.is_new == true && second[0].Record.is_new == false && second[0].Record.favorite && second[0].Record.title == "夏日纪念",
                    "A15: PatchMetadata did not invalidate MetadataCache immediately.");
                Need(album.Delete(saved.id), "A15: Delete returned false.");
                Need(album.Read().Count == 0, "A15: Delete did not invalidate MetadataCache.");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        private static void VerifyB1SpecialItemAndTodoStatus()
        {
            var state = new ScenarioGameState();
            var special = new LovePlusLoverSpecialItemState(state);
            special.InitializeNewSave();
            special.Acquire(156); // Ringtone/Special feature item -> triggers 0x04000698 in 677d24
            var enabled = special.EnablePendingNewItems(0);
            Need(enabled.Contains(156) &&
                special.TryEnabled(156, out var isEnabled) && isEnabled &&
                special.TryIsNew(156, out var isNew) && !isNew,
                "B1: EnablePendingNewItems did not enable SpecialItem 156 and clear NEW.");
            Need(state.ReadBitFlag(0x04000698) == 1u, "B1: SpecialItem 156 did not set native 0x04000698 flag.");
            Need(!string.IsNullOrEmpty(LovePlusLoverSpecialItemState.DescribeReward(156)), "B1: DescribeReward returned empty.");

            // Verify all 188 achievements in LovePlusAchievementCatalog have a real predicate (zero null predicates)
            Need(LovePlusAchievementCatalog.All.Count == 188 && LovePlusAchievementCatalog.All.All(a => a.IsUnlocked != null),
                "B1: LovePlusAchievementCatalog must expose all 188 achievements with non-null predicates.");
            var synced = special.SyncOfflineAchievements(girlId: 0, relationshipDays: 365, inventory: LovePlusLoverItemInventory.CreateNew(), photoCount: 50);
            Need(synced.Contains(74) && synced.Contains(20),
                "B1: SyncOfflineAchievements did not grant 365-day (#74) and 50-photo (#20) special items.");
            var day365 = LovePlusAchievementCatalog.All.Single(a => a.SpecialItemId == 74u);
            Need(LovePlusAchievementCatalog.IsUnlocked(day365, state, 365),
                "B1: 365-day achievement (#074) did not unlock.");
        }

        private static void VerifyB2InventoryCategoriesAndGivenGifts()
        {
            var state = new ScenarioGameState();
            LovePlusLoverCouponInventory.InitializeNewPlayer(state);
            LovePlusLoverPledgeState.InitializeNewPlayer(state);
            var coupons = new LovePlusLoverCouponInventory(state);
            var acquired = new DateTime(2026, 7, 1);
            coupons.Acquire(10, acquired);
            Need(coupons.IsOwned(10) && coupons.IsNew(10) && coupons.TryReadAcquiredDate(10, out var date) && date == acquired,
                "B2: Coupon acquisition/date read failed.");
            var pledges = new LovePlusLoverPledgeState(state);
            pledges.Acquire(3);
            Need(pledges.IsKnown && pledges.IsOwned(3) && (pledges.ReadOwnedMask() & (1u << 3)) != 0,
                "B2: Pledge ownership query failed.");
            var inv = LovePlusLoverItemInventory.CreateNew();
            inv.RecordGiven(5, acquired, consume: false);
            Need(inv.secondaryOwned[5], "B2: Given gift secondaryOwned flag missing.");
        }

        private static void VerifyB3TownMapAtmosphere()
        {
            var go = new GameObject("B3 TownMap Atmosphere Test");
            try
            {
                var pres = go.AddComponent<LovePlusTownMapPresentation>();
                // Must not throw with no scene lights bound yet
                pres.ApplyAtmosphere(new DateTime(2026, 7, 18, 22, 0, 0), rainy: true);
                pres.ApplyAtmosphere(new DateTime(2026, 7, 18, 12, 0, 0), rainy: false);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        private static void VerifyB4DiaryLockAndResetProtection()
        {
            var diary = new LovePlusLoverDiaryArchive();
            var d1 = new DateTime(2026, 7, 10, 12, 0, 0);
            var d2 = new DateTime(2026, 7, 11, 12, 0, 0);
            var plan = LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot();
            var ctx = new LovePlusLoverDiaryContextSnapshot();
            diary.GetOrCreate(d1).RecordEvent(d1, 10, 100, ctx, plan);
            diary.GetOrCreate(d2).RecordEvent(d2, 10, 101, ctx, plan);
            Need(diary.ToggleDayLock(d1) && diary.IsDayLocked(d1) && !diary.IsDayLocked(d2),
                "B4: ToggleDayLock did not lock d1 cleanly.");
            var snap = diary.CaptureSnapshot();
            var restored = LovePlusLoverDiaryArchive.Restore(snap);
            Need(restored.IsDayLocked(d1) && !restored.IsDayLocked(d2),
                "B4: Diary locked state did not round-trip through snapshot.");
            restored.ResetMonthForExplicitSynchronization(new DateTime(2026, 7, 31), new DateTime(2026, 6, 1));
            var kept = restored.FindDay(d1);
            Need(kept != null && kept.locked && kept.events.Length == 1,
                "B4: Locked diary day was wiped during ResetMonthForExplicitSynchronization.");
            Need(restored.FindDay(d2) == null,
                "B4: Unlocked diary day was not cleared during ResetMonthForExplicitSynchronization.");
        }

        private static void VerifyB5PhotoMailMarkAndFilter()
        {
            var dir = Path.Combine(Path.GetTempPath(), "lp-b5-album-" + Guid.NewGuid().ToString("N"));
            try
            {
                var album = new LovePlusPhotoAlbum(dir);
                var png = new byte[24];
                png[0] = 137; png[1] = 80; png[2] = 78; png[3] = 71; png[4] = 13; png[5] = 10; png[6] = 26; png[7] = 10;
                var today = new DateTime(2026, 7, 18, 12, 0, 0);
                var saved = album.Save(png, today, 0, 100, 100, "test");
                Need(LovePlusPhotoAlbum.Filter(album.Read(), LovePlusPhotoAlbumFilter.PhotoMail, today).Count == 0,
                    "B5: regular photo should not appear in PhotoMail.");
                album.SetPhotoMail(saved.id, true);
                Need(LovePlusPhotoAlbum.Filter(album.Read(), LovePlusPhotoAlbumFilter.PhotoMail, today).Count == 1,
                    "B5: PhotoMail filter did not include marked photo.");
                album.SetPhotoMail(saved.id, false);
                Need(LovePlusPhotoAlbum.Filter(album.Read(), LovePlusPhotoAlbumFilter.PhotoMail, today).Count == 0,
                    "B5: PhotoMail filter still included unmarked photo.");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        private static void VerifyB6PhoneDatePrepD6AndFoodFeedback()
        {
            // B6.1 Incoming telephone types 5, 15, 29, 30
            foreach (var kind in new byte[] { 4, 5, 15, 29, 30, 34 })
                Need(LovePlusLoverIncomingTelephoneTransaction.IsSupportedInformationalIncoming(kind),
                    "B6: expected informational incoming kind " + kind + " to be supported.");
            foreach (var kind in new byte[] { 0, 1, 2, 3, 35 })
                Need(!LovePlusLoverIncomingTelephoneTransaction.IsSupportedInformationalIncoming(kind),
                    "B6: unexpected informational incoming kind " + kind);

            // B6.2 Date prep drag grade helper
            var grades = LovePlusLoverDateAbilityInput.SetGrade(new[] { 0, 0, 0, 0 }, new[] { 4, 3, 2, 1 }, 0, 3);
            Need(grades[0] == 3, "B6: SetGrade did not set axis 0 to 3.");
            grades = LovePlusLoverDateAbilityInput.SetGrade(grades, new[] { 4, 3, 2, 1 }, 0, 0);
            Need(grades[0] == 0, "B6: SetGrade did not clear axis 0 back to 0.");

            // B6.3 Food 553/554 visual feedback surface
            var go = new GameObject("B6 Food Feedback Test", typeof(RectTransform), typeof(LovePlusFoodPointerSurface));
            try
            {
                var surface = go.GetComponent<LovePlusFoodPointerSurface>();
                var food = new LovePlusFoodInputSession(() => 1000ul);
                food.Execute(533, Array.Empty<uint>());
                surface.BindInput(food);
                food.Execute(553, new uint[] { 3 });
                Need(surface.HasActiveFeedback && surface.LastHeartFeedbackDelta == 3,
                    "B6: Food native 553 did not trigger +3 heart feedback.");
                food.Execute(554, new uint[] { 2 });
                Need(surface.HasActiveFeedback && surface.LastHeartFeedbackDelta == -2,
                    "B6: Food native 554 did not trigger -2 heart feedback.");
                food.Dispose();
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }

            // B6.4 D6 KissSpecial == 2 timed-tap state machine against retail kmr_tkn.ssb (no NotSupportedException!)
            var kissState = new ScenarioGameState();
            LovePlusRenewalKissStatistics.InitializeNewPlayer(kissState);
            var prog = new LovePlusProgressionState();
            prog.Relationship(0).SetCharacterType(0);
            prog.LoverMode.CompleteConfession(0, prog.Relationship(0), prog.Calendar.OriginalDate);
            using var kissData = new LovePlusLegacySkinshipResources(new LegacySkinshipSessionSmokeTest.ResourceHost());
            kissData.CommitCharacter(0, (uint)prog.LoverMode.CharacterType.Value);
            var ssb = new LovePlusRenewalSsbResource(new LegacySkinshipSessionSmokeTest.ResourceHost());
            ssb.Request(0, (uint)prog.LoverMode.CharacterType.Value);
            var presenter = new LegacySkinshipSessionSmokeTest.Host { Ready = true, Milliseconds = 1000 };
            byte evKind = 0;
            using var session = new LovePlusLegacySkinshipSession(
                prog.LoverMode, kissData, new LovePlusLegacySkinshipPoints(), presenter,
                n => kissState.NextRandom(n), () => false, () => 0, (f, b) => { }, () => ssb);
            session.BindKissOwner(kissState, presenter, () => evKind, v => evKind = v, () => -1,
                () => { }, () => { }, () => false, () => { });
            session.StartKiss(0);
            for (var i = 0; i < 6; i++) session.Tick(1f / 30f);
            Need(session.KissPhase == 1, "B6: D6 did not reach phase 1.");
            typeof(LovePlusLegacySkinshipSession).GetMethod("FirstKiss", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(session, null);
            Need(session.KissPhase == 2, "B6: D6 FirstKiss did not enter phase 2.");
            typeof(LovePlusLegacySkinshipSession).GetMethod("SelectTimedKissVoice", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(session, new object[] { (byte)3, 8, (byte)14, 10 });
            Need(session.KissPhase == 14, "B6: D6 KissSpecial=2 did not enter phase 14.");
            session.ContinueKiss();
            Need(session.KissPhase == 15, "B6: D6 task 10 ContinueKiss(14) did not advance to phase 15.");
            presenter.Milliseconds += 500;
            session.SampleKiss(true, true, 5, 100f, 100f);
            presenter.Milliseconds += 50;
            session.SampleKiss(false, false, 5, 100f, 100f);
            session.Tick(1f / 30f);
            Need(session.KissPhase == 16 && session.PendingTicket == null, "B6: D6 task 10 on-time tap did not reach phase 16 and release wait (got " + session.KissPhase + ").");
            session.ContinueKiss();
            Need(session.KissPhase == 15, "B6: D6 task 10 ContinueKiss(16) did not return to phase 15.");
            presenter.Milliseconds += 1600;
            session.Tick(1f / 30f);
            Need(session.KissPhase == 18 && session.PendingTicket == null, "B6: D6 task 10 timeout did not transition to phase 18 and release wait (got " + session.KissPhase + ").");
            session.ContinueKiss();
            Need(session.KissPhase == 2, "B6: D6 task 10 ContinueKiss(18) did not return to normal phase 2.");
        }

        private static void VerifyB7Original3dsLoverSectionsImport()
        {
            var dir = Path.Combine(Path.GetTempPath(), "lp-b7-3ds-" + Guid.NewGuid().ToString("N"));
            try
            {
                var asm = typeof(LovePlusSaveDocument).Assembly;
                var archiveType = asm.GetType("LovePlus.Scenario.LovePlusOriginal3dsArchive", true);
                var importerType = asm.GetType("LovePlus.Scenario.LovePlusOriginal3dsSaveImporter", true);

                // Build minimal valid decrypted 3DS slot-0 Lover (mode==2) save with all B7 sections populated.
                var sections = BuildSyntheticLoverSections();
                var saveDir = Path.Combine(dir, "raw");
                Directory.CreateDirectory(saveDir);
                WriteSynthetic3dsFiles(saveDir, sections);
                var archive = archiveType.GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                    .Invoke(null, new object[] { saveDir, null });
                var store = new LovePlusJsonSaveStore(Path.Combine(dir, "store"));
                var doc = (LovePlusSaveDocument)importerType.GetMethod("Convert", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                    .Invoke(null, new object[] { archive, 0, store });
                var restored = LovePlusSaveCodec.Restore(doc);
                var st = restored.ScenarioState;
                var lover = restored.Progression.LoverMode;
                var stats = new LovePlusLoverStatisticsState(st);

                // Verify Section 03 CameraWork (5 slots + date + exp + total photo count)
                var cam = new LovePlusCameraWork(st);
                Need(cam.IsKnown && cam.SelectedMemoryCard == 28 &&
                     cam.ReadOriginalField(0x16) == 2026 && cam.ReadOriginalField(0x18) == 7 &&
                     cam.ReadOriginalField(0x19) == 18 && cam.ReadOriginalField(0x20) == 2 &&
                     cam.ReadOriginalField(0x34) == 25,
                    "B7: Section 03 CameraWork full fields not imported.");
                // Verify Section 03 +0x16c Kiss & Contact
                Need(LovePlusRenewalKissStatistics.TryReadTotal(st, out var kissTotal) && kissTotal == 14 &&
                     LovePlusKissSessionCounters.TryRead(st, out var kissSess, out _) && kissSess == 14 &&
                     LovePlusCallingNameKissCounters.TryRead(st, out var area5, out _) && area5 == 1 &&
                     stats.TryRead(183, 0, out var cDays) && cDays == 18,
                    "B7: Section 03 +0x16c Kiss/Contact not imported.");
                // Verify Section 04/05 Lover Schedule (grades at action+0x09, external_lock at +0x1d8)
                Need(restored.StoryMode.LoverCurrentDay.Category(0) == 3 && restored.StoryMode.LoverCurrentDay.Grade(0) == 2 &&
                     restored.StoryMode.LoverCurrentDay.Grade(2) == 5 &&
                     restored.StoryMode.LoverCurrentDay.CaptureSnapshot().previous_grades[0] == 4,
                    "B7: Section 04/05 Lover plan grades not imported from action+0x09.");
                Need(new LovePlusLoverIncomingTelephoneState(st).TryReadPreviousMorningProcessed(out var prevM) && prevM == 1,
                    "B7: Section 05 Lover previous morning processed not imported.");
                // Verify Section 06 Statistics (including +0x1a..+0x32 clock counters)
                Need(stats.TryReadClockTotal(0x10, out var clkTotal) && clkTotal == 42 &&
                     stats.TryReadClockTotal(0x7c, out var clk7c) && clk7c == 41 &&
                     stats.TryReadClockTotal(0xcc, out var clkCc) && clkCc == 40 &&
                     stats.TryReadCallingDateClock(out var clk90) && clk90 == 40 &&
                     stats.TryRead(160, 0, out var clkB8) && clkB8 == 40,
                    "B7: Section 06 clock totals/counters not imported.");
                Need(stats.TryReadAttendance(8, out var streak) && streak == 7, "B7: Section 06 consecutive days not imported.");
                Need(stats.TryReadLogin(out var loginCnt, out _) && loginCnt == 19, "B7: Section 06 login count not imported.");
                // Verify Section 07 Shared Stock, Pledges, Selected indices
                var stock = new LovePlusLoverSharedStock(st, lover.Inventory);
                Need(stock.IsOwned(0, 5) && stock.IsOwned(1, 2) && stock.IsOwned(2, 4),
                    "B7: Section 07 shared stock cat 0/1/2 not imported.");
                var importedCoupons = new LovePlusLoverCouponInventory(st);
                Need(importedCoupons.IsKnown && importedCoupons.IsOwned(54) && !importedCoupons.IsOwned(0) && importedCoupons.IsNew(54),
                    "B7: Section 07 coupons KnownKey/ownership/fresh not imported.");
                var pledge = new LovePlusLoverPledgeState(st);
                Need(pledge.IsOwned(3), "B7: Section 07 pledge cat 5 not imported.");
                Need(lover.Inventory.selected2 == 11, "B7: Section 07 selected2 not imported.");
                // Verify Section 12 Lover Counters (ver 4), Skinship, unsigned Fashion value_70, Appearance, Daily
                Need(LovePlusLoverActivityStatistics.TryReadSkinshipStarts(st, out var skin) && skin == 12,
                    "B7: Section 12 skinship total not imported.");
                Need(lover.DaysSinceCounterReset == 5, "B7: Section 12 elapsed_counter not imported.");
                Need(lover.FashionRelationship.value_70 == 200 && lover.FashionRelationship.flags_84[2] == 1,
                    "B7: Section 12 FashionRelationship unsigned value_70 not imported.");
                Need(lover.Appearance.hair_210 == 3 && lover.Appearance.suntan_26b == 2,
                    "B7: Section 12 Appearance not imported.");
                Need(lover.DailyRelationship.steady_42c == 9 && lover.DailyRelationship.high_438 == 4 && lover.DailyRelationship.last_level_440 == 4,
                    "B7: Section 12 DailyRelationship not imported.");
                // Verify Section 17 L+ Shared, DateStats (incl. latest clock, neglect, player room, start sub-counters), Phone, Quiz, FirstGift
                Need(st.LplusShared != null && st.LplusShared.Level == 3, "B7: Section 17 L+ Shared level not imported.");
                Need(stats.TryRead(150, 0, out var dCnt) && dCnt == 8 && stats.TryRead(203, 0, out var qCnt) && qCnt == 14,
                    "B7: Section 17 DateStats/Quiz not imported.");
                Need(stats.TryReadLatestDateClock(out var lastDateClk) && lastDateClk.year == 2026 && lastDateClk.month == 7 && lastDateClk.day == 10,
                    "B7: Section 17 latest date clock not imported.");
                Need(new LovePlusLoverDateNeglectState(st).Count == 3 &&
                     new LovePlusLoverGiftHistory(st).TryReadFirstGift(out var fg) && fg == 42,
                    "B7: Section 17 DateNeglect or FirstGift not imported.");
                Need(new LovePlusLoverDateAngerState(st).Count == 2, "B7: Section 17 DateAnger not imported.");
                Need(new LovePlusLoverDateParentReturn(st).TryReadFlag(10, out var f10) && f10,
                    "B7: Section 17 incoming telephone flags not imported.");
                // Verify Section 23 Minigames (selector 220 arg 0 -> kind 1 TwinBee)
                Need(stats.TryRead(220, 0, out var twinBeeCnt) && twinBeeCnt == 1,
                    "B7: Section 23 TwinBee minigame count not imported.");
                // Verify Section 20 Raw preserved
                Need(st.TryReadNativeValue(0x33540000u, out var s20Len) && s20Len == 0x70,
                    "B7: Section 20 raw preservation missing.");
                // Verify Section 21 Outcome histories, Category 1/2/3/4/5/8/9/15 clocks, DateArchiveHistory & EventTotalDays
                Need(new LovePlusQuestOutcomeHistory(st).TryRead(2, out var q2) && q2 == 0x0015,
                    "B7: Section 21 QuestOutcomeHistory not imported.");
                Need(new LovePlusLoverKissOutcomeHistory(st).TryRead(out var kh) && kh == 0x0003,
                    "B7: Section 21 KissOutcomeHistory not imported.");
                Need(new LovePlusLoverFashionHistory(st).TryRead(0, out var fClk) && fClk.year == 2026,
                    "B7: Section 21 FashionHistory not imported.");
                var archiveHistory = new LovePlusLoverDateArchiveHistory(st);
                Need(archiveHistory.IsAvailable && archiveHistory.CountRecent(1, new DateTime(2026, 7, 20), 10) == 1,
                    "B7: Section 21 DateArchiveHistory not imported.");
                Need(new LovePlusLoverEventTotalDays(st).TryRead(0, out var evDay0) && evDay0 == 33u,
                    "B7: Section 21 EventTotalDays not imported.");
                // Verify Section 22 NotificationKey & unlock banks
                Need(st.ReadNativeValue(LovePlusLoverSpecialItemState.NotificationKey) == 1u &&
                    st.ReadNativeValue(LovePlusLoverSpecialItemState.FeatureUnlockKey) == 0x12345678u,
                    "B7: Section 22 SpecialItem extras not imported.");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        private static byte[][] BuildSyntheticLoverSections()
        {
            var sizes = new[]
            {
                0x73, 0xaa, 0xc6, 0x3c0, 0x1fc, 0x1fc, 0x14d, 0x1400, 0x1e4c, 0x2864,
                0x304, 0x2000, 0x5e4, 0x43, 0xd2d, 0x3f07, 0x41, 0x400, 0xa00, 0x800,
                0x70, 0x548, 0x29b, 0x152, 0x6b
            };
            var sec = sizes.Select(n => new byte[n]).ToArray();
            void WriteClock(byte[] b, int o, DateTime dt)
            {
                BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(o, 4), dt.Year);
                b[o + 4] = (byte)dt.Month; b[o + 5] = (byte)dt.Day; b[o + 6] = (byte)dt.DayOfWeek;
                b[o + 7] = (byte)dt.Hour; b[o + 8] = (byte)dt.Minute; b[o + 9] = (byte)dt.Second;
            }
            var opening = new DateTime(2026, 4, 1, 9, 0, 0);
            var observed = new DateTime(2026, 7, 18, 15, 0, 0);
            // Sec 0: header (version 4, occupied byte at +4, opening done at +6)
            BinaryPrimitives.WriteUInt32LittleEndian(sec[0].AsSpan(0, 4), 4);
            sec[0][4] = 1; sec[0][6] = 1;
            WriteClock(sec[0], 0x0c, opening); WriteClock(sec[0], 0x18, observed); WriteClock(sec[0], 0x30, observed);
            // Sec 1: metadata
            BinaryPrimitives.WriteUInt32LittleEndian(sec[1].AsSpan(0, 4), 1); WriteClock(sec[1], 0x1a, observed);
            // Sec 2: profile
            BinaryPrimitives.WriteUInt32LittleEndian(sec[2].AsSpan(0, 4), 1);
            System.Text.Encoding.UTF8.GetBytes("Taro").CopyTo(sec[2], 4);
            System.Text.Encoding.UTF8.GetBytes("Yamada").CopyTo(sec[2], 0x14);
            System.Text.Encoding.UTF8.GetBytes("たろう").CopyTo(sec[2], 0x24);
            System.Text.Encoding.UTF8.GetBytes("やまだ").CopyTo(sec[2], 0x44);
            System.Text.Encoding.UTF8.GetBytes("Taro").CopyTo(sec[2], 0x64);
            sec[2][0x84] = 4; sec[2][0x85] = 9;
            BinaryPrimitives.WriteInt32LittleEndian(sec[2].AsSpan(0x96, 4), 0); // girl 0
            WriteClock(sec[2], 0x9a, opening);
            // Sec 3: player + kiss/contact (+0x16c) + camera equipment (+0x2fc)
            BinaryPrimitives.WriteUInt32LittleEndian(sec[3].AsSpan(0, 4), 3);
            BinaryPrimitives.WriteUInt32LittleEndian(sec[3].AsSpan(0x16c, 4), 3); // Player+30 ver 3
            BinaryPrimitives.WriteUInt16LittleEndian(sec[3].AsSpan(0x16c + 0x1a, 2), 14); // kiss session total
            BinaryPrimitives.WriteUInt16LittleEndian(sec[3].AsSpan(0x16c + 0x1c, 2), 14); // renewal kiss total
            BinaryPrimitives.WriteUInt16LittleEndian(sec[3].AsSpan(0x16c + 0x26, 2), 1);  // area 5
            BinaryPrimitives.WriteUInt16LittleEndian(sec[3].AsSpan(0x16c + 0x2c, 2), 18); // contact days
            BinaryPrimitives.WriteInt32LittleEndian(sec[3].AsSpan(0x33c, 4), 30);
            BinaryPrimitives.WriteInt32LittleEndian(sec[3].AsSpan(0x340, 4), 30);
            for (var e = 0; e < 8; e++) sec[3][0x370 + e] = 0xff;
            BinaryPrimitives.WriteUInt32LittleEndian(sec[3].AsSpan(0x2fc, 4), 1);
            for (var c = 0; c < 5; c++) BinaryPrimitives.WriteInt16LittleEndian(sec[3].AsSpan(0x300 + c * 2, 2), -1);
            BinaryPrimitives.WriteInt16LittleEndian(sec[3].AsSpan(0x300 + 3 * 2, 2), 28); // slot 3 memory card = 28
            BinaryPrimitives.WriteUInt16LittleEndian(sec[3].AsSpan(0x30a, 2), 2026); // last photo year
            sec[3][0x30c] = 7; sec[3][0x30d] = 18; sec[3][0x30e] = 2; // month, day, exp
            BinaryPrimitives.WriteUInt32LittleEndian(sec[3].AsSpan(0x30f, 4), 25); // total photos taken
            sec[3][0x318] = 1 << 3;
            // Sec 4 & 5: Lover schedules (002008d0: grades at action+0x09, external_lock at +0x1d8)
            BinaryPrimitives.WriteUInt32LittleEndian(sec[4].AsSpan(0, 4), 1);
            WriteClock(sec[4], 4, observed);
            for (var i = 0; i < 4; i++)
            {
                var aOff = 0x10 + i * 0x37;
                BinaryPrimitives.WriteUInt32LittleEndian(sec[4].AsSpan(aOff, 4), 1);
                sec[4][aOff + 4] = (byte)(i == 0 ? 3 : 0);
                sec[4][aOff + 9] = (byte)(i == 0 ? 2 : 5);
                sec[4][0x1d8 + i] = 0;
            }
            BinaryPrimitives.WriteUInt32LittleEndian(sec[5].AsSpan(0, 4), 1);
            WriteClock(sec[5], 4, observed.AddDays(-1));
            for (var i = 0; i < 4; i++)
            {
                var aOff = 0x10 + i * 0x37;
                BinaryPrimitives.WriteUInt32LittleEndian(sec[5].AsSpan(aOff, 4), 1);
                sec[5][aOff + 4] = (byte)(i == 0 ? 4 : 0);
                sec[5][aOff + 9] = (byte)(i == 0 ? 4 : 5);
                sec[5][0x1d8 + i] = 1;
            }
            sec[5][0xec + 0x1a] = 1;
            // Sec 6: statistics
            BinaryPrimitives.WriteUInt32LittleEndian(sec[6].AsSpan(0, 4), 2);
            BinaryPrimitives.WriteUInt32LittleEndian(sec[6].AsSpan(0x04, 4), 42);
            BinaryPrimitives.WriteUInt32LittleEndian(sec[6].AsSpan(0x08, 4), 30); // progress day
            BinaryPrimitives.WriteUInt32LittleEndian(sec[6].AsSpan(0x10, 4), 7);  // consecutive
            BinaryPrimitives.WriteUInt32LittleEndian(sec[6].AsSpan(0x1a, 4), 41); // clock7c
            BinaryPrimitives.WriteUInt32LittleEndian(sec[6].AsSpan(0x1e, 4), 40); // clock90
            BinaryPrimitives.WriteUInt32LittleEndian(sec[6].AsSpan(0x26, 4), 40); // clockB8
            BinaryPrimitives.WriteUInt32LittleEndian(sec[6].AsSpan(0x2a, 4), 40); // clockCc
            BinaryPrimitives.WriteUInt32LittleEndian(sec[6].AsSpan(0x39, 4), 19); // login count
            WriteClock(sec[6], 0x3d, observed);
            // Sec 7: items (cat 0 bit 5, cat 1 bit 64+2=66, cat 2 bit 100+4=104, coupon #54 bit 190+54=244, cat 5 bit 261+3=264, selected2=11)
            BinaryPrimitives.WriteUInt16LittleEndian(sec[7].AsSpan(0, 2), 5);
            void SetBit(byte[] b, int o, int idx) => b[o + (idx >> 3)] |= (byte)(1 << (idx & 7));
            SetBit(sec[7], 2, 5); SetBit(sec[7], 2, 66); SetBit(sec[7], 2, 104); SetBit(sec[7], 2, 244); SetBit(sec[7], 2, 264);
            SetBit(sec[7], 0xa6, 244);
            BinaryPrimitives.WriteInt16LittleEndian(sec[7].AsSpan(0x13a1, 2), 11);
            BinaryPrimitives.WriteInt16LittleEndian(sec[7].AsSpan(0x13a3, 2), -1);
            BinaryPrimitives.WriteInt16LittleEndian(sec[7].AsSpan(0x13a5, 2), -1);
            BinaryPrimitives.WriteInt16LittleEndian(sec[7].AsSpan(0x13a7, 2), -1);
            BinaryPrimitives.WriteInt16LittleEndian(sec[7].AsSpan(0x13a9, 2), 3);
            // Sec 8 & 9: bit/byte script banks
            BinaryPrimitives.WriteUInt32LittleEndian(sec[8].AsSpan(0, 4), 10);
            BinaryPrimitives.WriteUInt32LittleEndian(sec[9].AsSpan(0, 4), 5);
            // Sec 12: relationships (mode == 2, girl 0)
            BinaryPrimitives.WriteUInt32LittleEndian(sec[12].AsSpan(0, 4), 2);
            BinaryPrimitives.WriteUInt32LittleEndian(sec[12].AsSpan(4, 4), 2); // Lover mode
            for (var g = 0; g < 3; g++) sec[12][8 + g * 0xaf + 0x0c] = (byte)g;
            var lr = sec[12].AsSpan(0x215);
            BinaryPrimitives.WriteUInt32LittleEndian(lr.Slice(0, 4), 1);
            lr[0x0c] = 0; lr[0x2e] = 200;
            BinaryPrimitives.WriteUInt32LittleEndian(lr.Slice(0x30, 4), 4); // retail CounterBlock version 4
            BinaryPrimitives.WriteUInt16LittleEndian(lr.Slice(0x36, 2), 12); // skinship total
            BinaryPrimitives.WriteUInt16LittleEndian(lr.Slice(0x91, 2), 5);  // elapsed_counter
            lr[0x9b] = 200; lr[0x9d] = 1 << 2; // fashion_relationship (unsigned 200 > 127)
            // Appearance at +0xa5: hair_210 is at offset 0x39+0x39+120+120+42+28+4 = 428; suntan_26b at +428+5+72+13 = 518
            lr[0x0a5 + 428] = 3; // hair_210
            lr[0x0a5 + 518] = 2; // suntan_26b
            BinaryPrimitives.WriteInt16LittleEndian(lr.Slice(0x385, 2), 9); // steady_42c
            BinaryPrimitives.WriteInt16LittleEndian(lr.Slice(0x387, 2), 4); // high_438
            lr[0x389] = 4; // last_level_440
            // Sec 15: Mail header clocks
            BinaryPrimitives.WriteUInt16LittleEndian(sec[15].AsSpan(0, 2), 2026); sec[15][2] = 7; sec[15][3] = 18;
            BinaryPrimitives.WriteUInt16LittleEndian(sec[15].AsSpan(6, 2), 2026); sec[15][8] = 7; sec[15][9] = 18;
            // Sec 17: L+ shared (level=3 in top 4 bits of +0x38 -> payload offset 0x28), DateStats, Phone, Quiz
            BinaryPrimitives.WriteUInt32LittleEndian(sec[17].AsSpan(0x004, 4), 1);
            BinaryPrimitives.WriteUInt32LittleEndian(sec[17].AsSpan(0x008 + 0x28, 4), 3u << 28);
            BinaryPrimitives.WriteUInt32LittleEndian(sec[17].AsSpan(0x104, 4), 3);
            BinaryPrimitives.WriteInt16LittleEndian(sec[17].AsSpan(0x108, 2), 11);
            BinaryPrimitives.WriteInt16LittleEndian(sec[17].AsSpan(0x10c, 2), 2); // anger
            BinaryPrimitives.WriteInt16LittleEndian(sec[17].AsSpan(0x10e, 2), 3); // neglect
            BinaryPrimitives.WriteUInt16LittleEndian(sec[17].AsSpan(0x112, 2), 8); // seasonal date count
            BinaryPrimitives.WriteInt16LittleEndian(sec[17].AsSpan(0x118, 2), 2026); // latest date clock
            sec[17][0x11a] = 7; sec[17][0x11b] = 10; sec[17][0x11c] = 14; sec[17][0x11d] = 30;
            BinaryPrimitives.WriteUInt32LittleEndian(sec[17].AsSpan(0x201, 4), 1u << 10); // phone flag 10
            BinaryPrimitives.WriteUInt32LittleEndian(sec[17].AsSpan(0x240, 4), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(sec[17].AsSpan(0x244, 2), 42); // first gift
            BinaryPrimitives.WriteUInt32LittleEndian(sec[17].AsSpan(0x248, 4), 14); // quiz count
            // Sec 23: Minigames (ver 1, kind 1 TwinBee = 1)
            BinaryPrimitives.WriteUInt32LittleEndian(sec[23].AsSpan(0, 4), 1);
            BinaryPrimitives.WriteUInt32LittleEndian(sec[23].AsSpan(0x84, 4), 1);
            // Sec 20: raw bytes
            BinaryPrimitives.WriteUInt32LittleEndian(sec[20].AsSpan(0, 4), 1);
            sec[20][8] = 0x5a;
            // Sec 21: outcome histories + category 4 fashion clock
            BinaryPrimitives.WriteUInt32LittleEndian(sec[21].AsSpan(0, 4), 5);
            for (var i = 0; i < 32; i++) BinaryPrimitives.WriteUInt32LittleEndian(sec[21].AsSpan(0x00c + i * 4, 4), 0xffffffffu);
            BinaryPrimitives.WriteUInt16LittleEndian(sec[21].AsSpan(0x08c, 2), 0x0003); // kiss outcome
            BinaryPrimitives.WriteUInt16LittleEndian(sec[21].AsSpan(0x08c + 4, 2), 0x0015); // quest outcome 2
            var days2026 = (int)(new DateTime(2026, 7, 18) - new DateTime(2000, 1, 1)).TotalDays;
            BinaryPrimitives.WriteInt32LittleEndian(sec[21].AsSpan(0x0a2 + 1 * 0x3c, 4), days2026);
            BinaryPrimitives.WriteInt32LittleEndian(sec[21].AsSpan(0x0a2 + 4 * 0x3c, 4), days2026);
            BinaryPrimitives.WriteUInt32LittleEndian(sec[21].AsSpan(0x516, 4), 33u);
            for (var i = 1; i < 8; i++) BinaryPrimitives.WriteUInt32LittleEndian(sec[21].AsSpan(0x516 + i * 4, 4), uint.MaxValue);
            // Sec 22: special item NEW + feature unlock bank
            BinaryPrimitives.WriteUInt32LittleEndian(sec[22].AsSpan(0, 4), 1);
            BinaryPrimitives.WriteUInt32LittleEndian(sec[22].AsSpan(0x28, 4), 1u);
            BinaryPrimitives.WriteUInt32LittleEndian(sec[22].AsSpan(0x68, 4), 0x12345678u);
            return sec;
        }

        private static void WriteSynthetic3dsFiles(string dir, byte[][] slot0Sections)
        {
            int[] commonSizes = { 0x100, 0x51, 0x1c, 0x5e00, 0x1c, 0x200 };
            for (var i = 0; i < commonSizes.Length; i++)
            {
                var b = new byte[commonSizes[i]];
                if (i == 0) System.Text.Encoding.UTF8.GetBytes("LP2H69").CopyTo(b, 0);
                if (i == 3 || i == 4) BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0, 4), 1);
                File.WriteAllBytes(Path.Combine(dir, "savedata" + i), b);
            }
            for (var slot = 0; slot < 3; slot++)
            {
                for (var s = 0; s < slot0Sections.Length; s++)
                {
                    var bytes = slot == 0 ? slot0Sections[s] : new byte[slot0Sections[s].Length];
                    if (slot != 0)
                    {
                        if (s == 0) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0, 4), 4);
                        else if (s == 1 || s == 2) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0, 4), 1);
                        else if (s == 6 || s == 12) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0, 4), 2);
                        else if (s == 8) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0, 4), 10);
                        else if (s == 9) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0, 4), 5);
                    }
                    File.WriteAllBytes(Path.Combine(dir, "savedata" + (commonSizes.Length + slot * 25 + s)), bytes);
                }
            }
        }

        private static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
