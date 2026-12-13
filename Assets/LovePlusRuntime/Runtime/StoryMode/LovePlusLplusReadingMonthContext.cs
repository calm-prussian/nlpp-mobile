namespace LovePlus.Scenario
{
    /// <summary>Actual Home+14c,49d074 runtime object, not persistent section17.
    /// Raw CondContext+4c→backend+50 retains this owner for287..290. The
    /// original49caac defaults are observed; network reading-month remains excluded.</summary>
    public sealed class LovePlusLplusReadingMonthContext
    {
        public long OriginMilliseconds { get; }
        public byte State { get; }
        public sbyte Value { get; }
        private LovePlusLplusReadingMonthContext(long origin, byte state, sbyte value)
        { OriginMilliseconds = origin; State = state; Value = value; }
        public static LovePlusLplusReadingMonthContext NativeConstructor() => new(0, 0, 0);
        //Only for an explicit native record observation; this does not fetch
        //network data, start reading-month, or write a portable save.
        public static LovePlusLplusReadingMonthContext FromOriginalObservation(long origin, byte state, sbyte value)
            => new(origin, state, value);
    }
}
