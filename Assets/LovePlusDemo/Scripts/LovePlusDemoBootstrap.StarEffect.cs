using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusSkinshipStarPresenter ordinaryStarPresenter;
        private short ordinaryStarX, ordinaryStarY;

        private void ClearOrdinaryStarPointer() => ordinaryStarX = ordinaryStarY = 0;

        private void CaptureOrdinaryStarPointer(Vector2 point)
        {
            var viewport = worldCamera.pixelRect;
            ordinaryStarX = unchecked((short)((point.x - viewport.x) * 240f / viewport.width - 120f));
            ordinaryStarY = unchecked((short)((point.y - viewport.y) * 320f / viewport.height - 160f));
        }

        private void ConfigureOrdinaryStarEffects(LovePlusLoverSkinshipControlOwner control)
        {
            DisposeOrdinaryStarEffects();
            ordinaryStarX = ordinaryStarY = 0; // New scene's cache; real pointer samples replace it.
            var runtime = scenarioDriver.Runtime;
            var root = new GameObject("Original ordinary star effects", typeof(RectTransform), typeof(LovePlusSkinshipStarPresenter));
            var view = root.GetComponent<LovePlusSkinshipStarPresenter>();
            view.Initialize(canvas, () => worldCamera.pixelRect, () => loverRenewalPaused,
                selector => audioPresentation.Play(ScenarioAudioBus.SoundEffect, selector, new[] { 0u, selector }));
            ordinaryStarPresenter = view;
            touchPresentation.PointerAccepted += CaptureOrdinaryStarPointer;
            touchPresentation.PointerAcceptedWithoutModel += ClearOrdinaryStarPointer;
            control.BindStarEffect((context, variant, sound) =>
            {
                if (!ReferenceEquals(context.Runtime, runtime) || !ReferenceEquals(scenarioDriver?.Runtime, runtime) || ordinaryStarPresenter != view)
                    throw new InvalidOperationException("Star effect belongs to an expired scene VM.");
                view.Present(context.GameState, variant, sound, ordinaryStarX, ordinaryStarY);
                return 1;
            });
        }

        private void DisposeOrdinaryStarEffects()
        {
            if (touchPresentation != null) touchPresentation.PointerAccepted -= CaptureOrdinaryStarPointer;
            if (touchPresentation != null) touchPresentation.PointerAcceptedWithoutModel -= ClearOrdinaryStarPointer;
            if (ordinaryStarPresenter != null)
            {
                ordinaryStarPresenter.Release();
                Destroy(ordinaryStarPresenter.gameObject);
            }
            ordinaryStarPresenter = null;
        }
    }
}
