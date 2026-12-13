using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusRetrospectOwnerSnapshot
    {
        public LovePlusCalendarSnapshot calendar;
        public LovePlusOpeningProfileSnapshot opening_profile;
        public LovePlusPlayerActiveSnapshot player_active;
        public LovePlusLoginDayCounterSnapshot login_day_counter;
        public string profile_confession_date;
        public string profile_native_date;
        public uint? profile_girl;
        public LovePlusFriendScheduleHistorySnapshot actions;
        public LovePlusFriendModeSnapshot friend_mode;
        public LovePlusStoryModeSnapshot story;
        public LovePlusLoverWallet wallet;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public LovePlusLoverSleepSnapshot lover_current_sleep;
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool has_scheduled_event_checkpoint;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public uint? checkpoint_random_state;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public uint[] checkpoint_random_state_words;
        public ScenarioStateValue[] native_values;
        public int[] encounter_log;
    }

    [Serializable]
    public sealed class LovePlusRetrospectSnapshot
    {
        public int schema = 1;
        public bool active;
        // Only the inactive owner is stored here. The selected owner lives in
        // the ordinary runtime roots and uses their existing script/save path.
        public LovePlusRetrospectOwnerSnapshot inactive;
    }

    /// <summary>487ca4's independent Player/Clock/Profile/two Action owners,
    /// plus Mail's alternate bank. Shared flags, relationships and inventory
    /// continue in the ordinary roots; no whole-game rollback occurs on exit.</summary>
    public static class LovePlusRetrospectState
    {
        private static readonly HashSet<uint> OwnerKeys = BuildOwnerKeys();
        public static bool IsOwnerKey(uint key) => OwnerKeys.Contains(key);

        private static HashSet<uint> BuildOwnerKeys()
        {
            var keys = new HashSet<uint>
            {
                LovePlusProgressDayCounterState.CurrentKey,
                LovePlusPlayerEventCounterState.ValueKey,
                LovePlusPlayerEventCounterState.KnownKey,
                LovePlusPlayerEventCounterState.PreviousKey,
                LovePlusFriendModeMailReplyResolver.RetrospectSentInOwnerSlotKey
            };
            for (uint i = 0; i < 7; i++) keys.Add(0x4c510180u + i); //Player+3c names.
            for (uint i = 0; i < 6; i++) keys.Add(LovePlusLoverPlayerNameSession.DailyKnownKey + i);
            for (uint i = 0; i < 5; i++) keys.Add(0x4c510196u + i); //Same Player+3c custom fields.
            for (uint i = 0; i < 4; i++)
            {
                keys.Add(LovePlusNativeStateKeys.PlayerAbility(i));
                keys.Add(LovePlusNativeStateKeys.PlayerAbilityPrevious(i));
            }
            for (uint i = 0; i < 8; i++) keys.Add(0xa5fc0000u + i); // Player ability growth fields.
            keys.Add(LovePlusNativeStateKeys.StoryActionPoint);
            keys.Add(LovePlusNativeStateKeys.StoryFatiguePoint);
            for (uint i = 0; i < 19; i++) keys.Add(0xa5f67100u + i); // Player+30 kiss counters.
            keys.Add(0x4c510001u); keys.Add(0x4c510002u); // Player+30/+26; not shared History.
            for (uint i = 0; i < 16; i++) keys.Add(LovePlusLoverScriptDateHistory.KnownKey + i);
            for (uint i = 0; i < LovePlusLegacyKissPlayerState.KeyCount; i++) keys.Add(LovePlusLegacyKissPlayerState.FirstKey + i);
            keys.Add(0x4c540002u); keys.Add(0x4c540003u); // Player+14 marker.
            for (uint i = 0; i < 3; i++) keys.Add(0x4c540020u + i); // Player+14 travel return clock.
            keys.UnionWith(LovePlusCameraWork.PlayerOwnerKeys());
            var stats = LovePlusLoverStatisticsState.AvailabilityKey;
            foreach (var offset in new uint[] { 8, 9, 10, 11, 12, 13, 21, 25, 1056, 1057, 1080, 1081 })
                keys.Add(stats + offset);
            for (uint i = 0; i < 87; i++) keys.Add(LovePlusLoverStatisticsState.ContactKey + i);
            for (uint i = 0; i < 6; i++) keys.Add(LovePlusLoverStatisticsState.AttendanceKnownKey + i);
            for (uint i = 0; i < 4; i++) keys.Add(LovePlusLoverStatisticsState.LoginKnownKey + i);
            for (uint i = 0; i < 3; i++) keys.Add(stats + 1152 + i); // Clock+90/+94.
            for (uint i = 0; i < 7; i++) keys.Add(stats + 1216 + i); // Clock+10/+7c/+cc.
            return keys;
        }

        public static LovePlusRetrospectSnapshot Copy(LovePlusRetrospectSnapshot snapshot)
        {
            if (snapshot == null) return null;
            Validate(snapshot);
            return JsonConvert.DeserializeObject<LovePlusRetrospectSnapshot>(JsonConvert.SerializeObject(snapshot));
        }

        public static void Validate(LovePlusRetrospectSnapshot snapshot)
        {
            if (snapshot == null) return;
            var owner = snapshot.inactive;
            if (snapshot.schema != 1 || owner == null || owner.calendar == null ||
                owner.opening_profile == null || owner.player_active == null ||
                owner.friend_mode == null || owner.story == null || owner.native_values == null ||
                owner.encounter_log == null || owner.encounter_log.Length != 8 ||
                owner.native_values.Any(value => value == null || !IsOwnerKey(value.id)) ||
                owner.native_values.Select(value => value.id).Distinct().Count() != owner.native_values.Length ||
                owner.friend_mode.retrospect_mail_bank == snapshot.active ||
                (owner.lover_current_sleep != null && !snapshot.active) ||
                (owner.has_scheduled_event_checkpoint &&
                 (owner.story.phase != (int)LovePlusStoryModePhase.ExecutingScenario ||
                  (owner.checkpoint_random_state_words != null && owner.checkpoint_random_state_words.Length != 0 &&
                   owner.checkpoint_random_state_words.Length != 4))) ||
                (!owner.has_scheduled_event_checkpoint &&
                 (owner.checkpoint_random_state.HasValue || owner.checkpoint_random_state_words != null)))
                throw new FormatException("Invalid independent Retrospect owner snapshot.");
            LovePlusCalendarState.FromSnapshot(owner.calendar);
            LovePlusOpeningProfileState.FromSnapshot(owner.opening_profile);
            LovePlusPlayerActiveState.Restore(owner.player_active);
            LovePlusLoginDayCounterState.Restore(owner.login_day_counter);
            LovePlusFriendScheduleHistoryState.FromSnapshot(owner.actions);
            LovePlusFriendModeState.FromSnapshot(owner.friend_mode);
            LovePlusStoryModeState.FromSnapshot(owner.story);
            owner.wallet?.Validate();
            if (owner.lover_current_sleep != null)
                LovePlusLoverSleepSession.Restore(owner.lover_current_sleep);
        }

        internal static LovePlusRetrospectOwnerSnapshot Capture(LovePlusProgressionState progression,
            ScenarioGameState state, LovePlusStoryModeState story) =>
            CaptureWithCheckpoint(progression, state, story, false);

        internal static LovePlusRetrospectOwnerSnapshot CaptureWithCheckpoint(LovePlusProgressionState progression,
            ScenarioGameState state, LovePlusStoryModeState story, bool hasScheduledEventCheckpoint)
        {
            var p = progression.CaptureSnapshot();
            var s = state.CaptureSnapshot();
            return new LovePlusRetrospectOwnerSnapshot
            {
                calendar = p.calendar, opening_profile = p.opening_profile, player_active = p.player_active,
                login_day_counter = p.login_day_counter, profile_confession_date = p.profile_confession_date,
                profile_native_date = p.profile_native_date,
                profile_girl = p.profile_girl,
                actions = p.friend_schedule_history, friend_mode = p.friend_mode, story = story.CaptureSnapshot(),
                wallet = p.lover_mode.wallet?.Copy(),
                lover_current_sleep = progression.IsRetrospectActive || p.lover_mode.sleep == null
                    ? null : LovePlusLoverSleepSession.Restore(p.lover_mode.sleep).CreateSnapshot(),
                has_scheduled_event_checkpoint = hasScheduledEventCheckpoint,
                checkpoint_random_state = hasScheduledEventCheckpoint ? (uint?)s.random_state : null,
                checkpoint_random_state_words = hasScheduledEventCheckpoint && s.random_state_words != null
                    ? (uint[])s.random_state_words.Clone() : null,
                encounter_log = (int[])s.encounter_log.Clone(),
                native_values = s.native_values.Where(value => IsOwnerKey(value.id)).ToArray()
            };
        }

        internal static void Apply(LovePlusRetrospectOwnerSnapshot owner, LovePlusProgressionSnapshot p,
            ScenarioGameState state)
        {
            // Mail+4108 and generated phrase history are shared by both banks.
            var sharedMail = p.friend_mode;
            p.calendar = owner.calendar; p.opening_profile = owner.opening_profile;
            p.player_active = owner.player_active; p.login_day_counter = owner.login_day_counter;
            p.profile_confession_date = owner.profile_confession_date; p.friend_schedule_history = owner.actions;
            p.profile_native_date = owner.profile_native_date;
            p.profile_girl = owner.profile_girl;
            p.friend_mode = owner.friend_mode;
            p.friend_mode.contact_mail_flags = sharedMail.contact_mail_flags;
            p.friend_mode.contact_mail_receipt_history = sharedMail.contact_mail_receipt_history;
            p.friend_mode.generated_mail_history = (byte[])sharedMail.generated_mail_history.Clone();
            p.lover_mode.wallet = owner.wallet?.Copy();
            p.lover_mode.sleep = owner.lover_current_sleep == null
                ? null : LovePlusLoverSleepSession.Restore(owner.lover_current_sleep).CreateSnapshot();
            var s = state.CaptureSnapshot();
            s.native_values = s.native_values.Where(value => !IsOwnerKey(value.id)).Concat(owner.native_values).ToArray();
            s.encounter_log = (int[])owner.encounter_log.Clone();
            if (owner.has_scheduled_event_checkpoint)
            {
                if (owner.checkpoint_random_state.HasValue)
                    s.random_state = owner.checkpoint_random_state.Value;
                if (owner.checkpoint_random_state_words != null)
                    s.random_state_words = (uint[])owner.checkpoint_random_state_words.Clone();
            }
            state.RestoreSnapshot(s);
        }

        internal static LovePlusLoadedSave SelectBank(LovePlusLoadedSave source, bool retrospect,
            bool sourceHasCheckpoint = false)
        {
            if (source.Progression.IsRetrospectActive == retrospect) return source;
            var selected = Copy(source.Progression.Retrospect) ??
                throw new NotSupportedException("This save did not retain the inactive mode owners.");
            var state = ScenarioGameState.FromSnapshot(source.ScenarioState.CaptureSnapshot());
            var inactive = CaptureWithCheckpoint(source.Progression, state, source.StoryMode, sourceHasCheckpoint);
            var p = source.Progression.CaptureSnapshot();
            Apply(selected.inactive, p, state);
            // 004a33d8 -> 00268ddc restores mode 3 -> 2 on Normal Lover Mode entry;
            // 004a3d34 restores mode 2 -> 3 on Retrospect Mode entry/resume.
            if (!retrospect && p.lover_mode != null && p.lover_mode.native_mode == 3)
                p.lover_mode.native_mode = 2;
            else if (retrospect && p.lover_mode != null && p.lover_mode.native_mode == 2)
                p.lover_mode.native_mode = 3;
            p.retrospect = new LovePlusRetrospectSnapshot { active = retrospect, inactive = inactive };
            return new LovePlusLoadedSave(source.Revision, source.SavedAtUtc,
                LovePlusProgressionState.FromSnapshot(p), state, LovePlusStoryModeState.FromSnapshot(selected.inactive.story), source.Guide);
        }

        internal static LovePlusRetrospectOwnerSnapshot Create(DateTime now, LovePlusPlayerProfile profile)
        {
            var progression = new LovePlusProgressionState(1, originalDate:
                LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(now.AddDays(-1), 1), observedDate: now, friendDayKind: 1);
            var state = new ScenarioGameState();
            new LovePlusProgressDayCounterState(state).ResetForMode();
            new LovePlusPlayerAbilityState(state).InitializeOriginalDefaults();
            new LovePlusLoverStatisticsState(state).InitializeNewSave();
            LovePlusRenewalKissStatistics.InitializeNewPlayer(state);
            LovePlusLoverPlayerNameSession.InitializeNativeConstructor(state);
            LovePlusCameraWork.InitializeNewPlayer(state);
            new LovePlusPlayerEventCounterState(state).InitializeNewPlayer();
            new LovePlusLoverScriptDateHistory(state).InitializeNewSave();
            state.WriteNativeValue(0x4c510001u, 1); state.WriteNativeValue(0x4c510002u, 0);
            new LovePlusLoverClockRecoveryState(state).ClearPlayerClockMarker();
            var story = new LovePlusStoryModeState(profile);
            story.BeginOpening(); story.CompleteOpening();
            var owner = Capture(progression, state, story);
            owner.friend_mode.retrospect_mail_bank = true;
            owner.wallet = LovePlusLoverWallet.CreateNew();
            return owner;
        }
    }
}
