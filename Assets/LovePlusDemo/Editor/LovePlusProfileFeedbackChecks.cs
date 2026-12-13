using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusProfileFeedbackChecks
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly Color32 Green = new Color32(187, 246, 233, 255);

        public static IReadOnlyList<string> Validate(LovePlusDemoBootstrap host, Canvas canvas, EventSystem events, Action<string> capture = null)
        {
            var errors = new List<string>();
            T Get<T>(string name) => (T)typeof(LovePlusDemoBootstrap).GetField(name, Private).GetValue(host);
            void Set(string name, object value) => typeof(LovePlusDemoBootstrap).GetField(name, Private).SetValue(host, value);
            void Call(string name) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(host, null);
            void Require(bool condition, string message) { if (!condition) errors.Add(message); }
            var root = Get<GameObject>("newGameRoot");
            var controls = Get<Selectable[]>("profileFieldControls");
            var texts = Get<Text[]>("profileFieldTexts");
            var confirm = root.GetComponentsInChildren<Button>().Single(button => button.name == "Profile Confirm");
            var cancel = root.GetComponentsInChildren<Button>().Single(button => button.name == "Profile Cancel");
            var canvasRect = ((RectTransform)canvas.transform).rect;
            foreach (var button in new[] { cancel, confirm })
            {
                var corners = new Vector3[4];
                ((RectTransform)button.transform).GetWorldCorners(corners);
                var bottom = canvas.transform.InverseTransformPoint(corners[0]);
                var right = canvas.transform.InverseTransformPoint(corners[2]);
                Require(Mathf.Abs(bottom.y - canvasRect.yMin) < .05f, button.name + " must touch the screen bottom");
                Require(button == cancel ? Mathf.Abs(bottom.x - canvasRect.xMin) < .05f :
                    Mathf.Abs(right.x - canvasRect.xMax) < .05f, button.name + " must touch the screen side");
            }
            var cursor = Get<Image>("profileCursorImage");
            Require(cursor.rectTransform.rect.width <= 1.2f && cursor.rectTransform.rect.height >= 10,
                "Choice cursor must be a thin vertical caret");
            foreach (var input in controls.OfType<InputField>())
                Require(input.caretColor.a > .9f && input.caretWidth == 1,
                    input.name + " must use a visible native line caret");
            for (var index = 0; index < 4; index++)
            {
                Require(texts[index].color.a > .9f, "Name/reading text must render normally: " + index);
                Require(!controls[index].GetComponentsInChildren<Text>().Any(text => text.name.StartsWith("Character ")),
                    "Name/reading must use natural font spacing: " + index);
            }

            Require(!confirm.interactable, "Empty profile must disable confirm");
            Fill();
            Require(confirm.interactable, "Complete profile must enable confirm");
            foreach (var index in new[] { 0, 1, 2, 3, 7 })
            {
                var previous = texts[index].text;
                if (controls[index] is InputField input) input.text = " ";
                else texts[index].text = " ";
                Call("RefreshProfileChoiceValues");
                Require(!confirm.interactable, "Missing field must disable confirm: " + index);
                if (controls[index] is InputField restore) restore.text = previous;
                else texts[index].text = previous;
                Call("RefreshProfileChoiceValues");
                Require(confirm.interactable, "Restoring a field must enable confirm: " + index);
            }
            Set("selectedBirthMonth", 0); Call("RefreshProfileChoiceValues");
            Require(!confirm.interactable, "Missing birthday must disable confirm");
            Fill(); Set("selectedBloodType", LovePlusBloodType.Unknown); Call("RefreshProfileChoiceValues");
            Require(!confirm.interactable, "Missing blood type must disable confirm");
            Fill(); Set("selectedBirthplace", string.Empty); Call("RefreshProfileChoiceValues");
            Require(!confirm.interactable, "Missing birthplace must disable confirm");
            Fill();
            foreach (var input in controls.OfType<InputField>())
            {
                var previous = input.text;
                input.text = string.Empty;
                Require(!confirm.interactable, "Typing/deleting must update confirm immediately: " + input.name);
                input.text = previous;
                Require(confirm.interactable, "Typing a complete value must update confirm immediately: " + input.name);
            }

            foreach (var control in controls.OfType<Button>())
            {
                control.onClick.Invoke();
                var label = control.name == "生日 Choice" ? "month" :
                    control.name == "血型 Choice" ? "blood" :
                    control.name == "出生地 Choice" ? "region" : "kana-" + control.name;
                CheckPicker(label);
                if (control.name == "生日 Choice")
                {
                    Choose("6月");
                    CheckPicker("day");
                    Choose("7日");
                }
                else if (control.name == "出生地 Choice")
                {
                    Choose("関東");
                    CheckPicker("birthplace");
                    Choose("東京都");
                }
                else if (control.name == "姓读音 Choice")
                {
                    Choose("さ"); Choose("と"); Choose("う"); Choose("候选");
                    CheckPicker("reading-candidates");
                    Choose("さとう");
                }
                Call("CloseProfilePicker");
            }
            ((InputField)controls[0]).text = "WWww";
            ((InputField)controls[2]).text = "Wewe";
            return errors.Distinct().ToArray();

            void Choose(string name) => Get<GameObject>("profilePickerRoot")
                .GetComponentsInChildren<Button>().Single(button => button.name == name).onClick.Invoke();

            void CheckPicker(string label)
            {
                var picker = Get<GameObject>("profilePickerRoot");
                var options = picker.GetComponentsInChildren<Button>();
                var utility = new HashSet<string> { "删除", "候选", "◀", "▶" };
                var cells = options.Where(option => !utility.Contains(option.name)).ToArray();
                foreach (var group in cells.GroupBy(option => option.transform.parent))
                {
                    var columns = group.Select(option => Mathf.Round(((RectTransform)option.transform).anchoredPosition.x * 10))
                        .Distinct().OrderBy(value => value).ToArray();
                    var rows = group.Select(option => Mathf.Round(((RectTransform)option.transform).anchoredPosition.y * 10))
                        .Distinct().OrderByDescending(value => value).ToArray();
                    foreach (var option in group)
                    {
                        var position = ((RectTransform)option.transform).anchoredPosition;
                        var column = Array.IndexOf(columns, Mathf.Round(position.x * 10));
                        var row = Array.IndexOf(rows, Mathf.Round(position.y * 10));
                        var expected = (row + column) % 2 == 0 ? (Color)Green : Color.white;
                        Require(IsColor(option.targetGraphic.color, expected) || IsColor(option.targetGraphic.color, Green),
                            "Picker must alternate blue/white at " + label + "/" + option.name);
                    }
                }
                Require(cells.Length < 2 || cells.Any(option => IsColor(option.targetGraphic.color, Color.white)),
                    "Picker must retain white cells: " + label);
                foreach (var option in options)
                {
                    var resting = option.targetGraphic.color;
                    if (utility.Contains(option.name))
                        Require(IsColor(resting, Green), "Utility option must use the profile highlight: " + option.name);
                    var pointer = new PointerEventData(events);
                    ExecuteEvents.Execute(option.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                    Require(IsColor(option.targetGraphic.color, Green), "Pressed option must be green: " + label + "/" + option.name);
                    ExecuteEvents.Execute(option.gameObject, pointer, ExecuteEvents.pointerUpHandler);
                    Require(IsColor(option.targetGraphic.color, resting), "Release must restore the cell color: " + label + "/" + option.name);
                    ExecuteEvents.Execute(option.gameObject, pointer, ExecuteEvents.pointerExitHandler);
                    Require(IsColor(option.targetGraphic.color, resting), "Pointer exit must preserve the cell color: " + label + "/" + option.name);
                }
                foreach (var item in picker.GetComponentsInChildren<Transform>()) item.gameObject.layer = 31;
                Canvas.ForceUpdateCanvases();
                capture?.Invoke(label);
            }

            void Fill()
            {
                ((InputField)controls[0]).text = "王▲";
                ((InputField)controls[2]).text = "Alex";
                texts[1].text = "さとう"; texts[3].text = "たろう";
                Set("selectedFamilyReadingCode", 149); Set("selectedGivenReadingCode", 470);
                Set("selectedBirthMonth", 6); Set("selectedBirthDay", 7);
                Set("selectedBloodType", LovePlusBloodType.B); Set("selectedBirthplace", "東京都");
                ((InputField)controls[7]).text = "HN";
                Call("RefreshProfileChoiceValues");
            }
        }

        private static bool IsColor(Color value, Color expected) =>
            Mathf.Abs(value.r - expected.r) < .005f && Mathf.Abs(value.g - expected.g) < .005f &&
            Mathf.Abs(value.b - expected.b) < .005f;
    }
}
