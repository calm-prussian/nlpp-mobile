using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverInvitationClockSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_invitation_clock_native.json")));
            const uint currentKey = LovePlusLoverStatisticsState.AvailabilityKey + 1153;
            var state = new ScenarioGameState();
            var owner = new LovePlusLoverStatisticsState(state);
            Require(!owner.TryReadCallingDateClock(out _), "Legacy clock fabricated zero.");
            owner.InitializeNewSave();
            Require(owner.TryReadCallingDateClock(out var initial) && initial == (uint)document["initial"][0], "Constructor current differs.");
            Require(owner.TryReadCallingDatePreviousClock(out var previous) && previous == (uint)document["initial"][1], "Constructor previous differs.");
            var count = 0;
            foreach (var row in document["advance"])
            {
                state = new ScenarioGameState(); owner = new LovePlusLoverStatisticsState(state);
                owner.InitializeNewSave();
                state.WriteNativeValue(currentKey, (uint)row[0]);
                owner.TryAdvanceClockCounters((uint)row[1]);
                Require(owner.TryReadCallingDateClock(out var days) && days == (uint)row[2], "Original Clock+8c Add current differs: " + row);
                Require(owner.TryReadCallingDatePreviousClock(out previous) && previous == (uint)row[3], "Original Add previous differs: " + row);
                count++;
            }
            foreach (var row in document["reset"])
            {
                //The dispatcher replay guard is a process responsibility;
                //the state mutator corresponds to its non-replay branch.
                if ((int)row[2] != 0) continue;
                state = new ScenarioGameState(); owner = new LovePlusLoverStatisticsState(state);
                owner.InitializeNewSave();
                state.WriteNativeValue(currentKey, (uint)row[0]);
                state.WriteNativeValue(LovePlusLoverStatisticsState.CallingDateCountKey, (uint)row[1]);
                owner.TryRecordCallingDate();
                Require(owner.TryReadCallingDateClock(out var days) && days == (uint)row[3], "Original1081 reset differs.");
                Require(owner.TryReadCallingDatePreviousClock(out previous) && previous == (uint)row[4], "Original1081 previous differs.");
                Require(state.ReadNativeValue(LovePlusLoverStatisticsState.CallingDateCountKey) == (uint)row[5], "Original1081 count differs.");
                var restored = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                Require(new LovePlusLoverStatisticsState(restored).TryReadCallingDateClock(out days) && days == 0, "Clock reset did not persist.");
                count++;
            }
            Debug.Log("LOVEPLUS_LOVER_INVITATION_CLOCK_OK: " + count + " original constructor/Add/1081 owner cases.");
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
