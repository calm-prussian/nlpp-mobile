namespace LovePlus.Scenario
{
    // The mutable global8a825c bytes, shared by film/VM borrowers. Nullable
    // fields distinguish an unwritten scene-local placeholder from an actual
    // write when it first adopts the real global owner.
    internal sealed class LovePlusNativePhotographyPresentationState
    {
        internal int? Capacity, Remaining;
        internal int? FilterItem;
        internal bool? Restricted, ThreeDimensional, Festival;
        internal readonly int[] Settings = new int[9];
        internal readonly bool[] SettingsWritten = new bool[9];
        internal bool SettingsBound;
        internal bool[] Filters;
        internal byte Armed, Matched, Once, Probability;
        internal bool PrepareMatchedFrame, ProbabilityWritten;
        internal void ClearProbability()
        {
            Armed = Matched = Once = Probability = 0;
            PrepareMatchedFrame = false;
        }
        internal void WriteSetting(int field, int value) { Settings[field] = value; SettingsWritten[field] = true; SettingsBound = true; }
        internal void ApplyWritesTo(LovePlusNativePhotographyPresentationState destination)
        {
            if (ReferenceEquals(this, destination)) return;
            if (Capacity.HasValue) destination.Capacity = Capacity;
            if (Remaining.HasValue) destination.Remaining = Remaining;
            if (FilterItem.HasValue) destination.FilterItem = FilterItem;
            if (Restricted.HasValue) destination.Restricted = Restricted;
            if (ThreeDimensional.HasValue) destination.ThreeDimensional = ThreeDimensional;
            if (Festival.HasValue) destination.Festival = Festival;
            for (var i = 0; i < Settings.Length; i++) if (SettingsWritten[i]) destination.WriteSetting(i, Settings[i]);
            if (Filters != null) destination.Filters = (bool[])Filters.Clone();
            if (ProbabilityWritten)
            {
                destination.Armed = Armed;
                destination.Matched = Matched;
                destination.Once = Once;
                destination.Probability = Probability;
                destination.PrepareMatchedFrame = PrepareMatchedFrame;
                destination.ProbabilityWritten = true;
            }
        }
    }
}
