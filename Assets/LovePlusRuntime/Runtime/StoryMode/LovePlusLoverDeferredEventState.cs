using System;

namespace LovePlus.Scenario
{
    /// <summary>Private4b3260 overlay and4b5740 delta restoration. The caller
    /// must atomically publish its completed Diary and these returned roots.</summary>
    public sealed class LovePlusLoverDeferredEventState : IDisposable
    {
        private readonly ScenarioGameState baselineState;
        private readonly LovePlusLoverArchiveSummaryState.Entry baseline;
        private readonly LovePlusLoverDiaryContextSnapshot historyStart;
        private readonly LovePlusLoverDiaryReplayContext working;
        private readonly LovePlusPlayerProfile profile;
        private bool closed;
        public ScenarioGameState State { get { RequireOpen(); return working.State; } }
        public LovePlusProgressionState Progression { get { RequireOpen(); return working.Progression; } }
        public LovePlusPlayerProfile Profile { get { RequireOpen(); return working.ReplayProfile; } }
        public DateTime Clock { get { RequireOpen(); return working.SceneClock; } }

        public LovePlusLoverDeferredEventState(LovePlusLoverArchiveSummaryState.Entry selected,
            ScenarioGameState state, LovePlusProgressionState progression, LovePlusPlayerProfile profile, DateTime homeClock)
        {
            if (state == null || progression == null || profile == null) throw new ArgumentNullException();
            this.profile = profile;
            baselineState = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            var context = LovePlusLoverDiaryContextSnapshot.Capture(profile, progression, state);
            var clock = LovePlusLoverArchiveSummaryState.EncodeClock(homeClock);
            baseline = LovePlusLoverArchiveSummaryState.CreateCaptured(clock, clock, 0, 0, 0, context);
            working = LovePlusLoverDiaryReplayContext.Apply(selected, state, progression, profile);
            historyStart = LovePlusLoverDiaryContextSnapshot.Capture(profile, working.Progression, working.State);
        }

        public LovePlusLoverDiaryReplayContext Complete()
        {
            RequireOpen();
            var merged = LovePlusLoverDiaryDay.Copy(baseline);
            var target = merged.context;
            var initialIdentity = historyStart.shared?.native_personality;
            var baselineIdentity = target.shared?.native_personality;
            if (initialIdentity == null || baselineIdentity == null)
                throw new NotSupportedException("Deferred merge relationship identity is unavailable.");
            if (initialIdentity.girl == baselineIdentity.girl) Merge(target);
            //Use the actual working roots so unrelated flags, inventory, RNG
            //and counters retain their real script writes through restoration.
            var result = LovePlusLoverDiaryReplayContext.Apply(merged, working.State, working.Progression, profile);
            //The archive array can represent only all8 growth bytes. Preserve
            //each actual baseline observation when that array was incomplete.
            for (var axis = 0; axis < 4; axis++) for (var flag = 0; flag < 2; flag++)
            {
                var key = LovePlusOriginalAbilityEffectResolver.AbilityGrowthFlagStateKey(axis, flag);
                result.State.CopyNativeValueFrom(baselineState, key, key);
            }
            closed = true; working.Dispose();
            return result;
        }

        private void Merge(LovePlusLoverDiaryContextSnapshot target)
        {
            var currentNames = LovePlusLoverPlayerNameSession.CaptureArchive(working.State);
            for (var i = 0; i < 5; i++)
            {
                var value = Code(currentNames, i);
                if (value == Code(historyStart.calling_names, i)) continue;
                if (target.calling_names == null) target.calling_names = new LovePlusPlayerCallingNameArchive();
                if (target.calling_names.codes != null) target.calling_names.codes[i] = value;
                else
                {
                    if (target.calling_names.partial_codes == null) target.calling_names.partial_codes = new uint?[5];
                    target.calling_names.partial_codes[i] = value;
                }
            }
            if (!LovePlusLoverPlayerNameSession.TryReadEffectiveKind(working.State, out var currentKind) ||
                !LovePlusLoverPlayerNameSession.TryReadEffectiveKind(historyStart.calling_names, out var initialKind))
                throw new NotSupportedException("Deferred merge calling-name kind is unavailable.");
            if (currentKind != initialKind)
            {
                if (target.calling_names == null) target.calling_names = new LovePlusPlayerCallingNameArchive();
                target.calling_names.kind = currentKind;
            }
            if (target.abilities?.Length != 4 || historyStart.abilities?.Length != 4)
                throw new NotSupportedException("Deferred merge ability copy is unavailable.");
            var abilitiesState = ScenarioGameState.FromSnapshot(baselineState.CaptureSnapshot());
            var abilities = new LovePlusPlayerAbilityState(abilitiesState);
            for (var axis = 0; axis < 4; axis++)
            {
                if (!working.State.TryReadNativeValue(LovePlusNativeStateKeys.PlayerAbility((uint)axis), out var current))
                    throw new NotSupportedException("Deferred current ability is unavailable.");
                var delta = unchecked((short)(unchecked((short)current) - unchecked((short)historyStart.abilities[axis])));
                abilities.Set(axis, target.abilities[axis]);
                if (delta > 0) for (var flag = 0; flag < 2; flag++)
                    if (!abilitiesState.TryReadNativeValue(LovePlusOriginalAbilityEffectResolver.AbilityGrowthFlagStateKey(axis, flag), out _))
                        throw new NotSupportedException("Deferred positive ability merge requires actual baseline growth flags.");
                LovePlusOriginalAbilityEffectResolver.ApplyEffect(abilities, abilitiesState, axis, delta);
                target.abilities[axis] = abilities.Get(axis);
            }
            var currentType = working.Progression.FriendMode.MailCallbacks;
            if (historyStart.player_type == null || target.player_type == null ||
                !currentType.PersonalityKind.HasValue || !historyStart.player_type.kind.HasValue)
                throw new NotSupportedException("Deferred merge player-type records are unavailable.");
            if (currentType.PersonalityKind != historyStart.player_type.kind) target.player_type.kind = currentType.PersonalityKind;
            var type = new LovePlusFriendMailCallbackState();
            type.Restore(target.player_type.first, target.player_type.second);
            type.Add10(currentType.Value10 - historyStart.player_type.first);
            type.Add1C(currentType.Value1C - historyStart.player_type.second);
            target.player_type.first = type.Value10; target.player_type.second = type.Value1C;
            var currentLover = working.Progression.LoverMode.CaptureSnapshot();
            var currentPersonality = currentLover.shared?.native_personality;
            var from = historyStart.shared?.native_personality;
            var to = target.shared?.native_personality;
            if (currentPersonality == null || from == null || to == null || !currentLover.feeling.HasValue ||
                !historyStart.feeling.HasValue || !target.feeling.HasValue)
                throw new NotSupportedException("Deferred merge relationship fields are unavailable.");
            if (currentPersonality.kind != from.kind) to.kind = currentPersonality.kind;
            to.AddFirst(currentPersonality.first - from.first); to.AddSecond(currentPersonality.second - from.second);
            target.shared.character_type = to.kind; target.shared.axis_1c = to.first; target.shared.axis_28 = to.second;
            target.feeling = unchecked((short)(unchecked((short)target.feeling.Value) +
                unchecked((short)currentLover.feeling.Value) - unchecked((short)historyStart.feeling.Value)));
            // Older contexts may omit this byte. An unobserved byte that
            // remained unobserved produces no change to the live relationship.
            if (currentLover.shared.byte_50 != historyStart.record_50)
            {
                if (!currentLover.shared.byte_50.HasValue)
                    throw new NotSupportedException("Deferred merge lost the saved relationship byte.");
                target.record_50 = currentLover.shared.byte_50;
            }
        }

        private static uint Code(LovePlusPlayerCallingNameArchive names, int index) =>
            names?.codes?.Length == 5 ? names.codes[index] : names?.partial_codes?.Length == 5 && names.partial_codes[index].HasValue
                ? names.partial_codes[index].Value : throw new NotSupportedException("Deferred merge calling-name code is unavailable.");
        private void RequireOpen() { if (closed) throw new ObjectDisposedException(nameof(LovePlusLoverDeferredEventState)); }
        public void Dispose() { if (closed) return; closed = true; working.Dispose(); }
    }
}
