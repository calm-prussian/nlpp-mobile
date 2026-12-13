using System;

namespace LovePlus.Scenario
{
    /// <summary>Original556e10 predicates against the live old interaction child.
    /// Every external query is supplied by its actual owner; absence is explicit.</summary>
    public sealed class LovePlusLegacyJudgeContext
    {
        public bool HasPlayerOwner { get; set; }
        public LovePlusLegacySkinshipPoints Points { get; set; }
        public bool DateSkill24 { get; set; }
        public uint CharacterType { get; set; }
        public short Feeling { get; set; }
        public byte Level14 { get; set; }
        public byte Stage108 { get; set; }
        public ushort Count10A { get; set; }
        public ushort Count10C { get; set; }
        public ushort Count10E { get; set; }
        public uint ValueEC { get; set; }
        public byte Relationship40 { get; set; }
        public long StartedMilliseconds { get; set; }
        public Func<long> CurrentMilliseconds { get; set; }
        public int? DateEvaluation { get; set; }
        public Func<ushort, uint> RandomBelow { get; set; }
        //725194 /725174 /1fca4c are queried in the original short-circuit order.
        public Func<bool> IsFirstMotionPlaying { get; set; }
        public Func<bool> IsSecondMotionPlaying { get; set; }
        public Func<bool> IsModelMotionPlaying { get; set; }
        public Func<bool> IsVoicePlaying { get; set; }

        public uint Evaluate(int selector, short operand, int acceptedCandidateCount)
        {
            if (!HasPlayerOwner || Points == null) return 0;
            int actual;
            switch (selector)
            {
                case 1: case 2: actual = Points.Read(2, DateSkill24); break;
                case 3: case 4: actual = Points.Read(1, DateSkill24); break;
                case 5: case 6: actual = Points.Read(3, DateSkill24); break;
                case 7: case 8: actual = Points.Read(4, DateSkill24); break;
                case 9: case 10: actual = Points.Reserve; break;
                case 11: case 12: actual = Points.Read(1, DateSkill24) + Points.Read(2, DateSkill24) + Points.Reserve; break;
                case 13: case 14: case 15:
                    var grade = (uint)LovePlusGirlFeelingRules.Level(unchecked((int)CharacterType), Feeling);
                    var expected = unchecked((uint)(int)operand);
                    return (selector == 13 ? grade == expected : selector == 14 ? grade >= expected : grade <= expected) ? 1u : 0u;
                case 16: return Level14 == unchecked((uint)(int)operand) ? 1u : 0u;
                case 17: case 18: actual = Level14; break;
                case 19: case 20: case 21: case 22: case 23: return Stage108 == 23 - selector ? 1u : 0u;
                case 24: case 34:
                    if (CurrentMilliseconds == null) throw new InvalidOperationException("Original interaction clock is not bound.");
                    var due = unchecked(StartedMilliseconds + operand * 1000L);
                    return (selector == 24 ? CurrentMilliseconds() <= due : CurrentMilliseconds() >= due) ? 1u : 0u;
                case 25: case 26: actual = Count10A; break;
                case 27: case 28: actual = Count10C; break;
                case 29: return ValueEC == unchecked((uint)(int)operand) ? 1u : 0u;
                case 30: case 31: actual = unchecked((int)ValueEC); break;
                case 32: case 33:
                    if (!DateEvaluation.HasValue) return 1;
                    actual = DateEvaluation.Value;
                    break;
                case 35: actual = Count10E; break;
                case 38: return (uint)(Relationship40 ^ 1);
                case 39:
                    if (acceptedCandidateCount < 1) return 1;
                    if (RandomBelow == null) throw new InvalidOperationException("Original shared random stream is not bound.");
                    return unchecked((int)RandomBelow(100)) < operand ? 1u : 0u;
                case 40:
                    if (IsFirstMotionPlaying == null || IsSecondMotionPlaying == null || IsModelMotionPlaying == null || IsVoicePlaying == null)
                        throw new InvalidOperationException("Original motion and voice owners are not bound.");
                    return (IsFirstMotionPlaying() || IsSecondMotionPlaying() || IsModelMotionPlaying()) && !IsVoicePlaying() ? 1u : 0u;
                default: return 0;
            }
            var atMost = selector == 2 || selector == 4 || selector == 6 || selector == 8 || selector == 10 || selector == 12 ||
                selector == 18 || selector == 26 || selector == 28 || selector == 31 || selector == 33;
            return (atMost ? actual <= operand : actual >= operand) ? 1u : 0u;
        }
    }
}
