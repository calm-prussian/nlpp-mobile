using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTitleVisibleFashionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("tools/data/title_visible_fashion_native.json"));
            var corpora = ((JObject)fixture["sources"]).Properties().ToDictionary(value => value.Name,
                value => JObject.Parse(File.ReadAllText("tools/data/" + value.Name)));
            var contentRoot = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT") ??
                Path.GetFullPath("build/LovePlusContent/v1");
            var database = LovePlusFashionDocument.FromJson(File.ReadAllText(
                Path.Combine(contentRoot, "performance/unity_fashion_v1.json")));
            var holder = new GameObject("Original Title final descriptor publication");
            var fashion = holder.AddComponent<LovePlusFashionPresentationController>();
            fashion.Initialize(database);
            var state = new ScenarioGameState();
            //A stale ScriptProcess environment must not control Title. The
            //real caller explicitly passes background-1/filter1, without3ebb1c.
            fashion.SetCoordinateEnvironment(new LovePlusFashionCoordinateEnvironment
            {
                CurrentBackground = () => 0,
                CurrentState = () => state,
                CurrentResolvedBackground = () => 49,
                CurrentScriptWeather = () => 2,
                CurrentScriptUmbrellaMode = () => 2
            });
            var projections = 0;
            var publications = 0;
            var candidateUmbrellas = 0;
            try
            {
                foreach (var row in fixture["cases"])
                {
                    var source = corpora[(string)row["corpus"]]["rows"][(int)row["index"]];
                    var girl = (uint)source["girl"];
                    var label = $"{row["corpus"]}:{row["index"]} girl={girl} date={source["date"]} hour={source["hour"]}";
                    var raw = LovePlusVisibleFashionSmokeTest.Read(source["expected"]);
                    var expected = LovePlusVisibleFashionSmokeTest.Read(row["expected"]);
                    var owner = source["after"].ToObject<LovePlusLoverAppearanceState>();
                    owner.casual_descriptor_0c = LovePlusVisibleFashionSmokeTest.Read(source["casual_after"]);
                    var rawJson = JsonConvert.SerializeObject(raw);
                    var projectedOwner = owner.Copy();
                    var projected = LovePlusVisibleFashion.PrepareLover(girl, raw, -1, 0,
                        (uint)source["expected"]["coat_equip"], (uint)source["expected"]["outer_equip"],
                        database, projectedOwner);
                    Check(projected, expected, "Runtime final descriptor " + label);
                    Need(projectedOwner.flags_20c == (uint)row["flags"] &&
                         projectedOwner.display_accessory_seen_32c == (uint)row["seen"],
                        "Title final descriptor lost its original Lover side effects.");
                    Need(JsonConvert.SerializeObject(raw) == rawJson, "Title projection changed raw coordinate output.");
                    if (raw.Items[3] >= 369 && raw.Items[3] <= 377)
                    {
                        candidateUmbrellas++;
                        Need(projected.Items[3] == -1, "The native Title mask retained a candidate umbrella.");
                    }
                    projections++;
                    //Context25's30 rare outfits require the separate rebuilt
                    //model resource contract. Their full runtime descriptors
                    //are checked above; ordinary publication has504 cases.
                    if ((int)source["expected"]["context"] == 25) continue;
                    fashion.ResetCharacter(girl);
                    LovePlusCommittedFashionState committed = null;
                    LovePlusFashionItemVisualState items = null;
                    LovePlusFashionAppearanceState appearance = null;
                    LovePlusCoordinateAppearance published = null;
                    void Cloth(LovePlusCommittedFashionState value)
                    { committed = value; published = fashion.CaptureVisibleCoordinateAppearance(girl); }
                    void Items(LovePlusFashionItemVisualState value) => items = value;
                    void Appearance(LovePlusFashionAppearanceState value) => appearance = value;
                    fashion.FashionCommitted += Cloth;
                    fashion.ItemVisualStateRequested += Items;
                    fashion.AppearanceChanged += Appearance;
                    try
                    {
                        fashion.ApplyTitleOutfit(girl, new LovePlusTitleLoverCoordinate.Prepared
                        {
                            Owner = owner,
                            Outfit = new LovePlusLoverMeetingCoordinate.Prepared
                            {
                                Visible = raw,
                                Casual = owner.casual_descriptor_0c,
                                BodyStyle = (int)source["expected"]["body_type"],
                                Context = (int)source["expected"]["context"]
                            }
                        });
                    }
                    finally
                    {
                        fashion.FashionCommitted -= Cloth;
                        fashion.ItemVisualStateRequested -= Items;
                        fashion.AppearanceChanged -= Appearance;
                    }
                    Need(committed != null && published != null && items != null && appearance != null,
                        "Title did not publish all model/appearance/item outputs.");
                    Check(published, expected, "Published final descriptor " + label);
                    var expectedItems = expected.GeneratedItems.Concat(expected.Items).Where(value => value >= 0)
                        .Select(value => (uint)value).Distinct().ToArray();
                    Need(committed.NativeActiveItemOrder.SequenceEqual(expectedItems) &&
                         items.ActiveItems.OrderBy(value => value).SequenceEqual(expectedItems.OrderBy(value => value)),
                        "Title final accessories were lost before real actor publication.");
                    Need(committed.Mp3Equip == (uint)source["expected"]["equip"],
                        label + $" MP3 changed: actual={committed.Mp3Equip} expected={source["expected"]["equip"]}");
                    var expectedCloth = expected.Cloth.Select((selector, slot) => new { selector, variant = expected.Variants[slot] })
                        .Where(value => value.selector >= 0).ToArray();
                    Need(committed.ClothResolutions.Select(value => (int)value.Selector).SequenceEqual(expectedCloth.Select(value => value.selector)) &&
                         committed.ClothResolutions.Select(value => value.Variant).SequenceEqual(expectedCloth.Select(value => value.variant)),
                        label + " final cloth changed: actual=" + string.Join(",", committed.ClothResolutions.Select(value => $"{value.Selector}/v{value.Variant}")) +
                        " expected=" + string.Join(",", expectedCloth.Select(value => $"{value.selector}/v{value.variant}")));
                    var nativeResources = row["resources"].ToArray();
                    for (var slot = 0; slot < nativeResources.Length; slot++)
                    {
                        var actualResource = committed.ClothResolutions[slot];
                        Need(actualResource.Resource.resource_id == (uint)nativeResources[slot]["main"] &&
                             (actualResource.VariantAuxResource?.resource_id ?? 0) == (uint)nativeResources[slot]["auxiliary"],
                            label + " main/variant resource differs from4132bc/423648 at slot=" + slot);
                    }
                    Need(appearance.HairResolution?.Selector == committed.HairResolution?.Selector,
                        "Title appearance event overwrote the projected model hair.");
                    Need(fashion.CaptureCoordinateAppearance(girl).Items.SequenceEqual(raw.Items),
                        "Title rendering cleared raw candidate items.");
                    var field = typeof(LovePlusFashionPresentationController).GetField("titleVisibleOwner",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    Need(field.GetValue(fashion) == null, "Title visibility leaked into a later ScriptProcess.");
                    publications++;
                }
                Need(projections == 534 && publications == 504 && candidateUmbrellas > 0,
                    "Incomplete Title descriptor regression corpus.");
                Debug.Log($"LOVEPLUS_TITLE_VISIBLE_FASHION_OK: {projections} original ARM descriptors; " +
                    $"{publications} real model/hair/item publications; {candidateUmbrellas} raw umbrella candidates preserved and hidden");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void Check(LovePlusCoordinateAppearance actual, LovePlusCoordinateAppearance expected, string label)
        {
            Need(actual.Cloth.SequenceEqual(expected.Cloth) && actual.Variants.SequenceEqual(expected.Variants) &&
                 actual.Items.SequenceEqual(expected.Items) && actual.GeneratedItems.SequenceEqual(expected.GeneratedItems) &&
                 actual.Hair == expected.Hair && actual.Color.SequenceEqual(expected.Color),
                label + " differs: actual=" + JsonConvert.SerializeObject(actual) + " expected=" + JsonConvert.SerializeObject(expected));
        }

        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
