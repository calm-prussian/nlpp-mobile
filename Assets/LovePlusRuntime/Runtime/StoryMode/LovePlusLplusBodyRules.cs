using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    public readonly struct LovePlusLplusBodyDescriptor
    {
        public readonly short Body;
        public readonly byte Variant;
        public LovePlusLplusBodyDescriptor(short body,byte variant) { Body=body;Variant=variant; }
    }

    /// <summary>Retail418024 outer-style normalization and the independent
    /// 1f4788 body gate. Metadata uses original FSP row order, without model IO.</summary>
    public static class LovePlusLplusBodyRules
    {
        private sealed class Row
        {
            internal short Body;
            internal byte Type,Variant,Family,Style;
        }
        private sealed class Cache
        {
            internal readonly Row[][] Girls=new Row[3][];
            internal Cache(LovePlusFashionDocument document)
            {
                if(document.schema!=LovePlusFashionDocument.Schema || document.characters==null)
                    throw new NotSupportedException("Original complete cloth metadata is unavailable.");
                for(uint girl=0;girl<3;girl++)
                {
                    var axis=LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl);
                    var character=document.characters.SingleOrDefault(value=>value.character_axis==axis);
                    if(character?.records==null)throw new NotSupportedException("Original girl cloth rows are unavailable.");
                    Girls[girl]=character.records.Where(value=>value.family=="cloth").Select(value=>
                    {
                        var hex=value.raw_hex;
                        if(hex==null || hex.Length<24 || hex.Length%2!=0)throw new FormatException("Original cloth record is incomplete.");
                        var raw=new byte[hex.Length/2];for(var i=0;i<raw.Length;i++)raw[i]=Convert.ToByte(hex.Substring(i*2,2),16);
                        if(BitConverter.ToInt16(raw,0)!=value.selector || raw[6]!=value.variant)
                            throw new FormatException("Cloth identity differs from original FSP bytes.");
                        return new Row {Body=BitConverter.ToInt16(raw,0),Type=raw[4],Variant=raw[6],Family=raw[8],Style=raw[9]};
                    }).ToArray();
                    if(Girls[girl].Length==0)throw new NotSupportedException("Original girl cloth rows are missing.");
                }
            }
        }
        private static readonly ConditionalWeakTable<LovePlusFashionDocument,Cache> Caches=new();

        public static short ResolveOuterBody(LovePlusFashionDocument document,short body,byte variant,uint originalGirl)
        {
            //418818 accepts-1 as an all-girls scan, but4186c0 rejects that
            //unsigned girl in the replacement scan. All invalid axes preserve
            //the original body, regardless of whether a source row was found.
            if(originalGirl>=3)return body;
            if(document==null)throw new NotSupportedException("Original cloth metadata is unavailable.");
            var rows=Caches.GetValue(document,value=>new Cache(value)).Girls[originalGirl];
            var variants=rows.Where(row=>row.Body==body).ToArray();
            if(variants.Length>10)throw new NotSupportedException("Original418024 fixed ten-row buffer domain is exceeded.");
            var selected=variants.FirstOrDefault(row=>row.Variant==variant);
            //418818 leaves normalized bytes8/9 at their constructor zeros for
            //type2. A missing variant also leaves the original body unchanged.
            if(selected==null || selected.Type==2 || selected.Family==0 || selected.Style==0)return body;
            var replacement=rows.FirstOrDefault(row=>row.Family==selected.Family && row.Style==0);
            return replacement?.Body ?? body;
        }

        public static bool ShouldKeepAlternateOutfit(short body) =>
            LovePlusRenewalVoiceConditions.IsSwimsuitBody(body) || body==0x6b || body==0xbc || body==0x111 ||
            body==0x18a || body==0x19a || body==0x1a9;
    }
}
