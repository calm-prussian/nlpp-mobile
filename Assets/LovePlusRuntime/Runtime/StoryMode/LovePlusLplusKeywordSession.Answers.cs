using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLplusKeywordSession
    {
        public sealed class AnswerChoice
        {
            public int Index { get; }
            public string Caption { get; }
            internal AnswerChoice(int index, string caption) { Index = index; Caption = caption; }
        }
        public System.Collections.Generic.IReadOnlyList<AnswerChoice> AnswerChoices
        { get { Alive(); return Array.AsReadOnly(answers.Select((row, index) => new AnswerChoice(index, row.Caption)).ToArray()); } }
        public bool CanTouchAnswer(int index) => !disposed && !playing && CurrentId == -1 &&
            index >= 0 && index < answers.Count && VisibleTouchCaption(answers[index].Caption);
        public bool ChooseTouchAnswer(int index)
        {
            Alive(); if (!CanTouchAnswer(index)) return false;
            return SelectAnswer(index);
        }
        public bool CanRecognizeVoiceAnswer(int index) => !disposed && !playing && CurrentId == -1 &&
            !RecognitionDisabled && index >= 0 && index < answers.Count &&
            answers[index].Kind == 0 && !string.IsNullOrWhiteSpace(answers[index].DecodedReading);
        public bool ChooseRecognizedVoiceAnswer(int index)
        {
            Alive(); if (!CanRecognizeVoiceAnswer(index)) return false;
            return SelectAnswer(index);
        }
        // code.bin 0x1f9a30..0x1f9a88: when speech fails to match a Kind == 0 answer reading,
        // selects the first Kind == 2 (Reading == -100, +4 == NULL) fallback answer group if present.
        public bool CanRecognizeUnrecognizedVoiceAnswer() => !disposed && !playing && CurrentId == -1 &&
            !RecognitionDisabled && answers.Any(row => row.Kind == 2);
        public bool ChooseUnrecognizedVoiceAnswer()
        {
            Alive(); if (!CanRecognizeUnrecognizedVoiceAnswer()) return false;
            var fallbackIndex = answers.FindIndex(row => row.Kind == 2);
            return fallbackIndex >= 0 && SelectAnswer(fallbackIndex);
        }
        //1f9144: the category-response phase is distinct from keyword links.
        //Its short answer script has no feedback/ordinary-successor commit.
        public bool BuildCategorySuccessors(bool reset = true)
        {
            Alive(); if (playing) throw new InvalidOperationException("Cannot build answers during playback.");
            Reset(reset); var previous = catalog.Find(PreviousId);
            if (previous == null) return false;
            LovePlusLplusKeywordCatalog.CategoryLink exact = null, fallback = null;
            foreach (var row in catalog.CategoryLinks)
                if (row.Id == previous.Category)
                {
                    if (row.Response == ResponseCode) exact = row;
                    else if (row.Response == -1) fallback = row;
                }
            var link = exact ?? fallback;
            if (link == null) { PreviousId = -1; return false; }
            BuildAnswers(link);
            var eligible = new List<LovePlusLplusKeywordCatalog.Rate>();
            ushort total = 0;
            for (var i = 0; i < link.RateCount; i++)
            {
                var rate = catalog.Rates[link.RateStart+i];
                var limit = catalog.CategoryLinks.FirstOrDefault(row => row.Id == rate.Category)?.HistoryLimit ?? 0;
                var distance = 0;
                while (distance < history.Length && catalog.Find(history[distance])?.Category != rate.Category) distance++;
                if (distance < limit) continue;
                eligible.Add(rate); total = unchecked((ushort)(total+rate.Weight));
            }
            var draw = Random(total); var selected = (short)-1;
            foreach (var rate in eligible)
            {
                //The original deliberately uses <= at1f955c, not <.
                if (draw <= rate.Weight) { selected = rate.Category; break; }
                draw = unchecked((ushort)(draw-rate.Weight));
            }
            if (selected != -1)
            {
                var first = catalog.Keywords.FirstOrDefault(word => word.Category == selected);
                if (first != null) Qualify(new[] { first });
                if (forced.Count > 0)
                {
                    PreviousId = SelectForced(); return true;
                }
            }
            PreviousId = -1; return false;
        }
        private void BuildAnswers(LovePlusLplusKeywordCatalog.CategoryLink link)
        {
            for (var i = 0; i < link.AnswerCount; i++)
            {
                var row = catalog.Answers[link.AnswerStart+i];
                if (unchecked((uint)(int)row.Reading) < 0xffffff9du)
                {
                    if (row.Reading < 0 && row.Reading != -100)
                        throw Missing("safe original category answer reading "+row.Reading);
                    var key = row.Reading >= 0 ? catalog.AnswerReadingKey(row.Reading) : null;
                    var group = answers.FirstOrDefault(value => value.Kind == 0 && key != null && value.ReadingKey == key ||
                        value.Kind == 2 && row.Reading == -100);
                    if (group != null && group.Categories.Count >= 16) group = null;
                    if (group == null)
                    {
                        if (answers.Count >= 32) throw Missing("safe original answer-group capacity");
                        group = new AnswerGroup { Kind = row.Reading == -100 ? 2 : 0,
                            ReadingKey = key,
                            DecodedReading = row.Reading >= 0 ? catalog.DecodedAnswerReading(row.Reading) : null,
                            Caption = row.Reading == -100 ? null : catalog.AnswerCaption(row.Caption),
                            JapaneseCaption = row.Reading == -100 ? null : catalog.JapaneseAnswerCaption(row.Caption) };
                        answers.Add(group);
                    }
                    group.Categories.Add(row.Category);
                }
                else
                {
                    if (timedAnswers.Count >= 4) throw Missing("safe original timed-answer capacity");
                    var group = new AnswerGroup { Kind = 3, TimeoutSeconds = unchecked((byte)~row.Reading) };
                    group.Categories.Add(row.Category); timedAnswers.Add(group);
                }
            }
        }
        //1f9734: an answer category registers every matching mode-qualified
        //descriptor. No channel predicate is added where the original lacks it.
        private short SelectCategory(short category, bool reset)
        {
            Reset(reset);
            var eligible = catalog.Keywords.Where(word => word.Category == category && InMode(word)).ToArray();
            Qualify(eligible);
            return forced.Count == 0 ? (short)-1 : SelectForced();
        }
        public bool Timeout(long elapsedNanoseconds)
        {
            Alive();
            foreach (var group in timedAnswers)
                if (group.Kind == 3 && elapsedNanoseconds/1000000000L >= group.TimeoutSeconds)
                {
                    CurrentId = SelectCategory(group.Categories[0], true);
                    return true; //Original can return true while CurrentId stays-1.
                }
            CurrentId = -1; return false;
        }
        //Only an explicit already-produced original input result may call this.
        //Disabled microphone mode cannot manufacture category input.
        public bool ChooseAnswer(int index)
        {
            Alive(); if (RecognitionDisabled) return false;
            if (index < 0 || index >= answers.Count) throw new ArgumentOutOfRangeException(nameof(index));
            return SelectAnswer(index);
        }
        private bool SelectAnswer(int index)
        {
            var row = answers[index];
            var category = row.Categories[Random(row.Categories.Count)];
            if (category == -1) return false;
            CurrentId = SelectCategory(category, true); return true;
        }
        public void CompleteAnswerPlayback()
        {
            Alive(); if (!playing) throw new InvalidOperationException("Answer script has not completed its host boundary.");
            playing = false; //No1f9ea8, no1f7374, no ordinary successor build.
        }
        public void RestorePreviousSelection()
        { Alive(); if (playing) throw new InvalidOperationException("The answer VM has not ended."); CurrentId = PreviousId; }
    }
}
