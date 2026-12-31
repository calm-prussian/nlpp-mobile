using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario
{
    public readonly struct LovePlusVrCameraFaceStep
    {
        public readonly uint FaceSelector;
        public readonly uint DelayMilliseconds;

        public LovePlusVrCameraFaceStep(uint faceSelector, uint delayMilliseconds)
        {
            FaceSelector = faceSelector;
            DelayMilliseconds = delayMilliseconds;
        }
    }

    public sealed class LovePlusVrCameraPoseRecipe
    {
        public byte GuideId { get; }
        public byte PoseIndex { get; }
        public ulong WrapperToken { get; }
        public uint CameraSelector { get; }
        public uint PrimaryMotionSelector { get; }
        public uint? QueuedMotionSelector { get; }
        public IReadOnlyList<LovePlusVrCameraFaceStep> FaceSteps { get; }

        public LovePlusVrCameraPoseRecipe(
            byte guideId,
            byte poseIndex,
            ulong wrapperToken,
            uint cameraSelector,
            uint primaryMotionSelector,
            uint? queuedMotionSelector,
            IReadOnlyList<LovePlusVrCameraFaceStep> faceSteps)
        {
            GuideId = guideId;
            PoseIndex = poseIndex;
            WrapperToken = wrapperToken;
            CameraSelector = cameraSelector;
            PrimaryMotionSelector = primaryMotionSelector;
            QueuedMotionSelector = queuedMotionSelector;
            FaceSteps = faceSteps ?? Array.Empty<LovePlusVrCameraFaceStep>();
        }
    }

    /// <summary>
    /// Dynamically extracts authentic どこでもデート (Custom Date) camera, body motion,
    /// loop motion, and facial-expression timeline recipes from the player's installed
    /// [tka]963 scenario bank and condition_database — zero hardcoded copyrighted IDs.
    /// </summary>
    public sealed class LovePlusVrCameraPoseCatalog
    {
        private readonly int girlId;
        private readonly LovePlusFriendConditionDatabase conditionDatabase;
        private readonly Dictionary<ulong, ScenarioObjectIr> objectsByToken;
        private readonly Dictionary<(byte GuideId, byte PoseIndex), LovePlusVrCameraPoseRecipe> cache =
            new Dictionary<(byte, byte), LovePlusVrCameraPoseRecipe>();

        public int GirlId => girlId;
        public int LoadedObjectCount => objectsByToken.Count;

        public LovePlusVrCameraPoseCatalog(
            int girlId,
            ScenarioIrDocument scriptDocument,
            LovePlusFriendConditionDatabase conditionDatabase = null)
        {
            this.girlId = Math.Clamp(girlId, 0, 2);
            this.conditionDatabase = conditionDatabase;
            objectsByToken = new Dictionary<ulong, ScenarioObjectIr>();
            if (scriptDocument?.objects != null)
            {
                foreach (var obj in scriptDocument.objects)
                {
                    if (obj?.route != null)
                        objectsByToken[obj.route.Key] = obj;
                }
            }
        }

        public bool TryResolve(byte guideId, byte poseIndex, out LovePlusVrCameraPoseRecipe recipe)
        {
            var guide = LovePlusDokodemoDatePlaySession.GetGuide(guideId);
            var clampedGuide = guide.GuideId;
            var clampedPose = (byte)Math.Clamp((int)poseIndex, 0, Math.Max(0, guide.PoseCount - 1));
            var key = (clampedGuide, clampedPose);
            if (cache.TryGetValue(key, out recipe))
                return recipe != null;

            recipe = BuildRecipe(clampedGuide, clampedPose);
            cache[key] = recipe;
            return recipe != null;
        }

        public uint[] CollectAllMotionSelectors()
        {
            var set = new HashSet<uint>();
            var guides = LovePlusDokodemoDatePlaySession.Guides;
            for (var g = 0; g < guides.Count; g++)
            {
                var def = guides[g];
                for (byte p = 0; p < def.PoseCount; p++)
                {
                    if (!TryResolve(def.GuideId, p, out var recipe)) continue;
                    set.Add(recipe.PrimaryMotionSelector);
                    if (recipe.QueuedMotionSelector.HasValue)
                        set.Add(recipe.QueuedMotionSelector.Value);
                }
            }
            var result = new uint[set.Count];
            set.CopyTo(result);
            return result;
        }

        private LovePlusVrCameraPoseRecipe BuildRecipe(byte guideId, byte poseIndex)
        {
            if (objectsByToken.Count == 0)
                return null;

            var wrapperToken = LovePlusDokodemoDatePlaySession.ResolvePoseMotionToken(
                girlId, guideId, poseIndex, conditionDatabase);
            if (!TryLookupObject(wrapperToken, out var wrapper))
                return null;

            uint? cameraSelector = null;
            ulong motionObjectToken = 0UL;
            if (wrapper.blocks != null)
            {
                foreach (var block in wrapper.blocks)
                {
                    if (block?.operations == null) continue;
                    foreach (var op in block.operations)
                    {
                        if (op == null) continue;
                        if (string.Equals(op.op, "call_native", StringComparison.Ordinal) && op.function_id == 26)
                        {
                            if (TryReadLastConstantUInt(op, out var cam))
                                cameraSelector = cam;
                        }
                        else if (string.Equals(op.op, "dispatch_token64", StringComparison.Ordinal))
                        {
                            var target = ((ulong)op.target_route_high << 32) | op.target_route_low;
                            if (target != 0UL)
                                motionObjectToken = target;
                        }
                    }
                }
            }

            if (!cameraSelector.HasValue || motionObjectToken == 0UL || !TryLookupObject(motionObjectToken, out var motionObj))
                return null;

            uint? primaryMotion = null;
            uint? queuedMotion = null;
            var faceSteps = new List<LovePlusVrCameraFaceStep>();
            uint pendingDelayMs = 0u;

            if (motionObj.blocks != null)
            {
                foreach (var block in motionObj.blocks)
                {
                    if (block?.operations == null) continue;
                    foreach (var op in block.operations)
                    {
                        if (op == null || !string.Equals(op.op, "call_native", StringComparison.Ordinal))
                            continue;
                        switch (op.function_id)
                        {
                            case 50:
                                // Some original [tka]963 scripts (e.g. Guide 20/21 sofa poses) emit
                                // motion(0, 0) as a reset before the actual pose motion(blend, selector).
                                if (TryReadLastConstantUInt(op, out var primary) &&
                                    (!primaryMotion.HasValue || primaryMotion.Value == 0u))
                                {
                                    primaryMotion = primary;
                                }
                                break;
                            case 52:
                                if (!queuedMotion.HasValue && TryReadLastConstantUInt(op, out var queued))
                                    queuedMotion = queued;
                                break;
                            case 53:
                                if (TryReadLastConstantUInt(op, out var face))
                                {
                                    faceSteps.Add(new LovePlusVrCameraFaceStep(face, pendingDelayMs));
                                    pendingDelayMs = 0u;
                                }
                                break;
                            case 5:
                                if (TryReadLastConstantUInt(op, out var waitMs))
                                    pendingDelayMs += waitMs;
                                break;
                        }
                    }
                }
            }

            if (!primaryMotion.HasValue)
                return null;

            return new LovePlusVrCameraPoseRecipe(
                guideId,
                poseIndex,
                wrapperToken,
                cameraSelector.Value,
                primaryMotion.Value,
                queuedMotion,
                faceSteps.ToArray());
        }

        private bool TryLookupObject(ulong token, out ScenarioObjectIr obj)
        {
            if (objectsByToken.TryGetValue(token, out obj) && obj != null)
                return true;
            var masked = token & ~0xFFFFUL;
            return objectsByToken.TryGetValue(masked, out obj) && obj != null;
        }

        private static bool TryReadLastConstantUInt(ScenarioOperation operation, out uint result)
        {
            result = 0u;
            var args = operation?.arguments;
            if (args == null || args.Length == 0)
                return false;
            var expr = args[args.Length - 1]?.value;
            if (expr == null || !string.Equals(expr.kind, "constant", StringComparison.Ordinal))
                return false;
            if (expr.has_int_value)
            {
                result = unchecked((uint)expr.int_value);
                return true;
            }
            if (expr.value != null && expr.value.Type == JTokenType.Integer)
            {
                result = unchecked((uint)(long)expr.value);
                return true;
            }
            return false;
        }
    }
}
