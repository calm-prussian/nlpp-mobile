using System;
using System.IO;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDateOutfitPresentationSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var database = LovePlusFashionDocument.FromJson(File.ReadAllText(
                "build/LovePlusContentFull/v1/performance/unity_fashion_v1.json"));
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_date_outfit_native.json"));
            var host = new GameObject("Date outfit presentation");
            try
            {
                var fashion = host.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(database);
                foreach (var row in proof["cases"])
                {
                    var girl = (uint)row["girl"];
                    var draw = 0;
                    var inventory = row["inventory"].ToObject<int[]>();
                    var prepared = LovePlusLoverDateCoordinate.Prepare(girl, 3, (int)row["month"],
                        (int)row["personality"], (int)row["feeling"], (int)row["runtime_kind"],
                        (int)row["captured_charm"], 0, 0,
                        row["appearance"].ToObject<LovePlusLoverAppearanceState>(),
                        row["relationship"].ToObject<LovePlusLoverFashionRelationship>(),
                        item => Array.IndexOf(inventory, item) >= 0, _ => false,
                        bound => (uint)row["draws"][draw++][1]);
                    //Exercise descriptor metadata which used to be lost by the
                    //presentation projection; these values do not trigger RNG.
                    prepared.Coordinate.Appearance.HairVariant = 7;
                    prepared.Coordinate.Appearance.ColorKind = 2;
                    prepared.Coordinate.Appearance.SuntanMode = 1;
                    prepared.Coordinate.Appearance.SuntanStrength = 2;
                    var before = JsonConvert.SerializeObject(prepared.Coordinate.Appearance);
                    var drawsBefore = draw;
                    fashion.ResetCharacter(girl);
                    fashion.ApplyDateOutfit(girl, prepared);
                    if (JsonConvert.SerializeObject(fashion.CaptureCoordinateAppearance(girl)) != before || draw != drawsBefore)
                        throw new InvalidOperationException("Date presentation changed or rerolled the prepared outfit");
                    var captured = fashion.CaptureCoordinateAppearance(girl);
                    captured.Cloth[0] = -1;
                    if (JsonConvert.SerializeObject(prepared.Coordinate.Appearance) != before ||
                        JsonConvert.SerializeObject(fashion.CaptureCoordinateAppearance(girl)) != before)
                        throw new InvalidOperationException("Date presentation snapshot aliases its owner");
                    var completion = LovePlusLoverDateOutfitCompletion.Complete(prepared.Owner,
                        prepared.Relationship, prepared.Coordinate.Temporary, 0, 0, null, true);
                    var ordinary = LovePlusLoverOrdinaryAppearance.Rebuild(girl, completion.Owner, completion.Relationship, 1);
                    completion.VisibleAppearance = ordinary.Appearance;
                    completion.VisibleBodyStyle = ordinary.BodyStyle;
                    var completedBefore = JsonConvert.SerializeObject(completion.VisibleAppearance);
                    fashion.ApplyCompletedDateOutfit(girl, completion);
                    if (JsonConvert.SerializeObject(fashion.CaptureCoordinateAppearance(girl)) != completedBefore)
                        throw new InvalidOperationException("Completed date presentation retained its temporary outfit");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
            LovePlusVisibleFashionSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_DATE_OUTFIT_PRESENTATION_OK: prepared descriptors applied without reroll/alias; metadata retained; existing visible-fashion regression passed. No rendered capture claim.");
        }
    }
}
