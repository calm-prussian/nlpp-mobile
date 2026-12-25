using System;
using System.IO;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Demo.Bee
{
    internal sealed class TwinArt : IDisposable
    {
        internal readonly TwinStage[] Stages=new TwinStage[5];
        readonly Texture2D[,] textures=new Texture2D[11,67];
        readonly TwinLayout[,] layouts=new TwinLayout[11,30];
        readonly Texture2D[,] maps=new Texture2D[5,3];
        internal Texture2D Disc;
        internal Texture2D RoomBackdrop;
        readonly Texture2D[] miracleTextures=new Texture2D[6];
        readonly TwinLayout[] miracleLayouts=new TwinLayout[2];
        readonly Texture2D[] arcadeGlyphs=new Texture2D[44]; // 0..9, A..Z, . = ! [] - * # % (Package_00096 / Package_00139)
        internal readonly Texture2D[] AttentionTextures=new Texture2D[7]; // Package_00094 AttentionStart (0, 3, 4, 5, 6)
        int budget=5000000;

        static void Release(Texture2D t)
        {
            if(!t) return;
            if(Application.isPlaying) UnityEngine.Object.Destroy(t);
            else UnityEngine.Object.DestroyImmediate(t);
        }

        public void Dispose()
        {
            foreach(var t in textures) if(t) Release(t);
            foreach(var t in maps) if(t) Release(t);
            foreach(var t in miracleTextures) if(t) Release(t);
            foreach(var t in arcadeGlyphs) if(t) Release(t);
            foreach(var t in AttentionTextures) if(t) Release(t);
            if(RoomBackdrop) Release(RoomBackdrop);
            if(Disc) Release(Disc);
        }

        static Texture2D New(int w,int h)=>new Texture2D(w,h,TextureFormat.RGBA32,false)
            {filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
        static int Dimension(byte[] b,int i)=>b[i]*256+b[i+1];

        Texture2D Png(byte[] b,int maxDim=512)
        {
            if(b==null || b.Length<33 || b[0]!=137 || b[1]!=80 || b[2]!=78 || b[3]!=71 ||
               b[16]!=0 || b[17]!=0 || b[20]!=0 || b[21]!=0) throw new InvalidDataException("Invalid PNG");
            int w=Dimension(b,18),h=Dimension(b,22);
            if(w<1 || h<1 || w>maxDim || h>maxDim || (budget-=w*h)<0) throw new InvalidDataException("Texture dimensions");
            var t=New(2,2);
            try
            {
                if(!t.LoadImage(b) || t.width!=w || t.height!=h) throw new InvalidDataException("Invalid texture");
                return t;
            }
            catch { Release(t); throw; }
        }

        internal bool TryLoadFromMountedRom()
        {
            var romRoot=LovePlusResources.ActiveRomDirectoryPath;
            if(string.IsNullOrEmpty(romRoot)) return false;
            var uiRoot=Path.Combine(romRoot,"ui/minigames");
            if(!File.Exists(Path.Combine(uiRoot,"Package_00132/EventTable_Stage1.twbdat")) ||
               !File.Exists(Path.Combine(uiRoot,"Package_00135/Map01.png")))
                return false;

            LoadCore(
                readLoadedTexture: (group, index) =>
                {
                    if(group==135) return Png(File.ReadAllBytes(Path.Combine(uiRoot,$"Package_00135/Map0{index+1}.png")));
                    var bytes=LovePlusInventoryPanelUi.ReadPicture(romRoot,$"Package_{group:D5}/{index:D3}.l2mgtex.png");
                    if(bytes==null) throw new FileNotFoundException($"Missing Package_{group:D5}/{index:D3}");
                    return Png(bytes);
                },
                readBinary: rel =>
                {
                    var slash=rel.IndexOf('/');
                    var grp=int.Parse(rel.Substring(0,slash));
                    var name=rel.Substring(slash+1);
                    return File.ReadAllBytes(Path.Combine(uiRoot,$"Package_{grp:D5}/{name}"));
                });
            LoadCompanionSharedAssets();
            return true;
        }

        internal void Load(string file)
        {
            using(var pack=new LovePlusResources.TwinResourcePack(file))
            {
                LoadCore(
                    readLoadedTexture: (group, index) =>
                        Png(pack.Read(group==135 ? $"135/Map0{index+1}.png" : $"{group}/{index:D3}.png")),
                    readBinary: pack.Read);
            }
            LoadCompanionSharedAssets();
        }

        void LoadCore(Func<int,int,Texture2D> readLoadedTexture, Func<string,byte[]> readBinary)
        {
            string[] names={"Cabinet","EnemyStage1","EnemyStage2","EnemyStage3","EnemyStage4","EnemyStage5",
                null,"GameMain","InstCard",null,"Title"};
            int[] counts={11,14,24,24,17,26,0,67,1,0,2};
            int[] clips={1,7,8,8,8,12,0,30,1,0,1};
            for(int g=0;g<names.Length;g++)
            {
                if(names[g]==null) continue;
                int groupId=126+g;
                for(int i=0;i<counts[g];i++)
                {
                    textures[g,i]=readLoadedTexture(groupId,i);
                    if(groupId==134 && i==0)
                        Experiments.PrismMobileArt.StripInstCardOuterBlue(textures[g,i],markNonReadable:true);
                }
                var bytes=readBinary($"{groupId}/{names[g]}.l2rg");
                for(int i=0;i<clips[g];i++)
                {
                    if(g==7 && (i==4 || i==5 || i==8)) continue; // atlas subrects
                    var l=TwinLayout.Parse(bytes,i);
                    if(l.Nodes.Length>16 || Array.Exists(l.Textures,x=>x>=counts[g])) throw new InvalidDataException("Layout");
                    layouts[g,i]=l;
                }
            }
            textures[9,0]=readLoadedTexture(135,0);
            textures[9,1]=readLoadedTexture(135,1);
            for(int i=0;i<5;i++)
            {
                var stage=Stages[i]=new TwinStage(i+1,readBinary);
                for(int bottom=0;bottom<stage.Height;bottom+=2048)
                    maps[i,bottom/2048]=BuildMap(stage,textures[9,i==2?1:0],bottom);
            }
            LoadDisc();
        }

        internal void LoadCompanionSharedAssets()
        {
            var romRoot=LovePlusResources.ActiveRomDirectoryPath;
            if(string.IsNullOrEmpty(romRoot)) return;
            try
            {
                if(!RoomBackdrop)
                {
                    var roomBytes=LovePlusInventoryPanelUi.ReadPicture(romRoot,"Package_00095/000.l2mgtex.png");
                    if(roomBytes!=null) RoomBackdrop=Png(roomBytes);
                }
            }
            catch { /* optional backdrop */ }

            try
            {
                var miraclePath=Path.Combine(romRoot,"ui/minigames/Package_00097/Miracle.l2rg");
                if(File.Exists(miraclePath))
                {
                    var bytes=File.ReadAllBytes(miraclePath);
                    for(int i=0;i<6;i++)
                    {
                        if(!miracleTextures[i])
                        {
                            var mb=LovePlusInventoryPanelUi.ReadPicture(romRoot,$"Package_00097/{i:D3}.l2mgtex.png");
                            if(mb!=null) miracleTextures[i]=Png(mb);
                        }
                    }
                    miracleLayouts[0]=TwinLayout.Parse(bytes,0);
                    miracleLayouts[1]=TwinLayout.Parse(bytes,1);
                }
            }
            catch { /* optional miracle layout */ }

            try
            {
                for(int i=0;i<44;i++)
                {
                    if(arcadeGlyphs[i]) continue;
                    var gb=LovePlusInventoryPanelUi.ReadPicture(romRoot,$"Package_00096/{i:D3}.l2mgtex.png")
                        ?? LovePlusInventoryPanelUi.ReadPicture(romRoot,$"Package_00139/{(i+6):D3}.l2mgtex.png");
                    if(gb!=null) arcadeGlyphs[i]=Png(gb);
                }
            }
            catch { /* optional shared 8x8 arcade font */ }

            try
            {
                foreach(int id in new[]{0,3,4,5,6})
                {
                    if(AttentionTextures[id]) continue;
                    var ab=LovePlusInventoryPanelUi.ReadPicture(romRoot,$"Package_00094/{id:D3}.l2mgtex.png");
                    if(ab!=null)
                    {
                        var tex=Png(ab,512);
                        tex.filterMode=FilterMode.Bilinear;
                        if(id==0) tex.wrapMode=TextureWrapMode.Repeat;
                        AttentionTextures[id]=tex;
                    }
                }
            }
            catch { /* optional Package_00094 AttentionStart */ }
        }

        internal bool HasAttentionStart => AttentionTextures[0]!=null && AttentionTextures[4]!=null && AttentionTextures[6]!=null;
        internal bool HasArcadeFont => arcadeGlyphs[0]!=null && arcadeGlyphs[10]!=null;

        internal Texture2D ResolveArcadeGlyph(char c)
        {
            if(c>='0' && c<='9') return arcadeGlyphs[c-'0'];
            if(c>='A' && c<='Z') return arcadeGlyphs[10+(c-'A')];
            if(c>='a' && c<='z') return arcadeGlyphs[10+(c-'a')];
            int pIdx=c=='.'?0:c=='='?1:c=='!'?2:c=='-'?4:c=='*'?5:c=='#'?6:c=='%'?7:-1;
            return pIdx>=0 ? arcadeGlyphs[36+pIdx] : null;
        }

        internal void LoadDisc()
        {
            if(Disc) return;
            Disc=New(96,96);
            var pixels=new Color32[96*96];
            for(int k=0;k<pixels.Length;k++)
            {
                float x=k%96-47.5f,y=k/96-47.5f;
                pixels[k]=new Color(1,1,1,Mathf.Clamp01(47.5f-Mathf.Sqrt(x*x+y*y)));
            }
            Disc.SetPixels32(pixels); Disc.filterMode=FilterMode.Bilinear; Disc.Apply(false,true);
        }

        static Texture2D BuildMap(TwinStage s,Texture2D sheet,int bottom)
        {
            if(s.Height>6144 || sheet.width!=256 || sheet.height!=(s.Number==3?64:256))
                throw new InvalidDataException("Unsupported map size");
            var source=sheet.GetPixels32();
            int height=Math.Min(2048,s.Height-bottom);
            var data=new Color32[240*height];
            for(int y=0;y<height;y++)
            {
                int row=s.Rows[(s.Height/16-1-(bottom+y)/16)*2]*15;
                for(int x=0;x<15;x++)
                {
                    int tile=s.Patterns[row+x];
                    int src=(sheet.height-16-(tile/16)*16+y%16)*256+(tile%16)*16;
                    Array.Copy(source,src,data,y*240+x*16,16);
                }
            }
            var result=New(240,height);
            result.SetPixels32(data); result.Apply(false,true);
            return result;
        }

        internal void Map(TwinStage stage,int tick)
        {
            int bottom=Math.Min(tick/2,stage.Height-240);
            int remaining=240;
            while(remaining>0)
            {
                var tex=maps[stage.Number-1,bottom/2048];
                int offset=bottom%2048;
                int count=Math.Min(remaining,tex.height-offset);
                GUI.DrawTextureWithTexCoords(new Rect(0,remaining-count,240,count),tex,
                    new Rect(0,(float)offset/tex.height,1,(float)count/tex.height));
                remaining-=count; bottom+=count;
            }
        }

        internal Texture2D Get(int group,int index)=>textures[group-126,index];

        internal void Sprite(int id,float x,float y,int time=0,int clip=0,int group=133,float scale=1,bool forceLoop=false)
        {
            var layout=layouts[group-126,id];
            if(layout==null) return;
            if(forceLoop && clip>=0 && clip<layout.Starts.Length && !layout.Loops[clip])
            {
                int span=layout.Ends[clip]-layout.Starts[clip];
                if(span>0) time=((time%span)+span)%span;
            }
            layout.Draw(clip,time,x,y,scale,texIdx=>Get(group,texIdx));
        }

        internal bool DrawMiracle(int layoutIndex,int clip,float time,float x,float y,float scale=1f)
        {
            if(layoutIndex<0 || layoutIndex>=miracleLayouts.Length || miracleLayouts[layoutIndex]==null) return false;
            return miracleLayouts[layoutIndex].Draw(clip,time,x,y,scale,idx=>idx>=0 && idx<miracleTextures.Length?miracleTextures[idx]:null);
        }
    }
}
