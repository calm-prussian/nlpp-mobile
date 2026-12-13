using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private const string ProfileArtRoot = "LovePlusDemo/UI/ProfileInput/";
        private static readonly Color32 ProfileYellow = new Color32(249, 237, 145, 255);
        private static readonly Color32 ProfileGreen = new Color32(187, 246, 233, 255);
        private static readonly Color32 ProfileOutline = new Color32(126, 198, 220, 255);
        private RectTransform profileSafeRoot;
        private RectTransform profilePaper;
        private RectTransform profileStationeryRoot;
        private bool profileUsesStationeryArt;
        private readonly RectTransform[] profileGroups = new RectTransform[6];
        private LovePlusProfileFormLayout profilePaperLayout;
        private LovePlusTexturedButton profileConfirmButton;
        private LovePlusMyroomSaveDialog profileSaveDialog;

        private void CreateProfileStationery()
        {
            var deskTexture = LovePlus.Content.LovePlusResources.Load<Texture2D>(ProfileArtRoot + "desk");
            var paperTexture = LovePlus.Content.LovePlusResources.Load<Texture2D>(ProfileArtRoot + "paper");
            var titleSprite = LovePlus.Content.LovePlusResources.Load<Sprite>(ProfileArtRoot + "title");
            var penSprite = LovePlus.Content.LovePlusResources.Load<Sprite>(ProfileArtRoot + "pen");
            profileUsesStationeryArt = deskTexture != null || paperTexture != null || titleSprite != null || penSprite != null;

            var deskObject = CreateRectObject("Profile Wood Desk", newGameRoot.transform);
            var desk = deskObject.AddComponent<RawImage>();
            desk.texture = deskTexture;
            Stretch(desk.rectTransform);
            desk.raycastTarget = false;
            if (deskTexture != null)
            {
                // Cover rather than stretching the horizontal wood grain on long phones.
                desk.gameObject.AddComponent<LovePlusTextureCover>().Configure(new Rect(0, 0, 1, 1));
            }
            else
            {
                // Pure-code fallback omits the wooden desk and uses a clean light backdrop.
                desk.color = profileUsesStationeryArt
                    ? new Color32(219, 187, 146, 255)
                    : new Color32(238, 245, 247, 255);
            }

            var safe = CreateRectObject("Profile Safe Area", newGameRoot.transform);
            profileSafeRoot = (RectTransform)safe.transform;
            Stretch(profileSafeRoot);
            safe.AddComponent<LovePlusSafeArea>();
            var content = CreateRectObject("Profile Stationery", safe.transform);
            profileStationeryRoot = (RectTransform)content.transform;
            SetRect(profileStationeryRoot, Vector2.zero, new Vector2(240, 480));
            profilePaper = (RectTransform)CreateRectObject("Profile Paper Stack", content.transform).transform;
            profilePaper.anchorMin = profilePaper.anchorMax = new Vector2(.5f, 1);
            profilePaper.pivot = new Vector2(.5f, 1);
            profilePaper.sizeDelta = new Vector2(224, 424);
            profilePaper.anchoredPosition = new Vector2(0, -10);
            if (profileUsesStationeryArt)
            {
                Sheet("Back Sheet", new Vector2(-2, 1), .9f, new Color32(241, 241, 238, 255));
                Sheet("Middle Sheet", new Vector2(1, 2), .4f, Color.white);
                Sheet("Front Sheet", Vector2.zero, 0, Color.white);
            }
            else
            {
                // Code-rendered single form card with subtle outline and shadow when art is absent.
                var card = CreateRectObject("Front Sheet", profilePaper);
                Stretch((RectTransform)card.transform);
                var graphic = card.AddComponent<LovePlusRoundedRectGraphic>();
                graphic.color = Color.white;
                graphic.ConfigureBorder(6f, 1.2f, ProfileOutline, .35f);
                graphic.raycastTarget = false;
                var shadow = card.AddComponent<Shadow>();
                shadow.effectColor = new Color(0, 0, 0, .08f);
                shadow.effectDistance = new Vector2(0f, -1.2f);
            }

            if (paperTexture != null)
            {
                // The source paper contains Japanese print and six old rows. Sample only
                // its emblem; all new rows and localized labels are independent controls.
                var emblemObject = CreateRectObject("School Emblem", profilePaper);
                var emblem = emblemObject.AddComponent<RawImage>();
                emblem.texture = paperTexture;
                emblem.uvRect = new Rect(319f / 746, (1023f - 158) / 1023, 117f / 746, 105f / 1023);
                emblem.raycastTarget = false;
                SetProfileTopRect(emblem.rectTransform, new Vector2(0, -34), new Vector2(33.4f, 30));
            }

            if (titleSprite != null)
            {
                var title = AddImage("Profile Japanese Title", profilePaper, ProfileArtRoot + "title",
                    Vector2.zero, new Vector2(46, 46f * 34 / 104));
                SetProfileTopRect(title.rectTransform, new Vector2(0, -36), title.rectTransform.sizeDelta);
                title.raycastTarget = false;
            }
            else
            {
                var fallbackTitle = AddText("Profile Fallback Title", profilePaper, "转入申请书", 13,
                    new Color32(48, 65, 67, 255), Vector2.zero, new Vector2(160, 22), TextAnchor.MiddleCenter);
                fallbackTitle.fontStyle = FontStyle.Bold;
                fallbackTitle.raycastTarget = false;
                SetProfileTopRect(fallbackTitle.rectTransform, new Vector2(0, -32), new Vector2(160, 22));
            }

            var school = AddText("Profile School", profilePaper, "私立十羽野高等学校", 5,
                new Color32(120, 123, 122, 255), Vector2.zero, new Vector2(80, 9), TextAnchor.MiddleRight);
            SetProfileTopRect(school.rectTransform, new Vector2(60, -60), new Vector2(80, 9));
            school.raycastTarget = false;

            if (penSprite != null)
            {
                var pen = AddImage("Profile Navy Pen", profilePaper, ProfileArtRoot + "pen",
                    Vector2.zero, new Vector2(139, 139f * 120 / 504));
                pen.rectTransform.anchorMin = pen.rectTransform.anchorMax = new Vector2(.5f, 0);
                pen.rectTransform.anchoredPosition = new Vector2(-26, 16);
                pen.raycastTarget = false;
            }

            void Sheet(string name, Vector2 offset, float angle, Color color)
            {
                var sheet = AddSolidImage(name, profilePaper, color, Vector2.zero, Vector2.one);
                Stretch(sheet.rectTransform);
                sheet.rectTransform.offsetMin = sheet.rectTransform.offsetMax = offset;
                sheet.rectTransform.localEulerAngles = new Vector3(0, 0, angle);
                sheet.raycastTarget = false;
                var shadow = sheet.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0, 0, 0, .13f);
                shadow.effectDistance = new Vector2(.7f, -.7f);
            }
        }

        private void FinishProfileStationery()
        {
            if (profileUsesStationeryArt)
            {
                // Draw stationery over the paper header, keeping the eight input rows clear.
                var markers = AddImage("Profile Highlighters", profilePaper, ProfileArtRoot + "highlighters",
                    Vector2.zero, new Vector2(99, 99f * 281 / 633));
                SetProfileTopRect(markers.rectTransform, new Vector2(-66, -9), markers.rectTransform.sizeDelta);
                markers.raycastTarget = false;
                if (markers.sprite == null) markers.gameObject.SetActive(false);
                var eraser = AddImage("Profile Eraser", profilePaper, ProfileArtRoot + "eraser",
                    Vector2.zero, new Vector2(54, 54f * 172 / 252));
                SetProfileTopRect(eraser.rectTransform, new Vector2(84, -8), eraser.rectTransform.sizeDelta);
                eraser.raycastTarget = false;
                if (eraser.sprite == null) eraser.gameObject.SetActive(false);
            }

            ProfileFooter("Profile Cancel", "取消", false, ReturnFromProfileEntry);
            profileConfirmButton = ProfileFooter("Profile Confirm", "确定", true, SubmitNewGame);
            RefreshProfileConfirmState();
            profilePaperLayout = profileStationeryRoot.gameObject.AddComponent<LovePlusProfileFormLayout>();
            profilePaperLayout.Initialize(profilePaper, profileGroups, profileFieldItems);
        }

        private LovePlusTexturedButton ProfileFooter(string name, string label, bool confirm, System.Action action)
        {
            // These are screen controls. They must not inherit the fitted paper's scale/insets.
            var button = LovePlusTexturedButton.CreateArced(newGameRoot.transform, uiFont, name, label,
                Vector2.zero, arcOnRight: !confirm, onClick: action);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(confirm ? 1 : 0, 0);
            rect.anchoredPosition = Vector2.zero;
            return button;
        }

        private ProfileEntryStep MissingProfileEntry() =>
            string.IsNullOrWhiteSpace(familyNameInput.text) ? ProfileEntryStep.FamilyName :
            string.IsNullOrWhiteSpace(familyReadingInput.text) ? ProfileEntryStep.FamilyReading :
            string.IsNullOrWhiteSpace(givenNameInput.text) ? ProfileEntryStep.GivenName :
            string.IsNullOrWhiteSpace(givenReadingInput.text) ? ProfileEntryStep.GivenReading :
            selectedBirthMonth <= 0 || selectedBirthDay <= 0 ? ProfileEntryStep.Birthday :
            selectedBloodType == LovePlus.Scenario.LovePlusBloodType.Unknown ? ProfileEntryStep.BloodType :
            string.IsNullOrWhiteSpace(selectedBirthplace) ? ProfileEntryStep.Birthplace :
            string.IsNullOrWhiteSpace(handleNameInput.text) ? ProfileEntryStep.HandleName : ProfileEntryStep.Complete;

        private void RefreshProfileConfirmState()
        {
            if (profileConfirmButton == null) return;
            var complete = MissingProfileEntry() == ProfileEntryStep.Complete;
            for (var index = 0; complete && index < 4; index++)
                complete = new System.Globalization.StringInfo(profileFieldTexts[index].text).LengthInTextElements <= 4;
            profileConfirmButton.interactable = complete;
        }

        private static void SetProfileTopRect(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static void StretchProfileRow(RectTransform rect)
        {
            rect.anchorMin = new Vector2(.5f, 0);
            rect.anchorMax = new Vector2(.5f, 1);
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, -2);
        }
    }
}
