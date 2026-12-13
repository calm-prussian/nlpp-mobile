using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario.Editor
{
    public static class LplusConditionalVoiceSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lplus_conditional_voice_native.json"));
            foreach (var row in proof["cases"])
            {
                var owner = new LovePlusLplusConditionalVoiceSession((int)row[0]);
                owner.RestoreSnapshot(new LovePlusLplusConditionalVoiceSession.Snapshot
                    { group = (short)row[4], cursor = (short)row[5] });
                var mask = (int)row[2];
                var eligible = proof["rows"][(int)row[0]].Select(value => (ushort)value[0])
                    .Where(id => mask == 1 || mask == 2 && id % 2 == 0 || mask == 3 && id % 3 == 1).ToArray();
                var events = new JArray();
                Func<int, int> random = count =>
                {
                    var value = (int)row[6] == 0 ? 0 : (int)row[6] == 1 ? count - 1 : count / 2;
                    events.Add(new JArray("draw", count, value)); return value;
                };
                Action<uint> seed = value => events.Add(new JArray("seed", value));
                var method = (string)row[1];
                var result = method == "greeting" ? owner.SelectGreeting(eligible, random) :
                    method == "serial" ? owner.SelectSerial(eligible, (int)proof["day"], random, seed) :
                    owner.SelectActivity(eligible, unchecked((sbyte)(int)row[3]), (int)proof["day"], random, seed);
                var current = owner.Current;
                var snapshot = owner.CaptureSnapshot();
                Require(result == ((int)row[7] != 0) && (current?.SoundId ?? uint.MaxValue) == (uint)row[8] &&
                    (current?.SecondarySoundId ?? uint.MaxValue) == (uint)row[9] &&
                    (current?.ScriptToken ?? 0) == ((ulong)(uint)row[10] | ((ulong)(uint)row[11] << 32)) &&
                    snapshot.group == (short)row[12] && snapshot.cursor == (short)row[13] &&
                    JToken.DeepEquals(events, row[14]), "Original L+ selection differs: " + row + " actual=" +
                    (current?.SoundId.ToString() ?? "none") + " group=" + snapshot.group + " cursor=" + snapshot.cursor + " events=" + events);
                var restored = new LovePlusLplusConditionalVoiceSession((int)row[0]);
                restored.RestoreSnapshot(snapshot);
                Require(restored.CaptureSnapshot().group == snapshot.group && restored.CaptureSnapshot().cursor == snapshot.cursor,
                    "L+ sequence snapshot changed on restore.");
            }
            Console.WriteLine("LOVEPLUS_LPLUS_CONDITIONAL_VOICE_OK: " + proof["cases"].Count() +
                " original greeting/serial/activity candidates, exact random/seed calls, empty results and sequence snapshots. Condition evaluation/host separate.");
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
