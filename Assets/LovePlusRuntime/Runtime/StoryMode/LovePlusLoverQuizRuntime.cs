using System;
using System.Collections.Generic;
using UnityEngine;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusLoverQuizQuestion
    {
        public int category;
        public int index;
        public string text;
        public string[] answers;
        public int[] textIds;
        public int tableId;
    }

    [Serializable]
    public sealed class LovePlusLoverQuizCatalog
    {
        public string schema;
        public string dontKnow;
        public LovePlusLoverQuizQuestion[] questions;
        public LovePlusLoverQuizQuestion[] relationshipQuestions;
        public string[] months, days, giftNames, receivedGiftNames, spotNames, rinkoFirstMeeting;
        public int[] firstDateSpots, wrongSpotPool;
        private static LovePlusLoverQuizCatalog cached;

        public static LovePlusLoverQuizCatalog Load()
        {
            if (cached != null) return cached;
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/LoverQuiz/catalog");
            if (asset == null) throw new InvalidOperationException("Original quiz resources have not been staged.");
            var value = JsonUtility.FromJson<LovePlusLoverQuizCatalog>(asset.text);
            if (value?.schema != "loveplus-lover-quiz-v1" || value.questions?.Length != 300)
                throw new FormatException("Invalid original quiz catalog.");
            cached = value;
            return value;
        }
    }

    /// <summary>QuizProcess 35911c/3590e8; question selection and answer semantics.</summary>
    public sealed class LovePlusLoverQuizSession
    {
        public uint Girl { get; private set; }
        public byte Category { get; private set; }
        public uint Attempts { get; private set; }
        public uint Answered { get; private set; }
        public uint Correct { get; private set; }
        public int CorrectChoiceIndex { get; private set; }
        public bool HasQuestion { get; private set; }
        internal Action ValidateOwner;
        public bool IsFinished => unchecked((int)Answered) >= 3;
        public bool CanRetry => unchecked((int)Attempts) < 4;
        public LovePlusLoverModeState Lover { get; set; }
        public DateTime? ProfileConfessionDate { get; set; }
        public Func<string, string> TextResolver { get; set; }

        public void Initialize(uint girl)
        {
            RequireCurrent();
            Girl = girl;
            Attempts = 1;
            Answered = 0;
            Correct = 0;
            HasQuestion = false;
        }

        public void SetCategory(uint category)
        {
            RequireCurrent();
            category &= 255;
            if (category == 8 && Girl < 3) category = Girl + 5;
            Category = (byte)category;
        }

        public void SetCategoryFromWeek(uint weekday)
        {
            RequireCurrent();
            Category = CategoryFromWeek(weekday);
        }

        internal byte CategoryFromWeek(uint weekday)
        {
            switch (weekday & 255)
            {
                case 1: return 0;
                case 2: return 2;
                case 3: return 4;
                case 4: return 1;
                case 5: return 3;
                default: return Category;
            }
        }

        public uint CheckAnswer(uint oneBasedAnswer)
        {
            RequireCurrent();
            Answered = unchecked(Answered + 1);
            // 358474 reserves result2 for the original fourth 'don't know' option.
            if (oneBasedAnswer == 4) return 2;
            if (oneBasedAnswer != unchecked((uint)CorrectChoiceIndex + 1)) return 1;
            Correct = unchecked(Correct + 1);
            return 0;
        }

        public void Retry()
        {
            RequireCurrent();
            Answered = 0;
            Attempts = unchecked(Attempts + 1);
            Correct = 0;
            HasQuestion = false;
        }

        public ScenarioAsyncTicket Show(ScenarioGameState state, IScenarioPresentationSink presentation,
            LovePlusLoverQuizCatalog catalog = null)
        {
            RequireCurrent();
            if (state == null) throw new ArgumentNullException(nameof(state));
            var statistics = new LovePlusLoverStatisticsState(state);
            // Preserve the full shift source before category/question RNG or UI.
            statistics.RequireQuizHistory(Category >= 5 && Category <= 7 ? 19 : 20);
            var category = Category == 9 ? (int)state.NextRandom(5) : Category;
            var relationship = category >= 5 && category <= 7;
            if (category > 7) throw new NotSupportedException("Quiz category has no bound girl.");
            if (relationship) LovePlusLoverRelationshipQuiz.RequireAvailable(state, Lover, ProfileConfessionDate);
            catalog = catalog ?? LovePlusLoverQuizCatalog.Load();
            int index;
            do { index = (int)state.NextRandom(relationship ? 15u : 60u); }
            while ((relationship && !LovePlusLoverRelationshipQuiz.IsEligible(state, index)) ||
                statistics.ContainsQuizQuestion((ushort)(((relationship ? 5 : category) << 8) | index), relationship ? 9 : 20));
            var question = relationship ? catalog.relationshipQuestions[(category - 5) * 15 + index] : catalog.questions[category * 60 + index];
            if (question.category != category || question.index != index || question.answers?.Length != 3)
                throw new FormatException("Quiz question table ordering differs from the original.");
            var ability = new LovePlusPlayerAbilityState(state).Get(1);
            var count = ability < 128 ? 4 : ability < 192 ? 3 : 2;
            var permutation = new[] { 0, 1, 2 };
            var bound = count == 2 ? 2u : 3u;
            for (var i = 0; i < 10; i++)
            {
                var a = (int)state.NextRandom(bound);
                var b = (int)state.NextRandom(bound);
                var old = permutation[a]; permutation[a] = permutation[b]; permutation[b] = old;
            }
            CorrectChoiceIndex = Array.IndexOf(permutation, 0);
            HasQuestion = true;
            //3582c0 shuffles before3585d8 generates distractors and generates
            //only two answers at knowledge>=192. Preserve that RNG sequence.
            var answers = relationship ? LovePlusLoverRelationshipQuiz.Answers(state, Lover, catalog, question, Math.Min(count, 3), ProfileConfessionDate) : question.answers;
            var choices = new List<SceneChoiceCandidate>();
            for (var i = 0; i < Math.Min(count, 3); i++)
                choices.Add(new SceneChoiceCandidate { Text = TextResolver == null ? answers[permutation[i]] : TextResolver(answers[permutation[i]]),
                    RecordId = "quiz:" + category + ":" + index + ":" + i });
            if (count == 4) choices.Add(new SceneChoiceCandidate { Text = catalog.dontKnow, RecordId = "quiz:unknown" });
            presentation?.ShowDialogue(new SceneDialogueLine { Text = question.text, RecordId = "quiz:" + category + ":" + index });
            presentation?.ShowChoiceCandidates(choices);
            statistics.RecordQuizQuestion((ushort)(((relationship ? 5 : category) << 8) | index));
            return new ScenarioAsyncTicket(ScenarioTicketKind.Choice, (uint)count, "quizShow",
                //3e9af0 publishes the menu answer with6f0570(slot0). The
                //native784 accumulator remains its original opcode87 arity.
                ScenarioResumeValueBinding.ArgumentSlot0);
        }

        private void RequireCurrent()
        {
            ValidateOwner?.Invoke();
        }
    }

    public static class LovePlusLoverQuizRuntime
    {
        public static LovePlusLoverQuizSession Session(ScenarioRuntime runtime) =>
            LovePlusQuizCommands.Session(runtime);

        public static ScenarioCommandResult InitializeCommand(NativeCommandContext context)
        {
            return LovePlusQuizCommands.Execute(context);
        }

        public static void Initialize(NativeCommandContext context, bool recordStatistics = true)
        {
            if (context.Arguments.Count == 0) return;
            Session(context.Runtime).Initialize(context.RequireLastArgument());
            if (recordStatistics) LovePlusLoverQuizCommands.Initialize(context);
        }
    }
}
