using System;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusTravelOvernightPlayback travelOvernight;

        private Button AddTravelOvernightButton(GameObject page, Transform menu)
        {
            var button = LovePlusIconMenuItem.Create(menu, uiFont, "Travel Sleep", "睡 觉",
                LoadRoomMenuIcon("common_icon_sleep"), new Vector2(0, LoverHomeMainBarTopY), WhileTravelPageCurrent(page, StartTravelOvernight));
            button.UseNativeDisabledTint();
            SetRoomMenuLabel(button, "睡 觉");
            button.IconTransform.localScale = Vector3.one * .85f;
            return button;
        }

        private void StartTravelOvernight()
        {
            var session = loverTravelSession;
            if (travelOvernight != null || loverTravelGalleryPending || session == null) return;
            try
            {
                var clock = LoverLocalNow;
                var days = session.ObserveTravelClock(clock);
                applicationClock.ObserveDailyUpdate(days);
                if (!LovePlusLoverTravelOvernight.CanSleep(session, clock)) { RenderTravelHome(); return; }
                loverTravelRoot.SetActive(false);
                if (loverTravelExit != null) loverTravelExit.SetActive(false);
                backgroundPresentation.SetBackgroundVisible(false);
                var root = CreateRectObject("Travel Overnight Playback", canvas.transform);
                Stretch((RectTransform)root.transform);
                root.transform.SetAsLastSibling();
                var playback = root.AddComponent<LovePlusTravelOvernightPlayback>();
                travelOvernight = playback;
                bool IsCurrent() => ReferenceEquals(session, loverTravelSession) && ReferenceEquals(playback, travelOvernight);
                playback.Play(this, session, () => LoverLocalNow,
                    token => LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, token),
                    scenarioPresentation.VoiceResolver, audioPresentation.Document, gameSettings, dialogueTextResolver,
                    (token, time) => { if (IsCurrent()) session.RecordOvernightScript(token, time); },
                    () =>
                    {
                        if (!IsCurrent()) return;
                        StopTravelOvernight();
                        if (PublishTravelBoundary("travel-overnight")) OpenTravelHome(LoverLocalNow);
                    },
                    error => { if (IsCurrent()) AbortTravel(error); });
            }
            catch (Exception error) { AbortTravel(error.ToString()); }
        }

        private void StopTravelOvernight()
        {
            if (travelOvernight == null) return;
            var previous = travelOvernight;
            travelOvernight = null;
            previous.Stop();
            Destroy(previous.gameObject);
        }
    }

    internal sealed class LovePlusOvernightButtonArt : MonoBehaviour
    {
        private Sprite idle, pressed;

        public void Bind(Button button)
        {
            try
            {
                idle = LovePlusTravelOvernightPlayback.CreateMenuSprite("trip_00_OFF");
                pressed = LovePlusTravelOvernightPlayback.CreateMenuSprite("trip_00_ON");
            }
            catch (System.IO.InvalidDataException)
            {
                return; // The localized label also lets older content report the missing room at entry.
            }
            var art = new GameObject("Original Sleep Artwork", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            art.transform.SetParent(button.transform, false);
            art.rectTransform.sizeDelta = new Vector2(100, 38);
            art.preserveAspect = true;
            art.raycastTarget = false;
            art.sprite = idle;
            button.targetGraphic = art;
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState { pressedSprite = pressed };
            var label = button.GetComponentInChildren<Text>();
            if (label != null) label.enabled = false;
        }

        private void OnDestroy()
        {
            if (idle != null) Destroy(idle);
            if (pressed != null) Destroy(pressed);
        }
    }
}
