using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Called after the actual Title options password button opens.</summary>
    public static class LovePlusPasswordPageSmokeTest
    {
        public static void CheckKeyboardAndPress(LovePlusPasswordPage page)
        {
            var input = page.Input;
            Need(input.isFocused, "The actual password input did not receive keyboard focus.");
            input.text = string.Empty;
            foreach (var character in "Ab3")
                input.ProcessEvent(new Event { type = EventType.KeyDown, character = character });
            Need(input.text == "Ab3", "Keyboard characters did not enter the visible field.");
            input.caretPosition = 2;
            input.ProcessEvent(Event.KeyboardEvent("backspace"));
            Need(input.text == "A3", "Keyboard deletion did not preserve the neighboring character.");
            input.text = "AsciiWeek";
            Canvas.ForceUpdateCanvases();
            var position = RectTransformUtility.WorldToScreenPoint(null,
                input.transform.TransformPoint(new Vector3(-104 + 2.5f * 20.8f, 0)));
            var pointer = new PointerEventData(EventSystem.current)
            { position = position, button = PointerEventData.InputButton.Left, pointerId = 29 };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Need(hits.Count > 0 && hits[0].gameObject == input.gameObject,
                "A decorative password cell intercepted the input hit area.");
            ExecuteEvents.Execute(input.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(input.gameObject, pointer, ExecuteEvents.pointerUpHandler);
        }

        public static void CheckCaret(LovePlusPasswordPage page)
        {
            Need(page.Input.caretPosition == 2, "Tapping the third cell did not position the caret.");
            page.Input.DeactivateInputField();
            page.Input.text = string.Empty;
        }

        public static void Check(LovePlusPasswordPage page, Action<string> capture, Action reopen)
        {
            var input = page.Input;
            var confirm = page.GetComponentsInChildren<Button>().Single(button => button.name == "Password Confirm");
            Need(!confirm.interactable && input.characterLimit == 10, "Empty password confirmation or capacity is wrong.");
            capture("password-empty");
            input.text = "OOOOO";
            Need(confirm.interactable, "Typing did not enable confirmation.");
            confirm.onClick.Invoke();
            Need(Message().Contains("密码错误"), "Invalid input did not open the error dialog.");
            capture("password-error");
            page.Back();
            Need(page.IsVisible && input.text == "OOOOO", "Dismissing the error lost the entered password.");
            input.text = "AsciiWeek";
            capture("password-entered");
            confirm.onClick.Invoke();
            Need(Message().Contains("爱花"), "The accepted password did not identify Manaka's reward.");
            capture("password-success");
            page.Back();
            Need(!page.IsVisible, "Acknowledging success did not leave the password page.");
            reopen();
            input.text = "AsciiWeek";
            confirm.onClick.Invoke();
            Need(Message() == "此密码已认证。", "An ordinary duplicate must use original dialog 7.");
            capture("password-duplicate");
            page.Back();
            foreach (var sample in new[] { ("AsciiAKB", "凛子"), ("AsciiPlus", "宁宁"), ("4GamerNet", "女朋友") })
            {
                input.text = sample.Item1;
                confirm.onClick.Invoke();
                Need(Message() == "已确认密码。\n已获得送给" + sample.Item2 + "的礼物。",
                    "The gift result must select the original recipient-specific dialog.");
                capture("password-gift-" + sample.Item1);
                page.Back();
                reopen();
            }
            input.text = "WMLOVEPLUS";
            confirm.onClick.Invoke();
            Need(Message() == "密码已确认。\n获得了 LP币（リッチ）奖励\n「100 LP币」！\n可在恋人篇中使用。",
                "The money result must identify the original amount and Lover mode usage.");
            capture("password-money");
            page.Back();
            reopen();
            input.text = "u58R653223";
            confirm.onClick.Invoke();
            Need(Message() == "已确认密码。\n已获得送给女朋友的礼物。", "The special gift must use original dialog 11.");
            capture("password-special");
            page.Back();
            reopen();
            input.text = "v645599289";
            confirm.onClick.Invoke();
            Need(Message() == "已确认密码。此礼物\n已经获得。", "Another FEC alias must use the original shared-gift duplicate dialog 6.");
            capture("password-special-duplicate");
            page.Back();
            input.text = "LV h6363z2";
            confirm.onClick.Invoke();
            Need(Message().Contains("学籍编号") && Message().Contains("你的爱称"), "A legacy LV password must show native 0x2b[5] linkage bonus dialog.");
            page.Back();
            Need(!page.IsVisible, "Acknowledging LV linkage bonus did not leave the password page.");
            reopen();
            input.text = "12345678901";
            Need(input.text.Length == 10, "An eleventh input character bypassed the limit.");
            page.Back();
            Need(!page.IsVisible, "Password Back did not return to the options menu.");
            reopen();
            Need(input.text.Length == 0 && !confirm.interactable, "Reopening retained the previous edit or modal.");
            page.Back();

            string Message() => page.GetComponentsInChildren<Text>()
                .Single(text => text.name == "Information Message").text;
        }

        private static void Need(bool value, string error)
        {
            if (!value) throw new InvalidOperationException(error);
        }
    }
}
