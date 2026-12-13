using System;

namespace LovePlus.Scenario
{
    /// <summary>5a66fc day-order refill, using the original eighteen5a6c3c
    /// descriptors. Refill re-evaluates live predicates; it is not a playlist.</summary>
    public sealed class LovePlusLoverTravelEventResolver
    {
        private readonly LovePlusFriendConditionDatabase database;
        private static readonly string[] Girls = { "tkn", "kby", "ang" };
        private static readonly string[] Types = { "150{0}_stay-over_trip_evo", "151{0}_kinugawa_nikko", "152{0}_hakone" };
        public LovePlusLoverTravelEventResolver(LovePlusFriendConditionDatabase database)
        { this.database = database ?? throw new ArgumentNullException(nameof(database)); }
        public static string QueryName(int girl, int kind, int day)
        {
            if (girl < 0 || girl >= 3 || kind < 1 || kind > 3 || day < 1 || day > 2)
                throw new ArgumentOutOfRangeException();
            return "condition_" + string.Format(Types[kind - 1], Girls[girl]) + "_" + day.ToString("D2");
        }
        public LovePlusLoverTravelQueue Refill(int girl, int kind, uint travelDay,
            DateTime clock, LovePlusLoverTravelConditionContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            var queue = new LovePlusLoverTravelQueue();
            //Original day0 has no candidates. At day>=2 it queries days1&2;
            //day1 is carried with earlier-day semantics, never repeated as new.
            for (byte day = 1; day <= 2 && day <= travelDay; day++)
                queue.AppendQualifiedDay(day, day < travelDay,
                    (uint)(clock.Hour * 3600 + clock.Minute * 60 + clock.Second),
                    database.EvaluateTravelCaptured(QueryName(girl, kind, day), context.Evaluate));
            return queue;
        }
    }
}
