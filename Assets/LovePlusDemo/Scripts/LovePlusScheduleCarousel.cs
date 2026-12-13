using System;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>
    /// Resolves and animates the five visual positions in the original Schedule
    /// carousel, ordered far-left through far-right.
    /// </summary>
    public sealed class LovePlusScheduleCarousel : MonoBehaviour
    {
        public const int VisualSlotCount = 5;
        public const float TransitionDuration = 0.14f;

        private readonly RectTransform[] slots = new RectTransform[VisualSlotCount];
        private readonly CanvasGroup[] groups = new CanvasGroup[VisualSlotCount];
        private readonly Vector2[] restingPositions = new Vector2[VisualSlotCount];
        private readonly Vector2[] startPositions = new Vector2[VisualSlotCount];
        private readonly bool[] visible = new bool[VisualSlotCount];
        private readonly int[] displayedCandidates = new int[VisualSlotCount];
        private float elapsed;
        private bool playing;
        private Action settled;

        public static int[] ResolveCandidateIndices(int candidateCount, int selectedIndex)
        {
            if (candidateCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(candidateCount));
            }
            if (selectedIndex < 0 || selectedIndex >= candidateCount)
            {
                throw new ArgumentOutOfRangeException(nameof(selectedIndex));
            }

            var result = new[] { -1, -1, selectedIndex, -1, -1 };
            if (candidateCount == 1)
            {
                return result;
            }

            result[3] = Wrap(selectedIndex + 1, candidateCount);
            if (candidateCount == 2)
            {
                return result;
            }

            result[1] = Wrap(selectedIndex - 1, candidateCount);
            if (candidateCount == 3)
            {
                return result;
            }

            // Four choices use one neighbour on the left and two on the right,
            // matching the original C A B D composition without duplicating D.
            result[4] = Wrap(selectedIndex + 2, candidateCount);
            if (candidateCount == 4)
            {
                return result;
            }

            result[0] = Wrap(selectedIndex - 2, candidateCount);
            return result;
        }

        public void Register(int visualSlot, RectTransform rect, CanvasGroup group)
        {
            if (visualSlot < 0 || visualSlot >= VisualSlotCount)
            {
                throw new ArgumentOutOfRangeException(nameof(visualSlot));
            }
            slots[visualSlot] = rect != null
                ? rect
                : throw new ArgumentNullException(nameof(rect));
            groups[visualSlot] = group != null
                ? group
                : throw new ArgumentNullException(nameof(group));
            restingPositions[visualSlot] = rect.anchoredPosition;
        }

        public void SetVisibleSlots(int[] candidateIndices, bool preserveTransition = false)
        {
            if (candidateIndices == null || candidateIndices.Length != VisualSlotCount)
            {
                throw new ArgumentException("Five carousel indices are required.",
                    nameof(candidateIndices));
            }
            if (preserveTransition && playing &&
                candidateIndices.AsSpan().SequenceEqual(displayedCandidates)) return;
            candidateIndices.CopyTo(displayedCandidates, 0);
            playing = false;
            settled = null;
            for (var index = 0; index < VisualSlotCount; index++)
            {
                visible[index] = candidateIndices[index] >= 0;
                if (slots[index] != null)
                {
                    slots[index].gameObject.SetActive(visible[index]);
                    slots[index].anchoredPosition = restingPositions[index];
                }
                if (groups[index] != null)
                {
                    groups[index].alpha = 1f;
                }
            }
        }

        /// <param name="selectionDelta">
        /// +1 means the right neighbour becomes selected and the track moves left.
        /// </param>
        public void Play(int selectionDelta, Action onSettled = null)
        {
            if (selectionDelta == 0)
            {
                return;
            }
            var movement = selectionDelta > 0 ? 1 : -1;
            for (var index = 0; index < VisualSlotCount; index++)
            {
                if (!visible[index] || slots[index] == null)
                {
                    continue;
                }
                var sourceIndex = index + movement;
                startPositions[index] = sourceIndex >= 0 &&
                    sourceIndex < VisualSlotCount && visible[sourceIndex]
                    ? restingPositions[sourceIndex]
                    : restingPositions[index] + new Vector2(12f * movement, 0f);
                slots[index].anchoredPosition = startPositions[index];
                if (groups[index] != null)
                {
                    groups[index].alpha = sourceIndex >= 0 &&
                        sourceIndex < VisualSlotCount && visible[sourceIndex] ? 1f : 0f;
                }
            }
            elapsed = 0f;
            settled = onSettled;
            playing = true;
        }

        public void Advance(float deltaTime)
        {
            if (!playing)
            {
                return;
            }
            elapsed += Mathf.Max(0f, deltaTime);
            var progress = Mathf.Clamp01(elapsed / TransitionDuration);
            var eased = 1f - Mathf.Pow(1f - progress, 3f);
            for (var index = 0; index < VisualSlotCount; index++)
            {
                if (!visible[index] || slots[index] == null)
                {
                    continue;
                }
                slots[index].anchoredPosition = Vector2.LerpUnclamped(
                    startPositions[index], restingPositions[index], eased);
                if (groups[index] != null)
                {
                    groups[index].alpha = Mathf.MoveTowards(
                        groups[index].alpha, 1f, eased);
                }
            }
            if (progress < 1f) return;
            playing = false;
            var completed = settled;
            settled = null;
            completed?.Invoke();
        }

        private void OnDisable()
        {
            playing = false;
            settled = null;
        }

        private void Update() => Advance(Time.unscaledDeltaTime);

        private static int Wrap(int value, int count)
        {
            var result = value % count;
            return result < 0 ? result + count : result;
        }
    }
}
