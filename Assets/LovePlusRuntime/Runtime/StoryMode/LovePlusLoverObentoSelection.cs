using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Explicit original ScriptProcess inputs, not saved defaults.
    /// Null means unavailable; false means proven native owner absence.
    /// Readers must be stable/read-only and must not consume live RNG.</summary>
    public sealed class LovePlusLoverObentoInput
    {
        public bool? ProcessPresent { get; set; }
        public bool? ProcessHidden { get; set; }
        public bool? RelationshipPresent { get; set; }
        public byte? RelationshipMode { get; set; }
        public uint? CurrentGirl { get; set; }
        public bool? BitOwnerPresent { get; set; }
        public bool? ByteOwnerPresent { get; set; }
        public bool? TimeOwnerPresent { get; set; }
        public int? CharacterType { get; set; }
        public int? Feeling { get; set; }
        public uint? Friendship { get; set; }
        public int? Month { get; set; }
        //Legacy property name: actual Process+70 statistics+24 progress,
        //independent of the root Clock elapsed-days counter.
        public uint? SharedElapsedDay { get; set; }
        public int? ProcessHour { get; set; }
        public bool? DateOwnerPresent { get; set; }
        public bool? StandbyActive { get; set; }
        public Func<uint, byte?> ReadByteFlag { get; set; }
        public Func<uint, uint?> ReadBitFlag { get; set; }
        public Func<int, uint?> ReadAbility { get; set; }
        //7264e4 mode is exactly0. The owner/record must distinguish unknown
        //metadata/deadline from a known inactive record before returning.
        public Func<uint, uint, int, bool?> ReadTimeEnabledMode0 { get; set; }
        //Actual hosts can retain a nullable old progress counter and still
        //short-circuit known disabled records without fabricating a day.
        public Func<uint, int, bool?> ReadTimeEnabledAtProgressDay { get; set; }
    }

    /// <summary>40f044/40f2f4. Planning runs the original lazy path on a private
    /// RNG copy so missing late inputs fail before the first real RNG draw.</summary>
    public static partial class LovePlusLoverObentoSelection
    {
        public sealed class Draw
        {
            internal Draw(uint bound, uint value) { Bound = bound; Value = value; }
            public uint Bound { get; }
            public uint Value { get; }
        }

        public sealed class Prepared
        {
            private readonly uint[] before;
            private readonly ScenarioGameState owner;
            private bool committed;
            internal Prepared(ScenarioGameState owner, uint result, uint[] before, List<Draw> draws)
            { this.owner = owner; Result = result; this.before = before; Draws = draws.AsReadOnly(); }
            public uint Result { get; }
            public IReadOnlyList<Draw> Draws { get; }
            public uint Commit(ScenarioGameState state)
            {
                if (state == null) throw new ArgumentNullException(nameof(state));
                if (committed) throw new InvalidOperationException("The obento plan was already consumed.");
                if (!ReferenceEquals(state, owner)) throw new InvalidOperationException("The obento plan belongs to a different game owner.");
                var now = state.CaptureRandomState();
                for (var i = 0; i < before.Length; i++)
                    if (now[i] != before[i])
                        throw new InvalidOperationException("The obento RNG changed after preparation.");
                foreach (var draw in Draws)
                    if (state.NextRandom(draw.Bound) != draw.Value)
                        throw new InvalidOperationException("The original obento RNG sequence changed.");
                committed = true;
                return Result;
            }
        }

        public static uint Execute(ScenarioGameState state, LovePlusLoverObentoInput input, int argc)
        {
            if (argc < 0) throw new ArgumentOutOfRangeException(nameof(argc));
            if (argc != 0) return (uint)argc;
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (!Known(input.ProcessPresent, "ScriptProcess presence")) return 0;
            return Prepare(state, input).Commit(state);
        }

        public static Prepared Prepare(ScenarioGameState state, LovePlusLoverObentoInput input)
        {
            if (state == null || input == null) throw new ArgumentNullException();
            if (!Known(input.ProcessPresent, "ScriptProcess presence"))
                return new Prepared(state, 0, state.CaptureRandomState(), new List<Draw>());
            var before = state.CaptureRandomState();
            //Only four copied RNG words are required; no owner/save is repaired.
            var preview = ScenarioGameState.FromSnapshot(new ScenarioGameStateSnapshot
                { globals = new uint[1], random_state_words = before });
            var draws = new List<Draw>();
            Func<uint, uint> random = bound =>
            {
                var value = preview.NextRandom(bound);
                draws.Add(new Draw(bound, value)); return value;
            };
            var result = Select(input, random);
            return new Prepared(state, result, before, draws);
        }

        private static uint Select(LovePlusLoverObentoInput input, Func<uint, uint> random)
        {
            //3ac7b4 is always read before40f2f4, independent of replay byte.
            var date = Known(input.DateOwnerPresent, "Date singleton presence");
            var main = SelectMain(input, date, random);
            if (main < 0) main = (int)random(6);
            var sideA = random(44);
            uint sideB;
            do { sideB = random(44); } while (sideA == sideB);

            if (Known(input.BitOwnerPresent, "bit owner presence"))
            {
                uint[] pool = null;
                if (AnyPreference(input, 7)) pool = PreferenceGroup1;
                else if (AnyPreference(input, 8)) pool = PreferenceGroup2;
                else if (AnyPreference(input, 9)) pool = PreferenceGroup3;
                if (pool != null)
                {
                    sideA = pool[(int)random((uint)pool.Length)];
                    do { sideB = pool[(int)random((uint)pool.Length)]; } while (sideA == sideB);
                }
            }
            if (random(1024) < 4)
            {
                var rare = RareSide[(int)random(4)];
                //40f044 reads+c0 before comparing46. Require the real byte
                //for every rare attempt, even when the chosen item is not46.
                var standby = Known(input.StandbyActive, "SystemRoot Standby byte");
                if (!standby || rare != 46)
                {
                    if (random(2) == 0) sideA = rare;
                    else sideB = rare;
                }
            }
            return ((uint)main & 63) << 14 | (sideA & 127) << 7 | sideB & 127;
        }

        private static bool AnyPreference(LovePlusLoverObentoInput input, uint suffix)
        {
            for (uint girl = 1; girl <= 3; girl++)
            {
                if (input.ReadBitFlag == null) throw Missing("bit owner reader");
                if (Known(input.ReadBitFlag(girl << 24 | suffix), "preference bit") != 0) return true;
            }
            return false;
        }

        private static int SelectMain(LovePlusLoverObentoInput input, bool date, Func<uint, uint> random)
        {
            if (Known(input.ProcessHidden, "Process+e4") ||
                !Known(input.RelationshipPresent, "relationship owner presence")) return -1;
            //7291c0->72693c returns a girl ONLY inmode2, before268f5c.
            if (Known(input.RelationshipMode, "relationship mode") != 2) return -1;
            var girl = Known(input.CurrentGirl, "current girl");
            if (girl >= 3) return -1;
            if (!Known(input.BitOwnerPresent, "bit owner presence") ||
                !Known(input.ByteOwnerPresent, "byte owner presence") ||
                !Known(input.TimeOwnerPresent, "TIME owner presence")) return -1;
            var feeling = Known(input.Feeling, "Lover feeling");
            var type = Known(input.CharacterType, "Lover character type");
            if (LovePlusGirlFeelingRules.Level(type, feeling) < 4) return -1;
            var hour = unchecked((sbyte)Known(input.ProcessHour, "Process hour"));
            var timeId = date ? 0x04000008u : 0x04000007u;
            bool? timeEnabled;
            if (input.ReadTimeEnabledAtProgressDay != null)
                timeEnabled = input.ReadTimeEnabledAtProgressDay(timeId, hour);
            else
            {
                if (input.ReadTimeEnabledMode0 == null) throw Missing("TIME reader");
                timeEnabled = input.ReadTimeEnabledMode0(timeId,
                    Known(input.SharedElapsedDay, "statistics+24 progress counter"), hour);
            }
            if (Known(timeEnabled,
                "obento TIME record")) return -1;

            if (input.ReadByteFlag == null) throw Missing("byte owner reader");
            var count = new byte[13]; var total = 0;
            for (var i = 0; i < count.Length; i++)
            { count[i] = Known(input.ReadByteFlag(0x040001f4u + (uint)i), "obento history byte"); total += count[i]; }
            var eligible = new bool[13];
            if (date)
            {
                var rank = LovePlusLoverFeelingTick.FriendshipLevel(Known(input.Friendship, "Lover friendship"));
                eligible[0] = eligible[1] = eligible[2] = rank > 4;
                eligible[3] = eligible[4] = total > 9;
                eligible[5] = girl == 0 && total > 9;
                eligible[6] = total > 9;
                eligible[7] = girl == 1 && rank >= 20 && total >= 30;
                eligible[10 + (int)girl] = rank > 9 && total > 9;
            }
            else
            {
                eligible[0] = count[0] != 0;
                eligible[1] = count[1] != 0;
                eligible[2] = count[2] != 0;
                if (count[3] != 0)
                {
                    var sum = Ability(input, 0) + Ability(input, 1) + Ability(input, 2) + Ability(input, 3);
                    eligible[3] = Grade(unchecked((short)(sum >> 2))) < 3;
                }
                if (count[4] != 0) eligible[4] = Grade(Ability(input, 3)) > 4;
                if (girl == 0 && count[5] != 0) eligible[5] = Grade(Ability(input, 0)) > 4;
                if (count[6] != 0) eligible[6] = Grade(Ability(input, 2)) > 4;
                eligible[7] = girl == 1 && count[7] != 0;
                eligible[10 + (int)girl] = count[10 + (int)girl] != 0;
            }
            var month = unchecked((sbyte)Known(input.Month, "Process month"));
            eligible[8] = month > 6 && month < 9 && (date || count[8] != 0);
            eligible[9] = (month > 11 || month < 2) && (date || count[9] != 0);

            var selected = -1; var minimum = 65535;
            var candidates = new List<int>();
            for (var i = 0; i < eligible.Length; i++)
                if (eligible[i])
                {
                    candidates.Add(i);
                    if (count[i] < minimum) { minimum = count[i]; selected = i; }
                }
            //If a first zero exists, choose it without RNG. When all are
            //positive draw from ALL eligible entries, even with different counts.
            if (minimum > 0 && candidates.Count > 0) selected = candidates[(int)random((uint)candidates.Count)];
            return selected < 0 ? -1 : selected + 6;
        }

        private static int Ability(LovePlusLoverObentoInput input, int axis)
        {
            if (input.ReadAbility == null) throw Missing("Player ability reader");
            return unchecked((short)Known(input.ReadAbility(axis), "Player ability"));
        }
        private static int Grade(int value) => LovePlusLoverDatePowerRules.Grade(value);
        private static T Known<T>(T? value, string name) where T : struct
        { if (!value.HasValue) throw Missing(name); return value.Value; }
        private static NotSupportedException Missing(string name) =>
            new NotSupportedException("The original obento input is unavailable: " + name);
    }
}
