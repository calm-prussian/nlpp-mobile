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
        Need(defaults.ResolutionPercent == 100, "Existing users must retain native resolution.");
        var hair = new Preferences();
        Need(hair.Load().HairQuality == 1, "Missing preference should use optimized hair.");
        foreach (var quality in new[] { 1, 2, 0 })
        {
            var choice = hair.Load();
            choice.HairQuality = quality;
            hair.Save(choice);
            Need(hair.Load().HairQuality == quality, "Hair mode did not persist.");
            choice.ResetToDefaults();
            Need(choice.HairQuality == 1, "Hair mode did not reset.");
        }
        hair.Ints[Prefix + "HairQuality"] = 5;
        Need(hair.Load().HairQuality == 0, "Bad hair mode must use original.");
        var opt = new Preferences();
        Need(opt.Load().Optimizations == LovePlusGameSettingsState.Optimization.None, "Opt-in only.");
        for (int mask = 0; mask < 16; mask++)
        {
            var selected = opt.Load();
            selected.Optimizations = (LovePlusGameSettingsState.Optimization)mask;
            selected.ResolutionPercent = 75;
            selected.TargetFps = 144;
            opt.Save(selected);
            var loaded = opt.Load();
            Need((int)loaded.Optimizations == mask && loaded.ResolutionPercent == 75 &&
                loaded.TargetFps == 144, "Experimental settings did not round trip.");
        }
        opt.Ints[Prefix + "Optimizations"] = -1;
        Need((int)opt.Load().Optimizations == 0, "Corrupt values must disable all experiments.");
        var rates = new Preferences();
        var fps = rates.Load();
        Need(fps.TargetFps == 60, "Default frame rate changed.");
        fps.ResolutionPercent = 75;
        foreach (var expected in new[] { 72, 90, 120, 144, 30, 45, 48, 60 })
        {
            int previous = fps.TargetFps;
            fps.TargetFps = fps.StepFrameRate(1);
            rates.Save(fps);
            fps = rates.Load();
            Need(fps.TargetFps == expected && fps.StepFrameRate(-1) == previous &&
                fps.ResolutionPercent == 75, "Frame rate round trip failed.");
        }
        rates.Ints[Prefix + "TargetFps"] = 0;
        Need(rates.Load().TargetFps == 60, "Invalid frame rate should restore 60 FPS.");
        fps.TargetFps = 144;
        fps.ResetToDefaults();
        Need(fps.TargetFps == 60, "Reset must restore default frame rate.");
        var display = new Preferences();
        Need(display.Load().WorldSamples == 1, "Default AA must be off.");
        display.Ints[Prefix + "WorldAA"] = 1;
        Need(display.Load().WorldSamples == 4, "Legacy AA should migrate to 4x.");
        foreach (var samples in new[] { 4, 1, 2 })
        {
            var state = display.Load();
            state.WorldSamples = samples;
            display.Save(state);
            Need(display.Load().WorldSamples == samples, "AA round trip failed.");
        }
        display.Ints[Prefix + "WorldSamples"] = 3;
        Need(display.Load().WorldSamples == 1, "Invalid sample count.");
        foreach (var percent in new[] { 50, 55, 60, 65, 70, 75, 80, 85, 90, 95, 100, 50 })
        {
            var current = display.Load();
            current.ResolutionPercent = percent;
            current.WorldSamples = 2;
            display.Save(current);
            Need(display.Load().WorldSamples == 2 && display.Load().ResolutionPercent == percent, "Resolution failed to persist.");
        }
        var reset = display.Load();
        reset.ResetToDefaults();
        Need(reset.WorldSamples == 1 && reset.ResolutionPercent == 100, "Reset did not restore native resolution.");
        display.Ints[Prefix + "ResolutionPercent"] = -1;
        Need(display.Load().WorldSamples == 2 && display.Load().ResolutionPercent == 100, "Malformed resolution must fall back to native.");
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
