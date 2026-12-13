using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Models;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeManmSmokeTest
    {
        private sealed class Sample
        {
            public float frame,delta;
            public Dictionary<int,int[]> colors;
        }
        private sealed class Fixture
        {
            public string model;
            public int slot;
            public Sample[] samples;
        }
        public static void RunFromCommandLine()
        {
            var fixtures=JsonConvert.DeserializeObject<Fixture[]>(File.ReadAllText("build/native-manm/fixtures.json"));
            var count=0;
            foreach (var fixture in fixtures)
            {
                var root=new GameObject("Native MANM oracle");
                var material=new Material(Shader.Find("LovePlus/Character Unlit Eye"));
                try
                {
                    LovePlusNativeMaterialState.ConfigureComplexProgram(material,fixture.model,fixture.slot);
                    LovePlusNativeHeadManm.Bind(root,material,fixture.model,fixture.slot);
                    var player=root.GetComponent<LovePlusNativeHeadManm>();
                    if (player == null || player.BindingCount != 1) throw new InvalidOperationException("Original MANM target did not bind.");
                    foreach (var sample in fixture.samples)
                    {
                        player.StepFrames(sample.delta);
                        var colors=material.GetVectorArray("_NativeTevConstants");
                        for (var index=0;index<6;index++)
                            for (var channel=0;channel<4;channel++)
                                if (Mathf.RoundToInt(colors[index][channel]*255)!=sample.colors[index+6][channel])
                                    throw new InvalidOperationException($"Native MANM mismatch {fixture.model} frame={sample.frame}, constant={index}, channel={channel}: {colors[index][channel]*255} != {sample.colors[index+6][channel]}");
                        count++;
                    }
                    player.SetFace(0);
                    if (player.PlaybackEnabled) throw new InvalidOperationException("Native neutral face enabled MANM.");
                    var before=material.GetVectorArray("_NativeTevConstants");
                    player.StepSeconds(1);
                    var after=material.GetVectorArray("_NativeTevConstants");
                    for (var index=0;index<6;index++)
                        if (before[index]!=after[index]) throw new InvalidOperationException("Disabled MANM advanced.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root);
                    UnityEngine.Object.DestroyImmediate(material);
                }
            }
            Debug.Log("LOVEPLUS_NATIVE_MANM_OK:"+count);
        }
    }
}
