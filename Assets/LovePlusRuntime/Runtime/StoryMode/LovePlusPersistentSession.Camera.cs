using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusPersistentSession
    {
        public LovePlusPersistentSession CreateMyroomDebugTestCopy(LovePlusJsonSaveStore temporaryStore, int? interactionGirl = null)
        {
            if (!CanSave || HasScheduledEventCheckpoint || StoryMode.Phase != LovePlusStoryModePhase.LoverHome ||
                !Progression.LoverMode.IsActive || StoryMode.LoverCurrentDay == null || Progression.IsRetrospectActive)
                throw new InvalidOperationException("请在实时模式的恋人房间开始测试。");
            var document = LovePlusSaveCodec.Capture(Progression, ScenarioState, Revision, storyMode: StoryMode, guide: Guide);
            var day = document.story_mode.lover_current_day;
            // The day snapshot also stores the plan's grades and categories.
            // Reset all three together, keeping the copy's clock and previous day.
            var fresh = LovePlusLoverDayState.CreateFresh(StoryMode.LoverCurrentDay.Date).CaptureSnapshot();
            day.plan = fresh.plan;
            day.grades = fresh.grades;
            day.categories = fresh.categories;
            if (document.progression?.lover_mode != null)
            {
                // The isolated debug copy schedules slot 0 classroom action (cost 2).
                // Clear any unfinished sleep or executed main-date lock on the copied day,
                // and replenish Action Points on the temporary copy without touching live data.
                document.progression.lover_mode.sleep = null;
                var appointments = document.progression.lover_mode.appointments;
                if (appointments?.records != null)
                {
                    for (var index = 0; index < Math.Min(2, appointments.records.Length); index++)
                    {
                        var record = appointments.records[index];
                        if (record != null && record.status == 6)
                        {
                            record.date = null;
                            record.spot = -1;
                            record.status = 0;
                            record.native_empty_date_known = true;
                        }
                    }
                }
            }
            if (interactionGirl.HasValue && interactionGirl.Value != Progression.LoverMode.GirlId)
            {
                var girl = interactionGirl.Value;
                // The temporary test uses this heroine's own relationship defaults.
                // The live slot retains its actual partner and appearance.
                var lover = new LovePlusLoverModeState();
                lover.CompleteConfession(girl, Progression.Relationship((uint)girl), Progression.Calendar.OriginalDate);
                document.progression.lover_mode = lover.CaptureSnapshot();
                var friend = document.progression.friend_mode;
                if (friend != null && friend.phase == (int)LovePlusFriendModePhase.Completed)
                    friend.lover_girl_id = girl;
            }
            var copy = LovePlusSaveCodec.Restore(document);
            if (copy.Progression.PlayerActive == null ||
                copy.Progression.PlayerActive.Maximum < LovePlusLoverSchedulePlanState.OrdinaryCost(12))
            {
                copy.Progression.CommitPlayerActive(LovePlusPlayerActiveState.CreateNew());
            }
            else
            {
                var refreshedActive = copy.Progression.PlayerActive.Copy();
                refreshedActive.Add(refreshedActive.Maximum);
                copy.Progression.CommitPlayerActive(refreshedActive);
            }
            return new LovePlusPersistentSession(temporaryStore, slot, localNowProvider)
            {
                Progression = copy.Progression,
                ScenarioState = copy.ScenarioState,
                StoryMode = copy.StoryMode,
                Guide = copy.Guide,
                legacyAppointmentHelpSeen = SlotOwner.legacyAppointmentHelpSeen,
                Revision = Revision,
                SavedAtUtc = SavedAtUtc,
                HasLoadedSave = HasLoadedSave
            };
        }

        public int GrantCameraTestAccessories(DateTime clock)
        {
            if (!CanSave || HasScheduledEventCheckpoint || !Progression.LoverMode.IsActive ||
                StoryMode.Phase != LovePlusStoryModePhase.LoverHome || Progression.IsRetrospectActive)
                throw new InvalidOperationException("请在实时模式的恋人房间补齐相机配件。");
            var staged = ScenarioGameState.FromSnapshot(ScenarioState.CaptureSnapshot());
            var stock = new LovePlusLoverSharedStock(staged, Progression.LoverMode.Inventory);
            var granted = 0;
            for (var item = 0; item < 64; item++)
            {
                if (item == 18 || item == 19 || stock.IsOwned(0, item)) continue;
                stock.Acquire(0, item, clock);
                granted++;
            }
            if (granted == 0) return 0;
            ScenarioState.RestoreSnapshot(staged.CaptureSnapshot());
            return granted;
        }

        public int GrantAllLoverDebugItems(DateTime clock, LovePlusFriendMailTextCatalog textCatalog)
        {
            if (!CanSave || HasScheduledEventCheckpoint || !Progression.LoverMode.IsActive ||
                StoryMode.Phase != LovePlusStoryModePhase.LoverHome || Progression.IsRetrospectActive)
                throw new InvalidOperationException("请在实时模式的恋人房间获取全部物品。");
            var inventory = Progression.LoverMode.Inventory ?? throw new InvalidOperationException("此存档缺少物品库存记录。");
            inventory.Validate();
            var staged = ScenarioGameState.FromSnapshot(ScenarioState.CaptureSnapshot());
            var granted = 0;

            // 1. Category 6 regular items / gifts / foods / souvenirs (only valid named entries)
            for (var id = 0; id < 513; id++)
            {
                if (inventory.owned[id]) continue;
                if (textCatalog != null)
                {
                    string name = null;
                    try { name = textCatalog.Resolve(0x0404, id); } catch { name = null; }
                    if (string.IsNullOrWhiteSpace(name)) continue;
                }
                else if (id > 467) continue;
                inventory.RecordPurchase(id, clock.Year, clock.Month, clock.Day);
                granted++;
            }

            // 2. Category 3 received gifts / date accessories
            if (inventory.specialAccessoryOwned != null)
            {
                for (var id = 0; id < inventory.specialAccessoryOwned.Length; id++)
                {
                    if (inventory.specialAccessoryOwned[id]) continue;
                    if (textCatalog != null)
                    {
                        string name = null;
                        try { name = textCatalog.Resolve(0x040a, id); } catch { name = null; }
                        if (string.IsNullOrWhiteSpace(name)) continue;
                    }
                    inventory.specialAccessoryOwned[id] = true;
                    granted++;
                }
            }

            // 3. Shared stock: Category 0 camera accessories, Category 1 media, Category 2 event tickets
            if (staged.TryReadNativeValue(LovePlusLoverSharedStock.KnownKey, out _))
            {
                var stock = new LovePlusLoverSharedStock(staged, inventory);
                for (var id = 0; id < 64; id++)
                {
                    if (id == 18 || id == 19 || stock.IsOwned(0, id)) continue;
                    stock.Acquire(0, id, clock);
                    granted++;
                }
                if (inventory.mediaOwned != null)
                {
                    for (var id = 0; id < 36; id++)
                    {
                        if (inventory.mediaOwned[id]) continue;
                        stock.Acquire(1, id, clock);
                        granted++;
                    }
                }
                for (var id = 0; id < 30; id++)
                {
                    if (stock.IsOwned(2, id)) continue;
                    stock.Acquire(2, id, clock);
                    granted++;
                }
            }

            // 4. Coupons
            var coupons = new LovePlusLoverCouponInventory(staged);
            if (coupons.IsKnown)
            {
                for (var id = 0; id < 71; id++)
                {
                    if (coupons.IsOwned(id)) continue;
                    coupons.Acquire(id, clock);
                    granted++;
                }
            }

            if (granted > 0) ScenarioState.RestoreSnapshot(staged.CaptureSnapshot());
            return granted;
        }

        public void ApplyCameraEquipment(IReadOnlyList<int> selections, LovePlusSaveDocument baseline)
        {
            var staged = PrepareCameraEquipment(selections, baseline);
            ScenarioState.RestoreSnapshot(staged.CaptureSnapshot());
        }

        public void SaveCameraEquipment(IReadOnlyList<int> selections, LovePlusSaveDocument baseline)
        {
            var staged = PrepareCameraEquipment(selections, baseline);
            var document = CaptureSlotSave(Progression, staged, checked(Revision + 1), storyMode: StoryMode);
            store.SaveWithSharedBandSettings(slot, document, staged.SharedBandSettings);
            ScenarioState.RestoreSnapshot(staged.CaptureSnapshot());
            RecordCommittedSave(document);
        }

        private ScenarioGameState PrepareCameraEquipment(IReadOnlyList<int> selections, LovePlusSaveDocument baseline)
        {
            if (!CanSave || HasScheduledEventCheckpoint || baseline == null || baseline.revision != Revision ||
                StoryMode.Phase != LovePlusStoryModePhase.LoverHome || selections == null || selections.Count != 5)
                throw new InvalidOperationException("Camera settings require their unchanged Lover Home save boundary.");
            if (JsonConvert.SerializeObject(ScenarioState.CaptureSnapshot()) != JsonConvert.SerializeObject(baseline.scenario_state) ||
                JsonConvert.SerializeObject(Progression.CaptureSnapshot()) != JsonConvert.SerializeObject(baseline.progression) ||
                JsonConvert.SerializeObject(StoryMode.CaptureSnapshot()) != JsonConvert.SerializeObject(baseline.story_mode))
                throw new InvalidOperationException("相机设置期间存档状态已改变，请重新打开设置。");
            var staged = ScenarioGameState.FromSnapshot(ScenarioState.CaptureSnapshot());
            var work = new LovePlusCameraWork(staged);
            var stock = new LovePlusLoverSharedStock(staged, Progression.LoverMode.Inventory);
            for (var slot = 0; slot < 5; slot++)
            {
                var item = selections[slot];
                if (item != -1 && (LovePlusCameraWork.EquipmentKind(item) != slot || item == 18 || item == 19 || !stock.IsOwned(0, item)))
                    throw new InvalidOperationException("相机配件不在此存档的可选列表中。");
                //3d0994 confirms only a real list row. An unselected category
                //does not invent an unequip action or clear an orphaned selector.
                if (item != -1) work.ApplyOriginalSelection(slot, item);
            }
            return staged;
        }
    }
}
