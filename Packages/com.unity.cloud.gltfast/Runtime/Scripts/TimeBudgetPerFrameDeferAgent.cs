// SPDX-FileCopyrightText: 2023 Unity Technologies and the glTFast authors
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Threading.Tasks;
using UnityEngine;

namespace GLTFast
{

    /// <summary>
    /// Claims a certain fraction of the target frame time and keeps track of
    /// whether this time frame was surpassed by deferred import work within
    /// the current frame.
    /// </summary>
    public class TimeBudgetPerFrameDeferAgent : MonoBehaviour, IDeferAgent
    {

        [SerializeField]
        [Range(.01f, 5f)]
        [Tooltip("Per-frame time budget as fraction of the targeted frame time. Keep it well below 0.5, so there's enough time for other game logic and rendering. A value of 1.0 can lead to dropping a full frame. Even higher values can stall for multiple frames.")]
        float frameBudget = .5f;

        int m_LastFrame = -1;
        float m_LastTime;
        float m_TimeBudget = .5f / 30;

        /// <summary>
        /// Defers work to the next frame if a fix time budget is
        /// used up.
        /// </summary>
        /// <param name="newFrameBudget">Per-frame time budget as fraction of the targeted frame time</param>
        public void SetFrameBudget(float newFrameBudget = 0.5f)
        {
            frameBudget = newFrameBudget;
            UpdateTimeBudget();
        }

        void UpdateTimeBudget()
        {
            float targetFrameRate = Application.targetFrameRate;
            if (targetFrameRate <= 0) targetFrameRate = 30;
            m_TimeBudget = frameBudget / targetFrameRate;
            ResetLastTime();
        }

        void Awake()
        {
            UpdateTimeBudget();
        }

        void ResetLastTime()
        {
            m_LastFrame = -1;
            m_LastTime = Time.realtimeSinceStartup;
        }

        /// <inheritdoc />
        public bool ShouldDefer()
        {
            return !FitsInCurrentFrame(0);
        }

        /// <inheritdoc />
        public bool ShouldDefer(float duration)
        {
            return !FitsInCurrentFrame(duration);
        }

        bool FitsInCurrentFrame(float duration)
        {
            if (!Application.isPlaying) return true;
            var frame = Time.frameCount;
            var now = Time.realtimeSinceStartup;
            if (frame != m_LastFrame)
            {
                m_LastFrame = frame;
                m_LastTime = now;
            }
            return duration <= m_TimeBudget - (now - m_LastTime);
        }

        /// <inheritdoc />
        public Task BreakPoint()
        {
            return ShouldDefer() ? YieldOnceAsync() : Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task BreakPoint(float duration)
        {
            return ShouldDefer(duration) ? YieldOnceAsync() : Task.CompletedTask;
        }

        static async Task YieldOnceAsync()
        {
            await Task.Yield();
        }
    }
}
