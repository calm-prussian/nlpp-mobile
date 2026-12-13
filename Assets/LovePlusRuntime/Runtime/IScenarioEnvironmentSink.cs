namespace LovePlus.Scenario
{
    public interface IScenarioEnvironmentSink
    {
        uint WindStrength { get; }
        void SetWindStrength(uint selector);
        void SetScriptWeather(uint selector);
    }
}
