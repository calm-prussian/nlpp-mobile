using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusJsonSaveStore
    {
        private sealed class TravelGalleryDocument
        {
            public int schema = 1;
            public bool unlocked;
            public uint[] collected_flags;
            public LovePlusLoverTravelSnapshot archive;
        }

        private string TravelGalleryPath => Path.Combine(rootDirectory, "travel-gallery.json");

        public LovePlusTravelGallery LoadTravelGallery()
        {
            foreach (var path in new[] { TravelGalleryPath, TravelGalleryPath + ".bak" })
            {
                if (!File.Exists(path)) continue;
                try
                {
                    var data = JsonConvert.DeserializeObject<TravelGalleryDocument>(File.ReadAllText(path));
                    if (data?.schema == 1 && data.archive != null)
                        return new LovePlusTravelGallery(LovePlusLoverTravelState.Restore(data.archive),
                            data.unlocked, data.collected_flags);
                }
                catch (Exception error) when (error is JsonException || error is FormatException || error is IOException) { }
            }
            if (File.Exists(TravelGalleryPath) || File.Exists(TravelGalleryPath + ".bak") || Directory.Exists(TravelGalleryPath))
                throw new FormatException("No valid shared travel gallery could be read.");
            var gallery = new LovePlusTravelGallery(LovePlusLoverTravelState.CreateNew(), false);
            for (var index = 0; index < StorySlotCount; index++)
            {
                if (!TryLoad($"save{index + 1:00}", out var save)) continue;
                var data = save.scheduled_event_checkpoint ?? save;
                gallery = gallery.Merge(data.story_mode?.lover_travel);
                gallery.ObserveFlags(ScenarioGameState.FromSnapshot(data.scenario_state));
            }
            return gallery;
        }

        // A gallery edit owns only this shared file, never a story save.
        public void SaveTravelGallery(LovePlusTravelGallery gallery)
        {
            var snapshot = gallery.Archive.CaptureSnapshot();
            snapshot.current_token = 0;
            snapshot.current_started = null;
            var collected = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.OrderBy(gallery.CollectedFlags, value => value));
            var data = new TravelGalleryDocument
            {
                archive = snapshot,
                unlocked = gallery.UnlockedByFlags,
                collected_flags = collected.Length == 0 ? null : collected
            };
            Directory.CreateDirectory(rootDirectory);
            var temporary = TravelGalleryPath + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false), 1024, leaveOpen: true))
                {
                    writer.Write(JsonConvert.SerializeObject(data));
                    writer.Flush();
                    stream.Flush(true);
                }
                if (File.Exists(TravelGalleryPath))
                    File.Replace(temporary, TravelGalleryPath, TravelGalleryPath + ".bak");
                else
                    File.Move(temporary, TravelGalleryPath);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }
}
