using System;
using System.Collections.Generic;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusCameraPresentationController
    {
        public enum FullActivityFramingSource
        {
            LplusActivity,
            LunchBoxPresentation,
            LplusLunchBoxPresentation,
            PresentBoxPresentation
        }

        private enum ActivityFramingMode
        {
            Ordinary,
            FullActivity,
            LplusActivity,
            PresentBox,
            LunchBox,
            LplusLunchBox
        }

        public Func<(Transform Surface, bool SideBook, bool Leaning)> LplusActivityTable { private get; set; }
        public Func<(bool Active, Vector3 Head, Vector3 Chest)> LplusActivityBed { private get; set; }
        private (Transform Surface, bool SideBook, bool Leaning) appliedLplusTable;
        private float lplusLeanWeight;
        private bool appliedLplusBedActive;
        private Vector3 appliedLplusBedFocus;
        private float appliedLplusBedWeight;
        internal bool HasPortraitLplusTable => GetPortraitLplusTable().Surface != null;

        private (bool Active, Vector3 Head, Vector3 Chest) GetPortraitLplusBed()
        {
            if (worldCamera == null || worldCamera.aspect >= 1f ||
                EffectiveActivityFraming != ActivityFramingMode.LplusActivity || photographyCoordinatesActive ||
                CurrentSelector is not (66u or 149u or 233u))
                return default;
            return LplusActivityBed?.Invoke() ?? default;
        }

        private (Transform Surface, bool SideBook, bool Leaning) GetPortraitLplusTable()
        {
            if (worldCamera == null || worldCamera.aspect >= OriginalCharacterScreenAspect ||
                EffectiveActivityFraming != ActivityFramingMode.LplusActivity || photographyCoordinatesActive ||
                CurrentSelector is not (10u or 24u or 95u or 109u or 177u or 191u))
                return default;
            return LplusActivityTable?.Invoke() ?? default;
        }

        private const float LplusShortestTableDepthMeters = 1.154f;

        private void FrameLplusTable(ref Vector3 position, ref Vector3 lookAt, Quaternion rotation,
            ref float fieldOfView)
        {
            var table = GetPortraitLplusTable();
            if (appliedLplusTable.Surface != table.Surface)
                lplusLeanWeight = table.Leaning ? 1f : 0f;
            appliedLplusTable = table;
            if (table.Surface == null) return;
            // The pivot is the middle of the rear edge at the native table height.
            // Match Story Mode Option 1: keep 1.00x FOV for ordinary L+ tables via
            // vertical shift, widening only for SideBook or Leaning poses so the
            // side book and resting head stay inside the portrait frame.
            var forward = rotation * Vector3.forward;
            var up = rotation * Vector3.up;
            var edge = table.Surface.position - position;
            var depth = Vector3.Dot(edge, forward);
            if (depth <= 0.01f) return;
            float aspect = worldCamera.aspect;
            var aperture = Mathf.Lerp(table.SideBook ? 1.16f : 1f,
                table.SideBook ? 1.45f : 1.26f, lplusLeanWeight);
            var halfTan = Mathf.Tan(fieldOfView * .5f * Mathf.Deg2Rad) * aperture;
            if (aperture != 1f)
                fieldOfView = 2f * Mathf.Atan(halfTan) * Mathf.Rad2Deg;
            var viewHeight = 2f * depth * halfTan;
            var side = Mathf.Lerp(table.SideBook ? .18f : 0f, table.SideBook ? -.08f : -.18f, lplusLeanWeight);
            var rearHeight = Mathf.Lerp(table.SideBook ? .24f : SeatedTableMaxRearViewportY, .30f, lplusLeanWeight);
            var shiftUp = Mathf.Max(0f, Vector3.Dot(edge, up) + (.5f - rearHeight) * viewHeight);
            var frontEdge = table.Surface.TransformPoint(new Vector3(0f, 0f, LplusShortestTableDepthMeters));
            var toFront = frontEdge - position;
            var frontDepth = Vector3.Dot(toFront, forward);
            if (frontDepth > 0.01f)
            {
                var targetFrontNormalized = -(1f + 2f * SeatedTableFrontBottomMargin);
                var frontDeficit = Vector3.Dot(toFront, up) - targetFrontNormalized * frontDepth * halfTan;
                if (frontDeficit > shiftUp) shiftUp = frontDeficit;
            }
            var offset = up * shiftUp + rotation * Vector3.right * (side * aspect * viewHeight);
            position += offset;
            lookAt += offset;
            if (viewHeight > 1e-5f && (shiftUp > 0f || side != 0f))
            {
                AppliedSeatedTableViewportShift = new Vector2(side, shiftUp / viewHeight);
            }
        }

        /// <summary>
        /// In original 3DS vertical book mode (0x164488), cam_*_love_plus_sit_on_bed
        /// (66/149/233) spans two side-by-side screens: right screen frames X=0 while
        /// sitting, and left screen frames X=+38..+65cm when lying/rolling sideways
        /// on the bed (motions 962..968). On a single portrait viewport, smoothly pan
        /// and widen toward the upper body whenever her head moves off-center onto the
        /// bed, while remaining a strict no-op (weight 0) when sitting upright at X≈0.
        /// </summary>
        private void FrameLplusBed(ref Vector3 position, ref Vector3 lookAt, Quaternion rotation,
            ref float fieldOfView)
        {
            var bed = GetPortraitLplusBed();
            if (!bed.Active)
            {
                appliedLplusBedActive = false;
                appliedLplusBedWeight = 0f;
                return;
            }

            var scale = originalCharacterRoot != null
                ? Mathf.Max(0.01f, Mathf.Abs(originalCharacterRoot.lossyScale.x))
                : 1f;
            var forward = rotation * Vector3.forward;
            var right = rotation * Vector3.right;
            var up = rotation * Vector3.up;
            var headRel = bed.Head - position;
            var depth = Vector3.Dot(headRel, forward);
            if (depth <= 0.01f * scale)
            {
                appliedLplusBedActive = false;
                appliedLplusBedWeight = 0f;
                return;
            }

            var lateral = Mathf.Abs(Vector3.Dot(headRel, right)) / scale;
            var weight = Mathf.Clamp01((lateral - 0.12f) / 0.24f);
            var focus = Vector3.Lerp(bed.Chest, bed.Head, 0.58f);
            appliedLplusBedActive = true;
            appliedLplusBedWeight = weight;
            appliedLplusBedFocus = focus;
            if (weight <= 1e-4f) return;

            var aperture = Mathf.Lerp(1f, 1.38f, weight);
            var halfTan = Mathf.Tan(fieldOfView * .5f * Mathf.Deg2Rad) * aperture;
            fieldOfView = 2f * Mathf.Atan(halfTan) * Mathf.Rad2Deg;

            // Place the upper-body focus near horizontal center and slightly above
            // vertical center (v ≈ 0.52) so head/face/shoulders/arms stay framed cleanly
            // above the bottom floating speech bubbles and below the top clock bar.
            var focusRel = focus - position;
            var focusDepth = Mathf.Max(0.25f * scale, Vector3.Dot(focusRel, forward));
            var viewHeight = 2f * focusDepth * halfTan;
            var desiredUp = 0.02f * viewHeight;
            var shiftRight = Vector3.Dot(focusRel, right) * weight;
            var shiftUp = (Vector3.Dot(focusRel, up) - desiredUp) * weight;
            var offset = right * shiftRight + up * shiftUp;
            position += offset;
            lookAt += offset;
        }

        private readonly HashSet<FullActivityFramingLease> activityFramingLeases =
            new HashSet<FullActivityFramingLease>();

        private bool EffectiveFullActivityFraming => EffectiveActivityFraming != ActivityFramingMode.Ordinary;

        private ActivityFramingMode EffectiveActivityFraming
        {
            get
            {
                if (fullActivityFraming) return ActivityFramingMode.FullActivity;
                var lplus = false;
                var lplusMeal = false;
                var lunchBox = false;
                var presentBox = false;
                foreach (var lease in activityFramingLeases)
                {
                    if (lease.Source == FullActivityFramingSource.LplusActivity) lplus = true;
                    else if (lease.Source == FullActivityFramingSource.LplusLunchBoxPresentation) lplusMeal = true;
                    else if (lease.Source == FullActivityFramingSource.PresentBoxPresentation) presentBox = true;
                    else lunchBox = true;
                }
                if (lplus) return lplusMeal && !photographyCoordinatesActive
                    ? ActivityFramingMode.LplusLunchBox : ActivityFramingMode.LplusActivity;
                if (presentBox && !photographyCoordinatesActive) return ActivityFramingMode.PresentBox;
                return lunchBox && !photographyCoordinatesActive
                    ? ActivityFramingMode.LunchBox : ActivityFramingMode.Ordinary;
            }
        }

        /// <summary>
        /// Retains an explicit activity composition without changing the native
        /// camera preset or model transforms. Handheld presentations yield to
        /// the photography coordinate scope, including its unframed kind8 path.
        /// </summary>
        public IDisposable AcquireFullActivityFraming(FullActivityFramingSource source)
        {
            if (source != FullActivityFramingSource.LplusActivity &&
                source != FullActivityFramingSource.LunchBoxPresentation &&
                source != FullActivityFramingSource.LplusLunchBoxPresentation &&
                source != FullActivityFramingSource.PresentBoxPresentation)
                throw new ArgumentOutOfRangeException(nameof(source));
            RequireInitialized();
            var previous = EffectiveActivityFraming;
            var lease = new FullActivityFramingLease(this, source);
            activityFramingLeases.Add(lease);
            try
            {
                if (previous != EffectiveActivityFraming) RefreshViewport();
            }
            catch
            {
                activityFramingLeases.Remove(lease);
                throw;
            }
            return lease;
        }

        private void ReleaseFullActivityFraming(FullActivityFramingLease lease)
        {
            var previous = EffectiveActivityFraming;
            if (!activityFramingLeases.Remove(lease)) return;
            if (previous != EffectiveActivityFraming) RefreshViewport();
        }

        private sealed class FullActivityFramingLease : IDisposable
        {
            private LovePlusCameraPresentationController owner;
            public FullActivityFramingSource Source { get; }

            public FullActivityFramingLease(LovePlusCameraPresentationController owner,
                FullActivityFramingSource source)
            {
                this.owner = owner;
                Source = source;
            }

            public void Dispose()
            {
                var previous = owner;
                owner = null;
                if (previous != null) previous.ReleaseFullActivityFraming(this);
            }
        }
    }
}
