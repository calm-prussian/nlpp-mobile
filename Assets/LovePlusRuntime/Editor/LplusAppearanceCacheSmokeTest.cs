using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusAppearanceCacheSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lplus_appearance_cache_native.json"));
            var checks = 0;
            foreach(var row in proof["mainStateCallers"]["rows"])
            {
                var actual=LovePlusLplusAppearanceCache.ForceMainStatePublication((byte)row["mode"]) || (int)row["candidateReturn"]!=0;
                Need(actual==((int)row["apply"]!=0),"Original mode0/2 forced versus mode3 conditional caller differs.");checks++;
            }
            var empty = new LovePlusCoordinateAppearance();
            foreach (var row in proof["comparator"])
            {
                var raw = empty.ToNativeDescriptor(); raw[(int)row["offset"]] ^= 1;
                Need(LovePlusLplusAppearanceCache.SameIds(empty, Decode(raw)) == (bool)row["equal"], "Original14-ID comparator differs: " + row);
                checks++;
            }
            foreach (var row in proof["controlledCandidate"])
            {
                var cache = new LovePlusLplusAppearanceCache();
                cache.Accept(Decode(Hex((string)row["before"])));
                var candidate = Decode(Hex((string)row["candidate"]));
                Need(cache.Accept(candidate) == ((int)row["returnValue"] != 0), "Original cache publication gate differs: " + row);
                var expected = Decode(Hex((string)row["cache"])).ToNativeDescriptor();
                Need(cache.Capture().ToNativeDescriptor().SequenceEqual(expected), "Original complete cache copy/preservation differs.");
                candidate.Cloth[0] = 12345;
                Need(cache.Capture().ToNativeDescriptor().SequenceEqual(expected), "Candidate arrays alias the private Girl cache.");
                var copy = cache.Capture(); copy.Cloth[0] = 23456;
                Need(cache.Capture().ToNativeDescriptor().SequenceEqual(expected), "Captured arrays alias the private Girl cache.");
                checks += 4;
            }
            return "LOVEPLUS_LPLUS_APPEARANCE_CACHE_PASS checks=" + checks + " original60-byte-comparator/144-cache-frames/private-copies";
        }
        public static LovePlusCoordinateAppearance Decode(byte[] b)
        {
            var d = new LovePlusCoordinateAppearance();
            for (var i=0;i<4;i++) { d.Cloth[i]=BitConverter.ToInt16(b,0xc+i*4);d.Variants[i]=b[0xe+i*4]; }
            for (var i=0;i<3;i++) { d.GeneratedItems[i]=BitConverter.ToInt16(b,0x1c+i*2);d.Color[i]=b[0x34+i]; }
            for (var i=0;i<7;i++) d.Items[i]=BitConverter.ToInt16(b,0x22+i*2);
            d.Hair=BitConverter.ToInt16(b,0x30);d.HairVariant=BitConverter.ToUInt16(b,0x32);
            d.SuntanMode=b[0x37];d.SuntanStrength=b[0x38];d.ColorKind=b[0x39];return d;
        }
        private static byte[] Hex(string s) => Enumerable.Range(0,s.Length/2).Select(i=>Convert.ToByte(s.Substring(i*2,2),16)).ToArray();
        private static void Need(bool value,string message) { if(!value)throw new InvalidOperationException(message); }
    }
}
