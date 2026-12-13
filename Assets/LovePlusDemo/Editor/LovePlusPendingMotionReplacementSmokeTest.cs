using System;
using System.Reflection;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusPendingMotionReplacementSmokeTest
    {
        public static void RunFromCommandLine()
        {
            LovePlusCatalogJsonGenerator.VerifyFromCommandLine();
            var root = new GameObject("Pending motion replacement while loading");
            try
            {
                using var session = new LovePlusExternalModelCommandSession(root.transform,
                    root.AddComponent<LovePlusCharacterAvatarController>());
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(LovePlusExternalModelCommandSession);
                var queue = (LovePlusMotionPlaybackQueue)type.GetField("motionQueue", flags).GetValue(session);
                var pending = type.GetField("delayedMotion", flags);
                var deadline = type.GetField("motionDelayRemainingSeconds", flags);
                session.PlayMotion(72, true);
                session.PlayMotion(530, true);
                Require(!queue.HasCurrent && queue.PendingCount == 1 && session.QueuedMotionSelector == 530 &&
                    !session.IsMotionStartPending && !session.IsMotionComplete &&
                    !(bool)type.GetField("motionNeedsRebind", flags).GetValue(session),
                    "Replacing nextMotion during initial loading must only write the successor slot.");
                // Captured t141 object103 before L+ reload: a 3-second
                // standing start is still pending when the model is replaced.
                var standing = queue.Request(11, new uint[] { 3000, 1000, 11 }, false);
                pending.SetValue(session, standing); deadline.SetValue(session, 3f);
                session.EnqueueMotion(545, new uint[] { 500, 545 });
                Require(ReferenceEquals(pending.GetValue(session), standing) && session.CurrentMotionSelector == 11,
                    "Appending a queue entry cancelled the actual pending start.");
                session.PlayMotion(621, false, new uint[] { 0, 0, 621 });
                Require(!session.IsMotionStartPending && (float)deadline.GetValue(session) == 0 &&
                    session.CurrentMotionSelector == 621 && !session.HasQueuedMotion,
                    "New activity retained the old delayed standing start or its queued continuation.");
                Require((bool)type.GetField("motionNeedsRebind", flags).GetValue(session),
                    "The new activity was not scheduled for model rebind.");
                Debug.Log("LOVEPLUS_PENDING_MOTION_REPLACEMENT_OK: queued continuation preserved; accepted activity supersedes stale start during loading");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
