using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateTextSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_text_native.json")));
            var count = 0;
            foreach (var row in proof["rows"])
            {
                var found = LovePlusLoverDateTextScope.TryMapResource((int)row["map"], out var category, out var index);
                var expected = row["lookup"];
                Require(found == (expected.Type != JTokenType.Null), "Native map validity: " + row);
                if (found) Require(category == (ushort)expected[0] && index == (int)expected[1], "Native map lookup: " + row);
                count++;
            }
            var text = LovePlusFriendMailTextCatalog.Parse(File.ReadAllBytes(Path.Combine(root,
                "unity-assets/content/LovePlusDemo/Runtime/Mail/textresource_jpn.bytes")));
            var resolver = new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo());
            using (var scope = new LovePlusLoverDateTextScope(resolver, text))
            {
                scope.SetSpotLabels(new short[] { 10001, 10101, 10201, 10301, 10401, 10501 });
                for (var i = 0; i < 6; i++)
                    Require(resolver.Resolve((string)proof["tokens"][24 + i], false).IsFullyResolved, "Six generated choices");
                scope.SetSpotLabels(new short[] { 1 });
                Require(resolver.Resolve((string)proof["tokens"][29], false).IsFullyResolved, "Native higher slot retention");
                scope.SetAppointmentMap(101);
                Require(resolver.Resolve("▲デート場所▲", false).Text == text.Resolve(0x301, 24), "Appointment main map owner");
                scope.SetStageClock(LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2012, 8, 15, 18, 47, 0)));
                Require(resolver.Resolve("▲時刻▲/▲現在時刻▲", false).Text == text.Resolve(0x101,18)+"/"+text.Resolve(0x101,18),
                    "Stage init uses process hour only");
                scope.SetAppointmentTime(18, 47);
                Require(resolver.Resolve("▲時刻▲", false).Text == text.Resolve(0x101,18)+text.Resolve(0x100,4)+text.Resolve(0x100,7)+text.Resolve(0x102,66),
                    "Appointment formatter minute digits");
                var retainedSlots = new[] { 12, 13, 14, 15, 16, 17, 19 };
                var retainedValues = new string[retainedSlots.Length];
                for (var i = 0; i < retainedSlots.Length; i++)
                    retainedValues[i] = resolver.Resolve(text.Resolve(0x200, retainedSlots[i]), false).Text;
                scope.SetAppointmentDate(new DateTime(2026, 11, 1));
                var invitation = resolver.Resolve("▲月▲▲日▲、▲デート場所▲", false);
                Require(invitation.IsFullyResolved && invitation.Text == text.Resolve(0x103, 10) +
                    text.Resolve(0x102, 0) + "、" + text.Resolve(0x301, 24), "Telephone selected date and place tokens");
                scope.SetAppointmentDate(new DateTime(2028, 2, 29));
                Require(resolver.Resolve("▲月▲▲日▲", false).Text == text.Resolve(0x103, 1) + text.Resolve(0x102, 28),
                    "Telephone replacement date uses selected month/day including leap day");
                for (var i = 0; i < retainedSlots.Length; i++)
                    Require(resolver.Resolve(text.Resolve(0x200, retainedSlots[i]), false).Text == retainedValues[i],
                        "Native date selection leaves other slots unchanged: " + retainedSlots[i]);
                using (var overrideScope = resolver.CreateDynamicScope())
                {
                    overrideScope.Set("▲デート場所▲", "<test>&");
                    Require(resolver.Resolve("▲デート場所▲").Text == "&lt;test&gt;&amp;", "Dynamic rich text safety");
                }
                Require(resolver.Resolve("▲デート場所▲",false).Text == text.Resolve(0x301,24), "Nested scope restore");
            }
            Require(!resolver.Resolve("▲デート場所▲").IsFullyResolved && !resolver.Resolve("▲生成選択肢６▲").IsFullyResolved,
                "Date owner leaked to later scene");
            Require(!resolver.Resolve("▲月▲▲日▲").IsFullyResolved, "Telephone date owner leaked to later scene");
            var older=resolver.CreateDynamicScope();var newer=resolver.CreateDynamicScope();
            older.Set("▲時刻▲","older");newer.Set("▲時刻▲","newer");older.Dispose();
            Require(resolver.Resolve("▲時刻▲",false).Text=="newer","Out of order scope disposal");newer.Dispose();
            CheckScriptNames(text);
            Debug.Log("LoverDateTextSmokeTest passed: "+count+" original ARM map lookups, TRB labels, stage clock and scope isolation.");
        }
        private static void CheckScriptNames(LovePlusFriendMailTextCatalog text)
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/script_name_text_native.json"));
            var profile = new LovePlusPlayerProfile("family", "given", "ふぁみりー", "ぎぶん", 4, 14);
            var count = 0;
            foreach (var row in proof["rows"])
            {
                var state = new ScenarioGameState();
                LovePlusLoverPlayerNameSession.InitializeNativeConstructor(state);
                for (uint index = 0; index < 5; index++) state.WriteNativeValue(0x4c510181 + index, (uint)row["codes"][(int)index]);
                state.WriteNativeValue(0x4c510186, (uint)row["kind"]);
                state.WriteNativeValue(LovePlusLoverPlayerNameSession.DailyValuesKey + 4, (bool)row["forced"] ? 1u : 0u);
                state.WriteNativeValue(0x4c510160, 1);
                for (uint girl = 0; girl < 3; girl++) state.WriteNativeValue(0x4c510161 + girl, (uint)row["names"][(int)girl]);
                var date = new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id);
                var progression = new LovePlusProgressionState(originalDate: date); var selected = (int)row["girl"];
                progression.LoverMode.CompleteConfession(selected, progression.Relationship((uint)selected), date);
                progression.LoverMode.SetCallingName((byte)row["names"][selected]);
                var before = Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot());
                var resolver = new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo());
                using (var scope = new LovePlusLoverDateTextScope(resolver, text))
                {
                    Action<bool> initialize = fresh => LovePlusLoverScriptNameText.Initialize(state, progression.LoverMode,
                        profile, text, scope.SetNativeSlot, scope.SetNativeSlotUnavailable, fresh);
                    initialize(true);
                    foreach (var write in row["writes"])
                    {
                        var slot = (int)write["slot"]; if (slot < 4) continue;
                        var expected = slot == 4 ? text.ResolvePlayerCallingName(profile.FamilyName, profile.GivenName,
                            profile.FamilyNameReading, profile.GivenNameReading, (int)write["girl"], (int)write["kind"], (int)write["code"]) : (string)write["text"];
                        Require(resolver.Resolve(text.Resolve(0x200,slot),false).Text == expected, "Original script initial name differs: " + row);
                    }
                    Require(!resolver.Resolve(text.Resolve(0x200,5),false).IsFullyResolved, "Initial name text fabricated a proposal from the profile.");
                    scope.SetNativeSlot(5,"actual proposal"); scope.SetNativeSlot(4,"spoken name");
                    scope.SetSpotLabels(new short[]{10001,10101,10201,10301,10401,10501});
                    var next = new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo());
                    scope.Rebind(next); scope.Rebind(next);
                    Require(resolver.Resolve(text.Resolve(0x200,4),false).Text=="Richard", "Old resolver retained a rebound scope.");
                    initialize(false);
                    Require(next.Resolve(text.Resolve(0x200,5),false).Text=="actual proposal" &&
                        next.Resolve(text.Resolve(0x200,4),false).Text!= "spoken name", "Stage init reset slot5 or failed to reset slot4.");
                    Require(next.Resolve(text.Resolve(0x200,29),false).IsFullyResolved, "Resolver replacement lost a resident generated label.");
                    scope.SetSpotLabels(new short[]{1});
                    Require(next.Resolve(text.Resolve(0x200,29),false).IsFullyResolved, "Shorter later menu erased higher resident slots.");
                    Require(before==Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot()),"Text initialization wrote game state/RNG.");
                    CheckPartialNames(state,progression.LoverMode,profile,text);
                    scope.Dispose();
                    Require(next.Resolve(text.Resolve(0x200,5),false).Text=="Richard" && !next.Resolve(text.Resolve(0x200,29),false).IsFullyResolved,
                        "Closing text scope leaked resident text or unavailable bindings.");
                }
                count++;
            }
            Debug.Log("LOVEPLUS_SCRIPT_NAME_TEXT_OK native="+count+" missing-fields/rebind/stage-init/resident-labels/source-isolation");
        }
        private static void CheckPartialNames(ScenarioGameState source, LovePlusLoverModeState lover,
            LovePlusPlayerProfile profile, LovePlusFriendMailTextCatalog text)
        {
            for (uint key=0x4c510181; key<=0x4c510186; key++)
            {
                var state = ScenarioGameState.FromSnapshot(source.CaptureSnapshot()); state.CopyNativeValue(0xf1234567,key);
                if (key == 0x4c510181) Require(!LovePlusLoverPlayerNameSession.TryReadPronunciation(state,0,out _),"Missing pronunciation became known0.");
                if (key == 0x4c510186) state.WriteNativeValue(LovePlusLoverPlayerNameSession.DailyValuesKey+4,0);
                if (key == 0x4c510186 || key == 0x4c510181 + (source.ReadNativeValue(LovePlusLoverPlayerNameSession.DailyValuesKey+4)!=0 ? 0u : source.ReadNativeValue(0x4c510186)))
                    Require(!LovePlusLoverPlayerNameSession.TryReadCurrent(state,out _,out _),"Partial current name became kind/code0.");
                var resolver = new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo());
                using (var scope = new LovePlusLoverDateTextScope(resolver,text))
                {
                    LovePlusLoverScriptNameText.Initialize(state,lover,profile,text,scope.SetNativeSlot,scope.SetNativeSlotUnavailable,true);
                    if(key==0x4c510181)Require(!resolver.Resolve(text.Resolve(0x200,4),false).IsFullyResolved,"Unknown family-code suffix used a made-up default.");
                }
            }
            var partial=ScenarioGameState.FromSnapshot(source.CaptureSnapshot()); var other=(lover.GirlId+1)%3;
            partial.CopyNativeValue(0xf1234567,0x4c510161+(uint)other);
            Require(!LovePlusLoverHerNameSession.TryReadName(partial,lover,other,out _),"Missing heroine field became default name0.");
            Require(LovePlusLoverHerNameSession.TryReadName(partial,lover,lover.GirlId,out _),"Independent current heroine record was lost.");
            var independent=ScenarioGameState.FromSnapshot(source.CaptureSnapshot());
            Require(LovePlusLoverPlayerNameSession.TryReadCurrent(independent,out var kind,out var code),"Complete original name query failed.");
            for(uint i=0;i<4;i++)independent.CopyNativeValue(0xf1234567,LovePlusLoverPlayerNameSession.DailyValuesKey+i);
            Require(LovePlusLoverPlayerNameSession.TryReadCurrent(independent,out var retainedKind,out var retainedCode) &&
                retainedKind==kind && retainedCode==code,"Unrelated unknown cooldown bytes blocked729050's actual name reads.");
            independent.WriteNativeValue(0x4c510181+(uint)kind,0);
            Require(LovePlusLoverPlayerNameSession.TryReadCurrent(independent,out _,out var zero) && zero==0,"Known pronunciation0 was lost.");
        }
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
