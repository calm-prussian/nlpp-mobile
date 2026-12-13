using System;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Demo
{
    public static class LovePlusLplusStatusArt
    {
        public const string ResourceRoot = "LovePlusDemo/UI/LplusStatus/";
        public static Texture2D Load(string id) => LovePlusResources.Load<Texture2D>(ResourceRoot + id) ??
            throw new InvalidOperationException("Missing approved L+ status icon: " + id);
    }
}
