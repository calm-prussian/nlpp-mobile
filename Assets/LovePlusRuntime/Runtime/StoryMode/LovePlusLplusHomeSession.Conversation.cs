using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLplusHomeSession
    {
        public Func<uint, IWait> OpenConversationMinigame { get; set; }
        public interface IMinigameWait : IWait { bool Failed { get; } }
        public interface IToolWait : IWait { int? PendingRequestItem { get; } }
        public interface IContextAppearanceHost { IWait RefreshContextAppearance(Context context); }
        public interface IRecognitionExcludedHost { void LogRecognitionSkipped(byte originalState); }
        public interface IToolHost { IToolWait ShowTools(LovePlusLplusSharedState shared, LovePlusLplusTimeTools tools); }
        public LovePlusLplusKeywordSession Conversation { get; private set; }
        public LovePlusLplusTimeTools TimeTools { get; private set; }
        public LovePlusLplusSharedState Shared { get; private set; }
        public long InteractionStartedMilliseconds { get; private set; }
        public long LastTimedRequestMilliseconds { get; private set; }
        public byte ResponseCount { get; private set; }
        public byte FeedbackKind { get; private set; }
        public bool ContextChangeRequested { get; private set; }
        private long conversationClock, conversationStepStart;
        public Func<long> ConversationMonotonicClock { get; set; }
        private byte emptyConversationCycles, toolsReturnState;
        private int pendingPostMinigameKind = -1;
        private uint lastPreemptedTimeFlags;
        private IToolWait toolWait;
        public bool CanOpenTools => !disposed && !HasPendingKeywordTouch && Conversation != null && host is IToolHost &&
            (NativeState == 9 || NativeState == 13 && step == 1 || NativeState == 15 && step == 1);

        public void BindConversation(LovePlusLplusSharedState shared, LovePlusLplusKeywordSession keywords,
            LovePlusLplusTimeTools tools)
        {
            if (disposed || NativeState != 0 || Conversation != null) throw new InvalidOperationException("L+ task already started.");
            Shared = shared ?? throw new ArgumentNullException(nameof(shared));
            Conversation = keywords ?? throw new ArgumentNullException(nameof(keywords));
            TimeTools = tools ?? throw new ArgumentNullException(nameof(tools));
        }
        public void ObserveInteractionStarted(DateTime? value) => InteractionStartedMilliseconds =
            value.HasValue ? LovePlusLplusSharedState.NativeMilliseconds(value.Value) : 0;
        public void ObserveLastTimedRequest(DateTime value) => LastTimedRequestMilliseconds = LovePlusLplusSharedState.NativeMilliseconds(value);
        public void AddResponse(sbyte delta) => ResponseCount = unchecked((byte)(ResponseCount + delta));
        public void ClearResponse() => ResponseCount = 0;
        public void ObserveFeedbackKind(byte value) => FeedbackKind = value;
        public void RequestContextChange() { Current.AlternateOutfit = true; ContextChangeRequested = true; }
        public void AcknowledgeContextAppearancePrepared() { ContextChangeRequested = false; }

        public bool RequestTools()
        {
            if (!CanOpenTools) return false;
            toolsReturnState = NativeState;
            Go(17); toolWait = ((IToolHost)host).ShowTools(Shared, TimeTools) ??
                throw new InvalidOperationException("L+ tools returned no actual UI owner.");
            wait = toolWait; return true;
        }
        private void CompleteToolMenu()
        {
            if (toolWait == null) { Go(9); return; } //Existing isolated settings host.
            var item = toolWait.PendingRequestItem; toolWait = null;
            if (item.HasValue)
            {
                if (!Conversation.RequestItem(unchecked((uint)item.Value)))
                    throw new NotSupportedException("Original L+ menu request has no keyword mapping: " + item.Value);
                FadeTo(false, 12);
            }
            else Go(toolsReturnState == 13 || toolsReturnState == 15 ? (byte)13 : (byte)9);
        }
        private void TickConversationClock(double elapsedSeconds)
        {
            conversationClock = ConversationMonotonicClock != null ? ConversationMonotonicClock() :
                unchecked(conversationClock + (long)(elapsedSeconds * 1000000000.0));
            TimeTools?.Tick();
            if (Shared != null && (Shared.Flags & 0x1010u) == 0)
                lastPreemptedTimeFlags = 0;
        }
        private bool HasUnpreemptedDueTimeTool()
        {
            if (Shared == null || Conversation == null || Conversation.KeywordMode != 0) return false;
            var dueFlags = Shared.Flags & (0x70u | 0xf000u);
            if ((dueFlags & 0x1010u) == 0 || dueFlags == lastPreemptedTimeFlags) return false;
            lastPreemptedTimeFlags = dueFlags;
            return true;
        }
        private bool TryPreemptForDueTimeTool()
        {
            if (!HasUnpreemptedDueTimeTool()) return false;
            Conversation.Prepare(true);
            if (Conversation.CurrentId == -1) return false;
            Go(14);
            return true;
        }
        private bool TryPrepareIdleConversation()
        {
            if (Conversation == null) return false;
            Conversation.Prepare(true);
            if (Conversation.CurrentId == -1) return false;
            FadeTo(false, 12); return true;
        }
        private void ConversationStep(int next)
        { step = next; conversationStepStart = conversationClock; }
        private long ConversationElapsed => unchecked(conversationClock - conversationStepStart);
        private void TickConversationState()
        {
            if (Conversation == null) throw new NotSupportedException("L+ keyword task is unavailable.");
            switch (NativeState)
            {
                case 12:
                    if (step == 0)
                    {
                        var previous = Current.Mode; Current.Mode = 2;
                        RestoreActivityStatus();
                        Shared.ObserveBits(0x30, 0x40000, 0);
                        if (previous != 2) Shared.ObserveBits(0x38, 0x01e00000, 0);
                        emptyConversationCycles = 0; Conversation.ResetPlaybackDelay();
                        wait = Required(host.PrepareAppearance(Current)); ConversationStep(1);
                    }
                    else FadeTo(true, Conversation.CurrentId == -1 ? (byte)13 : (byte)14);
                    return;
                case 13: TickKeywordInput(); return;
                case 14: TickKeywordPlayback(); return;
                case 15: TickKeywordAnswer(); return;
                case 16:
                    //Mobile scope excludes the face protocol. Never replay an
                    //unrelated previous word or manufacture successful feedback.
                    (host as IRecognitionExcludedHost)?.LogRecognitionSkipped(16);
                    Conversation.SkipExcludedRecognition();
                    Go(13); //Actual4a7de8..4a7e04 terminal input state.
                    return;
            }
        }
        private void TickKeywordInput()
        {
            if (step == 0)
            {
                if (Conversation.CurrentId != -1) { Go(14); return; }
                if (!Conversation.HasNormalCandidates)
                {
                    Conversation.Prepare(true);
                    if (Conversation.CurrentId != -1) { Go(14); return; }
                    if (!Conversation.HasNormalCandidates) { Go(6); return; }
                }
                ConversationStep(1); return;
            }
            if (step == 1)
            {
                if (TryPreemptForDueTimeTool()) return;
                //Recognition stays disabled under the user's scope decision.
                //No microphone result or arbitrary touch topic is manufactured.
                if (Conversation.KeywordMode == 0)
                {
                    var changed = UpdateActivity(); RestoreActivityStatus();
                    if (changed) { FadeTo(false, 12); return; }
                }
                if (ConversationElapsed > 10000000000L) ConversationStep(4);
                return;
            }
            if (step == 4)
            {
                emptyConversationCycles++;
                if (Conversation.KeywordMode == 0 && emptyConversationCycles > 6) { FadeTo(false, 6); return; }
                if (Conversation.ChooseDefault()) { Go(14); return; }
                Conversation.Prepare(true); ConversationStep(0);
            }
        }
        private void TickKeywordPlayback()
        {
            if (step == 0)
            {
                var word = LovePlusLplusKeywordCatalog.ForGirl(Current.Girl).Find(Conversation.CurrentId) ??
                    throw new InvalidOperationException("L+ selected keyword descriptor is absent.");
                if (Conversation.KeywordMode == 1 && (word.Flags & 8) != 0)
                {
                    Conversation.ClearKeywordMode(); ObserveInteractionStarted(null);
                    FadeTo(false, 12); return;
                }
                ConversationStep(1); return;
            }
            if (step == 1)
            {
                if (ConversationElapsed >= Conversation.PlaybackDelayNanoseconds) ConversationStep(2);
                return;
            }
            if (step == 2)
            {
                var selected = Conversation.BeginPlayback();
                wait = PlayKeyword(selected); ConversationStep(3); return;
            }
            if (step == 3)
            {
                //The enclosing Tick has already required the real VM END.
                Conversation.CompletePlayback();
                if (ContextChangeRequested)
                {
                    wait = Required(host is IContextAppearanceHost appearance ?
                        appearance.RefreshContextAppearance(Current) : host.PrepareAppearance(Current));
                    ContextChangeRequested = false; ConversationStep(4); return;
                }
                FinishKeywordPlayback();
            }
            else if (step == 4 || step == 5) FinishKeywordPlayback();
        }
        private void FinishKeywordPlayback()
        {
                if (step == 5 && pendingPostMinigameKind >= 0)
                {
                    var completedKind = (uint)pendingPostMinigameKind;
                    var minigameFailed = wait is IMinigameWait minigameWait && minigameWait.Failed;
                    pendingPostMinigameKind = -1;
                    if ((Shared.Flags & 0x40000) != 0) { FadeTo(false, 6); return; }
                    if (!minigameFailed && Conversation.RequestPostMinigameReturn(completedKind))
                    {
                        ObserveInteractionStarted(null);
                        ClearResponse();
                        Go(12);
                        return;
                    }
                }
                // Consume even when an exit takes precedence. A later keyword
                // must never replay an earlier invitation.
                var requested = Conversation.TakeMinigameRequest(out var kind);
                if ((Shared.Flags & 0x40000) != 0) { pendingPostMinigameKind = -1; FadeTo(false, 6); return; }
                if (requested && OpenConversationMinigame != null)
                {
                    pendingPostMinigameKind = kind <= 2u ? (int)kind : -1;
                    wait = Required(OpenConversationMinigame(kind));
                    ConversationStep(5);
                    return;
                }
                if (Conversation.KeywordMode == 2 && Conversation.PreviousKeywordMode != 2)
                    Conversation.ClearKeywordMode();
                if (Conversation.KeywordMode == 0 && Conversation.PreviousKeywordMode != 0)
                { Conversation.ClearKeywordMode(); FadeTo(false, 6); return; }
                Go(Conversation.HasNormalCandidates || Conversation.ForcedCandidateCount > 0 ? (byte)13 : (byte)15);
        }
        private IWait PlayKeyword(LovePlusLplusKeywordSession.Playback selected)
        {
            if (selected.ScriptToken == 0) return new ImmediateKeywordWait();
            return Required(host.Play(Current, new Playback(uint.MaxValue, uint.MaxValue,
                selected.ScriptToken, selected.Clock)));
        }
        private sealed class ImmediateKeywordWait : IWait { public bool Complete => true; }
        private void TickKeywordAnswer()
        {
            if (step == 0)
            {
                Conversation.BuildCategorySuccessors(true);
                ConversationStep(Conversation.AnswerCount + Conversation.TimedAnswerCount == 0 ? 4 : 1); return;
            }
            if (step == 1)
            {
                if (TryPreemptForDueTimeTool()) return;
                if (Conversation.CurrentId == -1 && Conversation.Timeout(ConversationElapsed))
                { ConversationStep(Conversation.CurrentId == -1 ? 4 : 2); return; }
                if (ConversationElapsed > 20000000000L) ConversationStep(4);
                return;
            }
            if (step == 2)
            { wait = PlayKeyword(Conversation.BeginPlayback()); ConversationStep(3); return; }
            if (step == 3) { Conversation.CompleteAnswerPlayback(); ConversationStep(4); return; }
            if (step == 4)
            {
                if (TryPreemptForDueTimeTool()) return;
                Conversation.RestorePreviousSelection(); Go(13);
            }
        }
    }
}
