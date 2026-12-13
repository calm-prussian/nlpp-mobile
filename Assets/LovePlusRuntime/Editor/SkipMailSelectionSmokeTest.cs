using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class SkipMailSelectionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
            var proof=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/skip_mail_selection_native.json")));
            var baselines=new Dictionary<string,LovePlusSaveDocument>();
            var resolver=new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources());
            var now=new DateTime(2012,4,9,8,0,0); var count=0;
            foreach(var row in proof["rows"])
            {
                var key=$"{row["girl"]}/{row["character"]}/{row["feeling"]}";
                if(!baselines.TryGetValue(key,out var baseline))
                {
                    var source=SkipMailReplySmokeTest.CreateSkipBaseline((int)row["girl"],(int)row["character"],(int)row["feeling"],now);
                    baseline=LovePlusSaveCodec.Capture(source.Progression,source.State,0,storyMode:source.Story);
                    baselines.Add(key,baseline);
                }
                var skip=new LovePlusSkipSession(baseline,now,resolver,()=>now);
                var plan=skip.Plan.Capture(); plan.current_slot=(byte)row["slot"];plan.weekday=(byte)row["weekday"];
                typeof(LovePlusSkipPlanState).GetMethod("RestoreFrom",BindingFlags.Instance|BindingFlags.NonPublic)
                    .Invoke(skip.Plan,new object[]{plan});
                var state=skip.State;
                var saved=state.CaptureSnapshot(); saved.random_state_words=new uint[]{123456789,362436069,521288629,(uint)row["seed"]};
                state.RestoreSnapshot(saved);
                var flags=new LovePlusLoverMailNotificationState(state);
                if((bool)row["used"])
                    for(var id=1;id<=1832;id++)for(var girl=0;girl<3;girl++)flags.ObserveReceived(id,girl,true);
                var selected=new LovePlusSkipMailDelivery(skip).Select((int)row["girl"],(byte)row["kind"],now);
                Need(selected==(int)row["selected"],"Original Skip selected mail differs: "+row);
                Need(state.CaptureRandomState().SequenceEqual(row["rng"].Values<uint>()),"Original Skip candidate RNG differs: "+row);
                foreach(var pair in row["pool_after"])
                    Need(flags.TryReadReceived((int)pair[0],(int)row["girl"],out var received)&&received==(bool)pair[1],
                        "Original question pool reset differs: "+pair+" input "+row);
                count++;
            }
            Debug.Log("LOVEPLUS_SKIP_MAIL_SELECTION_OK "+count+" original ID/mask/local-RNG/global-RNG/pool-reset cases");
        }
        private static void Need(bool value,string message) { if(!value)throw new InvalidOperationException(message); }
    }
}
