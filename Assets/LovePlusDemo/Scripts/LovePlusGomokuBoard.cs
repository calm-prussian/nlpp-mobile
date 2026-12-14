using System;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    // A single texture for the grid, stones and selection. Only redraw on input.
    public sealed class LovePlusGomokuBoard : MonoBehaviour, IPointerClickHandler
    {
        const int Step=40, Width=Step*15;
        private Texture2D texture;
        private readonly Color32[] pixels = new Color32[Width*Width];
        internal Action<int> Selected;

        public void OnPointerClick(PointerEventData e)
        {
            var rect=(RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect,e.position,e.pressEventCamera,out var p)) return;
            var uv=Rect.PointToNormalized(rect.rect,p);
            int x=Mathf.FloorToInt(uv.x*15), y=Mathf.FloorToInt(uv.y*15);
            if ((uint)x<15 && (uint)y<15) Selected?.Invoke(x+15*y);
        }

        private void Disc(int i,int radius,Color32 color)
        {
            int cx=Step/2+i%15*Step, cy=Step/2+i/15*Step;
            for (int y=-radius;y<=radius;y++)
                for (int x=-radius;x<=radius;x++)
                    if (x*x+y*y<=radius*radius) pixels[(cy+y)*Width+cx+x]=color;
        }

        internal void Draw(LovePlusGomoku game,int cursor)
        {
            if (!texture)
            {
                texture=new Texture2D(Width,Width,TextureFormat.RGBA32,false);
                texture.wrapMode=TextureWrapMode.Clamp;
                GetComponent<RawImage>().texture=texture;
            }
            Color32 ink=new Color32(73,54,43,255), accent=new Color32(212,65,69,255);
            for (int y=0;y<Width;y++)
                for (int x=0;x<Width;x++)
                {
                    bool line=x>=19 && x<=580 && y>=19 && y<=580 &&
                        (x%Step==19 || x%Step==20 || y%Step==19 || y%Step==20);
                    pixels[y*Width+x]=line?ink:new Color32(241,202,145,255);
                }
            for (int i=0;i<225;i++)
            {
                if ((i%15==3 || i%15==11) && (i/15==3 || i/15==11) || i==112) Disc(i,5,ink);
                if (game[i]==0) continue;
                Disc(i,18,ink);
                Disc(i,16,game[i]==1 ? new Color32(36,43,52,255) : new Color32(255,253,246,255));
                if (i==game.Last) Disc(i,5,accent);
            }
            if (cursor>=0) { Disc(cursor,17,accent); Disc(cursor,13,new Color32(52,61,72,255)); }
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }

        private void OnDestroy()
        {
            if (!texture) return;
            if (Application.isPlaying) Destroy(texture); else DestroyImmediate(texture);
        }
    }
}
