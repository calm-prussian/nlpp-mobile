using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverCalendar
    {
        //1069/3f7f5c uses raw Today queries80..84 in the current year.
        //The test is 0 < examDay-currentDay <= 30, without a5am shift.
        // Original XDAY words01040502/01010702/01030a02/01020c02/01040202:
        //nth Sunday in May/July/October/December/February, then add1day.
        public static DateTime ExamDate(int year,int query)
        {
            var months=new[]{5,7,10,12,2};var weeks=new[]{4,1,3,2,4};
            if(query<80 || query>84) throw new ArgumentOutOfRangeException(nameof(query));
            return Sunday(year,months[query-80],weeks[query-80]).AddDays(1);
        }
        public bool IsExamSoon(DateTime clock)
        {
            foreach(var query in new[]{80,81,82,83,84})
            {
                var exam=ExamDate(clock.Year,query);
                var days=(exam.Date-clock.Date).Days;
                if(days>0 && days<=30) return true;
            }
            return false;
        }
    }
}
