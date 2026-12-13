using System;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusSkipPlanState skipScheduleDraft;
        private string skipScheduleBaseline;
        private readonly LovePlusScheduleCarousel[] skipCarousels = new LovePlusScheduleCarousel[4];
        private readonly LovePlusStoryScheduleIconPlayer[,] skipScheduleIcons = new LovePlusStoryScheduleIconPlayer[4,5];
        private ScheduleAbilityPanel skipScheduleAbilities;
        private Text skipScheduleStatus;

        private void ShowSkipSchedule()
        {
            StopLoverScheduleUi();
            skipScheduleDraft = LovePlusSkipPlanState.Restore(skipSession.Plan.Capture());
            skipScheduleBaseline = Newtonsoft.Json.JsonConvert.SerializeObject(skipSession.Plan.Capture());
            RenderSkipSchedule();
            if (!skipSession.Plan.IsDayComplete)
                normalResultPresenter.PrepareSdModel(skipSession.Progression.LoverMode.GirlId, skipSession.ActionClock.Month);
        }

        private bool SkipRowLocked(int slot) => slot < skipSession.Plan.CurrentSlot || skipSession.IsDateSlotLocked(slot);
        private byte[] SkipCandidates(int slot) => SkipRowLocked(slot)
            ? new[] { skipSession.IsDateSlotLocked(slot) ? (byte)24 : skipScheduleDraft.Action(slot).Category }
            : LovePlusSkipPlanState.Categories(skipScheduleDraft.Weekday, slot).ToArray();

        private void RenderSkipSchedule()
        {
            EnsureLoverRoomShell("日程"); HideLoverHome();
            if (loverScheduleRoot == null)
            {
                loverScheduleRoot = CreateLoverRoomPage("Skip Schedule", "日程");
                var page = loverScheduleRoot.transform;
                var owner = skipSession;
                var panel = loverScheduleRoot;
                bool Current() => ReferenceEquals(owner, skipSession) && ReferenceEquals(panel, loverScheduleRoot) &&
                    panel.activeInHierarchy && skipScheduleDraft != null;
                skipScheduleAbilities = new ScheduleAbilityPanel(this, page, LoverScheduleAbilityTop, loverRoomBackdrop);
                var rows = new RectTransform[4];
                for (var slot = 0; slot < 4; slot++)
                {
                    var index = slot;
                    rows[slot] = (RectTransform)CreateRectObject("Skip Plan Action " + slot, page).transform;
                    SetRect(rows[slot], Vector2.zero, new Vector2(ScheduleRowWidth, ScheduleRowHeight));
                    CreateScheduleTimePlate(rows[slot], slot);
                    var carousel = rows[slot].gameObject.AddComponent<LovePlusScheduleCarousel>(); skipCarousels[slot] = carousel;
                    foreach (var visual in new[] {0,4,1,3,2})
                    {
                        var icon = CreateStorySlotIcon("Candidate " + visual, rows[slot],
                            new Vector2(new[] {-46f,-29f,0,29f,46f}[visual],0), new[] {28f,36f,52f,36f,28f}[visual],
                            visual == 2 ? Color.white : new Color(.65f,.7f,.7f), visual == 0 || visual == 4);
                        skipScheduleIcons[slot,visual] = icon;
                        carousel.Register(visual, (RectTransform)icon.transform, icon.GetComponent<CanvasGroup>());
                    }
                    if (!SkipRowLocked(slot))
                    {
                        CreateStorySlotArrow(rows[slot], true, new Vector2(-88,0), () => { if(Current()) CycleSkipAction(index,-1); });
                        CreateStorySlotArrow(rows[slot], false, new Vector2(88,0), () => { if(Current()) CycleSkipAction(index,1); });
                        AddTransparentButton("Choose destination",rows[slot],Vector2.zero,new Vector2(80,ScheduleRowHeight))
                            .onClick.AddListener(() => { if (Current() && skipScheduleDraft.Action(index).Category == 2)
                            {
                                PlayUiSoundEffect(0x0100031au);
                                RenderSkipOutingMap(index);
                            } });
                    }
                }
                var preview = (RectTransform)CreateRectObject("Skip Plan Status", page).transform;
                SetRect(preview, Vector2.zero, new Vector2(ScheduleRowWidth,LoverSchedulePreviewHeight));
                skipScheduleStatus = AddText("Status",preview,"",10,Ink,Vector2.zero,new Vector2(220,30),TextAnchor.MiddleCenter);
                loverScheduleRoot.AddComponent<LoverScheduleLayout>().Initialize(rows,preview);
                CreateScheduleFooterButton(page, "Cancel", false, () =>
                {
                    if (!Current()) return;
                    PlayUiSoundEffect(0x0100031bu);
                    StopLoverScheduleUi();
                    skipScheduleDraft = null;
                    RenderSkipDay();
                });
                loverPlanConfirm = CreateScheduleFooterButton(page,"Confirm",true,() =>
                {
                    if(!Current())return;
                    if(skipScheduleBaseline != Newtonsoft.Json.JsonConvert.SerializeObject(owner.Plan.Capture()))
                        throw new InvalidOperationException("Skip plan changed during selection.");
                    PlayUiSoundEffect(0x0100031au);
                    owner.Plan.RestoreFrom(skipScheduleDraft.Capture()); skipScheduleDraft=null;
                    StartLoverScheduleTransition(() =>
                    {
                        if (!ReferenceEquals(owner, skipSession) || panel != loverScheduleRoot) return;
                        StopLoverScheduleUi();
                        RenderSkipDay();
                        StartSkipPlan();
                    }, LovePlusScreenTransition.TransitionColor.White);
                });
            }
            loverScheduleRoot.SetActive(true);
            var valid=true;
            var previewState = ScenarioGameState.FromSnapshot(skipSession.State.CaptureSnapshot());
            for(var slot=0;slot<4;slot++)
            {
                var candidates=SkipCandidates(slot); var action=skipScheduleDraft.Action(slot);
                var center=Array.IndexOf(candidates,action.Category); if(center<0)center=0;
                var indices=LovePlusScheduleCarousel.ResolveCandidateIndices(candidates.Length,center);
                skipCarousels[slot].SetVisibleSlots(indices, preserveTransition: true);
                for(var v=0;v<5;v++)if(indices[v]>=0)
                    skipScheduleIcons[slot,v].Show(new LovePlusScheduleCandidate(LovePlusScheduleCandidateSource.Normal,
                        new LovePlusScheduleAction(candidates[indices[v]])),v==2,action.Category==2&&LovePlusSkipOutingMap.Spot(action)>=0);
                if(!SkipRowLocked(slot))
                {
                    if(action.Category==2&&LovePlusSkipOutingMap.Spot(action)<0)valid=false;
                    else LovePlusSkipActionResolver.ApplyAbilities(action,2,previewState);
                }
            }
            var original = new LovePlusPlayerAbilityState(skipSession.State).Snapshot();
            var predicted = new LovePlusPlayerAbilityState(previewState).Snapshot();
            skipScheduleAbilities.Show(original, Enumerable.Range(0,4).Select(i=>predicted[i]-original[i]).ToArray());
            loverPlanConfirm.interactable=valid;
            skipScheduleStatus.text=valid?"":"请选择外出地点。";
            loverScheduleRoot.transform.SetAsLastSibling();
        }

        private void CycleSkipAction(int slot,int direction)
        {
            if(SkipRowLocked(slot))return;
            var candidates=SkipCandidates(slot);
            var index=Array.IndexOf(candidates,skipScheduleDraft.Action(slot).Category);
            var next = (index + direction + candidates.Length) % candidates.Length;
            PlayUiSoundEffect(0x01000328u);
            skipScheduleDraft.Select(slot, candidates[next]);
            RenderSkipSchedule();
            skipCarousels[slot].Play(direction, next != index ? PlayScheduleFlip : (Action)null);
        }
    }
}
