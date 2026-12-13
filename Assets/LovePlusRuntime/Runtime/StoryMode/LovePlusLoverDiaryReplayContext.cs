using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Original3a8804 overlays on private copies of the current
    /// environment. A summary is not a whole game-state or Profile snapshot.</summary>
    public sealed class LovePlusLoverDiaryReplayContext : IDisposable
    {
        private readonly ScenarioGameState state;
        private readonly LovePlusProgressionState progression;
        private readonly LovePlusPlayerProfile profile;
        private readonly short[] recordedAbilities;
        private bool disposed;
        public ScenarioGameState State { get { RequireOpen(); return state; } }
        public LovePlusProgressionState Progression { get { RequireOpen(); return progression; } }
        public LovePlusPlayerProfile ReplayProfile { get { RequireOpen(); return profile; } }
        public DateTime SceneClock { get; }
        public int SourceGirlId { get; }
        public int TargetGirlId { get; }
        public int? RoomStyle { get; }
        public IReadOnlyList<string> MissingFields { get; }

        private LovePlusLoverDiaryReplayContext(ScenarioGameState state, LovePlusProgressionState progression,
            LovePlusPlayerProfile profile, DateTime clock, int sourceGirl, int targetGirl,
            int? roomStyle, short[] abilities, List<string> missing)
        {
            this.state = state; this.progression = progression; this.profile = profile;
            SceneClock = clock; SourceGirlId = sourceGirl; TargetGirlId = targetGirl;
            RoomStyle = roomStyle; recordedAbilities = abilities;
            MissingFields = missing.AsReadOnly();
        }

        public static LovePlusLoverDiaryReplayContext Apply(LovePlusLoverArchiveSummaryState.Entry entry,
            ScenarioGameState currentState, LovePlusProgressionState currentProgression, LovePlusPlayerProfile currentProfile)
        {
            if (entry == null || currentState == null || currentProgression == null || currentProfile == null)
                throw new ArgumentNullException();
            if (!entry.clock.HasValue || entry.context == null)
                throw new NotSupportedException("The recorded summary clock or context is unavailable.");
            var source = entry.context;
            if (source.abilities?.Length != 4 || source.player_type == null || source.shared == null)
                throw new NotSupportedException("Recorded player abilities, player type or relationship copy is unavailable.");
            LovePlusLoverDiaryDay.ValidateContext(source);
            if (source.girl < 0 || source.girl >= 3)
                throw new FormatException("Invalid recorded source girl.");
            if (!currentProgression.LoverMode.IsActive)
                throw new NotSupportedException("Diary replay requires the current active Lover owner.");
            var snapshot = currentProgression.CaptureSnapshot();
            var target = snapshot.lover_mode;
            if (target.shared?.native_personality == null)
                throw new NotSupportedException("The destination relationship personality bounds are unavailable.");
            var missing = new List<string>();
            //This is the real native103/setMyRoom owner+30, not game mode.
            //An absent historical record clears the private mapped value; it
            //does not silently retain the current room as archived history.
            int? roomStyle = null;
            if (entry.record_30.HasValue)
            {
                if (entry.record_30 > 2) throw new NotSupportedException("Recorded room style is outside the supported original choices.");
                roomStyle = (int)entry.record_30.Value;
            }
            else missing.Add("room_style");
            snapshot.opening_profile.room_style = roomStyle ?? -1;
            var native = currentState.CaptureSnapshot();
            var values = native.native_values.ToDictionary(item => item.id, item => item.value);
            var roomKey = LovePlusNativeStateKeys.NativeCommandValue(103);
            values.Remove(roomKey); //The old generic103 cache must not retain a different current room.
            if (roomStyle.HasValue) values[roomKey] = (uint)roomStyle.Value;
            var abilities = new short[4];
            for (var axis = 0; axis < 4; axis++)
            {
                //3e33ec passes a signed16 current through the destination's
                //original0..255 scalar. Its previous value is not source data.
                abilities[axis] = (short)Math.Max(0, Math.Min(255, (int)unchecked((short)source.abilities[axis])));
                var currentKey = LovePlusNativeStateKeys.PlayerAbility((uint)axis);
                var previousKey = LovePlusNativeStateKeys.PlayerAbilityPrevious((uint)axis);
                if (values.TryGetValue(currentKey, out var before)) values[previousKey] = unchecked((uint)(short)before);
                else values.Remove(previousKey); //An unknown target is not a known zero scalar.
                values[currentKey] = (uint)abilities[axis];
                for (var flag = 0; flag < 2; flag++)
                {
                    var key = LovePlusOriginalAbilityEffectResolver.AbilityGrowthFlagStateKey(axis, flag);
                    if (source.ability_flags == null) values.Remove(key);
                    else values[key] = source.ability_flags[axis * 2 + flag];
                }
            }
            if (source.ability_flags == null) missing.Add("ability_growth_flags");
            ApplyNames(source.calling_names, currentState, values, missing);
            var playerType = source.player_type;
            playerType.Validate();
            var friend = snapshot.friend_mode;
            friend.mail_callback_previous_10 = friend.mail_callback_value_10;
            friend.mail_callback_previous_1c = friend.mail_callback_value_1c;
            friend.mail_callback_value_10 = playerType.first;
            friend.mail_callback_value_1c = playerType.second;
            friend.player_personality_kind = playerType.kind;
            friend.player_personality_change = playerType.change;
            if (!playerType.kind.HasValue || !playerType.change.HasValue) missing.Add("player_type_metadata");
            ApplyRelationship(source, target, currentProgression.LoverMode.GirlId, missing);
            native.native_values = values.Select(pair => new ScenarioStateValue { id = pair.Key, value = pair.Value }).ToArray();
            var resultState = ScenarioGameState.FromSnapshot(native);
            var resultProgression = RestoreForArchiveReplay(snapshot);
            DateTime clock;
            try
            {
                clock = new DateTime(2000, 1, 1).AddTicks(checked(unchecked((long)entry.clock.Value) * TimeSpan.TicksPerMillisecond));
            }
            catch (Exception e) when (e is OverflowException || e is ArgumentOutOfRangeException)
            { throw new FormatException("Invalid recorded scene clock.", e); }
            //No Player+0c/Profile copy exists in3a8804. Inventory, modifier
            //owners, flags, calendars, names/birthday text and global RNG stay
            //the current environment, with independent ownership here.
            return new LovePlusLoverDiaryReplayContext(resultState, resultProgression, currentProfile,
                clock, source.girl, target.girl_id, roomStyle, abilities, missing);
        }

        private static void ApplyRelationship(LovePlusLoverDiaryContextSnapshot source,
            LovePlusLoverModeSnapshot target, int scopeGirl, List<string> missing)
        {
            var from = source.shared;
            var archived = from.native_personality;
            if (archived == null)
                throw new NotSupportedException("Recorded relationship personality copy is unavailable.");
            var destination = target.shared.native_personality.Copy();
            //26b5e4 initializes the destination for the present scene girl,
            //then26b7f0 copies current axes and source identity through the
            //destination's unchanged bounds. The resulting previous axes are
            //those produced by the actual natural-type reset.
            destination.girl = scopeGirl;
            destination.change = 0;
            destination.SetObservedType(scopeGirl == 2 ? 2 : 3);
            destination.AddFirst(archived.first - destination.first);
            destination.AddSecond(archived.second - destination.second);
            destination.kind = archived.kind; destination.pending = archived.pending;
            destination.girl = archived.girl; destination.change = archived.change;
            //record+38 is also top-level owner+230. The native copy therefore
            //changes the active girl to the recorded identity after selecting
            //the destination by its pre-copy identity.
            target.girl_id = destination.girl;
            target.shared = new LovePlusLoverTransitionSource
            {
                native_personality = destination, character_type = destination.kind,
                axis_1c = destination.first, axis_28 = destination.second,
                change_byte = destination.change, pending_type = destination.pending,
                byte_40 = from.byte_40,
                //26abd0 reads that same copied record+38/owner+230 identity.
                byte_50 = source.record_50.HasValue ? (byte?)(source.record_50 >=
                    (destination.girl == 2 ? 49 : 45) ? 0 : source.record_50.Value) : null
            };
            target.feeling_previous = target.feeling;
            target.feeling = source.feeling.HasValue
                ? (int?)Math.Max(0, Math.Min(255, (int)unchecked((short)source.feeling.Value))) : null;
            if (!source.feeling.HasValue) missing.Add("lover_feeling");
            if (!source.record_50.HasValue) missing.Add("lover_record_50");
            if (!from.byte_40.HasValue) missing.Add("lover_record_40");
        }

        internal static ScenarioGameState CopyWithTravelCallingNames(ScenarioGameState current,
            LovePlusPlayerCallingNameArchive source)
        {
            var native = current.CaptureSnapshot();
            var values = native.native_values.ToDictionary(item => item.id, item => item.value);
            ApplyNames(source, current, values, new List<string>());
            // 3DS savedata3 travel records store calling-name codes/kind/custom
            // fields without the live save's daily cooldown array (42d700 leaves
            // the private replay owner's temporary override byte cleared).
            if (source != null && source.daily == null && source.partial_daily == null &&
                source.codes != null && source.kind.HasValue)
            {
                for (uint i = 0; i < 5; i++)
                    values[LovePlusLoverPlayerNameSession.DailyValuesKey + i] = 0;
                values[LovePlusLoverPlayerNameSession.DailyKnownKey] = 1;
            }
            native.native_values = values.Select(pair => new ScenarioStateValue { id = pair.Key, value = pair.Value }).ToArray();
            return ScenarioGameState.FromSnapshot(native);
        }

        private static void ApplyNames(LovePlusPlayerCallingNameArchive source, ScenarioGameState current,
            Dictionary<uint, uint> values, List<string> missing)
        {
            const uint known = 0x4c510180, codes = known + 1, kind = known + 6, custom = 0x4c510196;
            var owned = new[] { known, kind, LovePlusLoverPlayerNameSession.DailyKnownKey, custom }
                .Concat(Enumerable.Range(0, 5).Select(i => codes + (uint)i))
                .Concat(Enumerable.Range(0, 5).Select(i => LovePlusLoverPlayerNameSession.DailyValuesKey + (uint)i))
                .Concat(Enumerable.Range(1, 4).Select(i => custom + (uint)i));
            foreach (var key in owned) values.Remove(key);
            if (source == null) { missing.Add("calling_names"); return; }
            if (source.codes != null && source.codes.Length != 5 || source.partial_codes != null && source.partial_codes.Length != 5 ||
                source.kind > 4) throw new FormatException("Invalid recorded calling-name codes or kind.");
            for (var i = 0; i < 5; i++)
            {
                if (source.codes != null) values[codes + (uint)i] = source.codes[i];
                else if (source.partial_codes?[i] != null) values[codes + (uint)i] = source.partial_codes[i].Value;
            }
            if (source.kind.HasValue) values[kind] = source.kind.Value;
            if (source.codes != null && source.kind.HasValue) values[known] = 1;
            else missing.Add("calling_name_codes_or_kind");
            if (source.daily != null)
            {
                byte[] destination = new byte[5];
                for (var i = 0; i < 5; i++)
                {
                    if (!current.TryReadNativeValue(LovePlusLoverPlayerNameSession.DailyValuesKey + (uint)i, out var value) || value > 255)
                        throw new NotSupportedException("The destination calling-name bounded scalar is unavailable.");
                    destination[i] = (byte)value;
                }
                var copied = LovePlusLoverPlayerNameSession.CopyArchive(source,
                    new LovePlusPlayerCallingNameArchive { daily = destination });
                for (var i = 0; i < 5; i++) values[LovePlusLoverPlayerNameSession.DailyValuesKey + (uint)i] = copied.daily[i];
                values[LovePlusLoverPlayerNameSession.DailyKnownKey] = 1;
            }
            else
            {
                if (source.partial_daily != null)
                {
                    if (source.partial_daily.Length != 5) throw new FormatException("Invalid partial recorded name timer.");
                    for (var i = 0; i < 5; i++) if (source.partial_daily[i].HasValue)
                        values[LovePlusLoverPlayerNameSession.DailyValuesKey + (uint)i] = source.partial_daily[i].Value;
                }
                missing.Add("calling_name_timer");
            }
            uint?[] optional = { source.custom_24, source.custom_28, source.custom_2c, source.custom_2d };
            for (var i = 0; i < optional.Length; i++) if (optional[i].HasValue) values[custom + 1 + (uint)i] = optional[i].Value;
            if (optional.All(value => value.HasValue)) values[custom] = 1;
            else missing.Add("calling_name_custom_fields");
        }

        public LovePlusLoverDateArchiveReplayData.Context CreateDateContext()
        {
            RequireOpen();
            return new LovePlusLoverDateArchiveReplayData.Context(TargetGirlId, SceneClock, recordedAbilities, profile);
        }

        /// <summary>Temporary3a8804 scope only. It preserves an unrelated
        /// current Sleep owner while the recorded shared.girl/owner+230 is in
        /// effect. Normal save/restore keeps its strict identity validation.</summary>
        public static LovePlusProgressionState CopyProgressionForArchiveReplay(LovePlusProgressionState source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            return RestoreForArchiveReplay(source.CaptureSnapshot());
        }

        private static LovePlusProgressionState RestoreForArchiveReplay(LovePlusProgressionSnapshot snapshot)
        {
            // FileSelect retains native mode 3 while the normal bank is selected
            // beside an unfinished Retrospect bank. Preserve that owner and raw
            // mode; the active Retrospect bank must still never enter replay.
            if (snapshot?.lover_mode == null || snapshot.lover_mode.native_mode != 2 &&
                !(snapshot.lover_mode.native_mode == 3 && snapshot.retrospect?.active == false))
                throw new NotSupportedException("Archive replay requires its active temporary relationship owner.");
            var sleep = snapshot.lover_mode.sleep;
            snapshot.lover_mode.sleep = null;
            var result = LovePlusProgressionState.FromSnapshot(snapshot);
            result.LoverMode.RetainSleepForArchiveReplay(sleep);
            return result;
        }
        private void RequireOpen()
        { if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverDiaryReplayContext)); }
        public void Dispose() { disposed = true; }
    }
}
