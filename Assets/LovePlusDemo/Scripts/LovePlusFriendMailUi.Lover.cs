using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusFriendMailUi
    {
        private Action<int> playRingtone;
        private Func<LovePlusFriendMail, bool> openLoverLetter;
        private Action<int, int, int> sendLoverMail;
        private Func<LovePlusFriendMail, IReadOnlyList<int>> loverReplyOptions;
        private Func<string, int, int, bool> sendLoverReply;
        private Func<bool> beginLoverCompose;
        private int composeCategory;
        private int ringtoneCategory;
        private int ringtoneSelection;
        private bool ringtoneHasSelection;
        private GameObject ringtoneConfirm;
        private Button ringtonePlay;
        private readonly Dictionary<int, GameObject> ringtoneHighlights = new Dictionary<int, GameObject>();
        private bool IsLover => session.Progression.LoverMode.IsActive;
        private static readonly string[] RingtoneCategories = { "女友的邮件", "朋友的邮件", "联系邮件", "信息邮件", "谜之邮件" };

        public void ConfigureLover(Action<int> preview, Func<LovePlusFriendMail, bool> specialLetter, Action<int, int, int> send,
            Func<LovePlusFriendMail, IReadOnlyList<int>> replies = null,
            Func<string, int, int, bool> reply = null, Func<bool> compose = null)
        {
            playRingtone = preview;
            openLoverLetter = specialLetter; sendLoverMail = send;
            loverReplyOptions = replies; sendLoverReply = reply; beginLoverCompose = compose;
        }

        private IReadOnlyList<int> ReplyOptionsFor(LovePlusFriendMail mail) => mail == null
            ? Array.Empty<int>() : IsLover && loverReplyOptions != null
                ? loverReplyOptions(mail) : LovePlusFriendModeMailReplyResolver.Options(mail);

        private bool HasNewRingtone()
        {
            if (!IsLover) return false;
            var tones = new LovePlusMailRingtoneState(session.ScenarioState);
            if (!tones.IsAvailable) return false;
            foreach (var tone in tones.Available())
                if (tones.IsNew(tone)) return true;
            return false;
        }

        private void ShowLoverCompose()
        {
            selectedGirl = session.Progression.LoverMode.GirlId;
            selectedPhrase = -1; emojis.Clear(); composeCategory = 0;
            Show(Page.Compose);
        }
        public void SelectComposeCategory(int category)
        {
            if (!IsLover || CurrentPage != Page.Compose || (uint)category >= 4 ||
                !LovePlusLoverMailComposeTransaction.AvailableCategories(session.Progression, session.ScenarioState, session.SkipHome?.Appointments).Contains(category)) return;
            composeCategory = category; selectedPhrase = -1; emojis.Clear(); Show(Page.Compose);
        }
        public void ShowRingtoneCategories()
        {
            if (!IsLover) return;
            var tones = new LovePlusMailRingtoneState(session.ScenarioState);
            if (tones.RefreshUnlocks(session.Progression.LoverMode.GirlId)) persist?.Invoke("mail-ringtones-unlocked");
            if (!tones.IsAvailable) { Information("旧存档的铃声记录不完整，已保留原记录。", null); return; }
            Show(Page.RingtoneCategories);
        }

        public void ShowRingtones(int category)
        {
            if ((uint)category >= 5 || !IsLover) return;
            ringtoneCategory = category;
            ringtoneHasSelection = false;
            var tones = new LovePlusMailRingtoneState(session.ScenarioState);
            tones.TryReadSelected(category, out ringtoneSelection);
            Show(Page.Ringtones);
            if (ringtoneSelection < 0 || tones.HasUnknownUnlocks)
                Information("部分铃声或设置记录缺失，已保留。\n可重新选择已确认的铃声。", null);
        }

        public void SelectRingtone(int tone)
        {
            if (!IsLover || CurrentPage != Page.Ringtones) return;
            var tones = new LovePlusMailRingtoneState(session.ScenarioState);
            if (!tones.IsUnlocked(tone)) return;
            ringtoneSelection = tone;
            ringtoneHasSelection = true;
            // Cursor changes and previews do not write the native category choice.
            // Update in place so selecting a lower row does not reset scrolling.
            foreach (var entry in ringtoneHighlights) entry.Value.SetActive(entry.Key == tone);
            if (ringtoneConfirm != null) ringtoneConfirm.SetActive(true);
            if (ringtonePlay != null) ringtonePlay.interactable = true;
        }

        public void ConfirmRingtone()
        {
            if (!IsLover || CurrentPage != Page.Ringtones || !ringtoneHasSelection) return;
            var tones = new LovePlusMailRingtoneState(session.ScenarioState);
            if (!tones.IsUnlocked(ringtoneSelection)) return;
            // 2733a8 confirms -> 2afbd8 -> 6ce854; Back bypasses this writer.
            tones.Select(ringtoneCategory, ringtoneSelection);
            persist?.Invoke("mail-ringtone-selected");
            ShowRingtoneCategories();
        }

        public void PreviewRingtone()
        {
            if (IsLover && CurrentPage == Page.Ringtones &&
                new LovePlusMailRingtoneState(session.ScenarioState).IsUnlocked(ringtoneSelection))
                playRingtone?.Invoke(ringtoneSelection);
        }

        private void BuildRingtoneCategories()
        {
            ringtoneHasSelection = false;
            ringtoneHighlights.Clear();
            ringtoneConfirm = null;
            ringtonePlay = null;
            for (var category = 0; category < 5; category++)
            {
                var selected = category;
                var button = LovePlusOptionMenuItem.CreatePatterned(pageRoot, font, "Ringtone Category " + category,
                    RingtoneCategories[category], LovePlusOptionMenuItem.PatternedRowPosition(category, 5),
                    () => ShowRingtones(selected));
                BindPressSound(button);
            }
        }

        private void BuildRingtones()
        {
            var tones = new LovePlusMailRingtoneState(session.ScenarioState);
            var frame = Rect("Ringtone Panel", pageRoot, new Vector2(0, 11), new Vector2(224, 212));
            frame.gameObject.AddComponent<CanvasRenderer>();
            var panel = frame.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            panel.ConfigureBorder(5, 2, new Color32(186, 186, 186, 255));
            panel.color = new Color(.85f, .87f, .87f, .08f);
            panel.raycastTarget = false;
            var viewport = Rect("Ringtones Viewport", pageRoot, new Vector2(0, 11), new Vector2(208, 196));
            Solid(viewport, "Touch", Vector2.zero, viewport.sizeDelta, new Color(1, 1, 1, .01f));
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport; scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            var entries = tones.Available();
            var content = Rect("Ringtones", viewport, Vector2.zero, new Vector2(208, Math.Max(196, entries.Count * 38 + 8)));
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(.5f, 1);
            scroll.content = content;
            ringtoneHighlights.Clear();
            for (var i = 0; i < entries.Count; i++)
            {
                var tone = entries[i];
                var row = ComposeOption(content, new Vector2(0, -18 - 38 * i), false, 12);
                row.name = "Ringtone " + tone;
                row.anchorMin = row.anchorMax = new Vector2(.5f, 1);
                var highlight = Rect("Selection", row, Vector2.zero, row.sizeDelta);
                highlight.gameObject.AddComponent<CanvasRenderer>();
                var line = highlight.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                line.ConfigureBorder(12, 2, new Color(.40f, .89f, .91f));
                line.color = Color.clear; line.raycastTarget = false;
                highlight.gameObject.SetActive(tone == ringtoneSelection);
                ringtoneHighlights[tone] = highlight.gameObject;
                Texture(row, "Speaker", ResourceRoot, "Sel_Icon_vo07", new Vector2(-83, 0), new Vector2(24, 24));
                row.Find("Speaker").GetComponent<RawImage>().color = new Color32(62, 209, 220, 255);
                var label = Label(row, textCatalog.Resolve(0x5007, session.Progression.LoverMode.GirlId * 33 + tone),
                    new Vector2(tones.IsNew(tone) ? 0 : 10, 0), new Vector2(tones.IsNew(tone) ? 130 : 150, 25), 12);
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 8;
                label.resizeTextMaxSize = 12;
                LovePlusFonts.Bind(label, font);
                if (tones.IsNew(tone)) Texture(row, "New", "LovePlusDemo/UI/Myroom/", "common_icon_new_RGBA4", new Vector2(80, 10), new Vector2(28, 12));
                Hit(row, row.sizeDelta, () =>
                {
                    var changed = !ringtoneHasSelection || ringtoneSelection != tone;
                    SelectRingtone(tone);
                    if (changed && ringtoneHasSelection && ringtoneSelection == tone) playUiSound?.Invoke(0x01000319u);
                });
            }
            scroll.verticalNormalizedPosition = 1;
            var play = LovePlusMailPlayButton.Create(pageRoot, new Vector2(0, -117), font, () =>
            {
                playUiSound?.Invoke(0x0100031au);
                PreviewRingtone();
            });
            play.interactable = tones.IsUnlocked(ringtoneSelection);
            ringtonePlay = play;
            BindPressSound(play);
            var confirm = Footer("确定", true, ConfirmRingtone, "确认");
            ringtoneConfirm = confirm.gameObject;
            ringtoneConfirm.SetActive(ringtoneHasSelection);
        }
    }
}
