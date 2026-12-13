using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    [DisallowMultipleComponent]
    public sealed class LovePlusSpriteFrameAnimation : MonoBehaviour
    {
        [SerializeField] private float framesPerSecond = 10f;
        [SerializeField] private bool unscaledTime = true;

        private readonly List<Sprite> frames = new List<Sprite>();
        private Image target;
        private int frameIndex = -1;

        public void Initialize(Image image, IEnumerable<string> resourcePaths, float frameRate)
        {
            target = image ?? throw new ArgumentNullException(nameof(image));
            frames.Clear();
            foreach (var path in resourcePaths ?? Array.Empty<string>())
            {
                var sprite = LovePlus.Content.LovePlusResources.Load<Sprite>(path);
                if (sprite != null)
                {
                    frames.Add(sprite);
                }
            }

            framesPerSecond = Mathf.Max(1f, frameRate);
            frameIndex = -1;
            ApplyFrame(0);
            enabled = frames.Count > 1;
        }

        private void Awake()
        {
            if (target == null)
            {
                target = GetComponent<Image>();
            }
        }

        private void Update()
        {
            if (target == null || frames.Count == 0)
            {
                return;
            }

            var time = unscaledTime ? Time.unscaledTime : Time.time;
            ApplyFrame(Mathf.FloorToInt(time * framesPerSecond) % frames.Count);
        }

        private void ApplyFrame(int index)
        {
            if (target == null || frames.Count == 0 || frameIndex == index)
            {
                return;
            }

            frameIndex = index;
            target.sprite = frames[index];
        }
    }
}
