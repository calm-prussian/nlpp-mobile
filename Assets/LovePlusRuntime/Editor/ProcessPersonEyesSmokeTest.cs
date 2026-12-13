using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario.Editor
{
    public static class ProcessPersonEyesSmokeTest
    {
        private static int checks;
        private static readonly DateTime Epoch = new DateTime(2000, 1, 1);
        public static void RunFromCommandLine() => Console.WriteLine(RunChecks());

        public static string RunChecks()
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText("tools/data/process-person-eyes-native.json"));
            Need((string)proof["schema"] == "loveplus-process-person-eyes-native-v1", "Golden schema.");
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Original code identity.");
            foreach (var row in proof["streams"].Concat(proof["clockEdges"]).Concat(proof["renewal"]).Concat(proof["environments"]))
                VerifySequence(row);
            //The original opcode fixture is also retained here; actual Runtime
            //binding/Process absence/host retirement is covered by integration.
            foreach (var row in proof["getter"])
                Need((uint)row["result"] == ((bool)row["present"] ? (uint)row["value"] : 0), "Original961 raw U32/absent Process.");
            return "LOVEPLUS_PROCESS_PERSON_EYES_PASS checks=" + checks +
                   " sequences=" + (proof["streams"].Count() + proof["clockEdges"].Count() + proof["renewal"].Count() + proof["environments"].Count()) +
                   " real-ARM ctor/private-RNG/strict-nanoseconds/reset/renewal/environment; no-Unity-or-phone-claim";
        }

        private static void VerifySequence(JToken row)
        {
            var hardware = new Queue<DateTime>(new[] { Clock(row["clock"]), Clock(row["seedClock"]) });
            var times = new Queue<long>(new long[] { (long?)row["initialNow"] ?? 0 });
            var actualTimes = new List<long>();
            var baselineCalls = new List<Tuple<short, long>>();
            var renewalCalls = 0;
            JToken step = null;
            Func<long> now = () =>
            {
                Need(times.Count > 0, "No unexpected platform-clock observation.");
                var value = times.Dequeue(); actualTimes.Add(value); return value;
            };
            var eyes = new LovePlusProcessPersonEyes(() =>
            {
                Need(hardware.Count > 0, "Exactly two constructor RTC observations.");
                return hardware.Dequeue();
            }, now, (background, clock) =>
            {
                Need(step != null && step["baselineInput"].Type != JTokenType.Null, "Explicit original baseline observation.");
                baselineCalls.Add(Tuple.Create(background, Milliseconds(clock)));
                return (int)step["baselineInput"];
            }, () =>
            {
                renewalCalls++;
                return step["renewalInput"].Type == JTokenType.Null ? (int?)null : (int)step["renewalInput"];
            });
            Need(hardware.Count == 0, "Capture and seed use separate RTC reads.");
            CheckState(eyes, row["initial"], "Original constructor");
            foreach (var action in row["steps"])
            {
                step = action;
                CheckState(eyes, step["before"], "Original pre-action state");
                actualTimes.Clear(); baselineCalls.Clear(); renewalCalls = 0;
                times.Clear(); times.Enqueue((long)step["now"]);
                if (step["secondNow"].Type != JTokenType.Null) times.Enqueue((long)step["secondNow"]);
                //When no independently chosen second reading is supplied the
                //platform observation is constant for this synchronous action.
                else times.Enqueue((long)step["now"]);
                switch ((string)step["kind"])
                {
                    case "mode": eyes.SetMode((uint)step["argument"]); break;
                    case "bind": eyes.BindBackground(unchecked((short)(int)step["argument"]), Clock(step["capturedClock"])); break;
                    case "background": eyes.SetBackground((int)step["argument"]); break;
                    case "offset": eyes.SetOffset((int)step["argument"]); break;
                    case "reset": eyes.ResetCore(); break;
                    case "tick": eyes.Tick(); break;
                    default: throw new InvalidOperationException("Unexpected original action.");
                }
                CheckState(eyes, step["after"], "Original " + (string)step["kind"]);
                Need(actualTimes.SequenceEqual(step["monotonicReads"].Select(v => (long)v)), "Exact platform-clock call order " + step["kind"] +
                    " pattern=" + row["pattern"] + " actual=" + string.Join(",", actualTimes) + " expected=" + step["monotonicReads"]);
                Need(baselineCalls.Count == step["baselineReads"].Count(), "Exact baseline resolver call count.");
                for (var index = 0; index < baselineCalls.Count; index++)
                    Need(baselineCalls[index].Item1 == (int)step["baselineReads"][index][0] &&
                         baselineCalls[index].Item2 == (long)step["baselineReads"][index][1], "Actual background/date resolver binding.");
                Need(renewalCalls == ((string)step["kind"] == "tick" && (uint)step["before"]["mode"] != 0 ? 1 : 0),
                    "Mode0/getter/lifecycle does not read or advance Renewal.");
                var beforeRead = eyes.CaptureRandomState(); var stamp = eyes.LastScheduledNanoseconds;
                var value = eyes.Value;
                Need(eyes.Value == value && eyes.LastScheduledNanoseconds == stamp && beforeRead.SequenceEqual(eyes.CaptureRandomState()),
                    "Getter is a pure cached observation.");
                //Returning a diagnostic RNG copy cannot mutate the live owner.
                beforeRead[0] ^= uint.MaxValue;
                Need(!beforeRead.SequenceEqual(eyes.CaptureRandomState()), "Private RNG capture is independent.");
            }
        }

        private static void CheckState(LovePlusProcessPersonEyes eyes, JToken expected, string label)
        {
            Need(eyes.Value == (uint)expected["value"] && eyes.Baseline == (int)expected["baseline"] &&
                 eyes.Window == (int)expected["window"] && eyes.Offset == (int)expected["offset"] &&
                 eyes.Mode == (uint)expected["mode"] && eyes.Background == (short)expected["background"] &&
                 Milliseconds(eyes.CapturedClock) == (long)expected["capturedClock"] &&
                 eyes.LastScheduledNanoseconds == (long)expected["stamp"] && eyes.IntervalNanoseconds == (long)expected["interval"] &&
                 eyes.CaptureRandomState().SequenceEqual(expected["random"].Select(v => (uint)v)), label + ": " + expected +
                 " actual=" + eyes.Value + "/" + eyes.Baseline + "/" + eyes.Offset + "/" + eyes.Mode + "/" + eyes.Background +
                 "/" + Milliseconds(eyes.CapturedClock) + "/" + eyes.LastScheduledNanoseconds + "/" + eyes.IntervalNanoseconds +
                 "/" + string.Join(",", eyes.CaptureRandomState()));
        }

        private static DateTime Clock(JToken value) => value.Type == JTokenType.Date ? value.Value<DateTime>() :
            DateTime.Parse((string)value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        private static long Milliseconds(DateTime value) => (value.Ticks - Epoch.Ticks) / TimeSpan.TicksPerMillisecond;
        private static void Need(bool condition, string label)
        {
            checks++;
            if (!condition) throw new InvalidOperationException(label);
        }
    }
}
