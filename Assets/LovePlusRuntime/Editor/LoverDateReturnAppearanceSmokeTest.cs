using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateReturnAppearanceSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/lover_date_return_appearance_native.json"));
            foreach (var row in document["cases"])
            {
                var state = new ScenarioGameState();
                state.WriteNativeValue(LovePlusLoverStatisticsState.ReturnAppearanceKnownKey, 1);
                state.WriteNativeValue(LovePlusLoverStatisticsState.ReturnCount40Key, (uint)row["count"]);
                state.WriteNativeValue(LovePlusLoverStatisticsState.ReturnMarkerB9Key, (uint)row["marker"]);
                var owner = new LovePlusLoverAppearanceState { flags_20c = (uint)row["flags"] };
                if ((bool)row["statistics"]) new LovePlusLoverStatisticsState(state).ApplyReturnAppearance(owner);
                if (owner.flags_20c != (uint)row["result"])
                    throw new InvalidOperationException("Original return appearance flags differ: " + row);
            }
            var unknown = new LovePlusLoverStatisticsState(new ScenarioGameState());
            unknown.ApplyReturnAppearance(new LovePlusLoverAppearanceState { flags_20c = 0x100 });
            var rejected = false;
            try { unknown.ApplyReturnAppearance(new LovePlusLoverAppearanceState()); }
            catch (InvalidOperationException) { rejected = true; }
            if (!rejected) throw new InvalidOperationException("Legacy date return statistics were fabricated");
            var freshState = new ScenarioGameState(); var fresh = new LovePlusLoverStatisticsState(freshState);
            fresh.InitializeNewSave();
            if (!fresh.TryReadReturnAppearance(out var count, out var marker) || count != 0 || marker != 0)
                throw new InvalidOperationException("New-player date return owner is missing");
            var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(new LovePlusProgressionState(), freshState, 1))));
            if (!new LovePlusLoverStatisticsState(loaded.ScenarioState).TryReadReturnAppearance(out count, out marker))
                throw new InvalidOperationException("Date return statistics did not persist");
            Debug.Log("LOVEPLUS_DATE_RETURN_APPEARANCE_OK: 288 original live Lover return cases, legacy short circuit, new-save and persistence");
        }
    }
}
