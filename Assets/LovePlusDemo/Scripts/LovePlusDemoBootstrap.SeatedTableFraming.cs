using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private const ulong RinkoLibraryNapRoute = 0x0b007604b6000000UL; // k118 object 110

        private static bool IsNeneRestaurantRoute(ScenarioRuntime runtime) => runtime != null &&
            (runtime.IsExecutingRoute(0x0103ca0001010000UL) ||
             runtime.IsExecutingRoute(0x0103ca0001020000UL) ||
             runtime.IsExecutingRoute(0x0103ca0001030000UL));

        // a118 objects 42–44 share the home meal and its nested dialogue.
        private static bool IsNeneHomeMealRoute(ScenarioRuntime runtime) => runtime != null &&
            (runtime.IsExecutingRoute(0x01007601f6010000UL) ||
             runtime.IsExecutingRoute(0x01007601f6020000UL) ||
             runtime.IsExecutingRoute(0x01007601f6030000UL));

        // The room meal dialogue and its food callbacks share the same table.
        private static bool IsNeneRoomTableRoute(ScenarioRuntime runtime) =>
            IsNeneHomeMealRoute(runtime) || runtime?.IsExecutingRoute(0x01007602c0000000UL) == true || // a118 object 77
            IsNeneHomeCookingRoute(runtime);

        // a970 objects 13–15 and 32–34 include a wide food service.
        private static bool IsNeneHomeCookingRoute(ScenarioRuntime runtime) => runtime != null &&
            (runtime.IsExecutingRoute(0x0103ca0004010000UL) ||
             runtime.IsExecutingRoute(0x0103ca0004020000UL) ||
             runtime.IsExecutingRoute(0x0103ca0004030000UL) ||
             runtime.IsExecutingRoute(0x0103ca000c010000UL) ||
             runtime.IsExecutingRoute(0x0103ca000c020000UL) ||
             runtime.IsExecutingRoute(0x0103ca000c030000UL));

        private bool HasSeatedRoomCamera() => cameraPresentation?.UsesPortraitStoryFraming == true &&
            characterRoot != null && characterRoot.activeInHierarchy && eventSpritePresentation?.IsVisible != true &&
            (actorShadowGirl, cameraPresentation.CurrentSelector) is (0, 10u or 11u) or
                (1, 95u or 96u) or (2, 177u or 178u);

        // Universal portrait coverage for all static 3D table scenes
        // (LovePlusNativeSceneObjects.BackgroundModels) via shift-only framing (1.00x FOV).
        public static bool RequiresGeneralSeatedTableFraming(int girl, uint selector, uint background, float aspect)
        {
            if (aspect >= LovePlusCameraPresentationController.OriginalCharacterScreenAspect) return false;
            return (girl, selector) is (0, 10u or 11u) or (1, 95u or 96u) or (2, 177u or 178u);
        }

        private float? NeneMealContactHeight()
        {
            if (actorShadowGirl != 2 || cameraPresentation?.UsesPortraitStoryFraming != true ||
                cameraPresentation.CurrentSelector != 178u || backgroundPresentation?.HasVisibleSceneObject != true ||
                characterRoot == null || !characterRoot.activeInHierarchy || eventSpritePresentation?.IsVisible == true)
                return null;
            var background = backgroundPresentation.Current?.Resource.background_id;
            if (!(background == 10379u && IsNeneRestaurantRoute(scenarioDriver?.Runtime) ||
                background is 10103u or 10104u or 10105u && IsNeneRoomTableRoute(scenarioDriver?.Runtime)))
                return null;

            // Clear the underside of the overlapping hands during the post-meal pose.
            return scenarioFashionSession?.IsCurrentMotionResource(629) == true ? .046f : 0f;
        }

        private static bool HasRinkoLibraryFraming(ulong route) => route is
            RinkoLibraryNapRoute or
            0x0b0001003c040000UL or 0x0b0001005a040000UL or // k001 objects 6, 12
            0x0b0037000d040000UL or // k055 object 9
            0x0b009a000c000000UL or 0x0b009a000d000000UL or 0x0b009a000e000000UL or
            0x0b009a0034000000UL; // k154 objects 8–10, 28

        // k054 objects 3–5, entered by k941 with background 10726.
        private static bool IsRinkoClassroomDialogue(ulong route) => route is
            0x0b00360014010000UL or 0x0b00360014020000UL or 0x0b00360014030000UL;

        private float? RinkoTableContactHeight(ulong route)
        {
            if (actorShadowGirl != 1 || cameraPresentation?.UsesPortraitStoryFraming != true ||
                backgroundPresentation?.HasVisibleSceneObject != true ||
                characterRoot == null || !characterRoot.activeInHierarchy || eventSpritePresentation?.IsVisible == true)
                return null;

            var background = backgroundPresentation.Current?.Resource.background_id ?? 0u;
            if (cameraPresentation.CurrentSelector == 96u && background is 10786u or 10787u)
            {
                // k970 objects 35–37, including their cafeteria dialogue calls.
                var runtime = scenarioDriver?.Runtime;
                if (runtime == null || !(runtime.IsExecutingRoute(0x0b03ca000d010000UL) ||
                    runtime.IsExecutingRoute(0x0b03ca000d020000UL) ||
                    runtime.IsExecutingRoute(0x0b03ca000d030000UL))) return null;
                var fashion = scenarioFashionSession;
                return fashion?.IsCurrentMotionResource(531) == true ||
                    fashion?.IsCurrentMotionResource(537) == true ? -.040f : 0f;
            }

            var camera = cameraPresentation.CurrentSelector;
            if (background is 10103u or 10104u or 10105u && camera is 95u or 96u)
            {
                var session = scenarioFashionSession;
                if (session?.IsCurrentMotionResource(534) == true) return -.040f;
                if (session?.IsCurrentMotionResource(531) == true) return -.031f;
                return null;
            }
            if (camera == 96u && background == 10660u && scenarioFashionSession?.IsCurrentMotionResource(531) == true)
                return -.031f;
            if (camera != 95u) return null;
            if (background is 10726u or 10727u && IsRinkoClassroomDialogue(route))
                return RinkoClassroomContactHeight();

            var motion = scenarioFashionSession?.CurrentMotionSelector;
            return (route, background) switch
            {
                (0x0b009700cb000000UL, 20093u) when scenarioFashionSession?.IsCurrentMotionResource(534) == true => -.040f,
                (0x0b009700cb000000UL, 20093u) when scenarioFashionSession?.IsCurrentMotionResource(531) == true => -.031f,
                // k061 objects 23, 26 and 39 use different seated poses at the two hotel tables.
                (0x0b003d0096000000UL, 10897u) => motion is 76u or 534u or 537u or 778u ? -.043f : 0f,
                (0x0b003d00a0000000UL, 10897u) => motion is 74u or 531u ? -.030f : 0f,
                (0x0b003d00dd000000UL, 10898u) => motion switch
                {
                    80u or 537u => -.038f,
                    531u => -.030f,
                    _ => 0f
                },
                (0x0b00960098000000UL, 10897u) => motion == 636u ? -.020f : 0f, // k150 object 3
                (0x0b0076076c000000UL, 10262u) => motion is 531u or 534u or 570u ? -.030f : 0f, // k118 object 197
                (0x0b0001005a040000UL, 10765u) => motion == 537u ? .008f : 0f, // k001 object 12
                _ => null
            };
        }

        private float RinkoClassroomContactHeight()
        {
            var session = scenarioFashionSession;
            if (session == null) return 0f;

            // A script request can wait while the previous pose is still on screen.
            // Compare the bound native motion resource so aliases share the same contact height.
            if (session.IsCurrentMotionResource(86)) return -.062f;
            if (session.IsCurrentMotionResource(73)) return -.058f;
            if (session.IsCurrentMotionResource(85)) return -.055f;
            if (session.IsCurrentMotionResource(78)) return -.025f;
            if (session.IsCurrentMotionResource(83) || session.IsCurrentMotionResource(76)) return -.022f;
            return 0f;
        }
    }
}
