using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void BindSceneCallingNameVoice(ref LovePlusLoverPlayerNameSession owner,
            LovePlusLoverDateTextScope scope, ScenarioGameState state,
            LovePlusLoverModeState lover, LovePlusPlayerProfile profile)
        {
            ReleaseSceneCallingNameVoice(ref owner);
            owner = new LovePlusLoverPlayerNameSession(state, lover, profile,
                LovePlusFriendMailTextCatalog.LoadFromResources(), scope.SetNativeSlot);
            scenarioPresentation.SpecialVoiceResolver = owner.ResolveNativeVoice;
        }

        private void ReleaseSceneCallingNameVoice(ref LovePlusLoverPlayerNameSession owner)
        {
            if (owner != null && ReferenceEquals(scenarioPresentation?.SpecialVoiceResolver?.Target, owner))
                scenarioPresentation.SpecialVoiceResolver = null;
            owner?.Destroy(); owner = null;
        }

        private void BindLoverCallingNameText(LovePlusLoverDateTextScope scope, ScenarioGameState state,
            LovePlusLoverModeState lover, LovePlusPlayerProfile profile, bool newScope = true)
        {
            LovePlusLoverScriptNameText.Initialize(state, lover, profile,
                LovePlusFriendMailTextCatalog.LoadFromResources(), scope.SetNativeSlot,
                scope.SetNativeSlotUnavailable, newScope && !scope.UsesSharedNativeBank);
            sceneScriptText = scope;
            sceneScriptTextState = state;
        }

        private LovePlusDialogueProfile SavedCallingNameProfile(ScenarioGameState state,
            LovePlusLoverModeState lover, LovePlusPlayerProfile profile, string firstPerson)
        {
            var names = new[] { "愛花", "凛子", "寧々" };
            var called = profile.GivenName;
            LovePlusFriendMailTextCatalog text = null;
            if (state != null && lover != null)
            {
                for (var girl = 0; girl < names.Length; girl++)
                    if (LovePlusLoverHerNameSession.TryReadName(state, lover, girl, out var name))
                    {
                        if (text == null) text = LovePlusFriendMailTextCatalog.LoadFromResources();
                        names[girl] = text.Resolve((ushort)(0x202 + girl), name);
                    }
                if (LovePlusLoverPlayerNameSession.TryReadCurrent(state, out var kind, out var code))
                {
                    if (text == null) text = LovePlusFriendMailTextCatalog.LoadFromResources();
                    called = text.ResolvePlayerCallingName(profile.FamilyName, profile.GivenName,
                        profile.FamilyNameReading, profile.GivenNameReading,
                        lover.IsActive ? lover.GirlId : 0, kind, code);
                }
            }
            return new LovePlusDialogueProfile(profile.FamilyName, profile.GivenName,
                called, called, firstPerson, names[lover != null && lover.IsActive ? lover.GirlId : 0],
                names[0], names[2], names[1]);
        }

        private ScenarioCommandResult ShowLoverCallingNameSelection(uint native, int count, Func<int, string> label,
            string title = "选择称呼", string choicePrefix = "Date Name Choice ",
            ScenarioResumeValueBinding binding = ScenarioResumeValueBinding.ArgumentSlot0)
        {
            if (count < 1) throw new InvalidOperationException("Original calling-name list is empty.");
            var runtime = scenarioDriver.Runtime;
            var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, (uint)count, "lover-calling-name-" + native,
                binding, choiceListKind: ScenarioChoiceListKind.NativeMenu);
            ShowLoverNativeSelectionPage(runtime, ticket, count, label, 0, title, choicePrefix,
                "Date Calling Names", 6, LovePlusChoiceStyle.Compact);
            if (native == 959 || native == 973)
            {
                callingNameMenuRuntime = runtime; callingNameMenuTicket = ticket; callingNameMenuRoot = loverDateMenu;
            }
            return ScenarioCommandResult.Suspended(ticket, 0, preserveNativeReturnValue: true);
        }

        private void ShowLoverNativeSelectionPage(ScenarioRuntime runtime, ScenarioAsyncTicket ticket,
            int count, Func<int, string> label, int page, string title, string choicePrefix, string panelName, int pageSize,
            LovePlusChoiceStyle style = LovePlusChoiceStyle.Spacious)
        {
            HideLoverDateMenu();
            loverDateMenu = CreateSolidPanel(panelName, safeAreaRoot, Color.clear);
            LovePlusUiOverlayLayer.Apply(loverDateMenu, canvas);
            var pageRoot = loverDateMenu;
            if (ReferenceEquals(callingNameMenuRuntime, runtime) && ReferenceEquals(callingNameMenuTicket, ticket))
                callingNameMenuRoot = pageRoot;
            bool IsCurrentPage() => pageRoot != null && pageRoot.activeInHierarchy &&
                ReferenceEquals(loverDateMenu, pageRoot) &&
                ReferenceEquals(scenarioDriver?.Runtime, runtime) && ReferenceEquals(runtime.PendingTicket, ticket);
            CreateSelectionRows(pageRoot, count, label, page, pageSize, title, choicePrefix, choice =>
            {
                if (!IsCurrentPage()) return;
                HideLoverDateMenu(); scenarioDriver.ResumePending((uint)choice);
            }, page > 0 ? () =>
            {
                if (IsCurrentPage()) ShowLoverNativeSelectionPage(runtime, ticket, count, label, page - 1, title, choicePrefix, panelName, pageSize, style);
            } : null, (page + 1) * pageSize < count ? () =>
            {
                if (IsCurrentPage()) ShowLoverNativeSelectionPage(runtime, ticket, count, label, page + 1, title, choicePrefix, panelName, pageSize, style);
            } : null, style: style);
            loverDateExit?.transform.SetAsLastSibling();
        }
    }
}
