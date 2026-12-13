using System;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private static Color SaveDonutAccent(int index) => index switch
        {
            0 => new Color(.38f, .72f, .94f),
            1 => new Color(.35f, .78f, .68f),
            2 => new Color(.94f, .55f, .62f),
            3 => new Color32(134, 104, 189, 255),
            4 => new Color32(104, 134, 59, 255),
            5 => new Color32(202, 115, 61, 255),
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };

        private void RefreshSaveSlotPortraits()
        {
            for (var index = 0; index < saveSlotCards.Length; index++)
            {
                var card = saveSlotCards[index];
                if (card == null) continue;
                var summary = FileSelectSummary(index);
                var girl = summary.has_data && summary.has_lover_portrait ? summary.lover_girl_id : -1;
                var hasPortrait = girl >= 0 && girl < 3;
                var portrait = card.Find("Lover Portrait").GetComponent<Image>();
                var plate = card.Find("Original Card").GetComponent<Image>();
                var badge = card.Find("New Slot Badge");
                var orbit = card.Find("Rotating DATA Orbit");
                var name = orbit.Find("Original DATA Label").GetComponent<Image>();
                var mode = orbit.Find("Original Mode Label").GetComponent<Image>();
                // code.bin 002e7ddc: 7c244c[girl * 2 + mode], 7c2440[girl].
                // The original FileSelect byte selects RTM/Retrospect; Skip stays at Home.
                // Native relationship mode 3 (Retrospect) is not the UI mode index.
                portrait.gameObject.SetActive(hasPortrait);
                if (badge != null) badge.gameObject.SetActive(!hasPortrait);
                mode.gameObject.SetActive(hasPortrait);
                mode.sprite = FileSelectSprite(selectedSaveRetrospect ? "D_Select_face_txt01" : "D_Select_face_txt00");
                if (hasPortrait)
                    portrait.sprite = FileSelectSprite($"D_Select_Chr{girl * 2 + (selectedSaveRetrospect ? 1 : 0):00}");
                plate.sprite = FileSelectSprite(hasPortrait
                    ? "D_Select_face_plate00" : $"D_Select_big_data0{index % 3 + 1}");
                name.sprite = FileSelectSprite(hasPortrait
                    ? $"D_Select_face_name{girl:00}" : $"D_Select_big_data_t{index + 1:00}");
                // Pts_Dsel_donut: Chr behind the plate, name opposite the mode arc.
                name.rectTransform.anchoredPosition = hasPortrait
                    ? new Vector2(-21f, -47f) : new Vector2(19f, 47f);
                name.rectTransform.localEulerAngles = new Vector3(0f, 0f, hasPortrait ? 156f : -23f);
            }
        }

        private void RefreshSaveSlotInformation(LovePlusFileSelectSlotSummary summary)
        {
            saveSlotInformationText.gameObject.SetActive(false);
            saveInformationPanel.ShowSummary(summary, selectedSaveSlot + 1);
        }

        private void RefreshSaveSlotRankStars(int rank) => saveInformationPanel.ShowMedals(rank);

        private bool SelectedSaveHasLover()
        {
            var summary = FileSelectSummary(selectedSaveSlot);
            return summary.has_data && summary.has_lover_portrait &&
                summary.lover_girl_id >= 0 && summary.lover_girl_id < 3;
        }

        private Image AddFileSelectImage(string name,Transform parent,string resource,Vector2 position,Vector2 size)
        {
            var rect=LovePlusOriginalLayoutUi.Rect(name,parent,position,size);
            rect.anchorMin=rect.anchorMax=((RectTransform)parent).pivot;
            var image=rect.gameObject.AddComponent<LovePlusHighDefinitionUiImage>();
            image.sprite=FileSelectSprite(resource);image.raycastTarget=false;return image;
        }

        private static Sprite FileSelectSprite(string name)
        {
            return LovePlusFileSelectArt.Load(name);
        }
    }
}
