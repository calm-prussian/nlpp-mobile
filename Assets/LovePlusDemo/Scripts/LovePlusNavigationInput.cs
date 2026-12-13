using UnityEngine;
using UnityEngine.InputSystem;

namespace LovePlus.Demo
{
    public static class LovePlusNavigationInput
    {
        // Android maps both edge-back gestures and the system Back key to Escape.
        // Navigation on the phone is explicit through the in-game UI buttons.
        public static bool BackPressed => AllowsKeyboardBack(Application.platform) &&
            Input.GetKeyDown(KeyCode.Escape);

        public static bool GamepadStartPressed
        {
            get
            {
                foreach (var gamepad in Gamepad.all)
                {
                    if (gamepad.startButton.wasPressedThisFrame)
                        return true;
                }
                return false;
            }
        }

        public static bool AllowsKeyboardBack(RuntimePlatform platform)
        {
            return platform != RuntimePlatform.Android;
        }
    }
}
