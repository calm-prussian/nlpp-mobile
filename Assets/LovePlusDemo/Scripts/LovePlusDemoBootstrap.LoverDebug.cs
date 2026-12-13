using System;
using System.Globalization;
using System.Linq;
using System.Text;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private const string DebugClockFormat = "yyyy-MM-dd HH:mm";
        private static readonly string[] DebugAbilityNames = { "运动", "知识", "感性", "魅力" };

        private bool CanEditLoverDebugData => !IsSkipHome && !profilePreviewOnly && !IsMyroomDebugTest &&
            persistentSession?.Progression.LoverMode.IsActive == true && persistentSession.CanSave &&
            !persistentSession.HasScheduledEventCheckpoint && dateTravelDebugOriginal == null &&
            travelDreamDebugOriginal == null &&
            storyModeSession?.StoryMode.Phase == LovePlusStoryModePhase.LoverHome;

        private sealed class DebugFormResponsiveFit : MonoBehaviour
        {
            private RectTransform page;
            private RectTransform form;
            private float formHeight;
            private Vector2 lastPageSize;

            internal void Bind(RectTransform hostPage, RectTransform targetForm, float height)
            {
                page = hostPage;
                form = targetForm;
                formHeight = height;
                Apply();
            }

            private void OnEnable() => Canvas.preWillRenderCanvases += Apply;
            private void OnDisable() => Canvas.preWillRenderCanvases -= Apply;
            private void LateUpdate() => Apply();

            private void Apply()
            {
                if (page == null || form == null) return;
                var size = page.rect.size;
                if (size.x <= 1f || size.y <= 1f || size == lastPageSize) return;
                lastPageSize = size;
                var availableHeight = Mathf.Max(120f, size.y - 84f);
                var scale = Mathf.Clamp01(Mathf.Min(size.x / 232f, availableHeight / formHeight));
                form.localScale = Vector3.one * (scale > 0.1f ? scale : 1f);
            }
        }

        private Transform OpenLoverDebugPage(string name, string title, float height)
        {
            settingsOverlay.HideImmediately();
            StopLoverInventoryUi();
            loverInventoryRoot = CreateLoverRoomPage(name, title);
            var page = (RectTransform)loverInventoryRoot.transform;
            var form = LovePlusWindowFrame.Create(page, name + " Form", LovePlusWindowStyle.TelephonePlus,
                Vector2.zero, new Vector2(226, height)).rectTransform;
            Canvas.ForceUpdateCanvases();
            form.gameObject.AddComponent<DebugFormResponsiveFit>().Bind(page, form, height);
            LovePlusMyroomBackButton.Create(page, uiFont, () =>
            {
                ShowLoverSettingsMenu(false);
                ShowLoverRoomDebugMenu();
            });
            return form;
        }

        private void OpenDebugLoverClock()
        {
            if (!IsDebugModeEnabled || !CanEditLoverDebugData) return;
            ShowSharedDebugClockDialog(LoverLocalNow, allowFollowDevice: true, (selectedClock, followDevice) =>
            {
                var device = LoverDeviceNow;
                var target = followDevice ? device : selectedClock;
                if (target.Date < new DateTime(2000, 1, 2) || target.Year > 2189)
                {
                    SettingsPopup().ShowMessage("日期超出有效范围（2000–2189）。");
                    return;
                }
                try
                {
                    EnsureLoverHomeFashion();
                    storyModeSession.ObserveLoverClock(target, CreateLoverActionPicker(target), loverHomeFashion,
                        applicationClock, target - device);
                }
                catch (Exception error)
                {
                    Debug.LogWarning("LOVEPLUS_DEBUG_CLOCK: " + error);
                    SettingsPopup().ShowMessage("调整时间失败：" + error.Message);
                    return;
                }
                settingsOverlay?.HideImmediately();
                SaveDebugChangesAndEnterRoom();
            });
        }

        private void SaveDebugChangesAndEnterRoom()
        {
            if (!TrySavePersistentSession("lover-debug-settings"))
            {
                SettingsPopup().ShowDecision("当前修改尚未写入存档。重试保存吗？", SaveDebugChangesAndEnterRoom);
                return;
            }
            StopLoverInventoryUi();
            ShowLoverHome();
        }

        private void OpenDebugLoverPlayer()
        {
            if (!CanEditLoverDebugData) return;
            var form = OpenLoverDebugPage("Debug Lover Player Data", "调试玩家数据", 342);
            var progression = persistentSession.Progression;
            var lover = progression.LoverMode;
            var active = progression.PlayerActive;
            var ability = new LovePlusPlayerAbilityState(persistentSession.ScenarioState);
            var labels = new[] { "女友好感度", "女友心情", "金钱", "行动力" }.Concat(DebugAbilityNames).ToArray();
            var values = new int?[] { lover.Friendship, lover.Feeling, lover.Wallet?.balance, active?.Effective }
                .Concat(Enumerable.Range(0, 4).Select(axis => (int?)ability.Get(axis))).ToArray();
            var limits = new[] { 0x183b2, 255, 100000000, active?.Maximum ?? 0, 255, 255, 255, 255 };
            var fields = new InputField[values.Length];
            for (var i = 0; i < fields.Length; i++)
            {
                var y = 144 - i * 29;
                var border = CreateRectObject(labels[i] + " Border", form);
                SetRect((RectTransform)border.transform, new Vector2(28, y), new Vector2(116, 26));
                border.AddComponent<Image>().color = new Color32(180, 206, 208, 255);
                var input = CreateProfileInput(form, labels[i], "无数据", new Vector2(28, y), new Vector2(114, 24));
                input.contentType = InputField.ContentType.IntegerNumber;
                input.interactable = values[i].HasValue;
                input.text = values[i]?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                fields[i] = input;
            }
            LovePlusPillButton.Create(form, uiFont, "Debug Grant All Items", "一键获取全部物品",
                new Vector2(0, -104), GrantAllItems, new Vector2(164, 28));
            LovePlusStandardButton.Create(form, uiFont, "Debug Apply Player", "保存并回房间",
                new Vector2(0, -142), new Vector2(142, 32), Apply);

            void GrantAllItems()
            {
                try
                {
                    loverInventoryText ??= LovePlusFriendMailTextCatalog.LoadFromResources();
                    var count = persistentSession.GrantAllLoverDebugItems(LoverLocalNow, loverInventoryText);
                    if (count == 0)
                    {
                        SettingsPopup().ShowMessage("当前存档已拥有全部物品。");
                        return;
                    }
                    if (!TrySavePersistentSession("lover-debug-grant-all-items"))
                    {
                        SettingsPopup().ShowMessage($"已获取 {count} 件物品，但写入存档失败，请重试保存。");
                        return;
                    }
                    SettingsPopup().ShowMessage($"已一键获取全部物品（本次新增 {count} 件）并保存。");
                }
                catch (Exception error)
                {
                    Debug.LogWarning("LOVEPLUS_DEBUG_GRANT_ALL_ITEMS: " + error);
                    SettingsPopup().ShowMessage("获取物品失败：" + error.Message);
                }
            }

            void Apply()
            {
                var desired = new int[fields.Length];
                var changed = new bool[fields.Length];
                for (int i = 0; i < fields.Length; i++)
                {
                    if (!values[i].HasValue) continue;
                    var max = limits[i];
                    if (i == 3 && changed[0])
                    {
                        var preview = active.Copy();
                        preview.BindRelationship((uint)desired[0]);
                        max = preview.Maximum;
                    }
                    var rawText = fields[i].text?.Trim() ?? string.Empty;
                    if (!long.TryParse(rawText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                    {
                        SettingsPopup().ShowMessage($"{labels[i]}请输入有效数字。");
                        return;
                    }
                    // Auto-clamp out-of-range values to [0, max] on save.
                    if (parsed < 0) parsed = 0;
                    else if (parsed > max) parsed = max;
                    desired[i] = (int)parsed;
                    fields[i].text = desired[i].ToString(CultureInfo.InvariantCulture);
                    changed[i] = desired[i] != values[i];
                }
                if (changed[0])
                {
                    lover.AddFriendshipDelta(desired[0] - lover.Friendship.Value);
                    active?.BindRelationship((uint)desired[0]);
                }
                if (changed[1]) lover.ApplyDateFeelingDelta(desired[1] - lover.Feeling.Value);
                if (changed[2]) lover.Wallet.Add(desired[2] - lover.Wallet.balance);
                if (changed[3]) active.Add(desired[3] - active.Current);
                for (int axis = 0; axis < 4; axis++)
                    if (changed[axis + 4]) ability.SetAndGet(axis, desired[axis + 4]);
                SaveDebugChangesAndEnterRoom();
            }
        }

        private void ShowDebugLoverStatus()
        {
            if (!IsDebugModeEnabled || loverHomeRoot?.activeInHierarchy != true) return;
            var activeProgression = IsSkipHome ? skipSession?.Progression : persistentSession?.Progression;
            if (activeProgression?.LoverMode.IsActive != true) return;
            OpenLoverDebugModal();
        }

        private LovePlusMyroomSaveDialog loverScriptStatus;
        private bool CanInspectRealtimeScript => !profilePreviewOnly && !eventGalleryReplay &&
            activePlayMode != DemoPlayMode.LplusHome && activePlayMode != DemoPlayMode.LoverArchiveReplay &&
            (CurrentLoverScriptTime.HasValue || (IsSkipHome && skipSession?.Progression?.LoverMode.IsActive == true));

        private void ShowDebugLoverScriptStatus(Transform badge) => OpenLoverDebugModal();

        private string DebugLoverSummary()
        {
            var progression = persistentSession.Progression;
            var lover = progression.LoverMode;
            var active = progression.PlayerActive;
            var abilities = new LovePlusPlayerAbilityState(persistentSession.ScenarioState);
            var name = new[] { "高岭爱花", "小早川凛子", "姊崎宁宁" }[lover.GirlId];
            var text = new StringBuilder();
            text.AppendLine($"{persistentSession.SlotName} · {name} · 性格 {lover.CharacterType}");
            text.AppendLine($"游戏时间 {LoverLocalNow:yyyy-MM-dd HH:mm}");
            text.AppendLine($"手机时间 {LoverDeviceNow:yyyy-MM-dd HH:mm}");
            text.AppendLine($"交往开始 {lover.RelationshipStartedDate:yyyy-MM-dd}");
            text.AppendLine($"好感度 {lover.Friendship}　心情 {lover.Feeling}");
            text.AppendLine($"行动力 {active?.Effective}/{active?.Maximum}　金钱 {lover.Wallet?.balance}");
            for (int i = 0; i < DebugAbilityNames.Length; i++)
            {
                var value = abilities.Get(i);
                text.Append($"{DebugAbilityNames[i]} {value}（{LovePlusAbilityDisplay.GetHeartCount(value)} 心）");
                text.Append(i % 2 == 0 ? "　" : "\n");
            }
            for (int i = 0; lover.Appointments != null && i < 4; i++)
            {
                var appt = lover.Appointments.Record(i);
                if (appt.TryReadNativeStatus(out var status) && status >= 1 && status <= 3)
                    text.AppendLine($"约定 {i + 1}　{appt.Date:MM-dd HH:mm}　地点 {appt.Spot}");
            }
            return text.ToString().TrimEnd();
        }
    }
}
