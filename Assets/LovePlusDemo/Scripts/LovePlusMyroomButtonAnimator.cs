using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Plays the original Myroom BCLAN button acts (press, confirm) on a
    /// hand-built uGUI pane hierarchy whose object names match the original
    /// BCLYT pane names in Package_05360/Myroom.
    /// </summary>
    public sealed class LovePlusMyroomButtonAnimator : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IPointerClickHandler
    {
        private const string EditorPackagePath = "Package_05360/Myroom/anim";
        private const string ExternalRelativeRoot = "ui/myroom/animations";
        private const int PressAct = 0;
        private const int ConfirmAct = 2;
        private const int AttentionAct = 3;
        private const int EnabledAct = 4;
        private const int DisabledAct = 5;

        private readonly LovePlusBclanPanePlayer player = new LovePlusBclanPanePlayer();
        private string animationBaseName;
        private Action confirmed;
        private Action completion;
        private bool interactable = true;
        private bool pressOnlyInteraction;
        private bool collectiveExitOnConfirm;
        private bool animateAvailability = true;
        private bool attention, attentionPlaying, pointerHeld, exiting;
        private RectTransform pressScaleTarget;
        private GameObject normalOnlyGraphic;
        private AudioSource confirmSoundSource;
        private AudioClip confirmSound;
        private Action<uint> playOriginalSound;
        private uint confirmSoundSelector = 0x0100031a;
        private float playbackSpeed = 1f;
        private RectTransform exitPane, exitFollower;
        private Vector2 exitOrigin, followerOrigin;
        public float ExitDistance { get; set; } = 200f;

        public void RegisterExitFollower(RectTransform follower)
        {
            exitFollower = follower;
            followerOrigin = follower.anchoredPosition;
        }

        private void ApplyExitOffset()
        {
            if (exitPane == null || !exiting) return;
            var offset = (exitPane.anchoredPosition - exitOrigin) * (ExitDistance / 200f);
            exitPane.anchoredPosition = exitOrigin + offset;
            if (exitFollower != null) exitFollower.anchoredPosition = followerOrigin + offset;
        }

        private void ResetExitFollower()
        {
            if (exitFollower != null) exitFollower.anchoredPosition = followerOrigin;
        }


        /// <param name="baseName">
        /// The original animation base, e.g. "main_pts_btn00_0_tag" for
        /// main_pts_btn00_0_tag_act00.bclan and its siblings.
        /// </param>
        public void Initialize(
            string baseName,
            Action onConfirmed,
            bool pressOnly = false,
            bool useCollectiveExit = false,
            bool animateAvailability = true)
        {
            animationBaseName = string.IsNullOrWhiteSpace(baseName)
                ? throw new ArgumentException(nameof(baseName))
                : baseName;
            confirmed = onConfirmed;
            pressOnlyInteraction = pressOnly;
            collectiveExitOnConfirm = useCollectiveExit;
            this.animateAvailability = animateAvailability;
            if (useCollectiveExit)
                LovePlusBclanPanePlayer.LoadAct(EditorPackagePath, ExternalRelativeRoot,
                    animationBaseName + "_act02.bclan.json");
        }

        public bool PressOnlyInteraction => pressOnlyInteraction;
        public bool IsPlaying => player.Playing && !player.Finished;
        public bool IsAttentionPlaying => attentionPlaying && IsPlaying;

        // Original 28f080 selects act3 while Mail/Telephone has an incoming
        // notification. Press, release and collective exit keep their own acts.
        public bool Attention
        {
            get => attention;
            set
            {
                if (attention == value) return;
                attention = value;
                if (!pointerHeld && !exiting && completion == null) RestoreIdleVisual();
            }
        }
        public bool HasConfirmSound => playOriginalSound != null ||
            (confirmSoundSource != null && confirmSound != null);

        public bool Interactable
        {
            get => interactable;
            set
            {
                if (interactable == value)
                {
                    return;
                }

                interactable = value;
                completion = null;
                pointerHeld = exiting = false;
                RestoreIdleVisual();
                if (interactable && !attention) PlayAvailabilityAct();
            }
        }

        public void RegisterPane(string paneName, RectTransform rect, Image image)
        {
            player.RegisterPane(paneName, rect, image);
            if (paneName.StartsWith("main_anm_btn", StringComparison.Ordinal))
            { exitPane = rect; exitOrigin = rect.anchoredPosition; }
            if (pressOnlyInteraction &&
                paneName.IndexOf("_anm_", StringComparison.Ordinal) >= 0)
            {
                pressScaleTarget = rect;
            }
        }

        public void RegisterTexture(string textureName, Sprite sprite) =>
            player.RegisterTexture(textureName, sprite);

        // Host-selected content (sleep/schedule/date) is also the animation's
        // resting state. A later press, exit or OnDisable must retain it.
        public void SetPaneSprite(string paneName, Sprite sprite) =>
            player.SetPaneSprite(paneName, sprite);

        public void RegisterNormalOnlyGraphic(GameObject graphic)
        {
            normalOnlyGraphic = graphic;
        }

        public void ConfigureConfirmSound(AudioSource source, AudioClip clip)
        {
            confirmSoundSource = source;
            confirmSound = clip;
        }

        public void ConfigureSounds(Action<uint> playSound, uint confirmationSelector = 0x0100031a)
        {
            playOriginalSound = playSound;
            confirmSoundSelector = confirmationSelector;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!isActiveAndEnabled || !Interactable || completion != null || exiting)
            {
                return;
            }
            // code.bin FUN_0028eb6c: the press has its own cursor SE,
            // before FUN_0028f190 plays the accepted-click SE on release.
            playOriginalSound?.Invoke(0x01000319);
            pointerHeld = true;
            if (pressOnlyInteraction)
            {
                player.ResetToRest();
                if (pressScaleTarget != null)
                {
                    // Every compact Myroom icon act00 reaches this authored
                    // scale on frame one and holds it for the press duration.
                    pressScaleTarget.localScale = new Vector3(1.2f, 1.2f, 1f);
                }
                return;
            }
            SetNormalOnlyGraphicVisible(false);
            PlayAct(PressAct, holdLast: true, onComplete: null);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!isActiveAndEnabled || !Interactable || completion != null || exiting)
            {
                return;
            }
            // PointerClick follows PointerUp. Restore even when the finger is
            // still over the button so a cancelled click cannot latch act00.
            pointerHeld = false;
            RestoreIdleVisual();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (isActiveAndEnabled && Interactable && completion == null && !exiting)
            {
                pointerHeld = false;
                RestoreIdleVisual();
            }
        }

        /// <summary>Plays the confirm act and fires the callback, exactly like a
        /// pointer click; used by the automated smoke drivers.</summary>
        public void ConfirmForAutomation() => OnPointerClick(null);

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!isActiveAndEnabled || !Interactable || completion != null || exiting)
            {
                return;
            }
            var callback = confirmed;
            pointerHeld = false;
            SetNormalOnlyGraphicVisible(true);
            if (playOriginalSound != null)
            {
                playOriginalSound(confirmSoundSelector);
            }
            else if (confirmSoundSource != null && confirmSound != null)
            {
                confirmSoundSource.PlayOneShot(confirmSound);
            }
            if (pressOnlyInteraction)
            {
                player.ResetToRest();
                callback?.Invoke();
                return;
            }
            if (collectiveExitOnConfirm)
            {
                player.ResetToRest();
                callback?.Invoke();
                return;
            }
            if (!PlayAct(ConfirmAct, holdLast: true, onComplete: () =>
                {
                    player.ResetToRest();
                    callback?.Invoke();
                }))
            {
                player.ResetToRest();
                callback?.Invoke();
            }
        }

        public bool PlayExitForTransition(
            Action onComplete = null,
            float speed = 1f)
        {
            // Disabled primary actions (notably Telephone) still participate
            // in the original page-level exit animation.
            if (completion != null)
            {
                return false;
            }
            exiting = true;
            attentionPlaying = false;
            player.ResetToRest();
            ResetExitFollower();
            SetNormalOnlyGraphicVisible(true);
            var playing = PlayAct(ConfirmAct, holdLast: true, onComplete, speed);
            if (!playing) exiting = false;
            else ApplyExitOffset();
            return playing;
        }

        public void ResetVisual()
        {
            completion = null;
            pointerHeld = exiting = false;
            RestoreIdleVisual();
        }

        private void RestoreIdleVisual()
        {
            attentionPlaying = false;
            player.ResetToRest();
            ResetExitFollower();
            playbackSpeed = 1f;
            SetNormalOnlyGraphicVisible(true);
            if (attention && interactable)
            {
                PlayAvailabilityAct();
                PlayAct(AttentionAct, holdLast: false, onComplete: null);
            }
            else if (!interactable) PlayAvailabilityAct();
        }

        private void PlayAvailabilityAct()
        {
            // Compact icons omit the main bars' release act: their enabled /
            // disabled acts are 03 / 04, not 04 / 05. Both use RGB 128/255.
            var act = interactable ? EnabledAct : DisabledAct;
            if (animateAvailability)
                PlayAct(pressOnlyInteraction ? act - 1 : act, holdLast: true, onComplete: null);
            else
            {
                // The primary bar's acts3..8 select sleep/date/trip artwork;
                // they are not the other bars' enabled/disabled pair. Its
                // single-screen host supplies the selected content separately.
                player.ResetToRest();
                player.TintRest(interactable ? 1f : 128f / 255f);
            }
            if (normalOnlyGraphic != null)
            {
                var graphic = normalOnlyGraphic.GetComponent<Image>();
                if (graphic != null)
                {
                    var shade = interactable ? 1f : 128f / 255f;
                    graphic.color = new Color(shade, shade, shade, graphic.color.a);
                }
            }
        }

        private void OnEnable()
        {
            if ((attention || !interactable) && !string.IsNullOrEmpty(animationBaseName))
            {
                ResetVisual();
            }
        }

        private bool PlayAct(
            int act,
            bool holdLast,
            Action onComplete,
            float speed = 1f)
        {
            var document = LovePlusBclanPanePlayer.LoadAct(
                EditorPackagePath,
                ExternalRelativeRoot,
                $"{animationBaseName}_act{act:00}.bclan.json");
            if (!player.Play(document, holdLast))
            {
                return false;
            }
            playbackSpeed = Mathf.Max(0.01f, speed);
            attentionPlaying = attention && act == AttentionAct;
            completion = onComplete;
            return true;
        }

        public void Advance(float unscaledDeltaSeconds)
        {
            if (!player.Playing || player.Finished) return;
            var finished = player.Advance(unscaledDeltaSeconds * playbackSpeed);
            // Sample the original curve once, then adapt its travel for the
            // phone's taller viewport. The status card follows the same offset.
            ApplyExitOffset();
            if (!finished || completion == null) return;
            var callback = completion;
            completion = null;
            callback();
        }

        private void Update() => Advance(Time.unscaledDeltaTime);

        private void OnDisable()
        {
            completion = null;
            attentionPlaying = pointerHeld = exiting = false;
            player.ResetToRest();
            ResetExitFollower();
            playbackSpeed = 1f;
            SetNormalOnlyGraphicVisible(true);
        }

        private void SetNormalOnlyGraphicVisible(bool visible)
        {
            if (normalOnlyGraphic != null)
            {
                normalOnlyGraphic.SetActive(visible);
            }
        }
    }

    /// <summary>
    /// Replays the original Myroom collective exit: all compact icons vanish
    /// while all three primary menu bars move upward together.
    /// </summary>
    public sealed class LovePlusMyroomMenuTransition
    {
        private readonly List<LovePlusMyroomButtonAnimator> mainBars =
            new List<LovePlusMyroomButtonAnimator>();
        private readonly List<LovePlusMyroomButtonAnimator> compactIcons =
            new List<LovePlusMyroomButtonAnimator>();
        private readonly List<GameObject> instantHide = new List<GameObject>();
        private readonly HashSet<GameObject> hidden = new HashSet<GameObject>();

        public bool IsPlaying { get; private set; }

        public void RegisterMainBar(LovePlusMyroomButtonAnimator animator)
        {
            RegisterUnique(mainBars, animator);
        }

        public void RegisterCompactIcon(LovePlusMyroomButtonAnimator animator)
        {
            RegisterUnique(compactIcons, animator);
        }

        public void RegisterInstantHide(GameObject item)
        {
            if (item != null && !instantHide.Contains(item)) instantHide.Add(item);
        }

        public bool Play(Action onComplete, float primaryBarSpeed = 1f)
        {
            if (IsPlaying)
            {
                return false;
            }
            IsPlaying = true;

            foreach (var icon in compactIcons)
            {
                if (icon != null) Hide(icon.gameObject);
            }
            foreach (var item in instantHide) Hide(item);

            var remainingBars = 0;
            Action barCompleted = () =>
            {
                remainingBars--;
                if (remainingBars > 0)
                {
                    return;
                }
                IsPlaying = false;
                onComplete?.Invoke();
            };
            foreach (var bar in mainBars)
            {
                // Friend and Lover menus share the coordinator. An inactive
                // page cannot advance its animation or deliver completion.
                if (bar == null || !bar.gameObject.activeInHierarchy) continue;
                if (bar.PlayExitForTransition(barCompleted, primaryBarSpeed))
                {
                    remainingBars++;
                }
            }

            if (remainingBars == 0)
            {
                IsPlaying = false;
                onComplete?.Invoke();
            }
            return remainingBars > 0;
        }

        public void Reset()
        {
            IsPlaying = false;
            foreach (var bar in mainBars)
            {
                bar.ResetVisual();
            }
            foreach (var icon in compactIcons)
            {
                icon.ResetVisual();
            }
            foreach (var item in hidden) if (item != null) item.SetActive(true);
            hidden.Clear();
        }

        private void Hide(GameObject item)
        {
            if (item == null || !item.activeInHierarchy) return;
            hidden.Add(item);
            item.SetActive(false);
        }

        private static void RegisterUnique(
            ICollection<LovePlusMyroomButtonAnimator> animators,
            LovePlusMyroomButtonAnimator animator)
        {
            if (animator != null && !animators.Contains(animator))
            {
                animators.Add(animator);
            }
        }
    }
}
