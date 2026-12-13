using System;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Opt-in publication of the Friend fields written by this batch.
    /// A phone/Quiz cancellation drops the journal with its private records.</summary>
    public sealed class LovePlusFriendStateWrites
    {
        private readonly LovePlusProgressionState source, work;
        private readonly JObject[] before = new JObject[3];
        private readonly LovePlusFriendStateCommands.Changes[] writes = new LovePlusFriendStateCommands.Changes[3];
        private bool validated, committed;
        public LovePlusFriendStateWrites(LovePlusProgressionState source, LovePlusProgressionState work)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
            this.work = work ?? throw new ArgumentNullException(nameof(work));
            for (uint girl = 0; girl < 3; girl++) before[girl] = Fields(source.Relationship(girl));
        }
        public void RecordWrite(uint girl, LovePlusFriendStateCommands.Changes fields)
        {
            ValidateOwner();
            if (girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            writes[girl] |= fields;
        }
        public void ValidateOwner()
        {
            if (validated || committed) throw new InvalidOperationException("Friend work has begun publication or retired.");
        }
        public void ValidateCommit()
        {
            if (committed) throw new InvalidOperationException("Friend work already published.");
            for (uint girl = 0; girl < 3; girl++)
            {
                if (!JToken.DeepEquals(Select(before[girl], writes[girl]), Select(Fields(source.Relationship(girl)), writes[girl])))
                    throw new InvalidOperationException("The source Friend fields changed during this activity.");
                if (OwnsPersonality(girl))
                {
                    var personality = Fields(work.Relationship(girl))["native_personality"];
                    foreach (var field in new[] { "girl", "first_lower", "first_upper", "second_lower", "second_upper" })
                        if (!JToken.DeepEquals(before[girl]["native_personality"]?[field], personality?[field]))
                            throw new InvalidOperationException("300 cannot publish personality identity or scalar bounds.");
                }
            }
            validated = true;
        }
        internal bool OwnsPersonality(uint girl) => (writes[girl] & LovePlusFriendStateCommands.Changes.Personality) != 0;
        public void Commit()
        {
            if (!validated || committed) throw new InvalidOperationException("Friend work requires a validated enclosing commit.");
            for (uint girl = 0; girl < 3; girl++)
                source.Relationship(girl).CommitFriendStateFieldsFrom(work.Relationship(girl), writes[girl]);
            committed = true;
        }
        private static JObject Fields(LovePlusRelationshipState friend)
        {
            var fields = JObject.FromObject(friend.CaptureSnapshot());
            fields["tokimeki_previous"] = friend.PreviousTokimeki;
            fields["encounter_count_previous"] = friend.PreviousEncounterCount;
            fields["character_type_points_previous"] = JArray.FromObject(friend.PreviousCharacterTypePoints);
            return fields;
        }
        private static JObject Select(JObject record, LovePlusFriendStateCommands.Changes fields)
        {
            var selected = new JObject();
            void Add(string name) { selected[name] = record[name]?.DeepClone(); }
            if ((fields & LovePlusFriendStateCommands.Changes.Affection) != 0) { Add("tokimeki"); Add("native_candidate_score"); Add("tokimeki_previous"); }
            if ((fields & LovePlusFriendStateCommands.Changes.Encounter) != 0) { Add("encounter_count"); Add("encounter_count_previous"); }
            for (var axis = 0; axis < 4; axis++)
                if (((int)fields & (4 << axis)) != 0) { selected["point" + axis] = record["character_type_points"][axis].DeepClone(); selected["previous" + axis] = record["character_type_points_previous"][axis].DeepClone(); }
            if ((fields & LovePlusFriendStateCommands.Changes.Personality) != 0) { Add("character_type"); Add("native_personality"); }
            if ((fields & LovePlusFriendStateCommands.Changes.Phase) != 0) Add("character_type_change_state");
            return selected;
        }
    }
}
