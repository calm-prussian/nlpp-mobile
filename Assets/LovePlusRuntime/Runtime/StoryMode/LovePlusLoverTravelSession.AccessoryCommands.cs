using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverTravelSession
    {
        private void BindTravelAccessoryCommands(ScenarioRuntime value)
        {
            var lover = Progression.LoverMode;
            void Validate()
            {
                if (IsDisposed || !ReferenceEquals(runtime, value) ||
                    !ReferenceEquals(value.LoverScriptProcess, Process) || !ReferenceEquals(value.GameState, State))
                    throw new InvalidOperationException("Travel Fashion commands belong to a retired ScriptProcess.");
            }
            LovePlusFashionAccessoryCommands.Bind(value, new LovePlusFashionAccessoryCommands.Inputs
            {
                Replay = Process.Replay,
                Fashion = girl =>
                {
                    // The061 route asks its actual TripHome Fashion. Re-read
                    // HomeOutfit after43 replaces it; never inspect renderer RGB.
                    if (girl != (uint)lover.GirlId) return null;
                    return new LovePlusLoverFashionCheckAppearance(
                        () => unchecked((short)(HomeOutfit?.Coordinate?.AccessoryToCheck ??
                            throw new NotSupportedException("Travel Fashion accessory state is unavailable."))),
                        () => HomeOutfit?.Coordinate?.ChangeFlags ??
                            throw new NotSupportedException("Travel Fashion change flags are unavailable."));
                },
                Appearance = girl =>
                {
                    if (!lover.IsActive || lover.NativeMode != 2 || girl != (uint)lover.GirlId) return null;
                    if (lover.Appearance == null || !lover.CharacterType.HasValue)
                        throw new NotSupportedException("Travel appearance needs its actual Lover record.");
                    lover.Appearance.EnsureInitializedForFashion(girl, (uint)lover.CharacterType.Value);
                    return lover.Appearance;
                },
                Validate = Validate
            });
        }
    }
}
