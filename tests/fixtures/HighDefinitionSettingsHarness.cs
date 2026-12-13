using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using LovePlus.Demo;

public static class HighDefinitionSettingsHarness
{
    private const string Prefix = "LovePlus.Settings.";
    private static int checks;
    private sealed class Preferences
    {
        public readonly Dictionary<string, int> Ints = new Dictionary<string, int>();
        public readonly Dictionary<string, float> Floats = new Dictionary<string, float>();
        public int Commits;
        public LovePlusGameSettingsState Load() => (LovePlusGameSettingsState)typeof(LovePlusGameSettingsStore)
            .GetMethods(BindingFlags.Static | BindingFlags.NonPublic).Single(m => m.Name == "Load").Invoke(null, new object[] {
                new Func<string, int, int>((key, fallback) => Ints.TryGetValue(key, out var value) ? value : fallback),
                new Func<string, float, float>((key, fallback) => Floats.TryGetValue(key, out var value) ? value : fallback),
                new Func<string, bool>(key => Ints.ContainsKey(key)), null });
        public void Save(LovePlusGameSettingsState settings) => typeof(LovePlusGameSettingsStore)
            .GetMethods(BindingFlags.Static | BindingFlags.NonPublic).Single(m => m.Name == "Save").Invoke(null, new object[] { settings,
                new Action<string, int>((key, value) => Ints[key] = value), new Action<string, float>((key, value) => Floats[key] = value),
                new Action<string>(key => Ints.Remove(key)), new Action(() => Commits++), null });
    }
    public static void Main()
    {
        var fresh = new Preferences(); var defaults = fresh.Load();
        CheckBits(defaults, 3);
        Need(fresh.Ints.Count == 0 && fresh.Commits == 0, "First launch wrote preferences during read.");
        fresh.Ints[Prefix + "HighDefinitionAssets"] = 0;
        CheckBits(fresh.Load(), 0);
        for (var bits = 0; bits < 8; bits++)
        {
            var prefs = Legacy(bits); var state = prefs.Load(); CheckBits(state, bits);
            state.TextSpeed = 4; state.BgmVolume = .25f; prefs.Save(state);
            var loaded = prefs.Load(); CheckBits(loaded, bits);
            Need(loaded.TextSpeed == 4 && loaded.BgmVolume == .25f && prefs.Commits == 1 &&
                prefs.Ints[Prefix + "HighDefinitionUi"] == ((bits & 4) != 0 ? 1 : 0), "Unrelated setting changes overwrote retired preferences or failed persistence.");
            state.UseHighDefinitionBackgrounds = !state.UseHighDefinitionBackgrounds;
            prefs.Save(state); CheckBits(prefs.Load(), bits ^ 1);
            state.UseHighDefinitionCg = !state.UseHighDefinitionCg;
            prefs.Save(state); CheckBits(prefs.Load(), bits ^ 3);
            state.ResetToDefaults(); prefs.Save(state); CheckBits(prefs.Load(), 3);
        }
        foreach (var enabled in new[] { false, true })
        for (var bits = 0; bits < 8; bits++)
        {
            var prefs = Legacy(bits); prefs.Ints[Prefix + "HighDefinitionAll"] = enabled ? 1 : 0;
            var state = prefs.Load();
            CheckBits(state, enabled ? 3 : 0);
            Need(prefs.Commits == 0, "Master load unexpectedly wrote legacy preference keys.");
            state.UseHighDefinitionCg = !enabled;
            prefs.Save(state); CheckBits(prefs.Load(), enabled ? 1 : 2);
            Need(!prefs.Ints.ContainsKey(Prefix + "HighDefinitionAll"), "Retired master setting overrides current choices.");
        }
        Need(LovePlusHighDefinitionUi.Enabled, "Reading a retired preference disabled HD UI.");
        Console.WriteLine("LOVEPLUS_HD_PICTURES_OK checks=" + checks + " legacy=8 master=16 real_prefs_untouched=1");
    }
    private static Preferences Legacy(int bits)
    {
        var prefs = new Preferences(); prefs.Ints[Prefix + "HighDefinitionBackgrounds"] = (bits & 1) != 0 ? 1 : 0;
        prefs.Ints[Prefix + "HighDefinitionCg"] = (bits & 2) != 0 ? 1 : 0; prefs.Ints[Prefix + "HighDefinitionUi"] = (bits & 4) != 0 ? 1 : 0; return prefs;
    }
    private static void CheckBits(LovePlusGameSettingsState state, int bits) => Need(state.UseHighDefinitionBackgrounds == ((bits & 1) != 0) &&
        state.UseHighDefinitionCg == ((bits & 2) != 0), "Picture quality differs: " + bits);
    private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
}
