using System;
using System.Threading.Tasks;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLplusTableTask lplusTableTask;
        private LovePlusLplusStandaloneTable standaloneLplusTable;
        private LovePlusLplusSceneObjectPresenter standaloneLplusTablePresenter;
        private Func<uint> standaloneLplusTableGirl;
        private GameObject lplusBedActor;
        private Transform lplusBedHeadBone;
        private Transform lplusBedChestBone;

        private (bool Active, Vector3 Head, Vector3 Chest) LplusActivityBed()
        {
            if (!LplusOwnsChrome || lplusPendingScript != null || lplusHomeSession?.Current.Mode != 0 ||
                scenarioFashionSession?.HasVisiblePublishedAppearance != true)
                return default;
            var actor = scenarioFashionSession.ActiveVisual;
            if (actor == null) return default;
            if (lplusBedActor != actor)
            {
                lplusBedActor = actor;
                lplusBedHeadBone = null;
                lplusBedChestBone = null;
                var bones = actor.GetComponent<LovePlusModelIdentity>()?.BoneTransforms();
                if (bones != null)
                {
                    bones.TryGetValue(33, out lplusBedHeadBone);
                    bones.TryGetValue(21, out lplusBedChestBone);
                }
            }
            if (lplusBedHeadBone == null || lplusBedChestBone == null)
                return default;
            return (true, lplusBedHeadBone.position, lplusBedChestBone.position);
        }

        private (Transform Surface, bool SideBook, bool Leaning) LplusActivityTable()
        {
            if (!LplusOwnsChrome || lplusPendingScript != null || lplusSceneObjects?.VisibleObject == null ||
                !lplusSceneObjects.VisibleObject.activeInHierarchy || lplusHomeSession.Current.Mode != 0)
                return default;

            var resource = lplusSceneObjects.CurrentResource;
            if (resource is not (0x09da0009u or 0x09da000au or 0x09da0014u or 0x09da0018u))
                return default;
            var lean = scenarioFashionSession?.CurrentMotionSelector is 953u or 954u &&
                scenarioFashionSession.IsCurrentMotionResource((short)scenarioFashionSession.CurrentMotionSelector);
            return (lplusSceneObjects.VisibleObject.transform, resource == 0x09da0009u, lean);
        }

        private LovePlusLplusTableTask EnsureLplusTableTask()
        {
            if (lplusTableTask != null) return lplusTableTask;
            var session = lplusHomeSession ?? throw new InvalidOperationException("L+ table task has retired.");
            var presenter = lplusSceneObjects ?? throw new InvalidOperationException("L+ table presentation has not initialized.");
            var gate = cameraPresentation?.CaptureNativeTableClipGate();
            LovePlusLplusTableTask created = null;
            created = new LovePlusLplusTableTask(resource =>
            {
                if (!ReferenceEquals(lplusHomeSession, session) || !ReferenceEquals(lplusTableTask, created))
                    throw new InvalidOperationException("L+ table belongs to a retired task.");
                return presenter.PrepareResourceAsync(session.Current.Girl, resource);
            }, () =>
            {
                if (!ReferenceEquals(lplusSceneObjects, presenter) || ReferenceEquals(lplusTableTask, created)) presenter.Clear();
            }, enabled =>
            {
                //An old wrapper's delayed cleanup must not write through a
                //new task's already-published actual camera binding.
                if (ReferenceEquals(lplusTableTask, created) && ReferenceEquals(lplusHomeSession, session)) gate?.Invoke(enabled);
            });
            return lplusTableTask = created;
        }

        private LovePlusLplusStandaloneTable EnsureStandaloneLplusTable()
        {
            if (standaloneLplusTable != null) return standaloneLplusTable;
            LovePlusLplusStandaloneTable owner = null;
            owner = new LovePlusLplusStandaloneTable(() =>
            {
                var gate = cameraPresentation?.CaptureNativeTableClipGate();
                LovePlusLplusSceneObjectPresenter presenter = null;
                LovePlusLplusTableTask created = null;
                created = new LovePlusLplusTableTask(resource =>
                {
                    var girl = (standaloneLplusTableGirl ?? throw new NotSupportedException("The global table character is unknown."))();
                    if (girl >= 3) throw new NotSupportedException("The global table's actual character position has not been observed.");
                    presenter ??= new LovePlusLplusSceneObjectPresenter(originalCharacterCoordinateRoot,
                        startupContentScan?.Status == TaskStatus.RanToCompletion ? startupContentScan.Result : null, importBudget,
                        scenarioFashionSession.RegisterCharacterSceneSurface);
                    standaloneLplusTablePresenter = presenter;
                    return presenter.PrepareResourceAsync((int)girl, resource);
                }, () => presenter?.Clear(), enabled =>
                {
                    if (ReferenceEquals(standaloneLplusTable, owner) && ReferenceEquals(owner.Current, created)) gate?.Invoke(enabled);
                });
                return created;
            });
            return standaloneLplusTable = owner;
        }

        private Task PrepareLplusActivitySceneObjectAsync(int girl, sbyte activity)
        {
            if (lplusHomeSession?.Current.Girl != girl) throw new InvalidOperationException("L+ activity table belongs to another task.");
            var task = EnsureLplusTableTask(); task.ReplaceActivity(activity);
            return task.Loading ?? Task.CompletedTask;
        }

        private void ClearLplusCameraTableGate()
        { var gate = cameraPresentation?.CaptureNativeTableClipGate(); gate?.Invoke(false); }

        private void ConfigureLplusTableOwners(ScenarioRuntime runtime, LovePlusLoverModeState lover, Action validate)
        {
            var session = lplusHomeSession;
            var active = activePlayMode == DemoPlayMode.LplusHome && session != null;
            if (!active) standaloneLplusTableGirl = () => ResolveScriptDisplayedGirl(scenarioDriver.Runtime, lover);
            LovePlusLplusTableCommands.Bind(runtime, new LovePlusLplusTableCommands.Inputs
            {
                LplusPresent = active,
                Lplus = active ? EnsureLplusTableTask() : null,
                Standalone = active ? null : EnsureStandaloneLplusTable(),
                Validate = () =>
                {
                    validate?.Invoke();
                    if (active && !ReferenceEquals(lplusHomeSession, session))
                        throw new InvalidOperationException("L+ table belongs to a retired task.");
                }
            });
        }

        private void DisposeStandaloneLplusTable()
        {
            standaloneLplusTable?.Dispose(); standaloneLplusTable = null;
            standaloneLplusTablePresenter?.Dispose(); standaloneLplusTablePresenter = null;
            standaloneLplusTableGirl = null;
        }
    }
}
