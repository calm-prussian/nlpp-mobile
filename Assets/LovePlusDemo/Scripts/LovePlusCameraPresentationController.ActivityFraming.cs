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

        public Func<Vector3?> LplusBedHead { private get; set; }
        private Vector3 bedShift;

        private bool BedCameraActive => EffectiveActivityFraming == ActivityFramingMode.LplusActivity &&
            !photographyCoordinatesActive && !IsTransitioning && worldCamera.aspect < 1f &&
            CurrentSelector is 66u or 149u;

        // Evaluate against the published frame, including the last shift. Keep a
        // broad dead zone so breathing and small head movements do not pan the room.
        private bool UpdateBedShift()
        {
            var head = BedCameraActive ? LplusBedHead?.Invoke() : null;
            if (!head.HasValue)
            {
                if (bedShift == Vector3.zero) return false;
                bedShift = Vector3.zero;
                return true;
            }
            var point = worldCamera.WorldToViewportPoint(head.Value);
            if (point.z <= worldCamera.nearClipPlane ||
                (point.x >= .23f && point.x <= .77f && point.y >= .42f && point.y <= .82f))
                return false;

            var height = 2f * point.z * Mathf.Tan(worldCamera.fieldOfView * Mathf.Deg2Rad * .5f);
            var camera = worldCamera.transform;
            bedShift += height * ((point.x - .5f) * worldCamera.aspect * camera.right +
                (point.y - .62f) * camera.up);
            return true;
        }

        public Func<(Transform Surface, bool SideBook, bool Leaning)> LplusActivityTable { private get; set; }
        private (Transform Surface, bool SideBook, bool Leaning) appliedLplusTable;
        private float lplusLeanWeight;
        internal bool HasPortraitLplusTable => GetPortraitLplusTable().Surface != null;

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
