using System;
using LovePlus.Scenario;
using UnityEngine;
namespace LovePlus.Demo
{
    public sealed partial class LovePlusCameraPresentationController
    {
        private LovePlusPhotographyDistance photographyDistance;
        private LovePlusPhotographyOrbit photographyOrbit;
        private bool photographyCoordinatesActive;
        private Quaternion storyPhotographyRotation = Quaternion.identity;

        public void SetStoryPhotographyRotation(Quaternion offset)
        {
            if (storyPhotographyRotation.Equals(offset)) return;
            storyPhotographyRotation = offset;
            if (worldCamera != null && hasCurrentPose) RenderPose(currentPose);
        }
        //Both902 and903 select raw22d7a4 cameras and share Task88's native
        //model basis. Pose-specific framing must not own this coordinate scope.
        public void BeginPhotographyCoordinates()
        {
            if (photographyCoordinatesActive) return;
            photographyCoordinatesActive = true;
            RefreshViewport();
        }
        public void EndPhotographyCoordinates()
        {
            if (!photographyCoordinatesActive) return;
            photographyCoordinatesActive = false;
            nativeClipContext?.SetSpecialPhotographyProjection(false);
            RefreshViewport();
        }
        private bool PhotographyReflectsNativeX => photographyCoordinatesActive || photographyFraming != null ||
            nativeXReflectionRequired == null || nativeXReflectionRequired();
        public uint PhotographyViewFrame { get; private set; }
        private float photographyPitch,photographyYaw;
        public Vector2 PhotographyInputDegrees => new Vector2(photographyPitch,photographyYaw);
        public void DragPhotographyView(Vector2 normalizedDelta)
        {
            if(photographyOrbit==null)throw new InvalidOperationException("3D photography input is not active.");
            //Portable touch adapter: one viewport width corresponds to90degrees;
            //the recovered164488 consumer applies the original individual limits.
            photographyYaw=Mathf.Clamp(photographyYaw+normalizedDelta.x*90f,-150f,150f);
            photographyPitch=Mathf.Clamp(photographyPitch-normalizedDelta.y*90f,-55f,55f);
        }
        private Vector3 PhotographyUpDirection()
        {
            if(photographyOrbit?.Up==null)return originalCharacterRoot.up;
            var u=photographyOrbit.Up;var point=new Vector3(u[0],u[1],u[2]);
            if(PhotographyReflectsNativeX)point=NativePointToUnity(point);
            return originalCharacterRoot.TransformDirection(point);
        }
        private OriginalCameraPose photographyDistanceBasePose;
        private bool photographyDistanceChanged;
        public float? PhotographyDistanceCentimeters => photographyDistance?.Value;
        /// <summary>
        /// Effective magnification applied to camera-attached 2D static backdrops during
        /// photography (code.bin 0x22e670..0x22e6ac): preserves unzoomed world-plane scale
        /// under optical FOV zoom so the backdrop zooms 1:1 with the 3D heroine, and scales
        /// by initialDistance / currentDistance when zooming via camera distance without an
        /// optical zoom lens.
        /// </summary>
        public float PhotographyBackdropScale
        {
            get
            {
                var distanceScale = photographyDistance != null &&
                    photographyDistance.Value > 0f &&
                    photographyDistance.Maximum > photographyDistance.Value
                    ? photographyDistance.Maximum / photographyDistance.Value
                    : 1f;
                return Mathf.Max(1f, appliedPhotographyOpticalScale * distanceScale);
            }
        }
        public void BeginPhotographyDistance(int girl,int pose)
        {
            RequireInitialized();
            photographyDistance=new LovePlusPhotographyDistance(girl,pose);
            photographyDistanceBasePose=currentPose;photographyDistanceChanged=true;
            if(pose<6){photographyOrbit=new LovePlusPhotographyOrbit(girl,pose);photographyPitch=photographyYaw=0;}
            AdvancePhotographyPose();
        }
        public void PulsePhotographyDistance(float axis)
        {
            if(photographyDistance==null)throw new InvalidOperationException("Photography lens is not active.");
            photographyDistance.Advance(axis,0); //Explicit portrait phone button -> original physical-axis input.
            photographyDistanceChanged=true;if(photographyOrbit==null)AdvancePhotographyPose();
        }
        public void EndPhotographyDistance()
        {
            if(photographyDistance==null)return;
            photographyDistance=null;photographyDistanceChanged=false;photographyOrbit=null;
            if(photographyFraming==null){currentPose=photographyDistanceBasePose;if(worldCamera!=null)RenderPose(currentPose);}
            else PoseRendered?.Invoke();
        }
        private LovePlusPhotographyFraming photographyFraming;
        private OriginalCameraPose photographyBasePose;
        private float[] photographyPosition,photographyTarget;
        private Vector3 photographyRotationOrigin;
        public Vector3 PhotographyNativeOrigin(Vector3 actorWorldPosition)
        {
            var point=originalCharacterRoot.InverseTransformPoint(actorWorldPosition);
            return (PhotographyReflectsNativeX ? NativePointToUnity(point) : point)*100f;
        }
        public Vector3 PhotographyWorldPoint(Vector3 nativeCentimeters)
        {
            var point = nativeCentimeters / 100f;
            if (PhotographyReflectsNativeX) point = NativePointToUnity(point);
            return originalCharacterRoot.TransformPoint(point);
        }
        public Matrix4x4 PhotographyActorMatrix(Transform actor) =>
            LovePlus.Models.LovePlusNativeBoneMatrices.Native(originalCharacterRoot.worldToLocalMatrix * actor.localToWorldMatrix);
        public void PhotographyWorldPose(out Vector3 position, out Vector3 target) => GetWorldPosePoints(currentPose, out position, out target);
        public void BeginPhotographyPose(LovePlusPhotographyFraming framing,Vector3 actorOriginCentimeters)
        {
            if(framing==null)throw new ArgumentNullException(nameof(framing));
            RequireInitialized();
            if(!hasCurrentPose)throw new InvalidOperationException("Photography camera preset is not loaded.");
            EndPhotographyPose();
            photographyBasePose=currentPose;
            photographyRotationOrigin=actorOriginCentimeters/100f;
            photographyPosition=new[]{currentPose.PositionCentimeters.x,currentPose.PositionCentimeters.y,currentPose.PositionCentimeters.z};
            photographyTarget=new[]{currentPose.LookAtCentimeters.x,currentPose.LookAtCentimeters.y,currentPose.LookAtCentimeters.z};
            photographyFraming=framing;
            nativeClipContext?.SetSpecialPhotographyProjection(true);
            AdvancePhotographyPose();
        }
        private void AdvancePhotographyPose()
        {
            if(photographyOrbit!=null)
            {
                photographyOrbit.Advance(photographyPitch,photographyYaw,photographyDistance.Value);
                PhotographyViewFrame=unchecked(PhotographyViewFrame+1);
                var p=photographyOrbit.Position;var t=photographyOrbit.Target;
                currentPose.PositionCentimeters=new Vector3(p[0],p[1],p[2]);
                currentPose.LookAtCentimeters=new Vector3(t[0],t[1],t[2]);
                currentPose.YawTurnUnits=0;currentPose.RollTurnUnits=0;
                RenderPose(currentPose);return;
            }
            if(photographyFraming==null)
            {
                if(photographyDistance==null||!photographyDistanceChanged)return;
                currentPose=photographyDistanceBasePose;
                var p=currentPose.PositionCentimeters;var t=currentPose.LookAtCentimeters;
                var adjusted=photographyDistance.Position(new[]{p.x,p.y,p.z},new[]{t.x,t.y,t.z});
                currentPose.PositionCentimeters=new Vector3(adjusted[0],adjusted[1],adjusted[2]);
                RenderPose(currentPose);return;
            }
            photographyFraming.Advance(photographyPosition,photographyTarget,out var position,out var target);
            if(photographyDistance!=null&&photographyDistanceChanged)
                position=photographyDistance.Position(position,target);
            currentPose.PositionCentimeters=new Vector3(position[0],position[1],position[2]);
            currentPose.LookAtCentimeters=new Vector3(target[0],target[1],target[2]);
            currentPose.YawTurnUnits=photographyFraming.Yaw;
            RenderPose(currentPose);
        }
        public void EndPhotographyPose()
        {
            nativeClipContext?.SetSpecialPhotographyProjection(false);
            if(photographyFraming==null)return;
            photographyOrbit=null;photographyFraming=null;currentPose=photographyBasePose;
            if(worldCamera!=null)RenderPose(currentPose);
        }
    }
}
