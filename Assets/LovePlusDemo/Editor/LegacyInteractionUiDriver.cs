#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>Graphical QA only. Samples the production pointer component at
    /// actual animated MCB hits; no phase, point, result or clock is writable.</summary>
    public static class LegacyInteractionUiDriver
    {
        private static UnityRenewalSkinshipInput input;
        private static bool held;
        private static double pressedAt, nextPress, missingSince;
        private static Vector2 point;
        private static int round;
        private static bool sendingHold, holdSent;
        private static int attemptsBeforeHold;
        public static int HeldPointerSamples { get; private set; }
        public static int CompletedHeldGestures { get; private set; }
        private static bool RequireHeld => Environment.GetEnvironmentVariable("LOVEPLUS_LEGACY_HOLD_INPUT") == "1";
        public static int PointerSamples { get; private set; }
        public static int AcceptedPresses { get; private set; }
        public static int ObservedKissAttempts { get; private set; }
        // Explicit QA boundary: call only after the previous production
        // input lease has ended. Never reset an active player's gesture.
        public static void Reset()
        {
            if (input != null && input.Active) throw new InvalidOperationException("Cannot reset an active legacy input lease.");
            input = null; held = sendingHold = holdSent = false;
            pressedAt = nextPress = missingSince = 0; point = Vector2.zero;
            round = attemptsBeforeHold = PointerSamples = AcceptedPresses = ObservedKissAttempts = 0;
            HeldPointerSamples = CompletedHeldGestures = 0;
        }

        public static bool TryDrive(LovePlusDemoBootstrap demo)
        {
            var field = typeof(LovePlusDemoBootstrap).GetField("legacyDateSkinship", BindingFlags.Instance | BindingFlags.NonPublic);
            var session = (LovePlusLegacySkinshipSession)field?.GetValue(demo);
            if (session == null || !session.Active)
            {
                if (holdSent && CompletedHeldGestures == 0) throw new InvalidOperationException("The actual held pointer did not produce a counted legacy reaction.");
                input = null; held = false; return false;
            }
            var presentation = typeof(LovePlusDemoBootstrap).GetField("legacyDatePresentation", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(demo);
            var current = presentation?.GetType().GetField("input", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(presentation) as UnityRenewalSkinshipInput;
            if (current == null || !current.Active) return false;
            if (current != input)
            {
                input = current; input.SetEditorSamples(true); held = false; nextPress = EditorApplication.timeSinceStartup;
                input.FeedEditorSample(false, false, Vector2.zero); missingSince = 0;
            }
            AcceptedPresses = session.AcceptedPresses; ObservedKissAttempts = session.KissAttempts;
            if (holdSent && session.KissAttempts > attemptsBeforeHold && CompletedHeldGestures == 0)
            {
                CompletedHeldGestures++;
                Debug.Log("LOVEPLUS_LEGACY_HELD_INPUT: samples=" + HeldPointerSamples + " attempts=" + session.KissAttempts);
            }
            var driverField = typeof(LovePlusDemoBootstrap).GetField("scenarioDriver", BindingFlags.Instance | BindingFlags.NonPublic);
            var runtime = (driverField?.GetValue(demo) as ScenarioRuntimeDriver)?.Runtime;
            var native = session.KissActive ? 260u : 243u;
            var registeredWait = runtime?.PendingTicket?.Kind == ScenarioTicketKind.AllPresentation &&
                runtime.RegisteredAsyncCommands.Contains(native);
            if (!session.AcceptsPointer || !registeredWait && session.PendingTicket?.Payload != native)
            {
                if (held) { input.FeedEditorSample(false, true, point); held = false; }
                return false;
            }
            var now = EditorApplication.timeSinceStartup;
            if (held)
            {
                if (sendingHold && now - pressedAt < .85)
                {
                    //Follow the visibly moving original region, using only the production hit tester.
                    if (FindHit(3, out var moved) || FindHit(4, out moved)) point = moved;
                    input.FeedEditorSample(true, false, point); PointerSamples++; HeldPointerSamples++; return true;
                }
                if (!sendingHold && now - pressedAt < .04) return true;
                input.FeedEditorSample(false, true, point); PointerSamples++; held = false; sendingHold = false; nextPress = now + .12; round++;
                return true;
            }
            if (now < nextPress) return true;
            //Rotate visible face/chest regions as a player can. The driver
            //does not read the hidden random good/bad target indices.
            var wantsHold = RequireHeld && !holdSent && native == 260 && session.KissPhase == 2;
            if (wantsHold)
            {
                if (!FindHit(3, out point) && !FindHit(4, out point))
                {
                    if (missingSince == 0) missingSince = now;
                    if (now - missingSince > 10) throw new InvalidOperationException("Legacy hold needs a visible original region3/4; none is ray-reachable.");
                    return true;
                }
                attemptsBeforeHold = session.KissAttempts; sendingHold = holdSent = true;
                input.FeedEditorSample(true, false, point); PointerSamples++; HeldPointerSamples++; held = true; pressedAt = now; missingSince = 0;
                return true;
            }
            var wanted = new byte[] { 5, 1, 2, 3, 4, 6, 10, 12 }[round % 8];
            if (!FindHit(wanted, out point))
            {
                if (!FindHit(0, out point))
                {
                    if (missingSince == 0) missingSince = now;
                    if (now - missingSince > 10) throw new InvalidOperationException("Old interaction has no pointer-reachable animated collision region.");
                    return true;
                }
            }
            missingSince = 0; input.FeedEditorSample(true, false, point); PointerSamples++; held = true; pressedAt = now;
            return true;
        }
        private static bool FindHit(byte wanted, out Vector2 result)
        {
            for (var y = Screen.height * .75f; y > Screen.height * .2f; y -= 12)
                for (var x = Screen.width * .15f; x < Screen.width * .85f; x += 12)
                {
                    var point = new Vector2(x, y); var region = input.ResolveEditorRegion(point);
                    if (region != 0 && (wanted == 0 || region == wanted)) { result = point; return true; }
                }
            result = default; return false;
        }
    }
}
#endif
