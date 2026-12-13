using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public sealed class SceneVoiceCue
    {
        public uint VoiceId { get; internal set; }
        public long TimingValue { get; internal set; }
        public string VoicePath { get; internal set; }
    }

    public sealed class SceneDialogueLine
    {
        public string ObjectId { get; internal set; }
        public string RecordId { get; internal set; }
        public string Speaker { get; internal set; }
        public string Text { get; internal set; }
        // Only present after raw DBIN2/XML verification. Legacy Unicode-only
        // packs must not manufacture an original byte identity by re-encoding.
        public byte[] NativeSpeakerUtf8 { get; internal set; }
        public byte[] NativeTextUtf8 { get; internal set; }
        public uint VoiceId { get; internal set; }
        public string VoicePath { get; internal set; }
        public IReadOnlyList<SceneVoiceCue> VoiceCues { get; internal set; } =
            Array.Empty<SceneVoiceCue>();
    }

    public sealed class SceneChoiceCandidate
    {
        public string ObjectId { get; internal set; }
        public string RecordId { get; internal set; }
        public string Text { get; internal set; }
        public int NextTextIndexCandidate { get; internal set; }
        public int NextTokenTypeCandidate { get; internal set; }
        public uint RawNextOrFlags { get; internal set; }
    }

    public interface IScenarioDialogueVisibilityTracker
    {
        bool IsRecordCurrentlyVisible(string recordId);
    }

    public sealed class SceneDataPresentationBinding
    {
        private readonly SceneDataObject sceneObject;
        private readonly Dictionary<uint, SceneDialogueLine> dialogueByVoice =
            new Dictionary<uint, SceneDialogueLine>();
        private readonly Dictionary<int, SceneDialogueLine> dialogueByRecord =
            new Dictionary<int, SceneDialogueLine>();
        private readonly Dictionary<int, SceneDialogueLine> presentationByRecord =
            new Dictionary<int, SceneDialogueLine>();
        private readonly Dictionary<int, SceneChoiceCandidate> choiceByRecord =
            new Dictionary<int, SceneChoiceCandidate>();
        private readonly List<SceneChoiceCandidate> choices = new List<SceneChoiceCandidate>();
        private readonly HashSet<string> presentedRecords = new HashSet<string>(StringComparer.Ordinal);

        public SceneDataPresentationBinding(SceneDataObject sceneObject)
        {
            this.sceneObject = sceneObject ?? throw new ArgumentNullException(nameof(sceneObject));
            BuildBindings();
        }

        public string SceneObjectId => sceneObject.id;
        public IReadOnlyList<SceneChoiceCandidate> ChoiceCandidates => choices;

        public bool PresentDialogueForVoice(uint voiceId, IScenarioPresentationSink sink)
        {
            if (sink == null || !dialogueByVoice.TryGetValue(voiceId, out var line))
            {
                return false;
            }

            if (presentedRecords.Add(line.RecordId))
            {
                sink.ShowDialogue(line);
            }
            return true;
        }

        public void PresentChoiceCandidates(IScenarioPresentationSink sink)
        {
            if (sink == null)
            {
                throw new ArgumentNullException(nameof(sink));
            }

            sink.ShowChoiceCandidates(choices);
        }

        public SceneDialogueLine RequireDialogueRecord(int recordIndex)
        {
            if (!dialogueByRecord.TryGetValue(recordIndex, out var line))
            {
                throw new FormatException(
                    $"SceneData object {sceneObject.id} record {recordIndex} is not dialogue.");
            }
            return line;
        }

        public SceneChoiceCandidate RequireChoiceRecord(int recordIndex)
        {
            if (!choiceByRecord.TryGetValue(recordIndex, out var choice))
            {
                throw new FormatException(
                    $"SceneData object {sceneObject.id} record {recordIndex} is not a choice option.");
            }
            return choice;
        }

        public void PresentDialogueRecord(int recordIndex, IScenarioPresentationSink sink)
        {
            if (sink == null)
            {
                throw new ArgumentNullException(nameof(sink));
            }
            var line = RequireDialogueRecord(recordIndex);
            if (presentedRecords.Add(line.RecordId))
            {
                sink.ShowDialogue(line);
            }
        }

        public SceneDialogueLine PresentSingleRecord(
            int recordIndex,
            IScenarioPresentationSink sink)
        {
            if (sink == null)
            {
                throw new ArgumentNullException(nameof(sink));
            }
            if (!presentationByRecord.TryGetValue(recordIndex, out var line))
            {
                throw new FormatException(
                    $"SceneData object {sceneObject.id} record {recordIndex} has no text page.");
            }
            // A voice command may present this page before its explicit DBIN2
            // dispatch. Consume that one-page marker here so a later call to a
            // shared record (notably p900 selector 1) is presented again rather
            // than producing an invisible Dialogue ticket. Also re-present if
            // the dialogue window was hidden or replaced (e.g. by a fadeout or
            // sub-script call) between the voice command and this dispatch.
            var alreadyPresented = presentedRecords.Remove(line.RecordId);
            if (!alreadyPresented ||
                (sink is IScenarioDialogueVisibilityTracker visibility &&
                 !visibility.IsRecordCurrentlyVisible(line.RecordId)))
            {
                sink.ShowDialogue(line);
            }
            return line;
        }

        public void PresentChoiceRecords(
            IReadOnlyList<SceneDataRecord> records,
            IScenarioPresentationSink sink)
        {
            if (records == null)
            {
                throw new ArgumentNullException(nameof(records));
            }
            if (sink == null)
            {
                throw new ArgumentNullException(nameof(sink));
            }
            var selected = new SceneChoiceCandidate[records.Count];
            for (var index = 0; index < records.Count; index++)
            {
                var record = records[index];
                if (record == null)
                {
                    throw new FormatException("Selection group contains a null SceneData record.");
                }
                if (choiceByRecord.TryGetValue(record.index, out var choice))
                {
                    selected[index] = choice;
                    continue;
                }
                if (dialogueByRecord.TryGetValue(record.index, out var dialogue))
                {
                    // 135 original state-16 groups use type-9 dialogue records
                    // as selectable labels. Their immediate LOAD_ARGUMENT_SLOT
                    // 0 proves they are choices in this context, not a sequence
                    // of acknowledgement-gated dialogue pages.
                    selected[index] = new SceneChoiceCandidate
                    {
                        ObjectId = sceneObject.id,
                        RecordId = record.id,
                        Text = dialogue.Text,
                        RawNextOrFlags = unchecked((uint)record.raw_next_or_flags)
                    };
                    continue;
                }
                throw new FormatException(
                    $"SceneData object {sceneObject.id} record {record.index} has no selectable text.");
            }
            sink.ShowChoiceCandidates(selected);
        }

        public void ResetPresentationCursor() => presentedRecords.Clear();

        private void BuildBindings()
        {
            foreach (var record in sceneObject.records ?? Array.Empty<SceneDataRecord>())
            {
                if (record == null)
                {
                    continue;
                }

                if (record.kind == "dialogue")
                {
                    var cueArray = CreateVoiceCues(record);
                    var line = CreateDialogueLine(record, cueArray, 0);
                    dialogueByRecord.Add(record.index, line);
                    presentationByRecord.Add(record.index, line);
                    foreach (var cue in cueArray)
                    {
                        //A shared name selector can occur on many unrelated
                        //pages. Native8 must not look it up as an authored
                        //physical voice and accidentally present the last page.
                        if (LovePlusNativeNameVoice.IsReserved(cue.VoiceId)) continue;
                        dialogueByVoice[cue.VoiceId] =
                            CreateDialogueLine(record, cueArray, cue.VoiceId);
                    }
                }
                else if (record.kind == "choice_option")
                {
                    var text = sceneObject.TextAt(record.option_text_index);
                    var choice = new SceneChoiceCandidate
                    {
                        ObjectId = sceneObject.id,
                        RecordId = record.id,
                        Text = text,
                        NextTextIndexCandidate = record.next_text_index_candidate,
                        NextTokenTypeCandidate = record.next_token_type_candidate,
                        RawNextOrFlags = unchecked((uint)record.raw_next_or_flags)
                    };
                    choices.Add(choice);
                    choiceByRecord.Add(record.index, choice);
                    var cues = CreateVoiceCues(record);
                    presentationByRecord.Add(record.index, new SceneDialogueLine
                    {
                        ObjectId = sceneObject.id,
                        RecordId = record.id,
                        Speaker = string.Empty,
                        Text = text,
                        VoiceId = cues.Length == 0 ? 0 : cues[0].VoiceId,
                        VoicePath = cues.Length == 0 ? null : cues[0].VoicePath,
                        VoiceCues = cues,
                    });
                }
            }
        }

        internal static SceneVoiceCue[] CreateVoiceCues(SceneDataRecord record)
        {
            var cues = new List<SceneVoiceCue>();
            foreach (var value in record.values ?? Array.Empty<SceneDataValue>())
            {
                if (value?.voice == null)
                {
                    if (value?.raw_value0 is long raw && raw >= 0 && raw <= uint.MaxValue &&
                        LovePlusNativeNameVoice.IsReserved((uint)raw))
                    {
                        if (!value.raw_value1.HasValue)
                            throw new FormatException("Reserved SceneData name voice has no original timing value.");
                        cues.Add(new SceneVoiceCue { VoiceId = (uint)raw, TimingValue = value.raw_value1.Value });
                    }
                    continue;
                }
                cues.Add(new SceneVoiceCue
                {
                    VoiceId = checked((uint)value.voice.voice_id),
                    TimingValue = value.voice.timing_value,
                    VoicePath = value.voice.wav,
                });
            }
            return cues.ToArray();
        }

        private SceneDialogueLine CreateDialogueLine(
            SceneDataRecord record,
            IReadOnlyList<SceneVoiceCue> cues,
            uint requestedVoiceId)
        {
            SceneVoiceCue primary = null;
            foreach (var cue in cues)
            {
                if (primary == null || cue.VoiceId == requestedVoiceId)
                {
                    primary = cue;
                }
                if (cue.VoiceId == requestedVoiceId)
                {
                    break;
                }
            }
            return new SceneDialogueLine
            {
                ObjectId = sceneObject.id,
                RecordId = record.id,
                Speaker = sceneObject.TextAt(record.speaker_text_index),
                Text = sceneObject.TextAt(record.dialogue_text_index),
                NativeSpeakerUtf8 = sceneObject.NativeTextBytesAt(record.speaker_text_index),
                NativeTextUtf8 = sceneObject.NativeTextBytesAt(record.dialogue_text_index),
                VoiceId = primary?.VoiceId ?? 0,
                VoicePath = primary?.VoicePath,
                VoiceCues = cues,
            };
        }
    }
}
