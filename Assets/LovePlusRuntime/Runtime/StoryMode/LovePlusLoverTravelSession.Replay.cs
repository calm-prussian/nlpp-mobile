using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverTravelSession
    {
        private readonly LovePlusCoordinateAppearance replayDayOutfit, replaySwimsuit;
        private bool replayBound;
        public bool IsReplay => ReplayToken != 0;
        public bool IsGalleryReplay { get; }
        public ulong ReplayToken { get; }
        public DateTime ReplayClock { get; }

        public static LovePlusLoverTravelSession CreateReplay(ScenarioGameState sourceState,
            LovePlusProgressionState progression, LovePlusStoryModeState story, int slot, int eventIndex) =>
            new LovePlusLoverTravelSession(sourceState, progression, story, story.LoverTravel, progression.LoverMode.GirlId, slot, eventIndex, gallery: false);

        public static LovePlusLoverTravelSession CreateGalleryReplay(ScenarioGameState sourceState,
            LovePlusProgressionState progression, LovePlusStoryModeState story, LovePlusLoverTravelState archive,
            int girl, int slot, int eventIndex) =>
            new LovePlusLoverTravelSession(sourceState, progression, story, archive, girl, slot, eventIndex, gallery: true);

        public bool IsOvernightReplay => IsReplay && LovePlusLoverTravelTables.IsOvernight(Progression.LoverMode.GirlId, ReplayToken);
        public LovePlusPlayerProfile ReplayProfile => profile;

        private LovePlusLoverTravelSession(ScenarioGameState sourceState, LovePlusProgressionState progression,
            LovePlusStoryModeState story, LovePlusLoverTravelState archive, int girl, int slot, int eventIndex, bool gallery)
        {
            IsGalleryReplay = gallery;
            Archive = archive?.Copy() ?? throw new InvalidOperationException("Travel archive is missing.");
            var record = Archive.Record(girl, slot);
            if (record.status == 0 || (uint)eventIndex >= record.events.Length)
                throw new InvalidOperationException("That travel event is not archived.");
            var entry = record.events[eventIndex];
            var tokens = LovePlusLoverTravelTables.LogIndex(girl, record.kind);
            if (entry.script_index >= tokens.Length || tokens[entry.script_index] == 0 ||
                entry.location_offset > record.locations.Length || record.context.girl != girl)
                throw new FormatException("The travel event has an invalid script or input offset.");
            Kind = record.kind;
            ArchiveIndex = slot;
            Departure = LovePlusLoverTravelState.ReplayDeparture(record);
            ReplayClock = LovePlusLoverTravelState.ReplayClock(record, entry);
            ReplayToken = tokens[entry.script_index];
            recordedInputs = LovePlusLoverTravelInputRecorder.FromRecordedBytes(record.locations.Skip(entry.location_offset).ToArray());

            record.context.calling_names = record.calling_names ?? record.context.calling_names;
            record.context.record_50 = record.heroine_calling_name ?? record.context.record_50;
            if (gallery || record.original_profile_only)
            {
                // 42d700 overlays the archived Profile and names on the replay scene's copied owners.
                State = LovePlusLoverDiaryReplayContext.CopyWithTravelCallingNames(sourceState, record.context.calling_names);
                if (gallery && (!progression.LoverMode.IsActive || progression.LoverMode.GirlId != girl))
                {
                    var personality = record.context.shared?.native_personality ??
                        LovePlusNativePersonalityState.CreateFriend((uint)girl);
                    var galleryLover = LovePlusLoverModeState.CreateTravelGalleryProjection(girl, personality);
                    Progression = progression.CopyWithGalleryLover(galleryLover);
                }
                else
                    Progression = LovePlusLoverDiaryReplayContext.CopyProgressionForArchiveReplay(progression);
                if (record.context.record_50.HasValue)
                    Progression.LoverMode.SetCallingName(record.context.record_50.Value);
                profile = record.context.profile != null
                    ? LovePlusPlayerProfile.FromSnapshot(record.context.profile) : story.Profile;
            }
            else
            {
                using var owners = LovePlusLoverDiaryReplayContext.Apply(new LovePlusLoverArchiveSummaryState.Entry
                {
                    clock = LovePlusLoverArchiveSummaryState.EncodeClock(ReplayClock),
                    context = record.context,
                    record_30 = record.context.summary_record_30
                }, sourceState, progression, story.Profile);
                State = owners.State;
                Progression = owners.Progression;
                profile = owners.ReplayProfile;
            }
            // Gallery replay owns a private Player. An old file may lack its CameraWork
            // entirely; initialize the original constructor fields only on the replay copy.
            if (gallery && !LovePlusCameraWork.PlayerOwnerKeys().Any(key => State.TryReadNativeValue(key, out _)))
                LovePlusCameraWork.InitializeNewPlayer(State);
            Story = LovePlusStoryModeState.FromSnapshot(story.CaptureSnapshot());
            Process = new LovePlusLoverScriptProcessState(replay: 1);

            //5a006c applies the day outfit. Only 43(4) can replace it with header+d0.
            var day = entry.second_day;
            replayDayOutfit = record.outfits[day].Copy();
            replaySwimsuit = record.primary?.Copy() ?? new LovePlusCoordinateAppearance();
            var visible = replayDayOutfit.Copy();
            HomeOutfit = new LovePlusLoverTravelCoordinate.Prepared
            {
                Context = LovePlusLoverTravelStart.OutfitContext(Kind, day),
                Visible = visible,
                Casual = Progression.LoverMode.Appearance.casual_descriptor_0c?.Copy(),
                BodyStyle = LovePlusLoverDateAccessories.GetBody((uint)girl, visible.Cloth[0])?.style ?? -1,
                Coordinate = new LovePlusLoverDateCoordinate.Result { Appearance = visible }
            };
            HomeOpened = true;
        }

        public bool HasValidRecordedReplayChoice(int choiceCount) =>
            IsReplay && !IsDisposed && choiceCount > 0 && choiceCount <= byte.MaxValue &&
            recordedInputs != null && recordedInputs.HasByteInRange(1, (byte)choiceCount);

        public bool TryReadReplayChoice(ScenarioAsyncTicket ticket, out uint choice)
        {
            choice = 0;
            if (!IsReplay || IsDisposed || runtime?.Status != ScenarioRuntimeStatus.Suspended ||
                !ReferenceEquals(ticket, runtime.PendingTicket))
                throw new InvalidOperationException("Travel choice is not owned by this active replay.");
            if (ticket.Kind != ScenarioTicketKind.Choice || ticket.ChoiceListKind != ScenarioChoiceListKind.SceneData ||
                !ticket.HasValidChoiceCount || ticket.ChoiceResultEncoding != ScenarioChoiceResultEncoding.OneBased)
                throw new NotSupportedException("The original travel menu shape is unavailable.");
            //3e9af0 consumes one byte per poll. 241624 only closes on a valid choice.
            if (recordedInputs.ReadCursor >= recordedInputs.Count)
                throw new FormatException("The travel menu reached the end of its recorded input.");
            choice = recordedInputs.ReadByte();
            return choice > 0 && choice <= ticket.Payload;
        }
    }
}
