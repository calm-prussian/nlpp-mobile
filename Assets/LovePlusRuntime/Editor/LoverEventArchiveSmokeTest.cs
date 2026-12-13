using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventArchiveSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/lover_event_archive_native.json"));
            var count = 0;
            foreach (var row in document["rows"])
            {
                var archive = LovePlusLoverDateArchive.CreateNew(); archive.BeginRecord();
                var snapshot = archive.CaptureSnapshot();
                //This retained oracle explicitly supplies search0 at
                //WORD_OWNER+20 (it does not call the Word constructor).
                //Keep testing that valid old input, independently of the
                //actual constructor's FFFF covered by the capacity suite.
                snapshot.word_cursor.search = 0;
                if ((string)row["capacity"] == "events-full")
                    for (var i = 1; i < 192; i++) snapshot.events[i].used = 1;
                if ((string)row["capacity"] == "words-full")
                    foreach (var word in snapshot.words) { word.sequence = 0; word.value = 0; word.next = ushort.MaxValue; }
                archive = LovePlusLoverDateArchive.FromSnapshot(snapshot);
                var writer = new LovePlusLoverEventArchiveWriter((bool)row["present"] ? archive : null);
                foreach (var step in row["steps"])
                {
                    var input = step["input"];
                    switch ((string)input["op"])
                    {
                        case "start": writer.Start((ulong)input["token"], (uint)input["weather"], (uint)input["lighting"]); break;
                        case "show": writer.Show(Convert.FromBase64String((string)input["descriptor"])); break;
                        case "choice": writer.RecordChoice((uint)input["value"]); break;
                        case "coordinate": writer.Coordinate((uint)input["mode"]); break;
                        case "logging": writer.SetChoiceLogging((int)input["argc"], (uint)input["last"]); break;
                        case "token": writer.AppendSelectedToken((ulong)input["token"]); break;
                        case "query": writer.RecordQuery((uint)input["native"], (uint)input["value"]); break;
                        case "weather": writer.ChangeWeather((uint)input["weather"], 0xffffffffu - (uint)row["variant"]); break;
                    }
                    var hash = Digest(archive.CaptureSnapshot());
                    if (hash != (string)step["sha256"])
                        throw new InvalidOperationException("Original ordinary archive mismatch: " + row["capacity"] +
                            "/owner=" + row["present"] + "/" + input + " actual=" + hash + " expected=" + step["sha256"]);
                    count++;
                }
            }
            Debug.Log("LOVEPLUS_EVENT_ARCHIVE_NATIVE_OK steps=" + count);
            var recorded = new HashSet<uint>(document["recorded_queries"].Values<uint>());
            for (uint id = 0; id < 65536; id++)
                if (LovePlusLoverEventArchiveQueries.Records(id) != recorded.Contains(id))
                    throw new InvalidOperationException("Ordinary archive query predicate mismatch: " + id);
            foreach (var row in document["query_bounds"])
                if (LovePlusLoverEventArchiveQueries.Records((uint)row["native"]) != (bool)row["recorded"])
                    throw new InvalidOperationException("Ordinary archive query uint32 boundary mismatch.");
        }

        public static void RunRegressionsFromCommandLine()
        {
            RunArchiveRegressionsFromCommandLine();
            LoverOutingSmokeTest.RunFromCommandLine();
        }

        //Archive/selection consumers can run their complete relevant checks
        //without also claiming the independent relationship/outing suite.
        public static void RunArchiveRegressionsFromCommandLine()
        {
            RunFromCommandLine(); RunCaptureChecks();
            LoverDiarySmokeTest.RunFromCommandLine();
            Debug.Log(LoverArchiveSummaryOwnerSmokeTest.RunChecks(Path.GetFullPath(".")));
            LoverArchiveReaderSmokeTest.RunFromCommandLine();
            LoverDateArchiveSmokeTest.RunFromCommandLine();
        }

        private static string Digest(LovePlusLoverDateArchive.Snapshot snapshot)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                foreach (var e in snapshot.events)
                {
                    writer.Write(e.used); writer.Write(e.token); writer.Write(e.background); writer.Write(e.descriptor);
                    writer.Write(e.word); writer.Write(e.ordinal); writer.Write(e.next); writer.Write(e.weather); writer.Write(e.lighting);
                }
                foreach (var word in snapshot.words) { writer.Write(word.sequence); writer.Write(word.value); writer.Write(word.next); }
                foreach (var descriptor in snapshot.descriptors) { writer.Write(descriptor.references); writer.Write(descriptor.semantic); }
                foreach (var cursor in new[] { snapshot.event_cursor, snapshot.word_cursor })
                { writer.Write(cursor.previous); writer.Write(cursor.current); writer.Write(cursor.search); writer.Write(cursor.enabled); writer.Write(cursor.ordinal); }
                writer.Flush();
                using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream.ToArray())).Replace("-", "").ToLowerInvariant();
            }
        }
    }
}
