using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusCharacterPlaybackSmokeTest
    {
        private const string ScenePath = "Assets/LovePlusDemo/Scenes/LovePlusDemo.unity";
        private static int stage;
        private static int dialogueAdvances;
        private static int blinkCountAtHold;
        private static double heldPlaybackTime;
        private static string browClipAtHold;
        private static Vector3 heldPosition;
        private static Quaternion heldRotation;
        private static double nextActionTime;
        private static double deadline;
        private static bool stopping;
        private static string failure;

        public static void Run()
        {
            EditorSceneManager.OpenScene(ScenePath);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                stage = 0;
                dialogueAdvances = 0;
                blinkCountAtHold = 0;
                heldPlaybackTime = 0d;
                browClipAtHold = null;
                heldPosition = Vector3.zero;
                heldRotation = Quaternion.identity;
                stopping = false;
                failure = null;
                nextActionTime = EditorApplication.timeSinceStartup + 1.5;
                deadline = EditorApplication.timeSinceStartup + 90d;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                if (failure != null)
                {
                    Debug.LogError($"LOVEPLUS_CHARACTER_PLAYBACK_SMOKE_FAILED: {failure}");
                    EditorApplication.Exit(1);
                    return;
                }
                Debug.Log("LOVEPLUS_CHARACTER_PLAYBACK_SMOKE_COMPLETE");
                EditorApplication.Exit(0);
            }
        }

        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup < nextActionTime)
            {
                return;
            }

            try
            {
                switch (stage)
                {
                    case 0:
                        RequireButton("Touch Anywhere").onClick.Invoke();
                        Advance(0.5);
                        return;
                    case 1:
                        RequireButton("Button", "场景选择").onClick.Invoke();
                        Advance(0.5);
                        return;
                    case 2:
                        var neneReplay = FindTextButton("03　姊崎宁宁介绍");
                        if (neneReplay == null)
                        {
                            Wait("the Nene replay button", 0.25);
                            return;
                        }
                        neneReplay.onClick.Invoke();
                        Advance(0.5);
                        return;
                    case 3:
                        DriveToFirstNeneMotion();
                        return;
                    case 4:
                        WaitForTerminalHold();
                        return;
                    case 5:
                        VerifyTerminalHoldPersists();
                        return;
                    case 6:
                        WaitForBlink();
                        return;
                    default:
                        Finish();
                        return;
                }
            }
            catch (Exception exception)
            {
                failure = exception.ToString();
                Finish();
            }
        }

        private static void DriveToFirstNeneMotion()
        {
            var character = FindCharacter();
            if (character != null && character.MotionCharacterAxis == 1 &&
                character.MotionRequestCount > 0)
            {
                stage = 4;
                deadline = EditorApplication.timeSinceStartup + 15d;
                nextActionTime = EditorApplication.timeSinceStartup + 0.1;
                return;
            }

            var advance = FindButton("Advance Dialogue");
            if (advance != null && advance.interactable)
            {
                advance.onClick.Invoke();
                dialogueAdvances++;
                if (dialogueAdvances > 80)
                {
                    throw new UnityException("a000 did not reach a Nene body motion.");
                }
            }
            Wait("the first Nene body motion", 0.25);
        }

        private static void WaitForTerminalHold()
        {
            var character = FindCharacter() ??
                throw new UnityException("Nene presentation controller disappeared.");
            if (!character.IsBodyMotionHeldAtEnd)
            {
                Wait("the body motion terminal hold", 0.1);
                return;
            }

            heldPlaybackTime = character.CurrentBodyPlaybackTime;
            blinkCountAtHold = character.BlinkCount;
            browClipAtHold = character.CurrentBrowClip;
            heldPosition = character.transform.localPosition;
            heldRotation = character.transform.localRotation;
            stage = 5;
            deadline = EditorApplication.timeSinceStartup + 5d;
            nextActionTime = EditorApplication.timeSinceStartup + 1d;
        }

        private static void VerifyTerminalHoldPersists()
        {
            var character = FindCharacter() ??
                throw new UnityException("Nene presentation controller disappeared.");
            if (!character.IsBodyMotionHeldAtEnd ||
                Math.Abs(character.CurrentBodyPlaybackTime - heldPlaybackTime) > 0.001d)
            {
                throw new UnityException(
                    $"Body motion did not preserve its terminal frame: " +
                    $"held={heldPlaybackTime:0.000000}, now={character.CurrentBodyPlaybackTime:0.000000}.");
            }
            if ((character.transform.localPosition - heldPosition).sqrMagnitude > 0.000001f ||
                Quaternion.Angle(character.transform.localRotation, heldRotation) > 0.001f)
            {
                throw new UnityException(
                    "The character root continued synthetic body movement after the terminal hold.");
            }
            if (string.IsNullOrEmpty(character.CurrentEyePrimaryClip) ||
                string.IsNullOrEmpty(character.CurrentEyeSecondaryClip))
            {
                throw new UnityException("The recovered eye-pose pair is not active.");
            }
            if (string.IsNullOrEmpty(browClipAtHold) ||
                !browClipAtHold.StartsWith("n__brow__", StringComparison.Ordinal))
            {
                throw new UnityException($"The Nene brow layer is not active: {browClipAtHold}.");
            }

            stage = 6;
            deadline = EditorApplication.timeSinceStartup + 10d;
            nextActionTime = EditorApplication.timeSinceStartup + 0.1;
        }

        private static void WaitForBlink()
        {
            var character = FindCharacter() ??
                throw new UnityException("Nene presentation controller disappeared.");
            if (character.BlinkCount <= blinkCountAtHold)
            {
                Wait("an autonomous eye-pair blink", 0.1);
                return;
            }
            if (!string.Equals(
                    character.CurrentBrowClip, browClipAtHold, StringComparison.Ordinal))
            {
                throw new UnityException(
                    $"Blinking reset the brow layer: {browClipAtHold} -> " +
                    $"{character.CurrentBrowClip}.");
            }

            Debug.Log(
                "LOVEPLUS_CHARACTER_PLAYBACK_VALIDATED: " +
                $"selector={character.CurrentMotionSelector}, " +
                $"heldTime={character.CurrentBodyPlaybackTime:0.000000}, " +
                $"brow={character.CurrentBrowClip}, " +
                $"eyePair=[{character.CurrentEyePrimaryClip},{character.CurrentEyeSecondaryClip}], " +
                $"blinks={character.BlinkCount}");
            Finish();
        }

        private static void Advance(double delay)
        {
            stage++;
            deadline = EditorApplication.timeSinceStartup + 90d;
            nextActionTime = EditorApplication.timeSinceStartup + delay;
        }

        private static void Wait(string description, double delay)
        {
            if (EditorApplication.timeSinceStartup >= deadline)
            {
                throw new UnityException($"Timed out waiting for {description}.");
            }
            nextActionTime = EditorApplication.timeSinceStartup + delay;
        }

        private static LovePlusCharacterPresentationController FindCharacter() =>
            Resources.FindObjectsOfTypeAll<LovePlusCharacterPresentationController>()
                .FirstOrDefault(value =>
                    value.gameObject.scene.IsValid() && value.gameObject.activeInHierarchy);

        private static Button RequireButton(string name, string parentName = null) =>
            FindButton(name, parentName) ??
            throw new UnityException($"Missing active button {parentName}/{name}.");

        private static Button FindButton(string name, string parentName = null) =>
            Resources.FindObjectsOfTypeAll<Button>().FirstOrDefault(candidate =>
                candidate.gameObject.scene.IsValid() &&
                candidate.gameObject.activeInHierarchy &&
                candidate.name == name &&
                (parentName == null || candidate.transform.parent.name == parentName));

        private static Button FindTextButton(string label) =>
            Resources.FindObjectsOfTypeAll<Button>().FirstOrDefault(candidate =>
                candidate.gameObject.scene.IsValid() &&
                candidate.gameObject.activeInHierarchy &&
                candidate.transform.parent != null &&
                string.Equals(candidate.transform.parent.name, label, StringComparison.Ordinal));

        private static void Finish()
        {
            EditorApplication.update -= Tick;
            stopping = true;
            EditorApplication.isPlaying = false;
        }
    }
}
