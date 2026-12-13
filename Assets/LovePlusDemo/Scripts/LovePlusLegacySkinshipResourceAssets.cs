using System;
using System.Collections.Generic;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
namespace LovePlus.Demo
{
    public sealed class LovePlusLegacySkinshipResourceAssets : LovePlusLegacySkinshipResources.IHost
    {
        private readonly Dictionary<uint,byte[]> leases=new Dictionary<uint,byte[]>();
        public void Request(uint resource,Action<byte[]> completed)
        {
            var group=resource&0xffff0000u;var id=resource&0xffff;
            string name;
            if(group==0x0fee0000&&id==1)name="atsj_judge";
            else if(group==0x0ff00000&&id>=1&&id<=4)name="atsm_motion_"+(id-1);
            else if(group==0x0fef0000&&id>=1&&id<=3)name="atsr_"+new[]{"tkn","kby","ang"}[id-1];
            else throw new ArgumentOutOfRangeException(nameof(resource));
            var raw=LovePlusResources.LoadBytes("LovePlusDemo/UI/LegacySkinship/"+name)??
                throw new InvalidOperationException("Original legacy skinship bank is missing: "+name);
            leases[resource]=raw;completed(raw);
        }
        public void Release(uint resource)=>leases.Remove(resource);
    }
}
