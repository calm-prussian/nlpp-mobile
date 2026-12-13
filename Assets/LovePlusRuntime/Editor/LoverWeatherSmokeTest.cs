using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverWeatherSmokeTest
    {
        [Serializable] private sealed class Fixture { public Case[] cases; public EntryCase[] entry_cases; }
        [Serializable] private sealed class Case
        {
            public string date;
            public bool special;
            public uint selected;
            public uint baseline;
            public uint wind;
        }
        [Serializable] private sealed class EntryCase
        {
            public string executed_at, scheduled_at;
            public bool special;
            public uint selected, baseline, wind;
        }
        [Serializable] private sealed class CompletionFixture { public CompletionCase[] cases; }
        [Serializable] private sealed class CompletionCase
        {
            public uint flag;
            public uint initial;
            public uint[] expected;
        }

        public static void RunFromCommandLine()
        {
            var path = Path.Combine(Application.dataPath, "../tools/data/lover_weather_native.json");
            var fixture = JsonUtility.FromJson<Fixture>(File.ReadAllText(path));
            if (fixture.cases.Length != 1728) throw new InvalidOperationException("Native weather coverage changed.");
            foreach (var row in fixture.cases)
            {
                var date = DateTime.ParseExact(row.date, "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
                if (!LovePlusLoverWeatherResolver.TryResolve(date, row.special, out var weather, out var wind) ||
                    weather.selected != row.selected || weather.baseline != row.baseline || wind != row.wind)
                    throw new InvalidOperationException("Lover weather mismatch: " + row.date + "/" + row.special);
            }
            if (fixture.entry_cases == null || fixture.entry_cases.Length != 384)
                throw new InvalidOperationException("Date entry dual-clock weather cases are missing.");
            foreach (var row in fixture.entry_cases)
            {
                var executed = DateTime.ParseExact(row.executed_at, "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
                var scheduled = DateTime.ParseExact(row.scheduled_at, "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
                if (!LovePlusLoverWeatherResolver.TryResolveDateEntry(executed, scheduled, row.special, out var weather, out var wind) ||
                    weather.selected != row.selected || weather.baseline != row.baseline || wind != row.wind)
                    throw new InvalidOperationException("Date entry weather clocks differ: " + row.executed_at + "/" + row.scheduled_at);
            }
            if (LovePlusLoverWeatherResolver.TryResolve(new DateTime(2026, 10, 16), null, out _, out _))
                throw new InvalidOperationException("Unknown special calendar state was accepted.");
            if (!LovePlusLoverWeatherResolver.TryResolve(new DateTime(2026, 1, 2), null, out var newYear, out _) || newYear.selected != 0)
                throw new InvalidOperationException("Native New Year override is missing.");
            var state = new ScenarioGameState();
            state.WriteBitFlag(0x940005c1u, 1);
            state.WriteBitFlag(0x810005ccu, 1);
            state.WriteU8Flag(0x0400020bu, 9);
            LovePlusLoverCompletionFlags.ApplyObservedCompletionFlags(state);
            LovePlusLoverCompletionFlags.ApplyObservedCompletionFlags(state);
            if (state.ReadU8Flag(0x0400020au) != 1 || state.ReadU8Flag(0x0400020bu) != 9 ||
                state.ReadU8Flag(0x0400020cu) != 0)
                throw new InvalidOperationException("Completion repair overwrote history or invented a count.");
            var completions = JsonUtility.FromJson<CompletionFixture>(File.ReadAllText(
                Path.Combine(Application.dataPath, "../tools/data/lover_completion_flags_native.json")));
            foreach (var row in completions.cases)
            {
                var sample = new ScenarioGameState();
                if (row.flag != 0) sample.WriteBitFlag(row.flag, 1);
                for (uint category = 0; category < 3; category++) sample.WriteU8Flag(0x0400020au + category, row.initial);
                LovePlusLoverCompletionFlags.ApplyObservedCompletionFlags(sample);
                LovePlusLoverCompletionFlags.ApplyObservedCompletionFlags(sample);
                for (uint category = 0; category < 3; category++)
                    if (sample.ReadU8Flag(0x0400020au + category) != row.expected[category])
                        throw new InvalidOperationException("Native completion repair mismatch: " + row.flag);
            }
            Debug.Log("LOVEPLUS_LOVER_WEATHER_OK cases=" + fixture.cases.Length + " dateEntryCases=" + fixture.entry_cases.Length);
        }
    }
}
