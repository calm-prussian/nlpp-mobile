using System;

namespace LovePlus.Scenario
{
    /// <summary>Native570330 controller snapshots. Short mode is independent of
    /// tutorial+27c and does not itself request a kiss or produce an input.</summary>
    public sealed class LovePlusRenewalShortKissState
    {
        public bool Enabled { get; private set; }
        public byte SceneKind { get; private set; }
        public int CameraGirl { get; private set; } = -1;
        public int Background { get; private set; } = -1;
        public int SavedHearts { get; private set; }
        public float SavedGauge { get; private set; }

        public bool Configure(bool enabled, byte sceneKind, int cameraGirl, int resolvedBackground,
            ref int hearts, ref float gauge)
        {
            var restoreModel = !enabled && Enabled && SceneKind == 3;
            if (enabled)
            {
                // Repeated enables intentionally replace the backup, as570330.
                SavedHearts = hearts;
                SavedGauge = gauge;
                hearts = 1;
                SceneKind = sceneKind;
                CameraGirl = cameraGirl;
                Background = LovePlusNativeResolvedBackground.Normalize(resolvedBackground);
            }
            else
            {
                SceneKind = 0;
                CameraGirl = -1;
                Restore(ref hearts, ref gauge);
            }
            Enabled = enabled;
            return restoreModel;
        }

        public void Restore(ref int hearts, ref float gauge)
        {
            hearts = SavedHearts;
            gauge = SavedGauge;
        }
    }
}
