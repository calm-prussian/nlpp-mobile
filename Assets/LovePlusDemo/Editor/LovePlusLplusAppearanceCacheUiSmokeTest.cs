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
        public static void RunOutfitOrderAndLipSyncRegressionFromCommandLine()
        {
            var fashionPath = ResolveRuntimeJson("performance/unity_fashion_v1.json",
                "unity-assets/bootstrap/LovePlusDemo/Runtime/unity_fashion_v1.json");
            var document = LovePlusFashionDocument.FromJson(File.ReadAllText(fashionPath));
            var node = new GameObject("Lplus Outfit Order And LipSync Regression");
            var checks = 0;
            try
            {
                var controller = node.AddComponent<LovePlusFashionPresentationController>();
                controller.Initialize(document);
                for (uint girl = 0; girl < 3; girl++)
                {
                    controller.ResetCharacter(girl);
                    controller.InitializeCharacter(girl);
                    var axis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl);
                    var bodies = document.characters.Single(c => c.character_axis == axis).records
                        .Where(r => r.family == "cloth" && r.type == 0)
                        .GroupBy(r => r.selector)
                        .Select(g => g.First())
                        .Where(r => document.TryResolveCloth(axis, (uint)r.selector, (uint)r.variant, out _))
                        .Take(2).ToArray();
                    Need(bodies.Length >= 2, "Expected at least two distinct body cloths for L+ outfit staging check.");
                    var first = controller.CaptureCoordinateAppearance(girl);
                    first.Cloth[0] = bodies[0].selector;
                    first.Variants[0] = (uint)bodies[0].variant;
                    var cache = new LovePlusLplusAppearanceCache();
                    Need(cache.Accept(first), "Initial body did not enter GirlTask cache.");
                    var events = 0;
                    LovePlusCommittedFashionState last = null;
                    void Published(LovePlusCommittedFashionState value) { events++; last = value; }
                    controller.FashionCommitted += Published;
                    try
                    {
                        Apply(controller, girl, first);
                        controller.CompleteLplusCachedAppearance(girl, cache.Capture(), true);
                        Need(events == 1 && last.Resolution.Selector == (uint)first.Cloth[0],
                            "Initial L+ appearance did not publish.");
                        VerifyStagedContextAppearanceAndFollowUpCommit(
                            controller, cache, girl, first, bodies[1].selector, (uint)bodies[1].variant,
                            () => events, () => last, ref checks);
                    }
                    finally { controller.FashionCommitted -= Published; }
                }
                VerifyLipSyncPreFaceAndEnableContract(ref checks);
                Debug.Log("LOVEPLUS_LPLUS_OUTFIT_LIPSYNC_PASS checks=" + checks +
                    " staged-0x1f4630-no-premature-commit/follow-up-on-commit/pre-face-mouth-fallback/lipsync-reenable");
            }
            finally { UnityEngine.Object.DestroyImmediate(node); }
        }

        private static void VerifyStagedContextAppearanceAndFollowUpCommit(
            LovePlusFashionPresentationController controller,
            LovePlusLplusAppearanceCache cache,
            uint girl,
            LovePlusCoordinateAppearance initial,
            int alternateBody,
            uint alternateVariant,
            Func<int> readEvents,
            Func<LovePlusCommittedFashionState> readLast,
            ref int checks)
        {
            // 0x1f4630 (RefreshContextAppearance) stages a new body into Fashion
            // + GirlTask cache without publishing a 3D swap yet; follow-up script
            // on(girl) commits and publishes underneath the white fadeout cover.
            var alternate = initial.Copy();
            alternate.Cloth[0] = alternateBody;
            alternate.Variants[0] = alternateVariant;
            var beforeStageEvents = readEvents();
            var committedBeforeStage = controller.CaptureCommittedCoordinateAppearance(girl).Cloth[0];
            Apply(controller, girl, alternate);
            Need(cache.Accept(alternate), "Alternate body did not enter GirlTask cache.");
            controller.CompleteLplusCachedAppearance(girl, cache.Capture(), publish: false);
            Need(readEvents() == beforeStageEvents,
                "RefreshContextAppearance staged body prematurely published FashionCommitted before white fadeout.");
            Need(controller.CaptureCommittedCoordinateAppearance(girl).Cloth[0] == committedBeforeStage,
                "Staged body overwrote the currently visible committed outfit before on(girl).");
            Need(controller.CaptureCoordinateAppearance(girl).Cloth[0] == alternate.Cloth[0],
                "Staged body was lost from Fashion before follow-up on(girl) commit.");
            controller.Commit(girl);
            Need(readEvents() == beforeStageEvents + 1 && readLast().Resolution.Selector == (uint)alternate.Cloth[0],
                "Follow-up on(girl) Commit did not publish the staged alternate outfit.");
            checks += 5;
        }

        public static void RunEntryRegressionFromCommandLine()
        {
            RunFromCommandLine();
            LovePlusTitleVisibleFashionSmokeTest.RunFromCommandLine();
            LovePlusLplusLifetimeSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_LPLUS_ENTRY_REGRESSION_PASS: cached-legs/title/lifetime; graphics=separate");
        }

        public static void RunFromCommandLine()
        {
            var fashionPath = ResolveRuntimeJson("performance/unity_fashion_v1.json",
                "unity-assets/bootstrap/LovePlusDemo/Runtime/unity_fashion_v1.json");
            var document=LovePlusFashionDocument.FromJson(File.ReadAllText(fashionPath));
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

                        var otherBody = document.characters.Single(c => c.character_axis == axis).records
                            .First(r => r.family == "cloth" && r.type == 0 && r.selector != pair[0].selector &&
                                document.TryResolveCloth(axis, (uint)r.selector, (uint)r.variant, out _));
                        VerifyStagedContextAppearanceAndFollowUpCommit(
                            controller, cache, girl, first, otherBody.selector, (uint)otherBody.variant,
                            () => events, () => last, ref checks);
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
                VerifyLipSyncPreFaceAndEnableContract(ref checks);
                VerifyIssue33SchoolAndFixedLplusCoordinates(controller, document, ref checks);
                Debug.Log("LOVEPLUS_LPLUS_CACHE_UI_PASS checks="+checks+" actual-controller/events/variant-suppression/forced-publication/manual-clear/staged-outfit/lipsync/category6-fixed;GPU=separate");
            }
            finally {UnityEngine.Object.DestroyImmediate(node);}
        }

        public static void RunIssue33CoordinateChecksFromCommandLine()
        {
            var fashionPath = ResolveRuntimeJson("performance/unity_fashion_v1.json",
                "unity-assets/bootstrap/LovePlusDemo/Runtime/unity_fashion_v1.json");
            var document = LovePlusFashionDocument.FromJson(File.ReadAllText(fashionPath));
            var node = new GameObject("Issue 33 Lplus Coordinate & Cache Checks");
            var checks = 0;
            try
            {
                var controller = node.AddComponent<LovePlusFashionPresentationController>();
                controller.Initialize(document);
                VerifyLipSyncPreFaceAndEnableContract(ref checks);
                VerifyIssue33SchoolAndFixedLplusCoordinates(controller, document, ref checks);
                Debug.Log("LOVEPLUS_ISSUE33_COORDINATE_CHECKS_PASS checks=" + checks);
            }
            finally { UnityEngine.Object.DestroyImmediate(node); }
        }

        private static void VerifyIssue33SchoolAndFixedLplusCoordinates(
            LovePlusFashionPresentationController controller,
            LovePlusFashionDocument document,
            ref int checks)
        {
            // 1. Fresh LovePlusLplusAppearanceCache must accept its first candidate even if all IDs are -1.
            var freshCache = new LovePlusLplusAppearanceCache();
            var empty = new LovePlusCoordinateAppearance();
            Need(freshCache.Accept(empty) && !freshCache.Accept(empty),
                "Fresh LovePlusLplusAppearanceCache must accept its initial candidate once and deduplicate thereafter.");
            checks++;

            // 2. Category 6 (0x41cecc: Activity 1 sleeping, Activity 2 waking, Sunday Activity 3 breakfast)
            // and fixed L+ club/PE contexts (11, 19, 21) must resolve valid Lover clothing across all 3 heroines.
            var expectedCategory6Bodies = new[]
            {
                new[] { 83, 396 },
                new[] { 168, 412 },
                new[] { 248, 427 },
            };
            var clock = new DateTime(2026, 12, 27, 2, 15, 0);
            for (uint girl = 0; girl < 3; girl++)
            {
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession((int)girl, progression.Relationship(girl), progression.Calendar.OriginalDate);
                var state = new ScenarioGameState();
                controller.ResetCharacter(girl);
                controller.InitializeCharacter(girl);
                controller.ApplyLplusSchoolCoordinate(girl, clock, -1, progression.LoverMode, state);
                var staged = controller.CaptureVisibleCoordinateAppearance(girl);
                var mode3Cache = new LovePlusLplusAppearanceCache();
                Need(expectedCategory6Bodies[girl].Contains(staged.Cloth[0]) && mode3Cache.Accept(staged),
                    $"Issue #33 category 6 L+ coordinate failed for girl={girl}: body={staged.Cloth[0]}");
                checks++;

                foreach (byte fixedKind in new byte[] { 11, 19, 21 })
                {
                    controller.ResetCharacter(girl);
                    controller.InitializeCharacter(girl);
                    Need(controller.ApplyLplusFixedCoordinate(girl, fixedKind, clock, -1, progression.LoverMode, state) &&
                         controller.CaptureVisibleCoordinateAppearance(girl).Cloth[0] >= 0,
                        $"L+ fixed coordinate kind={fixedKind} failed for girl={girl}");
                    checks++;
                }
            }
        }

        private static string ResolveRuntimeJson(string externalRelative, string bootstrapRelative)
        {
            var external = Path.Combine(LovePlusExternalContentRoot.DefaultPath, externalRelative);
            if (File.Exists(external)) return external;
            var bootstrap = Path.GetFullPath(bootstrapRelative);
            if (File.Exists(bootstrap)) return bootstrap;
            throw new FileNotFoundException("Runtime JSON missing from external content and bootstrap.", external);
        }

        private static void VerifyLipSyncPreFaceAndEnableContract(ref int checks)
        {
            var presentationJson = ResolveRuntimeJson("performance/unity_presentation_v3.json",
                "unity-assets/bootstrap/LovePlusDemo/Runtime/unity_presentation_v3.json");
            var presentationDoc = LovePlusPresentationDocument.FromJson(File.ReadAllText(presentationJson));
            Need(presentationDoc.TryGetFace(0, out var face0), "Default face 0 missing from presentation database.");

            var host = new GameObject("Lplus LipSync Regression Host");
            try
            {
                var anim = host.AddComponent<Animation>();
                var controller = host.AddComponent<LovePlusCharacterPresentationController>();
                controller.MotionCharacterAxis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl(2);
                var girlName = LovePlusCharacterAxes.CharacterNameFromPresentationAxis(controller.MotionCharacterAxis);
                var face0Assets = face0.assets_by_character[girlName];
                var clips = new System.Collections.Generic.List<AnimationClip>();
                foreach (var mouthName in face0Assets.mouth_open_type_0_to_5.Distinct())
                {
                    var clip = new AnimationClip { name = mouthName, legacy = true };
                    clips.Add(clip);
                }
                controller.Initialize(anim, clips.ToArray());
                controller.SetDatabase(presentationDoc);

                // 0x2200d4..0x2200f8: before any setFace (e.g. L+ State 5 entry voice),
                // SetMouthOpenType falls back to face 0 instead of silently no-oping.
                controller.SetMouthOpenType(3);
                Need(controller.GazeState.Mouth.Selected == face0Assets.mouth_open_type_0_to_5[3],
                    "SetMouthOpenType ignored voice mouth before any setFace was applied.");

                // Re-enabling lip-sync via UnityScenarioAudioSink clears a prior script's off/34 disable.
                var audioSink = host.AddComponent<UnityScenarioAudioSink>();
                var voiceSource = host.AddComponent<AudioSource>();
                var lipSync = host.AddComponent<LovePlusVoiceLipSync>();
                lipSync.Initialize(voiceSource, controller);
                audioSink.LipSyncChanged += lipSync.SetEnabled;
                var enabledField = typeof(LovePlusVoiceLipSync).GetField("lipSyncEnabled",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                audioSink.SetLipSync(false);
                Need(!(bool)enabledField.GetValue(lipSync), "Audio sink off/34 did not disable LovePlusVoiceLipSync.");
                audioSink.SetLipSync(true);
                Need((bool)enabledField.GetValue(lipSync), "L+ actor SetLipSync(true) did not re-enable LovePlusVoiceLipSync.");
                checks += 3;
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }
        private static void Apply(LovePlusFashionPresentationController c,uint girl,LovePlusCoordinateAppearance d) =>
            c.ApplyMeetingOutfit(girl,new LovePlusLoverMeetingCoordinate.Prepared {Context=13,Visible=d.Copy()});
        private static void Need(bool value,string message) {if(!value)throw new InvalidOperationException(message);}
    }
}
