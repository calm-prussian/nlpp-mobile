using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusFashionPresentationController : IScenarioFashionRelationshipSink
    {
        public LovePlusSavedAppearance ReadScriptRelationshipAppearance(uint girlAxis) =>
            coordinateEnvironment.ScriptRelationshipAppearance?.Invoke(girlAxis);

        //3eaad4 ->41d7ac uses the actual +25e override, including -1. It is
        //not the final rendered descriptor with the separate umbrella layer.
        public LovePlusCoordinateAppearance CaptureScriptQueryAppearance(uint girl, int backgroundOverride)
        {
            if (girl >= 3) return null;
            InitializeCharacter(girl);
            var state = RequireState(girl);
            PrepareEquipmentOwner(girl, state);
            var appearance = CaptureCoordinateAppearance(girl);
            var lover = coordinateEnvironment.CurrentLoverAppearance?.Invoke(girl);
            var mask = scriptItemMask?.Read(girl) ?? 0;
            return lover == null
                ? LovePlusVisibleFashion.PrepareFriend(girl, appearance, backgroundOverride, state.ActivityMode.Value,
                    state.CoatEquip, state.OuterEquip, database, mask)
                : LovePlusVisibleFashion.PrepareLover(girl, appearance, backgroundOverride, state.ActivityMode.Value,
                    state.CoatEquip, state.OuterEquip, database, lover, mask);
        }
    }
}
