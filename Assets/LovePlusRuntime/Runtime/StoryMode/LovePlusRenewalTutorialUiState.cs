using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Transient Renewal +288 tutorial graphics. Native 1168 changes visibility
    /// only after resource construction; it neither waits nor persists a request.
    /// </summary>
    public sealed class LovePlusRenewalTutorialUiState : IDisposable
    {
        private readonly bool[] visible = new bool[3];
        private readonly float[] x = new float[3];
        private readonly float[] y = new float[3];
        private static readonly float[] BaseX = { 108f, 108f, 84f };
        private static readonly float[] BaseY = { 72f, 56f, -56f };

        public bool IsReady { get; private set; }
        public bool IsDisposed { get; private set; }
        public float Phase { get; private set; }
        public event Action<int, bool> VisibilityChanged;

        // 5753f0: the caller invokes this only when resource 169f0000 is ready.
        public void MarkReady()
        {
            if (IsDisposed || IsReady) return;
            IsReady = true;
            Phase = 0;
            for (var group = 0; group < 3; group++)
            {
                visible[group] = false;
                x[group] = BaseX[group] + 4f * LovePlusLoverBiorhythm.CosRadians(0);
                y[group] = BaseY[group] + 4f * LovePlusLoverBiorhythm.SinRadians(0);
            }
        }

        // 5752e0: both axes use cosine, including hidden graphics. One call is
        // one original owner update, independent of rendering frame duration.
        public void Step()
        {
            if (!IsReady || IsDisposed) return;
            var offset = (float)(4f * LovePlusLoverBiorhythm.CosRadians(Phase));
            for (var group = 0; group < 3; group++)
            {
                x[group] = group == 2 ? (float)(BaseX[group] - offset) : (float)(BaseX[group] + offset);
                y[group] = (float)(BaseY[group] + offset);
            }
            Phase = (float)(Phase + 0.7f);
        }

        public (float X, float Y) GetPosition(int group)
        {
            RequireGroup(group);
            return (x[group], y[group]);
        }

        public float GetAngleRadians(int group)
        {
            RequireGroup(group);
            return group == 2 ? -2.3561945f : -0.7853982f;
        }

        public int GetScreen(int group)
        {
            RequireGroup(group);
            return group == 2 ? 0 : 1;
        }

        public bool IsVisible(int group)
        {
            RequireGroup(group);
            return !IsDisposed && visible[group];
        }

        public void SetVisible(int group, bool value)
        {
            // Unconstructed original graphics pointers are all null. Do not
            // queue requests to replay after asynchronous resource readiness.
            if (!IsReady || IsDisposed) return;
            RequireGroup(group);
            visible[group] = value;
            VisibilityChanged?.Invoke(group, value);
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            IsReady = false;
            Array.Clear(visible, 0, visible.Length);
            VisibilityChanged = null;
        }

        private static void RequireGroup(int group)
        {
            // Original p091 uses 0..2. Native code has unchecked pointer
            // arithmetic for other values; never normalize those to a valid UI.
            if (group < 0 || group >= 3) throw new ArgumentOutOfRangeException(nameof(group));
        }

        // 402d28 -> 57a6c8. The host represents scene+110/+7c. A present
        // ScriptProcess +110 can exist independently of that Renewal child.
        public static uint ExecuteVisibility(IReadOnlyList<uint> arguments,
            bool hasInteractionManager, LovePlusRenewalTutorialUiState owner)
        {
            if (arguments == null) throw new ArgumentNullException(nameof(arguments));
            if (arguments.Count < 2 || !hasInteractionManager) return (uint)arguments.Count;
            owner?.SetVisible(unchecked((int)arguments[arguments.Count - 1]), arguments[arguments.Count - 2] != 0);
            return 0;
        }
    }
}
