using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>AcIn1/Pts_AcIn1_Plate_H01: notification and current-action variants.
    /// The caller supplies all schedule rules and text; this component only presents them.</summary>
    public sealed class LovePlusHomeActionPanel : MonoBehaviour
    {
        private const string Root = "LovePlusDemo/UI/HomeAction/";
        private Image icon;
        private Text heading;
        private LovePlusStoryScheduleIconPlayer actionIcon;
        private Transform art;
        private bool visible;
        public Text Message { get; private set; }
        public Text Feedback { get; private set; }

        public void Initialize(Font font)
        {
            art = new GameObject("Artwork", typeof(RectTransform)).transform;
            art.SetParent(transform, false);
            // The icon keeps its original size; the narrower plate and stripe
            // share the centered 220x44 card with it.
            Image("Frame", "AcInfo_01_Plate01", new Vector2(14.5f, 0), new Vector2(188, 38));
            Image("Message Stripe", "AcInfo_01_Plate_b", new Vector2(12.5f, -6), new Vector2(176, 18));
            var iconObject = new GameObject("Action Icon", typeof(RectTransform), typeof(LovePlusHighDefinitionUiImage));
            iconObject.transform.SetParent(art, false);
            icon = iconObject.GetComponent<Image>();
            icon.rectTransform.anchoredPosition = new Vector2(-86.5f, 2);
            icon.rectTransform.sizeDelta = new Vector2(44, 44);
            icon.raycastTarget = false;
            actionIcon = icon.gameObject.AddComponent<LovePlusStoryScheduleIconPlayer>();
            actionIcon.Initialize(icon);
            heading = Text("Remaining Time", font, 11, new Color(.22f, .30f, .32f), new Vector2(12.5f, 10));
            Message = Text("Current Action", font, 11, Color.white, new Vector2(12.5f, -7));
            Feedback = Text("Feedback", font, 10, new Color(.22f, .30f, .32f), Vector2.zero);
            Feedback.transform.SetParent(transform, false);
            Feedback.rectTransform.sizeDelta = new Vector2(220, 44);
            Feedback.gameObject.SetActive(false);
        }

        public void Show(string message, int category, string remaining = null)
        {
            visible = true;
            Feedback.text = "";
            art.gameObject.SetActive(true);
            Message.text = message;
            heading.text = remaining ?? "";
            heading.gameObject.SetActive(!string.IsNullOrEmpty(remaining));
            var candidate = new LovePlusScheduleCandidate(LovePlusScheduleCandidateSource.Normal,
                new LovePlusScheduleAction(checked((byte)category)));
            // Match the selected preview on the schedule page, including its
            // original CLTP frames, timing and registered HD replacement sprites.
            actionIcon.Show(candidate, true);
        }

        public void Hide()
        {
            visible = false;
            Feedback.text = "";
            art.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            // Existing Home error/mail feedback remains independently readable,
            // including at night when the original current-action card is absent.
            var feedback = !string.IsNullOrEmpty(Feedback.text);
            Feedback.gameObject.SetActive(feedback);
            art.gameObject.SetActive(visible && !feedback);
        }

        private Image Image(string name, string resource, Vector2 position, Vector2 size)
        {
            var child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(art, false);
            var image = child.AddComponent<LovePlusHighDefinitionUiImage>();
            image.rectTransform.sizeDelta = size;
            image.rectTransform.anchoredPosition = position;
            image.sprite = LovePlusResources.Load<Sprite>(Root + resource);
            image.raycastTarget = false;
            return image;
        }

        private Text Text(string name, Font font, int size, Color color, Vector2 at)
        {
            var child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(art, false);
            var text = child.AddComponent<Text>();
            LovePlusFonts.Bind(text, font);
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.rectTransform.sizeDelta = new Vector2(158, 18);
            text.rectTransform.anchoredPosition = at;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 7;
            text.resizeTextMaxSize = size;
            text.raycastTarget = false;
            return text;
        }
    }
}
