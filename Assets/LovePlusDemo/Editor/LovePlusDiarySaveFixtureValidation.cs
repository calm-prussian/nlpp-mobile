using System;
using System.Globalization;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>Offline validation only; never reads or writes a device save.</summary>
    public static class LovePlusDiarySaveFixtureValidation
    {
        public static void RunIfConfigured()
        {
            var beforePath = Environment.GetEnvironmentVariable("LOVEPLUS_DIARY_FIXTURE_BEFORE");
            var afterPath = Environment.GetEnvironmentVariable("LOVEPLUS_DIARY_FIXTURE_AFTER");
            if (string.IsNullOrEmpty(beforePath) && string.IsNullOrEmpty(afterPath)) return;
            if (string.IsNullOrEmpty(beforePath) || string.IsNullOrEmpty(afterPath))
                throw new ArgumentException("Both untouched backup and modified offline fixture are required.");
            var beforeText = File.ReadAllText(beforePath);
            var afterText = File.ReadAllText(afterPath);
            var before = JObject.Parse(beforeText); var after = JObject.Parse(afterText);
            var report = JObject.Parse(File.ReadAllText(Path.ChangeExtension(afterPath, ".fixture.json")));
            var dateText = (string)report["date"];
            var date = DateTime.ParseExact(dateText, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            // Exactly one historical day may differ, including original unknown fields.
            foreach (var document in new[] { before, after })
            {
                var days = (JArray)document["story_mode"]["lover_diary"];
                foreach (var day in days.OfType<JObject>().Where(day => (string)day["date"] == dateText).ToArray()) day.Remove();
            }
            if (!JToken.DeepEquals(before, after)) throw new InvalidOperationException("Fixture changed data outside the approved historical day.");
            LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(beforeText));
            var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(afterText));
            var daySnapshot = loaded.StoryMode.LoverDiary.FindDay(date);
            var model = new LovePlusLoverDiaryPresentation(date, daySnapshot, date.AddDays(1));
            if (daySnapshot == null || !model.Slots.Select(slot => slot.Events.Count).SequenceEqual(new[] { 4, 3, 2, 1 }) ||
                !model.Slots.Select(slot => (int)slot.Grade).SequenceEqual(new[] { 2, 1, 3, 4 }))
                throw new InvalidOperationException("Fixture did not survive the actual game restore contract.");
            Debug.Log("LOVEPLUS_DIARY_SAVE_FIXTURE_OK date=" + dateText + " events=10 scope=one-archive-day");
        }
    }
}
