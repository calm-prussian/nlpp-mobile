using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    // QA provides only screen coordinates; production MCB hit testing selects
    // the result. A hidden/missing actor cannot be turned into a successful tap.
    internal static class ScenarioTouchUiDriver
    {
        public static bool TryPressBody(UnityScenarioTouchSink pointer)
        {
            if (pointer == null) return false;
            for (var y = Screen.height * .8f; y > Screen.height * .2f; y -= 12)
                for (var x = Screen.width * .15f; x < Screen.width * .85f; x += 12)
                {
                    var point = new Vector2(x, y);
                    var region = pointer.ResolveEditorRegion(point);
                    if (region == 0 || region >= 20) continue;
                    pointer.FeedEditorPointerBegan(point);
                    return true;
                }
            return false;
        }
    }
}
