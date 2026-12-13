using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>Actual Fashion controller events, without pretending to load
    /// a GPU actor or to naturally qualify the controlled outfit descriptor.</summary>
    public static class LovePlusLplusAppearanceCacheUiSmokeTest
    {
        public static void RunEntryRegressionFromCommandLine()
        {
            RunFromCommandLine();
            LovePlusTitleVisibleFashionSmokeTest.RunFromCommandLine();
            LovePlusLplusLifetimeSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_LPLUS_ENTRY_REGRESSION_PASS: cached-legs/title/lifetime; graphics=separate");
        }

        public static void RunFromCommandLine()
        {
            var document=LovePlusFashionDocument.FromJson(File.ReadAllText(Path.Combine(
                LovePlusExternalContentRoot.DefaultPath,"performance/unity_fashion_v1.json")));
            var node=new GameObject("Lplus Private Cache Publication Checks");
            var checks=0;
            var overrides=JObject.Parse(File.ReadAllText("tools/data/lplus_appearance_cache_native.json"))["suntanOverrides"];
            try
            {
                var controller=node.AddComponent<LovePlusFashionPresentationController>();controller.Initialize(document);
                for(uint girl=0;girl<3;girl++)
                {
                    controller.ResetCharacter(girl);controller.InitializeCharacter(girl);
                    var fresh=controller.CaptureLplusSuntanOverride(girl);
                    Need(fresh.Mode==(sbyte)overrides["initial"][0]&&fresh.Strength==(byte)overrides["initial"][1],"Fashion constructor override differs.");checks++;
                    var axis=LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl);
                    var pair=document.characters.Single(c=>c.character_axis==axis).records
                        .Where(r=>r.family=="cloth"&&r.type==0).GroupBy(r=>r.selector)
                        .Select(g=>g.GroupBy(r=>r.variant).Select(g=>g.First()).ToArray())
                        .First(g=>g.Length>=2&&document.TryResolveCloth(axis,(uint)g[0].selector,(uint)g[0].variant,out _)&&
                            document.TryResolveCloth(axis,(uint)g[1].selector,(uint)g[1].variant,out _));
                    var first=controller.CaptureCoordinateAppearance(girl);
                    first.Cloth[0]=pair[0].selector;first.Variants[0]=(uint)pair[0].variant;
                    var cache=new LovePlusLplusAppearanceCache();Need(cache.Accept(first),"Initial body did not enter cache.");
                    var events=0;LovePlusCommittedFashionState last=null;
                    void Published(LovePlusCommittedFashionState value) {events++;last=value;}
                    controller.FashionCommitted+=Published;
                    try
                    {
                        Apply(controller,girl,first);
                        controller.CompleteLplusCachedAppearance(girl,cache.Capture(),true);
                        Need(events==1&&last.Resolution.Variant==first.Variants[0],"Actual controller did not publish cached variant.");
                        var changed=first.Copy();changed.Variants[0]=(uint)pair[1].variant;Apply(controller,girl,changed);
                        Need(!cache.Accept(changed),"Variant-only change wrongly replaced Girl cache.");
                        controller.CompleteLplusCachedAppearance(girl,cache.Capture(),false);
                        Need(events==1,"Suppressed original comparison still published FashionCommitted.");
                        Need(controller.CaptureCoordinateAppearance(girl).Variants[0]==changed.Variants[0],"Suppressing publication overwrote real Fashion.");
                        Need(controller.CaptureCommittedCoordinateAppearance(girl).Variants[0]==first.Variants[0],"C2 body query read uncommitted Fashion variant.");
                        controller.CompleteLplusCachedAppearance(girl,cache.Capture(),true); //Original mode0 forces apply1.
                        Need(events==2&&last.Resolution.Variant==first.Variants[0],"Forced mode0 published newer Fashion instead of old cache.");
                        Need(controller.CaptureCoordinateAppearance(girl).Variants[0]==changed.Variants[0],"Publication view escaped into real Fashion.");
                        var restored=cache.Capture();for(var i=0;i<7;i++)restored.Items[i]=100+i;
                        restored.GeneratedItems[0]=200;
                        controller.RestoreLplusCachedCoordinate(girl,restored);
                        var actual=controller.CaptureCoordinateAppearance(girl);
                        Need(actual.Items.All(v=>v==-1)&&actual.GeneratedItems[0]==200&&actual.Variants[0]==first.Variants[0],
                            "Actual413150/422384 restore did not clear manual slots/preserve generated/cache variants.");
                        checks+=9;

                        //L+ can retain the body's variant for a linked leg
                        //whose FSP table has only variant zero (phone:738/1).
                        var leg = document.characters.Single(c=>c.character_axis==axis).records
                            .Where(r=>r.family=="leg" && r.variant==0 &&
                                !document.TryResolveCloth(axis,(uint)r.selector,1,out _))
                            .OrderByDescending(r=>r.selector==738).First();
                        var linked = first.Copy();
                        linked.Cloth[2]=leg.selector;linked.Variants[2]=1;
                        Apply(controller,girl,linked);
                        controller.CompleteLplusCachedAppearance(girl,linked,true);
                        Need(last.ClothResolutions.Any(r=>r.Selector==leg.selector && r.Variant==1 &&
                            r.Resource!=null && r.Record.variant==0),
                            "Cached L+ publication dropped the independent leg model or changed its requested variant.");
                        Need(controller.CaptureCommittedCoordinateAppearance(girl).Variants[2]==1,
                            "Leg resource resolution rewrote the cached descriptor.");
                        Need(!document.TryResolveVisibleCloth(axis,(uint)pair[0].selector,uint.MaxValue,out _),
                            "Missing body variants must still fail instead of substituting an outfit.");
                        checks+=3;
                    }
                    finally {controller.FashionCommitted-=Published;}
                    foreach(var row in overrides["rows"])
                    {
                        controller.SetSuntan(unchecked((uint)(int)row["mode"]),(uint)row["strength"],girl);
                        var raw=controller.CaptureLplusSuntanOverride(girl);
                        Need(raw.Mode==(sbyte)row["result"][0]&&raw.Strength==(byte)row["result"][1],"Raw Fashion override writer differs.");
                        controller.RestoreLplusCachedCoordinate(girl,cache.Capture());
                        Need(controller.CaptureLplusSuntanOverride(girl)==raw,"Cached descriptor overwrote the explicit Fashion override.");checks+=2;
                    }
                }
                Debug.Log("LOVEPLUS_LPLUS_CACHE_UI_PASS checks="+checks+" actual-controller/events/variant-suppression/forced-publication/manual-clear;GPU=separate");
            }
            finally {UnityEngine.Object.DestroyImmediate(node);}
        }
        private static void Apply(LovePlusFashionPresentationController c,uint girl,LovePlusCoordinateAppearance d) =>
            c.ApplyMeetingOutfit(girl,new LovePlusLoverMeetingCoordinate.Prepared {Context=13,Visible=d.Copy()});
        private static void Need(bool value,string message) {if(!value)throw new InvalidOperationException(message);}
    }
}
