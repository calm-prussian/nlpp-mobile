using System;
using System.IO;
using LovePlus.Demo;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendModeTraceExportSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.Combine(Path.GetTempPath(), "loveplus-trace-export-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var document = LovePlusSaveCodec.Capture(new LovePlusProgressionState(day: 11),
                    new ScenarioGameState(), 1, DateTimeOffset.UnixEpoch);
                var json = LovePlusSaveCodec.Serialize(document);
                var save = Path.Combine(root, "save01.json");
                File.WriteAllText(save, json);
                var live = LovePlusSaveCodec.Restore(document);
                // The real Android bootstrap creates the session before its read-only export.
                _ = new LovePlusStoryModeSession(live.Progression, live.ScenarioState,
                    live.StoryMode, LovePlusStoryModeDemoContent.Create());
                var expected = LovePlusFriendModeDebugSnapshot.Capture(live.Revision,
                    live.Progression, live.ScenarioState, live.StoryMode);
                var output = FriendModeTraceExport.Export(root, Path.Combine(root, "trace.json"));
                var actual = JsonConvert.DeserializeObject<LovePlusFriendModeDebugSnapshot>(File.ReadAllText(output));
                if (JsonConvert.SerializeObject(actual) != JsonConvert.SerializeObject(expected))
                    throw new InvalidOperationException("Editor export must match Android post-session initialization, including owner clock keys");
                if (File.ReadAllText(save) != json)
                    throw new InvalidOperationException("Trace export must not persist initialization into the input save");
                Debug.Log("LOVEPLUS_FRIEND_TRACE_EXPORT_PARITY_OK");
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }
    }
}
