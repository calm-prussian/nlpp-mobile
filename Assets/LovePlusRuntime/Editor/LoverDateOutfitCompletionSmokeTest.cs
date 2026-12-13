using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateOutfitCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var count = LoverDateOutfitCompletionComparison.Verify(root);
            var row = JObject.Parse(File.ReadAllText(Path.Combine(root,
                "tools/data/lover_date_outfit_native.json")))["cases"][0];
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession((int)row["girl"], progression.Relationship((uint)row["girl"]),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var saved = progression.LoverMode.CaptureSnapshot();
            saved.shared.character_type = (int)row["personality"];
            saved.feeling = (int)row["feeling"];
            saved.appearance = row["appearance"].ToObject<LovePlusLoverAppearanceState>();
            saved.fashion_relationship = row["relationship"].ToObject<LovePlusLoverFashionRelationship>();
            foreach (var item in row["inventory"].ToObject<int[]>()) saved.inventory.secondaryOwned[item] = true;
            var lover = LovePlusLoverModeState.FromSnapshot(saved);
            var game = new ScenarioGameState();
            new LovePlusPlayerAbilityState(game).Set(3, (int)row["charm"]);
            var appointment = new LovePlusLoverAppointmentState();
            appointment.BeginDraft(0);
            appointment.SelectDate(new DateTime(2012, 4, 15, 12, 0, 0));
            appointment.SelectSpot(201); appointment.CommitDraft(false);
            var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointment,
                new DateTime(2026, (int)row["month"], 15, 12, 0, 0));
            var draw = 0;
            var outfit = LovePlusLoverDateOutfit.PrepareOrdinary(game, lover, entry, _ => false,
                bound => (uint)row["draws"][draw++][1]);
            var expected = JObject.FromObject(outfit.Prepared.Coordinate.Temporary);
            outfit.CompleteOrdinary(true);
            if (!outfit.Completed || outfit.Prepared.Coordinate.Temporary != null ||
                outfit.Prepared.Coordinate.Appearance != null || outfit.Prepared.Coordinate.ChangeFlags != 0 ||
                !JToken.DeepEquals(expected, JObject.FromObject(lover.Appearance.date_descriptor_48)))
                throw new InvalidOperationException("Ordinary outfit completion failed persistent/lifecycle state.");
            LoverDateOutfitCompletionComparison.Reject(() => outfit.CompleteOrdinary(true));
            LoverDateOutfitCompletionComparison.Reject(() => outfit.ReuseOrdinary(4, game.NextRandom));
            LoverDateOutfitCompletionComparison.Reject(() => outfit.ObserveExposureState(0, 0, null));
            //A second independent live outfit exercises ending plus actual
            //ordinary rebuild together, including released-temporary guards.
            lover = LovePlusLoverModeState.FromSnapshot(saved);
            draw = 0;
            outfit = LovePlusLoverDateOutfit.PrepareOrdinary(game, lover, entry, _ => false,
                bound => (uint)row["draws"][draw++][1]);
            var completion = outfit.CompleteOrdinaryWithDisplay(true, 1);
            var visible = LovePlusLoverOrdinaryAppearance.Rebuild((uint)lover.GirlId,
                lover.Appearance, lover.FashionRelationship, 1);
            if (!completion.VisibleAppearanceRebuilt || !outfit.Completed ||
                outfit.Prepared.Coordinate.Temporary != null ||
                !JToken.DeepEquals(JObject.FromObject(visible.Appearance), JObject.FromObject(completion.VisibleAppearance)) ||
                !JToken.DeepEquals(JObject.FromObject(visible.Appearance), JObject.FromObject(outfit.Prepared.Coordinate.Appearance)))
                throw new InvalidOperationException("Date completion did not publish its rebuilt ordinary descriptor.");
            completion.VisibleAppearance.Cloth[0] = -1;
            if (outfit.Prepared.Coordinate.Appearance.Cloth[0] == -1)
                throw new InvalidOperationException("Date ending display aliases its completion result.");
            LoverDateOutfitCompletionComparison.Reject(() => outfit.CompleteOrdinaryWithDisplay(true, 1));
            Debug.Log("LOVEPLUS_LOVER_DATE_OUTFIT_COMPLETION_OK nativeCases=" + count +
                "; persistent421de8..421f60, ended lifecycle, separate ordinary descriptor rebuilt from current persistent owners.");
        }
    }
}
