using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using UnityEngine;

namespace LovePlus.Models
{
    /// <summary>
    /// P/Invoke bridge to the C++17 runtime/native animation evaluator (loveplus_anim).
    /// Automatically probes native library availability once and transparently falls back
    /// to the bit-equivalent managed C# evaluator when the native plugin is absent.
    /// </summary>
    public static class LovePlusNativeAnimationBridge
    {
        public const uint ExpectedAbiVersion = 1u;

#if UNITY_IOS && !UNITY_EDITOR
        private const string PluginName = "__Internal";
#else
        private const string PluginName = "loveplus_anim";
#endif

        [StructLayout(LayoutKind.Sequential)]
        public struct NativeBoundTrack
        {
            public int TrackIndex;
            public float BaseTx;
            public float BaseTy;
            public float BaseTz;
            public float BaseRx;
            public float BaseRy;
            public float BaseRz;
            public float BaseSx;
            public float BaseSy;
            public float BaseSz;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct NativeUnityPose
        {
            public float Px;
            public float Py;
            public float Pz;
            public float Qx;
            public float Qy;
            public float Qz;
            public float Qw;
            public float Sx;
            public float Sy;
            public float Sz;

            public Vector3 Position => new Vector3(Px, Py, Pz);
            public Quaternion Rotation => new Quaternion(Qx, Qy, Qz, Qw);
            public Vector3 Scale => new Vector3(Sx, Sy, Sz);
        }

        public sealed class NativeMotHandle : SafeHandleZeroOrMinusOneIsInvalid
        {
            public uint DurationFrames { get; }
            public uint TrackCount { get; }

            internal NativeMotHandle(IntPtr ptr, uint durationFrames, uint trackCount) : base(ownsHandle: true)
            {
                SetHandle(ptr);
                DurationFrames = durationFrames;
                TrackCount = trackCount;
            }

            protected override bool ReleaseHandle()
            {
                try
                {
                    loveplus_anim_mot_destroy(handle);
                }
                catch
                {
                    // Never throw from finalizer thread.
                }
                return true;
            }
        }

        public sealed class NativeManmHandle : SafeHandleZeroOrMinusOneIsInvalid
        {
            public uint DurationFrames { get; }
            public uint FlatTrackCount { get; }

            internal NativeManmHandle(IntPtr ptr, uint durationFrames, uint flatTrackCount) : base(ownsHandle: true)
            {
                SetHandle(ptr);
                DurationFrames = durationFrames;
                FlatTrackCount = flatTrackCount;
            }

            protected override bool ReleaseHandle()
            {
                try
                {
                    loveplus_anim_manm_destroy(handle);
                }
                catch
                {
                    // Never throw from finalizer thread.
                }
                return true;
            }
        }

        private static int availabilityState; // 0 = unprobed, 1 = available, -1 = unavailable

        /// <summary>
        /// Forces LovePlusAnimationRuntimePlayer and LovePlusManmClip to execute the managed C# path
        /// even when libloveplus_anim is loaded, allowing equivalence verification in smoke tests.
        /// </summary>
        public static bool ForceManagedFallbackForTesting { get; set; }

        public static bool IsNativeBinaryLoaded
        {
            get
            {
                if (availabilityState == 0)
                {
                    try
                    {
                        availabilityState = loveplus_anim_abi_version() == ExpectedAbiVersion ? 1 : -1;
                    }
                    catch (DllNotFoundException)
                    {
                        availabilityState = -1;
                    }
                    catch (EntryPointNotFoundException)
                    {
                        availabilityState = -1;
                    }
                    catch (BadImageFormatException)
                    {
                        availabilityState = -1;
                    }
                }
                return availabilityState == 1;
            }
        }

        public static bool IsActive => !ForceManagedFallbackForTesting && IsNativeBinaryLoaded;

        public static NativeMotHandle TryParseMot(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || !IsNativeBinaryLoaded)
                return null;
            var ptr = loveplus_anim_mot_parse(bytes, (UIntPtr)bytes.Length, out var duration, out var trackCount);
            return ptr == IntPtr.Zero ? null : new NativeMotHandle(ptr, duration, trackCount);
        }

        public static int FindTrackIndex(NativeMotHandle handle, int globalBoneId)
        {
            if (handle == null || handle.IsInvalid || handle.IsClosed)
                return -1;
            var added = false;
            try
            {
                handle.DangerousAddRef(ref added);
                return loveplus_anim_mot_find_track(handle.DangerousGetHandle(), unchecked((uint)globalBoneId));
            }
            finally
            {
                if (added) handle.DangerousRelease();
            }
        }

        public static bool TrySampleMotBatch(
            NativeMotHandle handle,
            float frame,
            NativeBoundTrack[] bindings,
            int count,
            NativeUnityPose[] poses)
        {
            if (!IsActive || handle == null || handle.IsInvalid || handle.IsClosed)
                return false;
            if (count <= 0)
                return true;
            if (bindings == null || poses == null || bindings.Length < count || poses.Length < count)
                return false;

            var added = false;
            try
            {
                handle.DangerousAddRef(ref added);
                return loveplus_anim_mot_sample_unity_batch(
                    handle.DangerousGetHandle(),
                    frame,
                    bindings,
                    (uint)count,
                    poses) == 0;
            }
            finally
            {
                if (added) handle.DangerousRelease();
            }
        }

        public static NativeManmHandle TryParseManm(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || !IsNativeBinaryLoaded)
                return null;
            var ptr = loveplus_anim_manm_parse(bytes, (UIntPtr)bytes.Length, out var duration, out var flatCount);
            return ptr == IntPtr.Zero ? null : new NativeManmHandle(ptr, duration, flatCount);
        }

        public static bool TryEvaluateManmFlat(NativeManmHandle handle, float frame, float[] outValues, int count)
        {
            if (!IsActive || handle == null || handle.IsInvalid || handle.IsClosed)
                return false;
            if (count <= 0)
                return true;
            if (outValues == null || outValues.Length < count)
                return false;

            var added = false;
            try
            {
                handle.DangerousAddRef(ref added);
                return loveplus_anim_manm_evaluate_flat(
                    handle.DangerousGetHandle(),
                    frame,
                    outValues,
                    (uint)count) == 0;
            }
            finally
            {
                if (added) handle.DangerousRelease();
            }
        }

        [DllImport(PluginName, CallingConvention = CallingConvention.Cdecl)]
        private static extern uint loveplus_anim_abi_version();

        [DllImport(PluginName, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr loveplus_anim_mot_parse(
            [In] byte[] data,
            UIntPtr size,
            out uint outDurationFrames,
            out uint outTrackCount);

        [DllImport(PluginName, CallingConvention = CallingConvention.Cdecl)]
        private static extern void loveplus_anim_mot_destroy(IntPtr handle);

        [DllImport(PluginName, CallingConvention = CallingConvention.Cdecl)]
        private static extern int loveplus_anim_mot_find_track(IntPtr handle, uint globalBoneId);

        [DllImport(PluginName, CallingConvention = CallingConvention.Cdecl)]
        private static extern int loveplus_anim_mot_sample_unity_batch(
            IntPtr handle,
            float frame,
            [In] NativeBoundTrack[] bindings,
            uint bindingCount,
            [Out] NativeUnityPose[] outPoses);

        [DllImport(PluginName, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr loveplus_anim_manm_parse(
            [In] byte[] data,
            UIntPtr size,
            out uint outDurationFrames,
            out uint outFlatTrackCount);

        [DllImport(PluginName, CallingConvention = CallingConvention.Cdecl)]
        private static extern void loveplus_anim_manm_destroy(IntPtr handle);

        [DllImport(PluginName, CallingConvention = CallingConvention.Cdecl)]
        private static extern int loveplus_anim_manm_evaluate_flat(
            IntPtr handle,
            float frame,
            [Out] float[] outValues,
            uint valueCount);
    }
}
