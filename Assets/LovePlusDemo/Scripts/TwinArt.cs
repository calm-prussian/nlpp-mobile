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
        int budget=2000000;

        static void Release(Texture2D t)
        {
            if(Application.isPlaying) UnityEngine.Object.Destroy(t);
            else UnityEngine.Object.DestroyImmediate(t);
        }
        public void Dispose()
        {
            foreach(var t in textures) if(t) Release(t);
            foreach(var t in maps) if(t) Release(t);
            if(Disc) Release(Disc);
        }

        static Texture2D New(int w,int h)=>new Texture2D(w,h,TextureFormat.RGBA32,false)
            {filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
        static int Dimension(byte[] b,int i)=>b[i]*256+b[i+1];
        Texture2D Png(byte[] b)
        {
            if(b.Length<33 || b[0]!=137 || b[1]!=80 || b[2]!=78 || b[3]!=71 ||
               b[16]!=0 || b[17]!=0 || b[20]!=0 || b[21]!=0) throw new InvalidDataException("Invalid PNG");
            int w=Dimension(b,18),h=Dimension(b,22);
            if(w<1 || h<1 || w>512 || h>512 || (budget-=w*h)<0) throw new InvalidDataException("Texture dimensions");
            var t=New(2,2);
            try
            {
                if(!t.LoadImage(b) || t.width!=w || t.height!=h) throw new InvalidDataException("Invalid texture");
                return t;
            }
            catch { Release(t); throw; }
        }

        internal void Load(string file)
        {
            using(var pack=new LovePlusResources.TwinResourcePack(file))
            {
                string[] names={"Cabinet","EnemyStage1","EnemyStage2","EnemyStage3","EnemyStage4","EnemyStage5",
                    null,"GameMain","InstCard",null,"Title"};
                int[] counts={11,14,24,24,17,26,0,67,1,0,2};
                int[] clips={1,7,8,8,8,12,0,30,1,0,1};
                for(int g=0;g<names.Length;g++)
                {
                    if(names[g]==null) continue;
                    string group=(126+g)+"/";
                    for(int i=0;i<counts[g];i++) textures[g,i]=Png(pack.Read(group+i.ToString("D3")+".png"));
                    var bytes=pack.Read(group+names[g]+".l2rg");
                    for(int i=0;i<clips[g];i++)
                    {
                        if(g==7 && (i==4 || i==5 || i==8)) continue; // atlas subrects
                        var l=TwinLayout.Parse(bytes,i);
                        if(l.Nodes.Length>8 || Array.Exists(l.Textures,x=>x>=counts[g])) throw new InvalidDataException("Layout");
                        layouts[g,i]=l;
                    }
                }
                textures[9,0]=Png(pack.Read("135/Map01.png"));
                textures[9,1]=Png(pack.Read("135/Map02.png"));
                for(int i=0;i<5;i++)
                {
                    var stage=Stages[i]=new TwinStage(i+1,pack.Read);
                    for(int bottom=0;bottom<stage.Height;bottom+=2048)
                        maps[i,bottom/2048]=BuildMap(stage,textures[9,i==2?1:0],bottom);
                }
            }
            LoadDisc();
        }

        internal void LoadDisc()
        {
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
        internal void Sprite(int id,float x,float y,int time=0,int clip=0,int group=133,float scale=1)
        {
            var layout=layouts[group-126,id];
            int c=Mathf.Clamp(clip,0,layout.Ends.Length-1);
            layout.Sample(c,time);
            foreach(int idx in layout.Order)
            {
                var s=layout.Nodes[idx].State;
                int local=(int)s[9];
                if(local<0 || local>=layout.Textures.Length || s[10]<=0) continue;
                float w=s[5]*s[7]*scale,h=s[6]*s[8]*scale;
                var center=new Vector2(x+s[0]*scale,y+s[1]*scale);
                var color=GUI.color;
                GUI.color=color*new Color(1,1,1,Mathf.Clamp01(s[10]));
                var matrix=GUI.matrix;
                if(s[4]!=0) GUIUtility.RotateAroundPivot(s[4]*Mathf.Rad2Deg,center);
                GUI.DrawTexture(new Rect(center.x-w/2,center.y-h/2,w,h),Get(group,layout.Textures[local]));
                if(s[4]!=0) GUI.matrix=matrix;
                GUI.color=color;
            }
        }
    }
}
