using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Extra Player/Friend records for narrow activities that already
    /// own a State/Lover transaction. Only fields changed by the script's
    /// parameter commands are published after that activity commits.</summary>
    public sealed class LovePlusRelationshipParameterTransaction
    {
        private static readonly string[] FriendFields = { "feeling", "feeling_previous", "native_personality" };
        private static readonly string[] LoverFields = { "feeling", "feeling_previous", "friendship", "friendship_previous", "shared" };
        private static readonly string[] AxisFields = { "mail_callback_value_10", "mail_callback_value_1c", "mail_callback_previous_10", "mail_callback_previous_1c" };
        private readonly LovePlusProgressionState source;
        private readonly LovePlusLoverModeState sourceLover;
        private readonly LovePlusProgressionState work;
        private readonly JObject sourceBefore, workBefore;
        private readonly JObject sourceLoverBefore, loverBefore;
        private readonly JObject sourceAxesBefore, axesBefore;
        private bool validated, committed;
        private ScenarioGameState pendingMailPulse;
        private JObject expectedMailPublication;
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ScenarioGameState, object> acceptedMailPulses = new();

        public LovePlusLoverModeState Lover { get; }
        public LovePlusFriendMailCallbackState PlayerAxes { get; }
        public bool IsCommitted => committed;
        private readonly LovePlusHairLengthRequestWrites hairLengthRequests;
        private readonly LovePlusFriendStateWrites friendStateWrites;
        public LovePlusRelationshipState Friends(uint girl) => work.Relationship(girl);

        public LovePlusRelationshipParameterTransaction(LovePlusProgressionState progression,
            LovePlusLoverModeState workingLover = null, LovePlusFriendMailCallbackState workingPlayerAxes = null)
        {
            source = progression ?? throw new ArgumentNullException(nameof(progression));
            sourceLover = progression.LoverMode;
            //This is an in-memory parameter work area, including when its
            //phone runs under an executing Home event. It does not serialize
            //that parent's continuation or relax the actual disk-save gate.
            work = LovePlusProgressionState.FromSnapshot(progression.CaptureMailPulseSnapshot());
            Lover = workingLover == null || ReferenceEquals(workingLover, sourceLover) ? work.LoverMode : workingLover;
            PlayerAxes = workingPlayerAxes == null || ReferenceEquals(workingPlayerAxes, source.FriendMode.MailCallbacks)
                ? work.FriendMode.MailCallbacks : workingPlayerAxes;
            hairLengthRequests = new LovePlusHairLengthRequestWrites(sourceLover, Lover);
            friendStateWrites = new LovePlusFriendStateWrites(source, work);
            sourceBefore = Snapshot(source); workBefore = Snapshot(work);
            sourceLoverBefore = JObject.FromObject(sourceLover.CaptureSnapshot());
            loverBefore = JObject.FromObject(Lover.CaptureSnapshot());
            sourceAxesBefore = Axes(source.FriendMode.MailCallbacks); axesBefore = Axes(PlayerAxes);
        }

        public LovePlusRelationshipParameterCommands.Inputs CreateInputs(ScenarioGameState state,
            byte replay, int contextMode, Action validate = null) => new LovePlusRelationshipParameterCommands.Inputs
        {
            Replay = replay, ContextMode = contextMode, Lover = Lover, Friends = Friends,
            PlayerState = state, PlayerAxes = PlayerAxes, HairLengthRequests = hairLengthRequests,
            FriendStateWrites = friendStateWrites, Validate = () =>
            {
                if (committed) throw new InvalidOperationException("The relationship parameter work has committed.");
                validate?.Invoke();
            }
        };

        //Call immediately before the enclosing transaction publishes. Its own
        //legal appointment/manager/callback changes can then occur before Commit.
        public void ValidateCommit()
        {
            if (committed) throw new InvalidOperationException("Parameter work was already committed.");
            if (pendingMailPulse != null) throw new InvalidOperationException("The MailHost pulse has not published.");
            ValidateSourceParameters();
            hairLengthRequests.ValidateCommit();
            friendStateWrites.ValidateCommit();
            validated = true;
        }

        private void ValidateSourceParameters()
        {
            if (!ReferenceEquals(source.LoverMode, sourceLover))
                throw new InvalidOperationException("The source Relationship owner was replaced.");
            var current = Snapshot(source);
            RequireSourceParameters(current);
        }

        private void RequireSourceParameters(JObject current)
        {
            for (var girl = 0; girl < 3; girl++)
                RequireEqual(Project((JObject)sourceBefore["relationships"][girl], FriendFields),
                    Project((JObject)current["relationships"][girl], FriendFields));
            RequireEqual(Project(sourceLoverBefore, LoverFields), Project((JObject)current["lover_mode"], LoverFields));
            RequireEqual(sourceAxesBefore, Project((JObject)current["friend_mode"], AxisFields));
        }

        //Only the real Skip MailHost before/after-publication pair may move
        //the source baseline while this phone's private records remain live.
        public void ValidateMailPulse(ScenarioGameState prepared)
        {
            if (validated || committed || pendingMailPulse != null || prepared == null || acceptedMailPulses.TryGetValue(prepared, out _) ||
                prepared.MailPulseProgressionBefore == null ||
                prepared.MailPulseProgressionAfter == null)
                throw new InvalidOperationException("Parameter mail publication requires a sealed active pulse.");
            ValidateSourceParameters();
            var before = LovePlusProgressionState.FromSnapshot(prepared.MailPulseProgressionBefore);
            RequireSourceParameters(Snapshot(before));
            var after = LovePlusProgressionState.FromSnapshot(prepared.MailPulseProgressionBefore);
            prepared.ApplyMailParameterWrites(after.LoverMode, after.FriendMode.MailCallbacks, after.Relationship);
            RequireMailParameters(Snapshot(after), Snapshot(LovePlusProgressionState.FromSnapshot(prepared.MailPulseProgressionAfter)));
            //Publish uses a borrowed Lover and restores callback scalars. Its
            //Friend merge executes AddFeeling once even for an unchanged girl.
            if (prepared.MailPulsePublishesProgression)
            {
                before.LoverMode.ApplyMailPulse(after.LoverMode);
                var axes = after.FriendMode.MailCallbacks;
                before.FriendMode.MailCallbacks.Restore(axes.Value10, axes.Value1C, axes.Previous10, axes.Previous1C);
                for (uint girl = 0; girl < 3; girl++)
                    before.Relationship(girl).AddFeeling(after.Relationship(girl).Feeling - before.Relationship(girl).Feeling);
            }
            expectedMailPublication = Snapshot(before);
            pendingMailPulse = prepared;
        }

        public void AcceptMailPulse(ScenarioGameState prepared)
        {
            if (validated || committed || prepared == null || !ReferenceEquals(prepared, pendingMailPulse) ||
                !ReferenceEquals(source.LoverMode, sourceLover))
                throw new InvalidOperationException("Parameter mail publication belongs to another pulse or retired owner.");
            var current = Snapshot(source);
            RequireMailParameters(expectedMailPublication, current);
            //Replay actual setters, not liveAfter-liveBefore: a saturated
            //live255 +1 must still add1 to a lower private89/119 value.
            prepared.ApplyMailParameterWrites(Lover, PlayerAxes, Friends);
            RebaseMailWorkBaseline(prepared);
            for (var girl = 0; girl < 3; girl++)
                CopyFields((JObject)sourceBefore["relationships"][girl], (JObject)current["relationships"][girl], FriendFields);
            CopyFields(sourceLoverBefore, (JObject)current["lover_mode"], LoverFields);
            CopyFields(sourceAxesBefore, (JObject)current["friend_mode"], AxisFields);
            acceptedMailPulses.Add(prepared, new object());
            expectedMailPublication = null;
            pendingMailPulse = null;
        }

        private void RebaseMailWorkBaseline(ScenarioGameState prepared)
        {
            //The diff baseline must observe the same ordered mail setters.
            //Otherwise89(-1),mail(+1) can return to the original value and
            //look unchanged, although live only received the mail's+1.
            var snapshot = workBefore.ToObject<LovePlusProgressionSnapshot>();
            for (var girl = 0; girl < 3; girl++)
                snapshot.relationships[girl].feeling_previous = (int?)workBefore["relationships"][girl]["feeling_previous"];
            var baseline = LovePlusProgressionState.FromSnapshot(snapshot);
            var baselineLover = LovePlusLoverModeState.FromSnapshot(loverBefore.ToObject<LovePlusLoverModeSnapshot>());
            var baselineAxes = new LovePlusFriendMailCallbackState();
            baselineAxes.Restore((int)axesBefore[AxisFields[0]], (int)axesBefore[AxisFields[1]],
                (int?)axesBefore[AxisFields[2]], (int?)axesBefore[AxisFields[3]]);
            prepared.ApplyMailParameterWrites(baselineLover, baselineAxes, baseline.Relationship);
            var changed = Snapshot(baseline);
            var feelingFields = new[] { "feeling", "feeling_previous" };
            for (var girl = 0; girl < 3; girl++)
                CopyFields((JObject)workBefore["relationships"][girl], (JObject)changed["relationships"][girl], feelingFields);
            //Retain the invitation's own startup baseline. It need not equal
            //the live source, and no appointment/appearance fields move here.
            CopyFields(loverBefore, JObject.FromObject(baselineLover.CaptureSnapshot()), feelingFields);
            CopyFields(axesBefore, Axes(baselineAxes), new[] { AxisFields[0], AxisFields[2] });
        }

        private static void RequireMailParameters(JObject expected, JObject actual)
        {
            for (var girl = 0; girl < 3; girl++)
                RequireEqual(Project((JObject)expected["relationships"][girl], FriendFields),
                    Project((JObject)actual["relationships"][girl], FriendFields));
            RequireEqual(Project((JObject)expected["lover_mode"], LoverFields), Project((JObject)actual["lover_mode"], LoverFields));
            RequireEqual(Project((JObject)expected["friend_mode"], AxisFields), Project((JObject)actual["friend_mode"], AxisFields));
        }

        private static void CopyFields(JObject target, JObject value, string[] fields)
        {
            foreach (var field in fields) target[field] = value[field]?.DeepClone();
        }

        public void Commit()
        {
            if (committed || !validated)
                throw new InvalidOperationException("Parameter publication requires a validated enclosing commit.");
            //Use the latest source as the merge base. In particular an unchanged
            //private Feeling must not overwrite the invitation's normal outcome.
            var merged = Snapshot(source);
            var changed = Snapshot(work);
            for (var girl = 0; girl < 3; girl++)
                MergeFields((JObject)merged["relationships"][girl], (JObject)workBefore["relationships"][girl],
                    (JObject)changed["relationships"][girl], FriendFields);
            var lover = (JObject)merged["lover_mode"];
            MergeLover(lover, loverBefore, JObject.FromObject(Lover.CaptureSnapshot()));
            MergeFields((JObject)merged["friend_mode"], axesBefore, Axes(PlayerAxes), AxisFields);
            //Validate every prepared record before changing the live objects.
            var snapshot = merged.ToObject<LovePlusProgressionSnapshot>();
            //Friend previous is a RAM scalar, excluded from the native save
            //codec. Preserve it across this in-memory transaction explicitly.
            for (var girl = 0; girl < 3; girl++)
                snapshot.relationships[girl].feeling_previous = (int?)merged["relationships"][girl]["feeling_previous"];
            var prepared = LovePlusProgressionState.FromSnapshot(snapshot);
            for (uint girl = 0; girl < 3; girl++)
                source.Relationship(girl).PrepareParameterAxes(prepared.Relationship(girl), friendStateWrites.OwnsPersonality(girl));
            for (uint girl = 0; girl < 3; girl++)
                source.Relationship(girl).CommitParameterFieldsFrom(prepared.Relationship(girl), friendStateWrites.OwnsPersonality(girl));
            sourceLover.CommitParameterFieldsFrom(prepared.LoverMode);
            hairLengthRequests.Commit();
            friendStateWrites.Commit();
            var axes = prepared.FriendMode.MailCallbacks;
            source.FriendMode.MailCallbacks.Restore(axes.Value10, axes.Value1C, axes.Previous10, axes.Previous1C);
            committed = true;
        }

        private static JObject Snapshot(LovePlusProgressionState value)
        {
            var result = JObject.FromObject(value.CaptureMailPulseSnapshot());
            for (uint girl = 0; girl < 3; girl++)
                result["relationships"][(int)girl]["feeling_previous"] = value.Relationship(girl).PreviousFeeling.HasValue
                    ? new JValue(value.Relationship(girl).PreviousFeeling.Value) : JValue.CreateNull();
            return result;
        }
        private static JObject Axes(LovePlusFriendMailCallbackState value) => new JObject
        {
            [AxisFields[0]] = value.Value10, [AxisFields[1]] = value.Value1C,
            [AxisFields[2]] = value.Previous10.HasValue ? new JValue(value.Previous10.Value) : JValue.CreateNull(),
            [AxisFields[3]] = value.Previous1C.HasValue ? new JValue(value.Previous1C.Value) : JValue.CreateNull()
        };
        private static JObject Project(JObject value, string[] fields)
        {
            var result = new JObject();
            foreach (var field in fields) result[field] = value[field]?.DeepClone();
            return result;
        }
        private static void RequireEqual(JToken expected, JToken actual)
        {
            if (!JToken.DeepEquals(expected, actual))
                throw new InvalidOperationException("Live relationship parameters changed during the script.");
        }
        private static void MergeLover(JObject target, JObject before, JObject after)
        {
            MergeFields(target, before, after, new[] { "feeling", "feeling_previous", "friendship", "friendship_previous" });
            //94/95 touch these fields of the existing shared relationship only.
            //Other shared bytes, appearance, inventory and appointments belong
            //to the surrounding activity, including its post-script outcomes.
            if (before["shared"] is JObject b && after["shared"] is JObject a && target["shared"] is JObject t)
                MergeFields(t, b, a, new[] { "axis_1c", "axis_28", "native_personality" });
        }
        private static void MergeFields(JObject target, JObject before, JObject after, string[] fields)
        {
            foreach (var field in fields)
            {
                var b = before[field]; var a = after[field];
                if (JToken.DeepEquals(b, a)) continue;
                if (b is JObject bo && a is JObject ao && target[field] is JObject to)
                {
                    foreach (var property in ao.Properties())
                        MergeFields(to, bo, ao, new[] { property.Name });
                }
                else target[field] = a?.DeepClone();
            }
        }
    }
}
