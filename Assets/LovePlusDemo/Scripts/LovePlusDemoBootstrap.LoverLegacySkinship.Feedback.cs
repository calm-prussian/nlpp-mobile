using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private sealed partial class LegacySkinshipPresentation
        {
            private GameObject feedback;
            private Text feedbackText;
            private RawImage[] hearts;
            private Texture2D[] heartStates;
            private bool pointerPaused;
            private byte? drawMode;
            private bool ShowsLegacyFeedback => drawMode is not (0 or 5);

            private void ShowFeedback()
            {
                if (feedback == null)
                {
                    feedback = new GameObject("Legacy interaction feedback", typeof(RectTransform));
                    var rect = (RectTransform)feedback.transform;
                    rect.SetParent(demo.canvas.transform, false);
                    rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
                    var label = new GameObject("Instruction", typeof(RectTransform), typeof(Text));
                    label.transform.SetParent(rect, false);
                    feedbackText = label.GetComponent<Text>(); LovePlusFonts.Bind(feedbackText, demo.dialogueLineText.font);
                    feedbackText.fontSize = 24; feedbackText.alignment = TextAnchor.MiddleCenter; feedbackText.color = Color.white; feedbackText.raycastTarget = false;
                    var textRect = (RectTransform)label.transform;
                    textRect.anchorMin = new Vector2(.05f, .1f); textRect.anchorMax = new Vector2(.95f, .16f); textRect.offsetMin = textRect.offsetMax = Vector2.zero;
                    //Original group12,7e3b7c: miss/soso/success; no generated replacement art.
                    heartStates = new Texture2D[4];
                    var names = new[] { "heart_miss02", "heart_soso02", "heart_success02", "heart_waku" };
                    for (var i = 0; i < names.Length; i++) heartStates[i] = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/RenewalLegacy/" + names[i]);
                    hearts = new RawImage[5];
                    for (var i = 0; i < hearts.Length; i++)
                    {
                        var item = new GameObject("Original heart " + i, typeof(RectTransform), typeof(RawImage));
                        item.transform.SetParent(rect, false); hearts[i] = item.GetComponent<RawImage>(); hearts[i].raycastTarget = false;
                        var itemRect = (RectTransform)item.transform;
                        itemRect.anchorMin = itemRect.anchorMax = new Vector2(.5f, .22f); itemRect.sizeDelta = new Vector2(64, 64);
                    }
                }
                feedback.SetActive(ShowsLegacyFeedback);
                foreach (var heart in hearts) heart.gameObject.SetActive(false);
                RefreshFeedback();
            }
            private void RefreshFeedback()
            {
                if (feedback == null || !feedback.activeSelf) return;
                var session = currentSession();
                var waiting = session?.PendingTicket != null;
                // Once a script selects a draw mode, the Message and ClockInfo
                // adapters own visibility for their separate layers.
                if (waiting && !drawMode.HasValue) demo.dialogueRoot.SetActive(false);
                feedbackText.text = demo.loverRenewalPaused ? "已暂停" : session?.KissActive == true
                    ? session.KissPhase == 2 ? "轻触她的脸" : "等待她的回应" : waiting ? "轻触她，与她交流" : "等待她的回应";
            }
            private void UpdateFeedback(int classification, int attempt, int target)
            {
                ShowFeedback();
                for (var i = 0; i < hearts.Length; i++)
                {
                    hearts[i].gameObject.SetActive(i < target);
                    ((RectTransform)hearts[i].transform).anchoredPosition = new Vector2((i - (target - 1) * .5f) * 68, 0);
                    if (classification == 0 || i >= attempt) hearts[i].texture = heartStates[3];
                    else if (i == attempt - 1) hearts[i].texture = heartStates[classification == 4 ? 2 : classification == 5 ? 1 : 0];
                }
            }
            private void HideFeedback() { if (feedback != null) feedback.SetActive(false); }
            private void DisposeFeedback() { if (feedback != null) Object.Destroy(feedback); feedback = null; hearts = null; heartStates = null; }
        }
    }
}
