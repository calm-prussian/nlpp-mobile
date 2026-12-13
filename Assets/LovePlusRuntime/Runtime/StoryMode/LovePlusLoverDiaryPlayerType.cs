using System;

namespace LovePlus.Scenario
{
    /// <summary>Semantic fields of diary+ec (3e597c), excluding runtime pointers.
    /// The destination is newly constructed: setters retain its previous0 and
    /// bounds0..255 rather than copying the source scalar's previous values.</summary>
    [Serializable]
    public sealed class LovePlusLoverDiaryPlayerType
    {
        public int first, second;
        public int previous_first, previous_second;
        public int? kind;
        public byte? change;

        public void Validate()
        {
            if (first < 0 || first > 255 || second < 0 || second > 255 || kind < 0 || kind > 3 ||
                previous_first != 0 || previous_second != 0)
                throw new FormatException("Invalid Diary player-type copy.");
        }

        public static LovePlusLoverDiaryPlayerType Capture(LovePlusFriendMailCallbackState source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            return CopyCurrent(source.Value10, source.Value1C, source.PersonalityKind, source.PersonalityChange);
        }

        public static LovePlusLoverDiaryPlayerType CopyCurrent(int first, int second, int? kind, byte? change)
        {
            if (first < 0 || first > 255 || second < 0 || second > 255 || kind < 0 || kind > 3)
                throw new ArgumentOutOfRangeException();
            return new LovePlusLoverDiaryPlayerType
            { first = first, second = second, previous_first = 0, previous_second = 0, kind = kind, change = change };
        }
    }
}
