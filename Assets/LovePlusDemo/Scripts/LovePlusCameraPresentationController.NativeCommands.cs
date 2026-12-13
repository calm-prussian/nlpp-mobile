using System;
using System.Diagnostics;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusCameraPresentationController :
        IScenarioCameraNativePresentation, IScenarioCameraDirectPadState, IScenarioCameraShakeSink
    {
        private enum CameraEffect { None, Shake, Pan, Jump }

        private const float PanBackgroundViewportAmplitude = .12f;
        private CameraEffect nativeEffect;
        private OriginalCameraPose nativeEffectBaseline;
        private OriginalCameraPose nativeEffectDelta;
        private long nativeEffectStart;
        private uint nativeEffectDelay;
        private float panBackgroundViewportScale;
        private int nativeShakeTick;
        private LovePlusCameraShakeParameters nativeShake;
        private LovePlusCameraJumpState nativeJump;
        public bool HasNativeJump => nativeEffect == CameraEffect.Jump;
        // 22ea60 initializes CameraManager+46 to 1. No portable D-pad.
        public bool? NativeDirectPadEnabled { get; private set; } = true;
        public void SetNativeDirectPadEnabled(bool enabled) => NativeDirectPadEnabled = enabled;
        public float NativeJumpLookAtOffsetCentimeters => nativeJump?.LookAtOffsetCentimeters ?? 0;
        // Same monotonic clock domain as 70e24c.
        public Func<long> NativeEffectClock { get; set; } = () =>
            (long)(Stopwatch.GetTimestamp() * (1000000000.0 / Stopwatch.Frequency));

        public void SetCameraDirect(uint selector) => SetPhotographyCamera(selector);

        public void ShakeCamera(LovePlusCameraShakeParameters parameters)
        {
            StartNativeEffect(CameraEffect.Shake, parameters.DelayMilliseconds);
            nativeShake = parameters;
            nativeShakeTick = 0;
        }

        public void PanCamera(uint delayMilliseconds) => StartNativeEffect(CameraEffect.Pan, delayMilliseconds & 0xFFFFu);

        public void JumpCamera(LovePlusCameraJumpParameters parameters)
        {
            StartNativeEffect(CameraEffect.Jump, 0);
            nativeJump = new LovePlusCameraJumpState(parameters, nativeEffectStart);
        }

        private void StartNativeEffect(CameraEffect effect, uint delayMilliseconds)
        {
            RequireInitialized();
            if (!hasCurrentPose)
            {
                if (!database.TryGet(0, characterAxis, out var preset))
                    throw new InvalidOperationException("Camera effect requires the original default pose.");
                currentPose = presetPose = OriginalPose(preset);
                hasCurrentPose = true;
            }

            // 162804 retires the preceding effect without restoring its captured
            // pose. The replacement snapshots the actual currently displaced view.
            if (transition != null)
            {
                StopCoroutine(transition);
                transition = null;
                transitionIsScriptTask = false;
            }
            SetViewportEffectOffset(Vector2.zero);
            nativeEffectBaseline = currentPose;
            nativeEffectDelta = new OriginalCameraPose
            {
                PositionCentimeters = presetPose.PositionCentimeters - currentPose.PositionCentimeters,
                LookAtCentimeters = presetPose.LookAtCentimeters - currentPose.LookAtCentimeters +
                    Vector3.right * LovePlusCameraPanCurve.LookAtCentimeters,
                YawTurnUnits = ShortestTurnDelta(currentPose.YawTurnUnits, presetPose.YawTurnUnits),
            };
            if (effect == CameraEffect.Pan)
            {
                // The static background is parented to the camera. Restore
                // its screen-space motion opposite the direction of the turn.
                GetWorldPosePoints(nativeEffectBaseline, out _, out var lookAt);
                var shifted = nativeEffectBaseline;
                shifted.LookAtCentimeters.x += LovePlusCameraPanCurve.LookAtCentimeters;
                GetWorldPosePoints(shifted, out _, out var shiftedLookAt);
                var right = Vector3.Dot(shiftedLookAt - lookAt, worldCamera.transform.right);
                panBackgroundViewportScale = -PanBackgroundViewportAmplitude * Mathf.Sign(right);
            }
            ClearNativeEffect();
            nativeEffect = effect;
            nativeEffectStart = NativeEffectClock();
            nativeEffectDelay = delayMilliseconds;
        }

        private void AdvanceNativeEffect()
        {
            if (nativeEffect == CameraEffect.None || worldCamera == null) return;
            var now = NativeEffectClock();
            var elapsed = now - nativeEffectStart;
            if (nativeEffectDelay != 0)
            {
                if (elapsed >= nativeEffectDelay * 1000000L)
                {
                    nativeEffectDelay = 0;
                    nativeEffectStart = NativeEffectClock();
                }
                return;
            }

            var pose = nativeEffectBaseline;
            bool complete;
            switch (nativeEffect)
            {
                case CameraEffect.Shake:
                    complete = elapsed >= nativeShake.DurationMilliseconds * 1000000L;
                    if (!complete)
                    {
                        nativeShake.Sample(++nativeShakeTick, out var x, out var y);
                        pose.LookAtCentimeters += new Vector3(x, y, 0);
                    }
                    break;
                case CameraEffect.Pan:
                    complete = elapsed >= LovePlusCameraPanCurve.DurationMilliseconds * 1000000L;
                    var amount = LovePlusCameraPanCurve.Sample(elapsed);
                    pose.LookAtCentimeters += nativeEffectDelta.LookAtCentimeters * amount;
                    pose.PositionCentimeters += nativeEffectDelta.PositionCentimeters * amount;
                    pose.YawTurnUnits += (int)(nativeEffectDelta.YawTurnUnits * amount);
                    SetViewportEffectOffset(new Vector2(amount * panBackgroundViewportScale, 0f));
                    break;
                default:
                    complete = nativeJump.Update(NativeEffectClock);
                    pose.LookAtCentimeters.y += nativeJump.LookAtOffsetCentimeters;
                    break;
            }
            currentPose = pose;
            if (complete) ClearNativeEffect();
            RenderPose(currentPose);
        }

        private void ClearNativeEffect()
        {
            nativeEffect = CameraEffect.None;
            nativeJump = null;
        }

        private void OnDisable()
        {
            if (nativeEffect == CameraEffect.None) return;
            if (nativeEffect == CameraEffect.Pan) SetViewportEffectOffset(Vector2.zero);
            currentPose = nativeEffectBaseline;
            ClearNativeEffect();
            if (worldCamera != null && hasCurrentPose) RenderPose(currentPose);
        }
    }
}
