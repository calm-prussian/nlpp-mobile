using System;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusFriendMailUi
    {
        private static readonly string[] ComposeLabels = { "问候", "情话", "心情", "特殊" };
        // 002af258 initializes DAT_008c7c78 from these four RGBA values.
        private static readonly Color32[] ComposeColors =
        {
            new Color32(216, 230, 188, 255), new Color32(235, 199, 224, 255),
            new Color32(204, 209, 230, 255), new Color32(242, 234, 129, 255)
        };

        private void BuildLoverComposeOptions()
        {
            LovePlusMyroomListStyle.Panel(pageRoot, "Compose Panel");
            BuildComposeTabs();
            var options = Options;
            // Keep the five mood choices clear of the AP line.
            var pitch = options.Count == 5 ? 35 : 40;
            for (var i = 0; i < options.Count; i++)
            {
                var index = i;
                var selected = i == selectedPhrase;
                var row = ComposeOption(pageRoot, new Vector2(0, 56 - i * pitch), selected, 7);
                Label(row, PhraseLabel(options[i]), new Vector2(-16, 0), new Vector2(146, 25), 12);
                Hit(row, new Vector2(200, 30), () => ActivatePhrase(index));
                if (selected) AddOptionEmoji(row, index);
            }
            BuildComposePoints();
        }

        private void BuildComposeTabs()
        {
            var available = LovePlusLoverMailComposeTransaction.AvailableCategories(session.Progression, session.ScenarioState, session.SkipHome?.Appointments).ToList();
            if (!available.Contains(composeCategory))
            {
                composeCategory = available[0];
                selectedPhrase = -1; emojis.Clear();
            }
            var page = pageRoot;
            LovePlusMyroomListStyle.Tabs(page, font, "Compose Tab Stack", "Compose Category ",
                "Compose Previous", "Compose Next", available, composeCategory, ComposeLabels, ComposeColors, category =>
                {
                    if (page != pageRoot || !page.gameObject.activeInHierarchy) return;
                    var previous = composeCategory;
                    SelectComposeCategory(category);
                    if (composeCategory != previous) playUiSound?.Invoke(0x01000319u);
                });
        }

        private void BuildComposePoints()
        {
            if (session.ScenarioState.ReadNativeValue(0x534b4950) != 0) return;
            var points = session.Progression.PlayerActive;
            var cost = selectedPhrase >= 0 && selectedPhrase < Options.Count
                ? LovePlusLoverMailComposeTransaction.Cost(Options[selectedPhrase], emojis.TryGetValue(selectedPhrase, out var emoji) ? emoji : -1) : 0;
            new LovePlusMyroomListStyle.ActionPoints(pageRoot, font, new Vector2(0, -119))
                .Show(points == null ? (int?)null : Math.Max(0, points.Effective - cost),
                    points?.Effective, points?.Maximum);
        }

        private RectTransform ComposeOption(Transform parent, Vector2 position, bool selected, float radius)
            => LovePlusMyroomListStyle.Option(parent, "Pts_Mail_Btn02", position, selected, radius);

        private static void Rounded(Transform parent, string name, Vector2 position, Vector2 size, float radius, Color color)
            => LovePlusMyroomListStyle.Rounded(parent, name, position, size, radius, color);

    }
}
