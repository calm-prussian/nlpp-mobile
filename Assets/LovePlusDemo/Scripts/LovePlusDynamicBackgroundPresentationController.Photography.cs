using System;
using System.Collections.Generic;
using UnityEngine;
namespace LovePlus.Demo
{
    public sealed partial class LovePlusDynamicBackgroundPresentationController
    {
        private readonly Dictionary<Transform,Vector3> photographyBackgroundPositions=new Dictionary<Transform,Vector3>();
        private readonly Dictionary<Transform, Quaternion> photographyBackgroundRotations = new Dictionary<Transform, Quaternion>();
        public Vector3? PhotographyNativeBackgroundOffset { get; private set; }
        private bool photographyBackgroundStateActive;
        //1835ac ->1821e8 runs for every Task88, including903 pose8. It saves
        //and zeroes the stationary manager before any optional1843f0 framing.
        public void BeginPhotographyBackgroundState()
        {
            if(photographyBackgroundStateActive||CurrentScene==null)return;
            photographyBackgroundStateActive=true;
            PhotographyNativeBackgroundOffset=Vector3.zero;
            foreach(var part in loadedParts)
            {
                if(part.NativeSlot>=0)continue;
                var transform=part.Container.transform;
                photographyBackgroundPositions.Add(transform,transform.localPosition);
                photographyBackgroundRotations.Add(transform,transform.localRotation);
                transform.localPosition=Vector3.zero;
                transform.localRotation=Quaternion.identity;
            }
        }
        public void BeginPhotographyPlacement(float[] centimeters)
        {
            if(centimeters==null||centimeters.Length!=3)throw new ArgumentException(nameof(centimeters));
            BeginPhotographyBackgroundState();
            if(!photographyBackgroundStateActive)return;
            var native=new Vector3(centimeters[0],centimeters[1],centimeters[2]);
            PhotographyNativeBackgroundOffset=native;
            //1843f0 ->1cf1ac writes only stationary+ac..b8 positions. Keep the
            //constructor snapshot; repeated readiness cannot replace it with zero.
            foreach(var transform in photographyBackgroundPositions.Keys)
                if(transform!=null)transform.localPosition=new Vector3(-native.x,native.y,native.z)*.01f;
        }
        public void EndPhotographyPlacement()
        {
            foreach(var pair in photographyBackgroundPositions)
                if(pair.Key!=null)pair.Key.localPosition=pair.Value;
            foreach(var pair in photographyBackgroundRotations)
                if(pair.Key!=null)pair.Key.localRotation=pair.Value;
            photographyBackgroundRotations.Clear();
            photographyBackgroundPositions.Clear();PhotographyNativeBackgroundOffset=null;
            photographyBackgroundStateActive=false;
        }
    }
}
