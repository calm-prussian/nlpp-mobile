using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusSaveDocument cameraEquipmentBaseline;
        private ScenarioGameState cameraEquipmentState;
        private LovePlusCameraLoadout cameraEquipment;
        private int[] cameraEquipmentIndices;
        private LovePlusCameraEquipmentUi cameraEquipmentUi;

        private void ShowCameraEquipment()
        {
            StopLoverInventoryUi();
            try
            {
                CaptureCameraEquipmentBaseline();
                cameraEquipmentState = ScenarioGameState.FromSnapshot(cameraEquipmentBaseline.scenario_state);
                RefreshCameraEquipmentLoadout();
                ShowCameraEquipmentPage();
                if (persistentSession.ScenarioState.ReadBitFlag(0x0400069a) != 0)
                {
                    persistentSession.ScenarioState.WriteBitFlag(0x0400069a, 0);
                    TryPersistBrowsingMutation("camera-equipment-viewed");
                    CaptureCameraEquipmentBaseline();
                }
            }
            catch (Exception error)
            {
                loverInventoryRoot = CreateLoverRoomPage("Camera Equipment", "我的相机");
                AddText("Error", loverInventoryRoot.transform, error.Message, 12, Ink,
                    Vector2.zero, new Vector2(220, 100), TextAnchor.MiddleCenter);
                AddInventoryBackButton(playNativeSound: false);
            }
        }

        private void CaptureCameraEquipmentBaseline()
        {
            cameraEquipmentBaseline = LovePlusSaveCodec.Capture(persistentSession.Progression, persistentSession.ScenarioState,
                persistentSession.Revision, storyMode: persistentSession.StoryMode);
        }

        private void RefreshCameraEquipmentLoadout()
        {
            cameraEquipment = new LovePlusCameraWork(cameraEquipmentState).BuildLoadout(new LovePlusLoverSharedStock(cameraEquipmentState,
                persistentSession.Progression.LoverMode.Inventory));
            cameraEquipmentIndices = (int[])cameraEquipment.SelectedIndices.Clone();
        }

        private void ShowCameraEquipmentPage()
        {
            StopLoverInventoryUi();
            loverInventoryRoot = CreateLoverRoomPage("Camera Equipment", "我的相机");
            loverInventoryText ??= LovePlusFriendMailTextCatalog.LoadFromResources();
            var names = new string[5];
            var configurable = new bool[5];
            for (var slot = 0; slot < names.Length; slot++)
            {
                var index = cameraEquipmentIndices[slot];
                names[slot] = index < 0 ? "未装备" : loverInventoryText.Resolve(0x0402, cameraEquipment.Choices[slot][index]);
                configurable[slot] = slot != 3 && cameraEquipment.Choices[slot].Length > 0;
            }
            cameraEquipmentUi = loverInventoryRoot.AddComponent<LovePlusCameraEquipmentUi>();
            cameraEquipmentUi.Build(uiFont, names, configurable, cameraEquipment.Statistics,
                cameraEquipment.BodyKind, cameraEquipment.EffectKind, ShowCameraEquipmentChoices, LeaveCameraEquipment,
                PlayUiSoundEffect, BindRoomSubmenuPressSound);
        }

        private void LeaveCameraEquipment()
        {
            // Explicit choices already save when selected. Only a pending automatic card change
            // can need a save on exit, and it may only be published at a safe Home boundary.
            var live = new LovePlusCameraWork(persistentSession.ScenarioState);
            var staged = new LovePlusCameraWork(cameraEquipmentState);
            var canSave = persistentSession.CanSave && !persistentSession.HasScheduledEventCheckpoint &&
                persistentSession.StoryMode.Phase == LovePlusStoryModePhase.LoverHome &&
                cameraEquipmentBaseline.revision == persistentSession.Revision;
            if (canSave && staged.SelectedMemoryCard != live.SelectedMemoryCard && !TryCommitCameraEquipment()) return;

            StopLoverInventoryUi();
            OpenLoverTodo();
        }

        private bool TryCommitCameraEquipment()
        {
            try
            {
                var selected = new int[5];
                for (var slot = 0; slot < 5; slot++) selected[slot] = cameraEquipmentIndices[slot] < 0 ? -1 :
                    cameraEquipment.Choices[slot][cameraEquipmentIndices[slot]];
                persistentSession.ApplyCameraEquipment(selected, cameraEquipmentBaseline);
                CaptureCameraEquipmentBaseline();
                return true;
            }
            catch (Exception error)
            {
                cameraEquipmentUi.SetStatus("未能确认相机配件：" + error.Message);
                return false;
            }
        }

        private void ShowCameraEquipmentChoices(int slot)
        {
            if (slot == 3 || cameraEquipment.Choices[slot].Length == 0) return;
            var choices = cameraEquipment.Choices[slot];
            var labels = Array.ConvertAll(choices, item => loverInventoryText.Resolve(0x0402, item));
            cameraEquipmentUi.ShowChoices(slot, labels, cameraEquipmentIndices[slot], index =>
            {
                var scrollPosition = cameraEquipmentUi.ScrollPosition;
                var previous = cameraEquipmentState.CaptureSnapshot();
                new LovePlusCameraWork(cameraEquipmentState).ApplyOriginalSelection(slot, choices[index]);
                RefreshCameraEquipmentLoadout();
                if (!TryCommitCameraEquipment())
                {
                    cameraEquipmentState.RestoreSnapshot(previous);
                    RefreshCameraEquipmentLoadout();
                    cameraEquipmentUi.CloseDialog();
                    return;
                }
                ShowCameraEquipmentPage();
                cameraEquipmentUi.ScrollPosition = scrollPosition;
            });
        }

    }
}
