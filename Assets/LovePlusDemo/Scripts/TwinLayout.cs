using System;
using LovePlus.Demo.Experiments;
using UnityEngine;

namespace LovePlus.Demo.Bee
{
    /// <summary>Shared wrapper over PrismLayout so TwinBee, Kung-Fu, and Miracle overlays share one L2RG decoder.</summary>
    internal sealed class TwinLayout
    {
        readonly PrismLayout inner;
        TwinLayout(PrismLayout layout) => inner = layout;
        internal PrismLayout.Node[] Nodes => inner.Nodes;
        internal int[] Order => inner.Order;
        internal int[] Textures => inner.Textures;
        internal int[] Starts => inner.Starts;
        internal int[] Ends => inner.Ends;
        internal bool[] Loops => inner.Loops;
        internal static TwinLayout Parse(byte[] file, int index) => new TwinLayout(PrismLayout.Parse(file, index));
        internal void Sample(int clip, float elapsed) => inner.Sample(clip, elapsed);
        internal bool Draw(int clip, float elapsed, float x, float y, float scale, Func<int, Texture2D> resolveTexture) =>
            inner.Draw(clip, elapsed, x, y, scale, resolveTexture);
    }
}
