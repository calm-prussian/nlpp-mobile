namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLplusHomeSession
    {
        private int pendingTouchIndex = -1, pendingTouchRevision;
        private bool pendingTouchAnswer;
        private long pendingTouchStarted;
        public bool HasPendingKeywordTouch => !disposed && pendingTouchIndex >= 0;
        public bool ShowingKeywordAnswers => NativeState == 15;
        public bool CanEndConversation => !HasPendingKeywordTouch && KeywordInputWindow && (NativeState == 13 || NativeState == 15);
        public bool RequestEndConversation()
        {
            if (!CanEndConversation) return false;
            //UI TED/MOD sets +128. Special conversations return to activity;
            //ordinary conversations use control333 and real057 END/feedback23.
            if (NativeState == 13 && Conversation.KeywordMode != 0)
            { Conversation.ClearKeywordMode(); idleSeconds = 0; FadeTo(false, 6); }
            else
            {
                if (!Conversation.RequestKind(0)) return false;
                // Native state 13 (0x4a763c -> 0x4a764c) calls 0x1fb114 before Go(14);
                // state 15 (0x4a6b40..0x4a6b60) transitions directly to state 14 without it.
                if (NativeState == 13) Shared.RecordConversationRequest();
                Go(14);
            }
            return true;
        }
        private bool KeywordInputWindow => !disposed && Conversation != null && !Conversation.IsPlaying &&
            Conversation.CurrentId == -1 && (NativeState == 9 && step == 1 ||
                (NativeState == 13 || NativeState == 15) && step == 1);
        public bool CanTouchKeywords => !HasPendingKeywordTouch && KeywordInputWindow &&
            Shared.ReadBits(0x30, 0x1000000) == 0;
        public bool CanListenVoiceKeywords => !HasPendingKeywordTouch && KeywordInputWindow &&
            !Conversation.RecognitionDisabled;

        public bool SubmitRecognizedVoiceKeyword(int index, int revision, bool answer)
        {
            if (!CanListenVoiceKeywords || revision != Conversation.ChoiceRevision || answer != ShowingKeywordAnswers)
                return false;
            if (answer)
            {
                if (!Conversation.CanRecognizeVoiceAnswer(index))
                    return false;
                var selected = Conversation.ChooseRecognizedVoiceAnswer(index);
                ConversationStep(selected && Conversation.CurrentId != -1 ? 2 : 4);
                return selected;
            }
            if (!Conversation.CanRecognizeVoiceChoice(index) || !Conversation.ChooseRecognizedVoice(index))
                return false;
            if (NativeState == 9) FadeTo(false, 12);
            else Go(14);
            return true;
        }

        public bool SubmitUnrecognizedVoiceKeyword(int revision, bool answer)
        {
            if (!CanListenVoiceKeywords || revision != Conversation.ChoiceRevision || answer != ShowingKeywordAnswers)
                return false;
            if (answer)
            {
                if (!Conversation.CanRecognizeUnrecognizedVoiceAnswer())
                    return false;
                if (!Conversation.ChooseUnrecognizedVoiceAnswer())
                    return false;
                ConversationStep(Conversation.CurrentId != -1 ? 2 : 4);
                return true;
            }
            if (!Conversation.CanRecognizeUnrecognizedVoiceChoice() || !Conversation.ChooseUnrecognizedVoice())
                return false;
            if (NativeState == 9) FadeTo(false, 12);
            else Go(14);
            return true;
        }

        public bool RequestKeywordTouch(int index, int revision, bool answer)
        {
            if (!CanTouchKeywords || revision != Conversation.ChoiceRevision || answer != ShowingKeywordAnswers ||
                !(answer ? Conversation.CanTouchAnswer(index) : Conversation.CanTouchChoice(index))) return false;
            pendingTouchIndex = index; pendingTouchRevision = revision;
            pendingTouchAnswer = answer; pendingTouchStarted = conversationClock;
            return true;
        }
        private bool TickKeywordTouch()
        {
            if (!HasPendingKeywordTouch) return false;
            if (!KeywordInputWindow || pendingTouchRevision != Conversation.ChoiceRevision ||
                Shared.ReadBits(0x30, 0x1000000) != 0)
            { pendingTouchIndex = -1; return false; }
            //2fdb34 confirms after the original three 100ms selection pulses.
            if (conversationClock - pendingTouchStarted < 300000000L) return true;
            var index = pendingTouchIndex; pendingTouchIndex = -1;
            if (pendingTouchAnswer)
            {
                var selected = Conversation.ChooseTouchAnswer(index);
                ConversationStep(selected && Conversation.CurrentId != -1 ? 2 : 4);
            }
            else if (Conversation.ChooseTouch(index))
            {
                if (NativeState == 9) FadeTo(false, 12);
                else
                {
                    // Native state 13 (0x4a76e0 -> 0x4a77b8 -> 0x4a7648) calls 0x1fb114 before Go(14).
                    if (NativeState == 13) Shared.RecordConversationRequest();
                    Go(14);
                }
            }
            return true;
        }
    }
}
