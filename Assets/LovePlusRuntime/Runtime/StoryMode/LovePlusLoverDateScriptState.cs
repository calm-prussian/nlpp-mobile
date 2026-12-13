using System;

namespace LovePlus.Scenario
{
    /// <summary>One DatePlay transaction's script state. Keep the same owner across
    /// stage scripts. This snapshot is not a replacement for the complete date host.</summary>
    public sealed partial class LovePlusLoverDateScriptState
    {
        [Serializable]
        public sealed class Snapshot
        {
            public uint stage;
            public byte girl_room_leaving_counter; //Date+452, constructor0.
            public short? theater_count_3fc; //3abf3c initializes0; old absent metadata stays unknown.
            public int[] dvd_candidates; //Date+4ac, six indices or -1.
            public byte[] cd_candidates; //Date+4c4, thirty indices or36.
            public uint waypoint_direction; //Date+448;3abf3c initializes0.
            public int current_background = -1;
            public short main_map = -1, extra_map = -1, remembered_map = -1, waypoint;
            public short dining_map = -1; //Date+0a, independent of+08/+0c.
            public byte[] flags;
            public byte[] random_cache;
            public uint[] feeling_cache;
            public short invite_to_eat_rest, extra_spots_remaining;
            public short hunger, hunger_previous, hunger_lower, hunger_upper = 4;
            public byte byte_4ec = 2, pending_4ed = 1, pending_4ee = 1;
            public byte umbrella_dialogue_50a, cinema_selection_447;
            public ushort? carried_present_484;
            public LovePlusLoverDateSpotSelection.Snapshot spot_selection;
            public LovePlusLoverDateLocationVisits.Snapshot location_visits;
            public ushort? loaded_record_count_32a; //3abf3c0;3aeca4/3af600 loaded record count, not32c pending.
            public LovePlusLoverDateEventRecording.Snapshot event_recording;
            public LovePlusLoverDateChoiceReplay.Snapshot choice_replay;
            // Context+6d is a byte, not a bool. Null represents no context owner.
            public byte? context_umbrella = 1;
            public int[] selected_skills;
            public bool has_initial_effect_slots; //Fresh 3abf3c slots are 28 before ability selection.
            public byte[] action_plan; // Date+48c, eighteen signed byte query values; null is an unknown legacy owner.
            public bool replay;
        }

        private readonly Snapshot state;
        public uint Stage => state.stage;
        public bool IsReplay => state.replay;
        internal byte CachedCookingRating => state.byte_4ec;
        //3af9b0 gates the cache write on DateContext+6e, independently of the script replay byte.
        internal void StoreCookingRating(byte rating)
        {
            if (!IsReplay) state.byte_4ec = rating;
        }

        public short Waypoint => state.waypoint; //3ad814, Date+44c.
        public int Destination //143 ->3ae3b4, maps are signed shorts.
        {
            get
            {
                if (Stage >= 11 && Stage <= 16) return state.remembered_map;
                if (Stage == 24) return 0;
                return state.waypoint < 1 ? state.main_map : state.extra_map;
            }
        }

        public LovePlusLoverDateScriptState(bool isReplay = false)
        {
            state = new Snapshot { flags = new byte[41], random_cache = new byte[10], replay = isReplay };
            // 3abf3c. Some internal flags are outside native837/838's public range.
            state.feeling_cache = new uint[] { 2, 2, 2, 2, 2, 2, 2, 2, 2 };
            state.dvd_candidates = new[] { -1, -1, -1, -1, -1, -1 };
            state.cd_candidates = new byte[30]; Array.Fill(state.cd_candidates, (byte)36);
            state.carried_present_484 = 513; //3abf3c: original no-present sentinel.
            state.theater_count_3fc = 0;
            state.has_initial_effect_slots = true;
            state.flags[30] = state.flags[33] = state.flags[37] = 1;
            state.spot_selection = new LovePlusLoverDateSpotSelection().CaptureSnapshot();
            state.location_visits = new LovePlusLoverDateLocationVisits().CaptureSnapshot();
            state.loaded_record_count_32a = 0;
            state.event_recording = LovePlusLoverDateEventRecording.CreateNewDate().CaptureSnapshot();
            state.choice_replay = LovePlusLoverDateChoiceReplay.CreateNewDate().CaptureSnapshot();
        }

        public void SampleEntryBitFlags(ScenarioGameState liveFlags)
        {
            // 0x003b0078: when BitFlags owner is present, sample the three 0x7a3020 flags
            // into archive slots 6, 9, 13; when absent, constructor defaults remain 1, 1, 1.
            if (liveFlags == null) return;
            SetArchiveFlag(6, liveFlags.ReadBitFlag(0x04000026u) != 0);
            SetArchiveFlag(9, liveFlags.ReadBitFlag(0x0400063au) != 0);
            SetArchiveFlag(13, liveFlags.ReadBitFlag(0x04000027u) != 0);
        }

        private LovePlusLoverDateScriptState(Snapshot snapshot) { state = snapshot; }
        public Snapshot CaptureSnapshot() => Copy(state);
        public static LovePlusLoverDateScriptState Restore(Snapshot snapshot) =>
            new LovePlusLoverDateScriptState(Copy(snapshot));
        private static Snapshot Copy(Snapshot source)
        {
            if (source == null || source.stage >= 40 || source.flags == null || source.flags.Length != 41 ||
                source.random_cache == null || source.random_cache.Length != 10 ||
                source.feeling_cache == null || source.feeling_cache.Length != 9 ||
                (source.selected_skills != null && source.selected_skills.Length != 3) ||
                (source.dvd_candidates != null && source.dvd_candidates.Length != 6) ||
                (source.cd_candidates != null && source.cd_candidates.Length != 30) ||
                (source.action_plan != null && source.action_plan.Length != 18))
                throw new ArgumentException("Incomplete original DatePlay script snapshot.", nameof(source));
            return new Snapshot
            {
                dvd_candidates = source.dvd_candidates == null ? null : (int[])source.dvd_candidates.Clone(),
                cd_candidates = source.cd_candidates == null ? null : (byte[])source.cd_candidates.Clone(),
                stage = source.stage, waypoint_direction = source.waypoint_direction, girl_room_leaving_counter = source.girl_room_leaving_counter, current_background = source.current_background, main_map = source.main_map, extra_map = source.extra_map,
                theater_count_3fc = source.theater_count_3fc,
                remembered_map = source.remembered_map, waypoint = source.waypoint, dining_map = source.dining_map,
                flags = (byte[])source.flags.Clone(), random_cache = (byte[])source.random_cache.Clone(),
                feeling_cache = (uint[])source.feeling_cache.Clone(),
                invite_to_eat_rest = source.invite_to_eat_rest, extra_spots_remaining = source.extra_spots_remaining,
                hunger = source.hunger, hunger_previous = source.hunger_previous,
                hunger_lower = source.hunger_lower, hunger_upper = source.hunger_upper, byte_4ec = source.byte_4ec,
                pending_4ed = source.pending_4ed, pending_4ee = source.pending_4ee, replay = source.replay,
                context_umbrella = source.context_umbrella,
                umbrella_dialogue_50a = source.umbrella_dialogue_50a,
                cinema_selection_447 = source.cinema_selection_447,
                carried_present_484 = source.carried_present_484,
                spot_selection = CopySpotSelection(source.spot_selection),
                location_visits = CopyLocationVisits(source.location_visits),
                loaded_record_count_32a = source.loaded_record_count_32a,
                event_recording = LovePlusLoverDateEventRecording.FromSnapshot(source.event_recording).CaptureSnapshot(),
                choice_replay = LovePlusLoverDateChoiceReplay.FromSnapshot(source.choice_replay).CaptureSnapshot(),
                action_plan = source.action_plan == null ? null : (byte[])source.action_plan.Clone(),
                has_initial_effect_slots = source.has_initial_effect_slots,
                selected_skills = source.selected_skills == null ? null : (int[])source.selected_skills.Clone()
            };
        }

        public void SetPart(uint stage) //133 ->3ac1e8; invalid uints are ignored.
        {
            if (stage >= 40) return;
            state.stage = stage;
            if (stage == 8) state.flags[1] = 1;
            else if (stage == 10) state.remembered_map = state.main_map;
            else if (stage == 20) { state.flags[15] = 1; state.pending_4ee = 1; }
            else if (stage == 26) { state.flags[16] = 1; state.pending_4ed = 1; }
        }

        // Native837 normalizes its second argument to bool before 3b0054.
        public void SetFlag(uint index, bool value)
        { if (index < 24) state.flags[index] = (byte)(value ? 1 : 0); }
        public int GetFlag(uint index) => index < 24 ? unchecked((sbyte)state.flags[index]) : 0;

        public uint CarriedPresent => state.carried_present_484 ??
            throw new InvalidOperationException("Legacy DatePlay snapshot has no carried-present state.");
        public void SetCarriedPresent(uint item) => state.carried_present_484 = unchecked((ushort)item);

        // 139 ->3b0380 ->6ebcb4. The supplied callback is the transaction's
        // bounded RNG; the live return is uint, while replay stores only a byte.
        public uint GetRandom(uint index, uint exclusiveBound, Func<uint, uint> random)
        {
            if (exclusiveBound == 0 || index >= 10) return 0;
            if (IsReplay) return state.random_cache[index];
            if (random == null) throw new ArgumentNullException(nameof(random));
            var value = random(exclusiveBound);
            if (value >= exclusiveBound) throw new InvalidOperationException("Date RNG returned outside its original bound.");
            state.random_cache[index] = unchecked((byte)value);
            return value;
        }

        //857's ScriptProcess replay chooses the getter; live reads the girl's
        //current 726a30 level first, then stores it even if it is zero.
        public uint GetCachedFeeling(uint index) => index < 9 ? state.feeling_cache[index] : 0;
        public void StoreFeeling(uint index, uint value)
        { if (index < 9) state.feeling_cache[index] = value; }

        public void DecrementInviteToEatRest() //868 ->3ae824, signed short gate.
        { if (state.invite_to_eat_rest > 0) state.invite_to_eat_rest--; }
        //1076 ->3adb5c exposes only the LOW BYTE, even though the owner is short.
        public int Hunger => state.hunger;
        public uint InviteToEatRest => unchecked((byte)state.invite_to_eat_rest);

        public void SetActionPlan(uint effects)
        {
            state.action_plan = new byte[18];
            for (var i = 0; i < 18; i++) state.action_plan[i] = (byte)((effects >> i) & 1);
        }

        public int GetActionPlan(uint selector) //152 ->3ae47c
        {
            if (selector >= 18) return 0;
            if (state.action_plan == null)
                throw new InvalidOperationException("Date ability selection has not supplied the original action plan.");
            return unchecked((sbyte)state.action_plan[selector]);
        }

        public void SetSelectedSkills(System.Collections.Generic.IReadOnlyList<int> skills)
        {
            if (skills == null || skills.Count != 3) throw new ArgumentException("Three original ranked skill slots are required.");
            state.selected_skills = new[] { skills[0], skills[1], skills[2] };
            state.has_initial_effect_slots = false;
        }
        public bool CheckDateEffect(int effect) //586 ->3ae4b8 ->3ae5fc
        {
            if (state.selected_skills == null && state.has_initial_effect_slots) return effect == 28;
            if (state.selected_skills == null)
                throw new InvalidOperationException("Date ability selection has not supplied the original ranked skills.");
            return Array.IndexOf(state.selected_skills, effect) >= 0;
        }
    }
}
