using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverMailNotificationSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
            var proof=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_mail_notification_native.json")));
            var ids=new List<int>();
            for(var i=1;i<=1832;i++)
                if(LovePlusLoverMailNotificationState.TryResolveGlobalBit(i,out var bit))
                {
                    Require((int)proof["mapping"][i][0]==-1 && (int)proof["mapping"][i][1]==bit,"Native mapping "+i);
                    ids.Add(i);
                }
            foreach(var row in proof["rows"])
            {
                if((int)row["alternate"]!=0)continue; //production host explicitly owns normal bank.
                var game=new ScenarioGameState();var owner=new LovePlusLoverMailNotificationState(game);
                owner.InitializeNewSave();
                foreach(var id in ids)owner.ObserveReceived(id,true);
                for(var bit=6;bit<63;bit++)owner.ObservePrivateFlag(bit,true);
                owner.ClearAfterSuccessfulInvitation();
                var bytes=new Dictionary<int,byte>();foreach(var change in row["changes"])bytes[(int)change[0]]=(byte)change[1];
                foreach(var id in ids)
                {
                    LovePlusLoverMailNotificationState.TryResolveGlobalBit(id,out var bit);
                    var value=bytes.TryGetValue(0x4028+bit/8,out var changed)?changed:(byte)255;
                    Require(owner.TryReadReceived(id,out var received) && received==((value&(1<<(bit%8)))!=0),"Original notification cleanup "+id);
                }
                for(var bit=6;bit<63;bit++)
                    Require(owner.TryReadPrivateFlag(bit,out var flag) && flag==(((uint)row["flags"][bit/32]&(1u<<(bit%32)))!=0),"Original private flag "+bit);
                var restored=new ScenarioGameState();restored.RestoreSnapshot(game.CaptureSnapshot());
                Require(new LovePlusLoverMailNotificationState(restored).TryReadPrivateFlag(60,out var kept) && kept,"Saved private bit60 lost");
            }
            var legacy=new LovePlusLoverMailNotificationState(new ScenarioGameState());
            Require(!legacy.TryReadReceived(224,out _),"Legacy notification invented");
            legacy.ClearAfterSuccessfulInvitation();
            Require(legacy.TryReadReceived(1144,out var cleared) && !cleared && !legacy.TryReadReceived(224,out _) &&
                !legacy.TryReadPrivateFlag(60,out _),"Cleanup invented unrelated legacy state");
            Debug.Log("LoverMailNotificationSmokeTest passed: original278300/281aa0 mappings, flags, persistence and unknown legacy state.");
        }
        private static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    }
}
