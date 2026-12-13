using System;

namespace LovePlus.Scenario
{
    /// <summary>Shared personality owner at girl+0c, copied by26b7f0.
    /// Distinct from Friend's four character-route scores and+a0 change state.</summary>
    [Serializable]
    public sealed class LovePlusNativePersonalityState
    {
        public short first, previous_first, first_lower, first_upper;
        public short second, previous_second, second_lower, second_upper;
        public int kind, pending, girl;
        public byte change;
        private static readonly int[] Forbidden = { 1, 2, 3 };
        private static readonly int[] Deltas = { 2, 5, 10, 13, 15 };
        private static readonly byte[] Changes = { 0,2,3,2,1,0,1,3,4,2,0,2,1,4,1,0 };

        public static LovePlusNativePersonalityState CreateFriend(uint girl)
        {
            if (girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            return new LovePlusNativePersonalityState
            {
                first = 64, previous_first = 64, first_upper = 255,
                second = girl == 2 ? (short)192 : (short)64,
                previous_second = girl == 2 ? (short)192 : (short)64, second_upper = 255,
                kind = girl == 2 ? 2 : 3, pending = girl == 2 ? 2 : 3, girl = (int)girl
            };
        }
        public static byte ChangeCode(int previous, int next) => previous >= 0 && previous < 4 && next >= 0 && next < 4
            ? Changes[previous * 4 + next] : (byte)0;
        public LovePlusNativePersonalityState Copy()
        {
            if (girl < 0 || girl > 2 || kind < 0 || kind > 3 || pending < 0 || pending > 3)
                throw new FormatException("Invalid original girl personality identity.");
            return (LovePlusNativePersonalityState)MemberwiseClone();
        }

        public void SetObservedType(int value)
        {
            if (value < 0 || value > 3) throw new ArgumentOutOfRangeException(nameof(value));
            kind = value;
            ResetAxesForType(value);
        }
        //26b9b0 changes axes first;26b928 later decides the actual kind.
        internal void SetAxesForType(int value) => ResetAxesForType(value);
        //Native93 passes the owner's current kind to26b9b0. This must not
        //change kind, pending or the change byte like SetObservedType does.
        public void ResetCurrentTypeAxes() => ResetAxesForType(kind);

        private void ResetAxesForType(int value) //26b9b0
        {
            if (value < 0 || value >= 4 || girl < 0 || girl >= 3 || Forbidden[girl] == value) return;
            SetFirst(value == 0 || value == 1 ? 192 : 64);
            SetSecond(value == 0 || value == 2 ? 192 : 64);
        }
        public void AdvanceAxes(int days, bool realTime, int feelingLevel, int abilityGrade, int playerFirst, int playerSecond)
        {
            var firstStep = unchecked(days * (feelingLevel >= 0 && feelingLevel < 5 ? Deltas[feelingLevel] : 0));
            var secondStep = unchecked(days * Deltas[Math.Min(4, Math.Max(0, abilityGrade))]);
            if (!realTime)
            {
                firstStep = unchecked((int)((float)firstStep * .5f));
                secondStep = unchecked((int)((float)secondStep * .5f));
            }
            SetFirst(Move(first, playerFirst, firstStep));
            SetSecond(Move(second, 255 - playerSecond, secondStep));
        }
        public bool UpdatePending() //26b870
        {
            pending = CanChange() ? Quadrant() : kind;
            return pending != kind;
        }
        public bool ConfirmPending() //26b928
        {
            if (!CanChange()) { pending = kind; return false; }
            pending = Quadrant();
            if (pending == kind) return false;
            change = kind >= 0 && kind < 4 ? Changes[kind * 4 + pending] : (byte)0;
            if (change != 0) { kind = pending; ResetAxesForType(kind); }
            return true;
        }
        private int Quadrant() => second < 128 ? (first < 128 ? 3 : 1) : (first < 128 ? 2 : 0);
        private bool CanChange() => girl >= 0 && girl < 3 && Quadrant() != Forbidden[girl] &&
            Math.Abs(first - 127) >= 12 && Math.Abs(second - 127) >= 12;
        public void AddFirst(int delta) => SetFirst(unchecked((short)(first + delta))); //3d18e8
        public void AddSecond(int delta) => SetSecond(unchecked((short)(second + delta))); //3d1908
        private void SetFirst(int value) { previous_first = first; first = Clip(unchecked((short)value), first_lower, first_upper); }
        private void SetSecond(int value) { previous_second = second; second = Clip(unchecked((short)value), second_lower, second_upper); }
        private static short Clip(short value, short lower, short upper) => value < upper ? (short)Math.Max((int)value, lower) : upper;
        private static int Move(int value, int target, int step) => value > target ? Math.Max(target, unchecked(value - step)) :
            value < target ? Math.Min(target, unchecked(value + step)) : target;
    }
}
