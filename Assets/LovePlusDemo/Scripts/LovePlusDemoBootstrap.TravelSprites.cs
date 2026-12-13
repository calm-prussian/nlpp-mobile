using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void ConfigureTravelSpriteContext(ScenarioRuntime runtime, LovePlusLoverModeState lover,
            byte replay, Func<int> backgroundOverride)
        {
            LovePlusTravelSpriteCommands.Bind(runtime, new LovePlusTravelSpriteCommands.Inputs
            {
                Replay = replay,
                Month = () => runtime.ScriptInputClock?.Month ??
                    throw new NotSupportedException("The travel CG's original ScriptProcess month is unknown."),
                CurrentGirl = () => lover?.IsActive == true ? (uint)lover.GirlId : uint.MaxValue,
                LiveHairFamily = () => lover?.IsActive != true ? 1 :
                    (lover.Appearance ?? throw new NotSupportedException("The active Lover's original hair-family owner is unknown.")).hair_210,
                // Travel replays expose the archived trip header outfit (730328) so
                // 421 resolves the archived hair length; Home/DatePlay keep null.
                ReplayHeaderAppearance = activePlayMode == DemoPlayMode.LoverTravel &&
                    loverTravelSession?.IsReplay == true
                    ? (Func<LovePlusCoordinateAppearance>)(() => loverTravelSession.HomeOutfit?.Visible)
                    : null,
                Appearance = girl => fashionPresentation?.CaptureScriptQueryAppearance(girl, backgroundOverride()),
                Validate = () =>
                {
                    if (!ReferenceEquals(scenarioDriver?.Runtime, runtime))
                        throw new InvalidOperationException("Travel CG input belongs to a retired script VM.");
                }
            });
        }
    }
}
