using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateOutfitSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var fresh = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(root,
                "build/lover-implementation-20261024/fashion-new-save")), localNowProvider: () => new DateTime(2012, 4, 9));
            Require(new LovePlusLoverFashionHistory(fresh.ScenarioState).IsFullyKnown,
                "A genuinely new player did not construct the original fashion history queue.");
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_outfit_native.json")));
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root,
                "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            foreach (var row in doc["cases"])
            {
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession((int)row["girl"], progression.Relationship((uint)row["girl"]),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var snapshot = progression.LoverMode.CaptureSnapshot();
                snapshot.shared.character_type = (int)row["personality"];
                snapshot.feeling = (int)row["feeling"];
                snapshot.appearance = row["appearance"].ToObject<LovePlusLoverAppearanceState>();
                snapshot.fashion_relationship = row["relationship"].ToObject<LovePlusLoverFashionRelationship>();
                foreach (var id in row["inventory"].ToObject<int[]>()) snapshot.inventory.secondaryOwned[id] = true;
                //Primary purchases deliberately differ:72e4f0 reads bank2.
                for (var id = 0; id < 513; id++) snapshot.inventory.owned[id] = !snapshot.inventory.secondaryOwned[id];
                var before = JsonConvert.SerializeObject(snapshot);
                var lover = LovePlusLoverModeState.FromSnapshot(snapshot);
                var game = new ScenarioGameState();
                var abilities = new LovePlusPlayerAbilityState(game);
                abilities.Set(3, (int)row["charm"]);
                var appointments = new LovePlusLoverAppointmentState();
                appointments.BeginDraft(0);
                appointments.SelectDate(new DateTime(2012, 4, 15, 12, 0, 0));
                appointments.SelectSpot(201); appointments.CommitDraft(false);
                var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments,
                    new DateTime(2026, (int)row["month"], 15, 12, 0, 0));
                var draws = (JArray)row["draws"];
                var index = 0;
                var outfit = LovePlusLoverDateOutfit.PrepareOrdinary(game, lover, entry, _ => false, bound =>
                {
                    Require(index < draws.Count && bound == (uint)draws[index][0], "Date outfit RNG order differs.");
                    return (uint)draws[index++][1];
                });
                Require(index == draws.Count && outfit.CapturedCharm == (int)row["captured_charm"],
                    "DatePlay raw charm capture or RNG draws differ.");
                var coordinate = outfit.Prepared.Coordinate;
                LoverDateCoordinateComparison.Check(coordinate.Appearance, row["expected"], "DatePlay output");
                LoverDateCoordinateComparison.Check(coordinate.Temporary, row["expected"]["temporary"], "DatePlay temporary");
                Require(coordinate.ChangeFlags == (uint)row["change_flags"] &&
                    coordinate.AccessoryToCheck == (int)row["accessory_to_check"], "FashionCheck source fields differ.");
                foreach (var field in ((JObject)row["after"]).Properties())
                    Require(JToken.DeepEquals(JObject.FromObject(lover.Appearance)[field.Name], field.Value),
                        "DatePlay appearance write differs: " + field.Name);
                Require(JToken.DeepEquals(JObject.FromObject(lover.FashionRelationship), JObject.FromObject(row["relationship_after"].ToObject<LovePlusLoverFashionRelationship>())),
                    "DatePlay relationship write differs.");
                Require(JsonConvert.SerializeObject(snapshot) == before, "Outfit mutated the source save.");
                abilities.Set(3, 0);
                Require(outfit.CapturedCharm == (int)row["charm"], "Temporary abilities rewrote the outfit's captured charm.");
                var restored = LovePlusLoverModeState.FromSnapshot(JsonConvert.DeserializeObject<LovePlusLoverModeSnapshot>(
                    JsonConvert.SerializeObject(lover.CaptureSnapshot())));
                Require(JToken.DeepEquals(JObject.FromObject(restored.Appearance), JObject.FromObject(lover.Appearance)),
                    "Prepared date appearance failed save roundtrip.");
                outfit.Prepared.Owner.hair_210 = -1;
                Require(lover.Appearance.hair_210 != -1, "Outfit owner aliases the transaction's saved appearance.");
                var legacy = LovePlusLoverModeState.FromSnapshot(snapshot);
                legacy.Inventory.secondaryOwned = null;
                var rejected = false;
                try { LovePlusLoverDateOutfit.PrepareOrdinary(game, legacy, entry, _ => false); }
                catch (InvalidOperationException) { rejected = true; }
                Require(rejected, "Missing secondary ownership was guessed empty.");
            }
            var reuse = LoverDateCoordinateComparison.VerifyReuse(root);
            Debug.Log("LOVEPLUS_LOVER_DATE_OUTFIT_REUSE_OK nativeSteps=" + reuse);
            Debug.Log("LOVEPLUS_LOVER_DATE_OUTFIT_OK nativeCases=" + doc["cases"].Count() +
                "; raw charm before135, secondary ownership, full coordinate and saved owners.");
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }

        public static void RunDateScriptCoordinateContextsFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root,
                "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            LovePlusNativeFriendPrelude.PrepareResourceData(File.ReadAllText(Path.Combine(root,
                "unity-assets/bootstrap/LovePlusDemo/NativeFriendPrelude.json")));
            LovePlusNativeLocationCoordinate.PrepareResourceData(File.ReadAllText(Path.Combine(root,
                "unity-assets/bootstrap/LovePlusDemo/NativeFriendLocation.json")));

            var checks = 0;
            for (var girl = 0; girl < 3; girl++)
            {
                // Ordinary Sunday home date (DateType=0 -> context 3 with active Temporary, casual_descriptor_0c=null).
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var game = new ScenarioGameState();
                for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(game).Set(axis, 255);
                var appointments = progression.LoverMode.Appointments;
                var when = new DateTime(2026, 4, 19, 12, 0, 0);
                appointments.BeginDraft(0);
                appointments.SelectDate(when);
                appointments.SelectSpot(201);
                appointments.CommitDraft(false);
                var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, when);
                var outfit = LovePlusLoverDateOutfit.PrepareOrdinary(game, progression.LoverMode, entry);
                Require(outfit.Prepared.Coordinate.Temporary != null, "Ordinary Sunday date must hold an active Temporary outfit.");

                var originalTemporary = JObject.FromObject(outfit.Prepared.Coordinate.Temporary);
                var originalChangeFlags = outfit.Prepared.Coordinate.ChangeFlags;
                var originalAccessory = outfit.Prepared.Coordinate.AccessoryToCheck;
                var originalBodyStyle = outfit.Prepared.Clothing.BodyStyle;

                var date = new LovePlusLoverDateScriptState();
                date.SetPart(11);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(game, commands);
                using var stage = new LovePlusLoverDateStageContext(date, entry);
                stage.Bind(runtime);
                stage.BindProcess(commands, new LovePlusLoverScriptProcessState());
                var clock = stage.Clock;
                runtime.BindScriptClock(new DateTime((int)clock.year, clock.month, clock.day,
                    clock.hour, clock.minute, clock.second, clock.millisecond), clock.weekday);
                LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, 85, -1);
                LovePlusLoverDateCoordinate.PreparedOutfit lastPresented = null;
                stage.BindFashion(commands, runtime, outfit, new LovePlusLoverFashionHistory(game),
                    presentOutfit: p => lastPresented = p);

                uint Coordinate(uint kind) =>
                    LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(43, kind, (uint)girl));

                // Exact Bug #2 sequence: k937[17] context 12 (home-date quiz reward) -> repeat 12 -> k937[15] context 2 (casual)
                // -> school/location overrides (1, 0, 9->1) -> look contexts (17, 18) -> nightwear (10) -> context 3 reuse.
                Require(Coordinate(12) == 2 && outfit.Prepared.Context == 12 && lastPresented != null &&
                    outfit.Prepared.Coordinate.Appearance.Cloth[0] >= 0,
                    "Date native43(12) failed for girl=" + girl);
                var firstAltBody = outfit.Prepared.Coordinate.Appearance.Cloth[0];
                var firstAltVariant = outfit.Prepared.Coordinate.Appearance.Variants[0];
                checks++;

                Require(Coordinate(12) == 2 && outfit.Prepared.Context == 12 &&
                    (outfit.Prepared.Coordinate.Appearance.Cloth[0] != firstAltBody ||
                     outfit.Prepared.Coordinate.Appearance.Variants[0] != firstAltVariant),
                    "Repeated Date native43(12) did not avoid immediate recent repeat for girl=" + girl);
                checks++;

                foreach (var ctx in new uint[] { 2, 1, 0, 9, 17, 18, 10 })
                {
                    var expectedCtx = ctx == 9 ? 1 : (int)ctx;
                    Require(Coordinate(ctx) == 2 && outfit.Prepared.Context == expectedCtx &&
                        outfit.Prepared.Coordinate.Appearance.Cloth[0] >= 0,
                        "Date native43(" + ctx + ") failed for girl=" + girl);
                    Require(JToken.DeepEquals(originalTemporary, JObject.FromObject(outfit.Prepared.Coordinate.Temporary)),
                        "Date native43(" + ctx + ") corrupted active Temporary wardrobe for girl=" + girl);
                    Require(outfit.Prepared.Coordinate.ChangeFlags == originalChangeFlags &&
                        outfit.Prepared.Coordinate.AccessoryToCheck == originalAccessory,
                        "Date native43(" + ctx + ") corrupted FashionCheck fields for girl=" + girl);
                    checks++;
                }

                // Returning to context 3 must reuse the original date Temporary and restore its BodyStyle.
                Require(Coordinate(3) == 2 && outfit.Prepared.Context == 3 &&
                    JToken.DeepEquals(originalTemporary, JObject.FromObject(outfit.Prepared.Coordinate.Temporary)) &&
                    outfit.Prepared.Clothing.BodyStyle == originalBodyStyle,
                    "Date native43(3) reuse after non-date contexts lost Temporary or BodyStyle for girl=" + girl);
                checks++;

                var completion = outfit.CompleteOrdinary(true);
                Require(outfit.Completed &&
                    JToken.DeepEquals(originalTemporary, JObject.FromObject(progression.LoverMode.Appearance.date_descriptor_48)),
                    "Date completion after non-date contexts did not commit original Temporary wardrobe for girl=" + girl);
                checks++;

                // After-school date (DateType=1 -> context 1 with Temporary == null) must never invent a Temporary outfit.
                var schoolProg = new LovePlusProgressionState();
                schoolProg.LoverMode.CompleteConfession(girl, schoolProg.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var schoolGame = new ScenarioGameState();
                for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(schoolGame).Set(axis, 255);
                var schoolWhen = new DateTime(2026, 4, 20, 16, 0, 0);
                var schoolEntry = LovePlusLoverDateEntryContext.FromArchive(1, 201, schoolWhen, 16, 0);
                var schoolOutfit = LovePlusLoverDateOutfit.PrepareOrdinary(schoolGame, schoolProg.LoverMode, schoolEntry);
                Require(schoolOutfit.Prepared.Coordinate.Temporary == null, "After-school date should start without Temporary.");
                foreach (var ctx in new[] { 12, 2, 1, 17 })
                {
                    schoolOutfit.CoordinateScript(ctx, schoolWhen, schoolGame, 85);
                    Require(schoolOutfit.Prepared.Context == ctx && schoolOutfit.Prepared.Coordinate.Temporary == null &&
                        schoolOutfit.Prepared.Coordinate.Appearance.Cloth[0] >= 0,
                        "After-school Date CoordinateScript(" + ctx + ") failed or invented Temporary for girl=" + girl);
                    checks++;
                }
            }

            Debug.Log("LOVEPLUS_DATE_SCRIPT_COORDINATE_CONTEXTS_OK girls=3 checks=" + checks);
        }
    }
}
