using System;
using System.Collections.Generic;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Actual resource leases used by578f54/5792f0. Native groups12,
    ///14,13 are particle textures, not sound groups. FF1 contains SSB tables.</summary>
    public sealed class LovePlusRenewalResourceAssets : LovePlusRenewalResourceSession.IHost, IDisposable
    {
        private static readonly string[] Hearts = { "heart_miss02", "heart_soso02", "heart_success02", "heart_waku" };
        private static readonly string[] Bubble = { "soapbubble01" };
        private static readonly string[] Whiteout = { "whiteout01" };
        private const short WhiteoutHandle = 1;
        private static readonly int[] LegacyCountWindowGroups = { 6, 8, 7 };
        private readonly Dictionary<int, Texture2D[]> textures = new Dictionary<int, Texture2D[]>();
        private byte[] ssb;
        private Action releaseWhiteout;
        private bool disposed;
        internal bool LegacyCountWindowGroupsReady
        {
            get
            {
                foreach (var group in LegacyCountWindowGroups)
                    if (!IsEffectGroupLoaded(group)) return false;
                return true;
            }
        }

        internal void LoadLegacyCountWindowGroups()
        {
            foreach (var group in LegacyCountWindowGroups) LoadEffectGroup(group);
        }

        internal void ReleaseLegacyCountWindowGroups()
        {
            foreach (var group in LegacyCountWindowGroups) ReleaseEffectGroup(group);
        }

        public bool IsEffectGroupLoaded(int group)
        {
            if (!textures.TryGetValue(group, out var assets)) return false;
            foreach (var asset in assets) if (asset == null) return false;
            return true;
        }
        public void LoadEffectGroup(int group)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusRenewalResourceAssets));
            var names = group == 12 ? Hearts : group == 14 ? Bubble : group == 13 ? Whiteout :
                group == 6 ? new[]{"hold","Hold_Arrow_Off","Hold_Arrow_On"} :
                group == 7 ? new[]{"efsp_013","efsp_014"} : group == 8 ? new[]{"efsp_010","efsp_011"} :
                throw new ArgumentOutOfRangeException(nameof(group));
            var assets = new Texture2D[names.Length];
            for (var i = 0; i < names.Length; i++)
                assets[i] = LovePlusResources.Load<Texture2D>((group >= 6 && group <= 8 ? "LovePlusDemo/UI/LegacyKissCount/" : "LovePlusDemo/UI/RenewalLegacy/") + names[i]) ??
                    throw new InvalidOperationException("Original Renewal particle texture is missing: " + names[i]);
            textures[group] = assets;
        }
        public void ReleaseEffectGroup(int group) => textures.Remove(group);
        public byte[] LoadSsb(int girl)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusRenewalResourceAssets));
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            var name = girl == 0 ? "kmr_tkn" : girl == 1 ? "kmr_kby" : "kmr_ang";
            ssb = LovePlusResources.LoadBytes("LovePlusDemo/UI/RenewalLegacy/" + name) ??
                throw new InvalidOperationException("Original FF1 resource is missing: " + name);
            return ssb;
        }
        public void RequestSsb(uint resource, Action<byte[]> completed)
        {
            if ((resource & 0xffff0000u) != 0x0ff10000u || (resource & 0xffffu) < 1 || (resource & 0xffffu) > 3)
                throw new ArgumentOutOfRangeException(nameof(resource));
            if (completed == null) throw new ArgumentNullException(nameof(completed));
            completed(LoadSsb((int)(resource & 0xffffu) - 1));
        }
        public void ReleaseSsb(uint resource)
        {
            if ((resource & 0xffff0000u) != 0x0ff10000u) throw new ArgumentOutOfRangeException(nameof(resource));
            ssb = null;
        }
        internal short CreateWhiteout(Func<Texture2D, Action> present)
        {
            if (releaseWhiteout != null || !IsEffectGroupLoaded(13)) return -1;
            releaseWhiteout = present(textures[13][0]);
            return releaseWhiteout == null ? (short)-1 : WhiteoutHandle;
        }
        public void ReleaseEffectHandle(short handle)
        {
            if (handle == -1) return;
            if (handle != WhiteoutHandle) throw new NotSupportedException("Unbound original Renewal particle handle: " + handle);
            var release = releaseWhiteout;
            releaseWhiteout = null;
            release?.Invoke();
        }
        public void Dispose()
        {
            if (disposed) return;
            ReleaseEffectHandle(WhiteoutHandle);
            textures.Clear(); ssb = null; disposed = true;
        }
    }
}
