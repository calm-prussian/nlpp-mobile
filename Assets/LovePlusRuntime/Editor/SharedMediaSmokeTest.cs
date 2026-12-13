#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class SharedMediaSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_SHARED_MEDIA_SMOKE_PASS");
        }
        public static void RunAll(string root)
        {
            var native = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/shared_media_native.json")));
            foreach (var row in native["rows"])
            {
                var item = (int)row["item"];
                if (item < 0 || item >= 36)
                {
                    Need(!row["calls"].HasValues, "Out-of-range native item played audio.");
                    Reject(() => LovePlusLoverMediaPlayback.IsMusic(item));
                    continue;
                }
                Need(LovePlusLoverMediaPlayback.IsMusic(item) == ((int)row["kind"] == 0), "Native media kind differs.");
                if (item >= 30)
                {
                    Need((int)row["calls"][0]["address"] == 0x3611cc && (int)row["calls"][0]["args"][0] == item - 30,
                        "Film was mistaken for a CD or minigame.");
                    Reject(() => LovePlusLoverMediaPlayback.MusicSelector(item));
                    continue;
                }
                var selector = LovePlusLoverMediaPlayback.MusicSelector(item);
                Need(selector == (uint)row["sound"] && (uint)row["calls"][0]["args"][0] == selector,
                    "Original music dispatch differs.");
                Need(JToken.DeepEquals(row["calls"][0]["args"], new JArray(selector, 0, 1, 127, 0)), "Original music play arguments differ.");
                foreach (var previous in new uint?[] { null, 0x01000001, selector })
                {
                    var state = new ScenarioGameState();
                    var inventory = LovePlusLoverItemInventory.CreateNew();
                    LovePlusLoverSharedStock.InitializeNewPlayer(state);
                    var stock = new LovePlusLoverSharedStock(state, inventory);
                    var calls = new List<string>();
                    var playback = new LovePlusLoverMediaPlayback(stock, () => previous,
                        sound => calls.Add("play:" + sound), fade => calls.Add("stop:" + fade));
                    Reject(() => playback.Play(item));
                    Need(calls.Count == 0 && !playback.PlayingItem.HasValue, "Unowned music changed playback.");
                    stock.Acquire(1, item, new DateTime(2026, 10, 25));
                    var before = stock.ReadRecord(1, item);
                    playback.Play(item);
                    Need(playback.PlayingItem == item && calls.Count == 1 && calls[0] == "play:" + selector, "Owned CD failed to start.");
                    Reject(() => playback.Play(item));
                    playback.Stop();
                    Need(calls[1] == "stop:" + (uint)native["stop"][0]["args"][0], "Original stop fade differs.");
                    Need(calls.Count == (previous.HasValue ? 3 : 2), "Previous BGM restore count differs.");
                    if (previous.HasValue) Need(calls[2] == "play:" + previous.Value, "Previous BGM was not restored.");
                    playback.Dispose();
                    Need(calls.Count == (previous.HasValue ? 3 : 2) && !playback.PlayingItem.HasValue, "Repeated close changed BGM.");
                    Need(stock.ReadRecord(1, item) == before, "Music preview consumed or rewrote the CD.");
                }
            }
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        private static void Reject(Action action)
        {
            try { action(); }
            catch (ArgumentException) { return; }
            catch (InvalidOperationException) { return; }
            catch (NotSupportedException) { return; }
            throw new InvalidOperationException("Invalid media operation was accepted.");
        }
    }
}
#endif
