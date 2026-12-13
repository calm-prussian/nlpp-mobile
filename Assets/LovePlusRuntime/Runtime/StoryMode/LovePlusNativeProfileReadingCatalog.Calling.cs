using System;
using System.Collections.Generic;
using System.Linq;
namespace LovePlus.Scenario
{
    internal sealed partial class LovePlusNativeProfileReadingCatalog
    {
        //247e04(mode1) ->248f44 includes suffix alternatives and the original
        //per-character nickname dictionary. It is distinct from profile Find.
        public int[] FindCalling(string query,int girl)
        {
            if(string.IsNullOrEmpty(query))return Array.Empty<int>();
            if(girl<0||girl>2)throw new ArgumentOutOfRangeException(nameof(girl));
            var elements=TextElements(query);if(!elements.Any(x=>Category(x)>=0))return Array.Empty<int>();
            Func<string,int?> code=value=>codeByReading.TryGetValue(value,out var c)&&!(girl==1&&ProfileExcludedCodes.Contains(c))?(int?)c:null;
            var result=new List<int>();var exact=-1;var category=Category(elements[0]);
            if(category>=0)
                foreach(var baseId in new[]{0x7100,0x712e,0x715c})
                    if(ResolveTable(baseId+category).Contains(query,StringComparer.Ordinal))
                    {var c=code(query);if(c.HasValue){var suffix=Suffix(c.Value);if(suffix>=0){result.Add(suffix);exact=0;}break;}}
            var broad=new List<int>();var seen=new HashSet<long>();
            Action<int,bool> append=(value,extra)=>{if(broad.Count<64&&seen.Add(value+(extra?65536L:0L)))broad.Add(value);};
            for(var position=0;position<elements.Length&&broad.Count<64;position++)
            {
                category=Category(elements[position]);
                if(category>=0)
                {
                    var values=ResolveTable(0x715c+category);
                    if(position+1<elements.Length)
                    {
                        var pair=elements[position]+elements[position+1];var found=values.FirstOrDefault(x=>x.StartsWith(pair,StringComparison.Ordinal));
                        if(found!=null&&code(found).HasValue)append(code(found).Value,false);
                    }
                    if(values.Length>0&&code(values[0]).HasValue)append(code(values[0]).Value,false);
                    if(category==9&&values.Length>1&&values[1].StartsWith(elements[position],StringComparison.Ordinal)&&code(values[1]).HasValue)append(code(values[1]).Value,false);
                }
                if(girl!=1)
                    foreach(var extra in LovePlusCallingNameTables.ExtraCodes)
                        if(readings[extra].StartsWith(elements[position],StringComparison.Ordinal)){append(extra,true);break;}
                //The native 0x287 branch only inserts on a failed resource
                //read; the shipped0x7200/0x287 entry exists and is skipped.
                for(var extra=0x556;extra<0x59e;extra++)
                    if(readings[extra].StartsWith(elements[position],StringComparison.Ordinal))append(extra,true);
            }
            foreach(var item in broad.Take(64))
            {
                if(result.Count>=64)break;
                if(girl==1&&ProfileExcludedCodes.Contains(item))continue;
                result.Add(item);var suffix=Suffix(item);if(suffix>=0&&result.Count<64)result.Add(suffix);
            }
            if(exact>=0&&result.Count>exact+1){var v=result[exact];result[exact]=result[exact+1];result[exact+1]=v;}
            return result.ToArray();
        }
        private static int Suffix(int code)
        {
            if(code>=0x13c8&&code<0x1406)return code+0x3e;
            if(code>=0x130c&&code<0x136a)return code+0x5e;
            if(code>=0x1d&&code<0xc6d)
                for(var i=0;i<LovePlusCallingNameTables.SuffixPairs.Length;i+=2)
                    if(LovePlusCallingNameTables.SuffixPairs[i]==code)return LovePlusCallingNameTables.SuffixPairs[i+1];
            return -1;
        }
    }
}
