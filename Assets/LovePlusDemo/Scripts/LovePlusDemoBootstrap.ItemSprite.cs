using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusItemSpritePresenter itemSpritePresenter;
        private ScenarioRuntime itemSpriteRuntime;
        private object itemSpriteHomeOwner;
        private bool itemSpriteReplay;

        private void ConfigureScenarioItemSprite(NativeCommandRegistry commands, byte replay) =>
            ConfigureScenarioItemSpriteOutput(commands, replay);
        private void BindScenarioItemSpriteOutput(byte replay) => ConfigureScenarioItemSpriteOutput(null, replay);

        private void ConfigureScenarioItemSpriteOutput(NativeCommandRegistry commands, byte replay)
        {
            var vm = scenarioDriver.Runtime;
            var home = capsulePlayback != null ? (object)capsulePlayback : eventGalleryReplay ? eventGalleryContext :
                activePlayMode == DemoPlayMode.LoverTravel ? (object)loverTravelSession :
                activePlayMode == DemoPlayMode.LoverArchiveReplay ? (object)loverArchiveDate ?? loverArchiveEvent : persistentSession.Progression;
            if (itemSpritePresenter == null || itemSpritePresenter.IsRetired || itemSpriteReplay != (replay != 0) || !ReferenceEquals(itemSpriteHomeOwner, home))
            {
                RetireScenarioItemSprite();
                itemSpritePresenter = gameObject.AddComponent<LovePlusItemSpritePresenter>();
                itemSpritePresenter.Initialize(safeAreaRoot, uiFont);
            }
            itemSpriteHomeOwner = home; itemSpriteRuntime = vm; itemSpriteReplay = replay != 0;
            var owner = itemSpritePresenter;
            owner.BindRuntime(vm, (runtime, error) =>
            {
                if (ReferenceEquals(owner, itemSpritePresenter) && ReferenceEquals(runtime, itemSpriteRuntime) &&
                    ReferenceEquals(runtime, scenarioDriver?.Runtime)) runtime.ReportExternalFailure(error);
            });
            if (commands != null && replay == 0 && loverItemSession == null && LovePlusLoverItemSession.BoundInventory(vm) == null &&
                activePlayMode != DemoPlayMode.LoverTravel)
                foreach (var id in new uint[] { 351, 352 }) commands.Register(id, _ =>
                    throw new NotSupportedException("The live gift inventory owner is unavailable."), replace: true);
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            Func<byte, short, LovePlusItemSpriteProcess.Request> resolve = (category, item) =>
            {
                if (item < 0) throw new NotSupportedException("Original negative item metadata is unavailable: " + item);
                var entry = LovePlusInventoryPresentationCatalog.Resolve(category, item);
                return new LovePlusItemSpriteProcess.Request(category, item, entry.IconSelector,
                    text.Resolve((ushort)entry.NameTable, entry.NameEntry), null);
            };
            Action<ScenarioRuntime> validate = runtime =>
            {
                if (!ReferenceEquals(owner, itemSpritePresenter) || !ReferenceEquals(vm, itemSpriteRuntime) ||
                    !ReferenceEquals(runtime, vm) || !ReferenceEquals(vm, scenarioDriver?.Runtime) ||
                    vm.Status == ScenarioRuntimeStatus.Completed || vm.Status == ScenarioRuntimeStatus.Faulted)
                    throw new ObjectDisposedException("ItemSpriteProcess command owner");
            };
            if (commands == null) LovePlusItemSpriteCommands.BindOutput(vm, owner.Process, resolve, validate);
            else LovePlusItemSpriteCommands.Configure(commands, vm, owner.Process, resolve, replay, validate);
        }

        private void StopScenarioItemSprite(bool preserveScheduledExecution)
        {
            //Native root END does not destroy the Home manager's C0. Let its
            //actual349/timeout continue to idle while Home is visible.
            if (itemSpritePresenter == null) return;
            if (itemSpriteRuntime?.Status != ScenarioRuntimeStatus.Completed ||
                itemSpriteReplay && !(activePlayMode == DemoPlayMode.LoverArchiveReplay && loverArchiveDate != null))
                RetireScenarioItemSprite();
            else itemSpritePresenter.SetSurfaceVisible(false);
        }

        private void RetireScenarioItemSprite()
        {
            if (itemSpriteRuntime != null && ReferenceEquals(itemSpriteRuntime.ItemSpriteProcess, itemSpritePresenter?.Process))
                itemSpriteRuntime.ItemSpriteProcess = null;
            itemSpritePresenter?.Retire();
            if (itemSpritePresenter != null) Destroy(itemSpritePresenter);
            itemSpritePresenter = null; itemSpriteRuntime = null; itemSpriteHomeOwner = null; itemSpriteReplay = false;
        }
    }
}
