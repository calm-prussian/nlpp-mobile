using System;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;

public static class LoverClockRecoveryPartialHarness
{
    private const uint First = 0x4c540000;
    private static int checks;
    private static void Need(bool value, string message) { checks++; if (!value) throw new Exception(message); }
    private static string Snapshot(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
    private static ScenarioGameState RoundTrip(ScenarioGameState state) => LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
        LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 1, DateTimeOffset.UnixEpoch)))).ScenarioState;
    public static void Main(string[] args)
    {
        foreach (var missingValue in new[] {false, true})
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(missingValue ? First+1 : First, 255);
            state = RoundTrip(state); var owner = new LovePlusLoverClockRecoveryState(state); var before = Snapshot(state);
            Need(!owner.TryReadQuestTimeBits(out _) && owner.KnownQuestTimeBits == 0 && before == Snapshot(state), "Partial Quest time byte became fully known.");
            owner.ApplySameDayRollback(new DateTime(2026,10,30,23,0,0), new DateTime(2026,10,30,16,0,0));
            Need(!owner.TryReadQuestTimeBits(out _) && owner.KnownQuestTimeBits == 2, "Single-bit clear invented other Quest bits.");
        }
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(First+3,1); state = RoundTrip(state);
            var owner = new LovePlusLoverClockRecoveryState(state); var before = Snapshot(state);
            Need(!owner.TryReadPlayerClockMarker(out _) && before == Snapshot(state), "Missing Player marker became a known zero.");
            owner.ClearPlayerClockMarker(); Need(owner.TryReadPlayerClockMarker(out var value) && value == 0, "Actual marker clear did not establish zero.");
        }
        foreach(var key in new[]{First,First+1}) foreach(var value in new[]{0u,255u})
        {
            var state = new ScenarioGameState();state.WriteNativeValue(key,value);var before=Snapshot(state);var rejected=false;
            try{new LovePlusLoverClockRecoveryState(state).InitializeNewSave();}catch(InvalidOperationException){rejected=true;}
            Need(rejected&&before==Snapshot(state),"Quest constructor overwrote residual historical data.");
        }
        foreach(var invalid in new[]{First,First+1})
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(First,255); state.WriteNativeValue(First+1,255);
            state.WriteNativeValue(invalid,256);state.WriteBitFlag(0x0400063f,1);state.WriteBitFlag(0x04000640,1);
            var before=Snapshot(state);var rejected=false;
            try{new LovePlusLoverClockRecoveryState(state).ApplySameDayRollback(new DateTime(2026,10,30,23,0,0),new DateTime(2026,10,30,14,0,0));}
            catch(FormatException){rejected=true;}
            Need(rejected&&before==Snapshot(state),"Late malformed Quest byte partially changed rollback flags.");
        }
        LovePlus.Scenario.Editor.LoverClockRollbackSmokeTest.RunAll(args[0]);
        Console.WriteLine("LOVEPLUS_CLOCK_PARTIAL_OK checks="+checks+" original=432");
    }
}
