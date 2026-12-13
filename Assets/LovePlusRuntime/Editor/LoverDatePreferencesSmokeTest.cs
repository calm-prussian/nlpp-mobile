using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDatePreferencesSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_date_preferences_native.json"));
            foreach (var row in proof["styles"])
            {
                var owner = LovePlusLoverAppearanceState.CreateNew(); var relation = LovePlusLoverFashionRelationship.CreateNew();
                owner.style_263 = (sbyte)row["style"]; owner.style_score_265 = (byte)row["scores"][0];
                owner.style_score_266 = (byte)row["scores"][1]; owner.style_score_267 = (byte)row["scores"][2];
                for (var i = 0; i < 3; i++) relation.flags_84[i + 4] = (sbyte)row["flags"][i];
                var satisfied = LovePlusLoverDatePreferences.ApplyClothing((uint)row["girl"], (int)row["personality"],
                    owner, relation, (int)row["body"], (int)row["satisfied"] != 0, (uint)row["answer"]);
                Need(owner.style_263 == (int)row["after_style"] &&
                    new[] { owner.style_score_265.Value, owner.style_score_266.Value, owner.style_score_267.Value }.SequenceEqual(row["after_scores"].ToObject<byte[]>()) &&
                    relation.flags_84.Skip(4).Take(3).SequenceEqual(row["after_flags"].ToObject<sbyte[]>()) && satisfied == ((int)row["after_satisfied"] != 0),
                    "Original420c38 differs: " + row);
            }
            foreach (var row in proof["hair"])
            {
                var owner = LovePlusLoverAppearanceState.CreateNew(); owner.hair_212 = 7;
                for (var i = 0; i < 72; i++) owner.hair_preferences_215[i] = new sbyte[] { -5, -1, 0, 1, 5 }[i % 5];
                LovePlusLoverDatePreferences.ApplyHair((uint)row["girl"], owner, (int)row["selector"], (int)row["accepted"] != 0);
                Need(owner.hair_212 == (int)row["style"] && owner.hair_214 == unchecked((byte)(int)row["hair214"]) && owner.hair_preferences_215.SequenceEqual(row["matrix"].ToObject<sbyte[]>()), "Original420804 differs: " + row);
            }
            foreach (var row in proof["colors"])
            {
                var owner = LovePlusLoverAppearanceState.CreateNew();
                owner.clothing_25d = 10; owner.clothing_25e = 20; owner.clothing_25f = 30;
                owner.clothing_260 = 40; owner.clothing_261 = 50; owner.clothing_262 = 60;
                owner.clothing_kind_2b6 = 7; owner.clothing_kind_2b7 = 8; owner.elapsed_31c = 19;
                var proposed = new LovePlusCoordinateAppearance { Color = new uint[] { 123, 124, 125 } };
                LovePlusLoverDatePreferences.ApplyColor(owner, proposed, (int)row["accepted"] != 0);
                Need(new[] {owner.clothing_25d.Value, owner.clothing_25e.Value, owner.clothing_25f.Value,
                    owner.clothing_260.Value, owner.clothing_261.Value, owner.clothing_262.Value}.SequenceEqual(row["colors"].ToObject<byte[]>()) &&
                    new[] {owner.clothing_kind_2b6.Value,owner.clothing_kind_2b7.Value}.SequenceEqual(row["kinds"].ToObject<byte[]>()) &&
                    owner.elapsed_31c == (int)row["elapsed"], "Original421cf0 differs");
            }
            foreach (var row in proof["hair_queries"])
                Need(LovePlusLoverDatePreferences.HairLength((uint)row[0], (int)row[1]) == (int)row[2], "Original417fd0 visible hair lookup differs: " + row);
            VerifyBindings(proof);
            VerifySave();
            Debug.Log("LOVEPLUS_LOVER_DATE_PREFERENCES_OK: 720 original420c38, 418 original420804,6 original421cf0,209 current hair queries; live presentation queries, VM writes/replay guards, preference owner copy and disk save.");
        }

        private static void VerifyBindings(JObject proof)
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var lover = progression.LoverMode;
            var game = new ScenarioGameState();
            var date = new DateTime(2012, 4, 15, 12, 0, 0);
            lover.Appointments.BeginDraft(0); lover.Appointments.SelectDate(date);
            lover.Appointments.SelectSpot(201); lover.Appointments.CommitDraft(false);
            var entry = LovePlusLoverDateEntryContext.FromMainDateTask(lover.Appointments, date);
            var outfit = LovePlusLoverDateOutfit.PrepareOrdinary(game, lover, entry, _ => false);
            var visible = outfit.Prepared.Coordinate.Appearance.Copy();
            var commands = new NativeCommandRegistry();
            LovePlusLoverDatePreferences.Configure(commands, outfit, lover, _ => visible);
            var vm = new ScenarioRuntime(game, commands);

            //Keep one live callback and change its descriptor after binding, as
            //native36/40 do. Both queries must see these latest display values.
            foreach (var row in proof["hair_queries"].Where(row => (int)row[0] == 0))
            {
                visible.Hair = (int)row[1];
                Need(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(186, 0)) == unchecked((uint)(int)row[2]),
                    "VM186 read a prepared snapshot instead of current presentation");
            }
            foreach (var row in proof["styles"].Where(row => (int)row["girl"] == 0).GroupBy(row => (int)row["body"]).Select(group => group.First()))
            {
                visible.Cloth[0] = (int)row["body"];
                var expected = LovePlusLoverDateAccessories.GetBody(0, visible.Cloth[0])?.style ?? -1;
                Need(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(188, 0)) == unchecked((uint)expected),
                    "VM188 read a prepared snapshot instead of current presentation");
            }
            visible = null;
            Need(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(186, 0)) == 1 &&
                LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(188, 0)) == 0,
                "Absent visible Fashion owner defaults differ");

            var temporary = outfit.Prepared.Coordinate.Temporary;
            temporary.Hair = LovePlusLoverDateHair.Selector(0, 0, 1);
            temporary.Color = new uint[] { 101, 102, 103 };
            var expectedOwner = lover.Appearance.Copy();
            var expectedRelation = lover.FashionRelationship.Copy();
            var expectedSatisfied = LovePlusLoverDatePreferences.ApplyClothing(0, lover.CharacterType.Value,
                expectedOwner, expectedRelation, temporary.Cloth[0], outfit.Prepared.Clothing.PreferredStyleSatisfied, 1);
            LovePlusLoverDatePreferences.ApplyHair(0, expectedOwner, temporary.Hair, true);
            LovePlusLoverDatePreferences.ApplyColor(expectedOwner, temporary, true);
            foreach (var native in new[] { 190, 192, 194 })
                LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(native, 1, 0));
            Need(JsonConvert.SerializeObject(lover.Appearance) == JsonConvert.SerializeObject(expectedOwner) &&
                JsonConvert.SerializeObject(lover.FashionRelationship) == JsonConvert.SerializeObject(expectedRelation) &&
                outfit.Prepared.Clothing.PreferredStyleSatisfied == expectedSatisfied,
                "Preference VM argument order or proposal source differs");
            Need(JsonConvert.SerializeObject(outfit.Prepared.Owner) == JsonConvert.SerializeObject(lover.Appearance) &&
                JsonConvert.SerializeObject(outfit.Prepared.Relationship) == JsonConvert.SerializeObject(lover.FashionRelationship),
                "Preference write left stale prepared owners");
            var before = JsonConvert.SerializeObject(lover.CaptureSnapshot());
            foreach (var replay in new byte[] { 1, 2, 255 })
            {
                LovePlusLoverDatePreferences.Configure(commands, outfit, lover, _ => visible, replay);
                foreach (var native in new[] { 190, 192, 194 })
                    LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(native, 2, 0));
                Need(JsonConvert.SerializeObject(lover.CaptureSnapshot()) == before, "Replay mutated long-term preference owners");
            }
        }

        private static void VerifySave()
        {
            var progression = new LovePlusProgressionState(); progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2012,4,9,LovePlusOriginalCalendarDateSeed.Id));
            var live = progression.LoverMode; var before = JsonConvert.SerializeObject(live.CaptureSnapshot());
            var copy = LovePlusLoverModeState.FromSnapshot(live.CaptureSnapshot());
            LovePlusLoverDatePreferences.ApplyHair(0, copy.Appearance, LovePlusLoverDateHair.Selector(0, 0, 1), true);
            LovePlusLoverDatePreferences.ApplyColor(copy.Appearance, new LovePlusCoordinateAppearance {Color=new uint[]{80,90,100}}, true);
            copy.FashionRelationship.flags_84[6] = 1;
            LovePlusLoverDatePreferences.ApplyClothing(0, copy.CharacterType.Value, copy.Appearance,
                copy.FashionRelationship, 0, true, 1);
            Need(JsonConvert.SerializeObject(live.CaptureSnapshot()) == before, "Preference clone leaked before date commit");
            var document = LovePlusSaveCodec.Capture(progression, new ScenarioGameState(),1);
            document.progression.lover_mode.appearance = copy.Appearance;
            document.progression.lover_mode.fashion_relationship = copy.FashionRelationship;
            var store = new LovePlusJsonSaveStore(Path.Combine(Application.dataPath,"../build/lover-implementation-20261024/date-preferences-save"));
            store.Save("preferences",document);Need(store.TryLoad("preferences",out var saved),"Preference save missing");
            var restored = LovePlusSaveCodec.Restore(saved).Progression.LoverMode;
            Need(JsonConvert.SerializeObject(restored.Appearance) == JsonConvert.SerializeObject(copy.Appearance),"Preference state lost on disk roundtrip");
            Need(JsonConvert.SerializeObject(restored.FashionRelationship) == JsonConvert.SerializeObject(copy.FashionRelationship),
                "Preference relationship flags lost on disk roundtrip");
        }
        private static void Need(bool value,string message) {if(!value)throw new InvalidOperationException(message);}
    }
}
