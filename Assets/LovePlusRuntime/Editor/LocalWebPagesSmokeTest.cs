using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LocalWebPagesSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var data=JObject.Parse(File.ReadAllText("tools/data/local_web_pages_native.json"));
            foreach(var row in data["rows"])
            {
                var date=DateTime.Parse((string)row["date"]);
                var news=LovePlusLocalWebPages.News(date).Select(a=>BitConverter.ToString(a.CaptureRaw()).Replace("-","").ToLowerInvariant()).ToArray();
                Need(news.SequenceEqual(row["news"].Values<string>()),"Original news raw rows: "+date+" actual="+string.Join(",",news));
                var programmes=LovePlusLocalWebPages.Programmes(date).Select(a=>BitConverter.ToString(a.CaptureRaw()).Replace("-","").ToLowerInvariant()).ToArray();
                Need(programmes.SequenceEqual(row["programmes"].Values<string>()),"Original programme raw rows: "+date+" actual="+string.Join(",",programmes));
                var fortune=LovePlusLocalWebPages.DailyFortune(date);
                Need(fortune.Order.SequenceEqual(row["order"].Values<int>()),"Original private fortune order: "+date);
                Need(fortune.TextIds.SequenceEqual(row["texts"].Select(r=>(int)r[1])),"Original fortune text ids: "+date);
            }
            Debug.Log("LocalWebPagesSmokeTest PASS180 original news/programme/ranking/text matrices across3 calendar years.");
        }
        private static void Need(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    }
}
