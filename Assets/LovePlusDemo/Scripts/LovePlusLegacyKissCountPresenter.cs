using System;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;
namespace LovePlus.Demo
{
    /// <summary>Original TaskBB artwork and point animation. The single-screen
    /// port fits its original 400x240 top-left overlay to the portrait canvas.</summary>
    public sealed class LovePlusLegacyKissCountPresenter : MonoBehaviour
    {
        private LovePlusLegacyKissCountWindow state;
        private Func<int> readPoints;
        private Func<bool> paused;
        private CanvasGroup opacity;
        private RawImage[] widgets;
        private Texture2D[] textures;
        private RectTransform root;
        private ushort observed;
        public LovePlusLegacyKissCountWindow State => state;
        public bool UsesFirstOriginalScreen { get; private set; }
        public void Initialize(Canvas canvas, bool firstScreen, Func<int> points, Func<bool> isPaused)
        {
            if (state != null) throw new InvalidOperationException("Count-window task already initialized.");
            if (canvas == null) throw new ArgumentNullException(nameof(canvas));
            readPoints = points ?? throw new ArgumentNullException(nameof(points)); paused = isPaused;
            UsesFirstOriginalScreen = firstScreen;
            textures = new Texture2D[7];
            for (var i=0;i<7;i++) textures[i] = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/LegacyKissCount/"+Names[i]) ??
                throw new InvalidOperationException("Original TaskBB texture missing: "+Names[i]);
            root = (RectTransform)transform; root.SetParent(canvas.transform,false);
            root.anchorMin = root.anchorMax = new Vector2(0,1); root.pivot = new Vector2(0,1);
            root.anchoredPosition = new Vector2(0,-60); root.sizeDelta = new Vector2(100,50);
            opacity = gameObject.AddComponent<CanvasGroup>(); opacity.blocksRaycasts=false; opacity.interactable=false;
            widgets = new RawImage[10];
            for(var i=0;i<10;i++)
            {
                var item = new GameObject("Original count layer "+i,typeof(RectTransform),typeof(LovePlusHighDefinitionUiRawImage)); item.transform.SetParent(root,false);
                var image=item.GetComponent<RawImage>(); image.texture=textures[TextureIndex[i]];image.raycastTarget=false;widgets[i]=image;
                image.uvRect = LovePlusNativeSpriteUv.For(0x10320001u + (uint)TextureIndex[i], textures[TextureIndex[i]]);
                var rect=(RectTransform)item.transform;rect.anchorMin=rect.anchorMax=new Vector2(0,1);rect.pivot=new Vector2(0,1);
                rect.anchoredPosition=new Vector2(X[i],Y[i]);rect.sizeDelta=new Vector2(Widths[i],Heights[i]);
            }
            //Original negative-z hierarchy: base behind fill/end, not last-created overlay.
            widgets[8].transform.SetAsFirstSibling();
            state=new LovePlusLegacyKissCountWindow();state.BeginLoad();state.CompleteLoad();Render();
        }
        internal void Reveal() => state?.Reveal();

        private void Update()
        {
            if(state==null || paused?.Invoke()==true)return;
            var next=unchecked((ushort)readPoints());
            if(next!=observed){observed=next;state.SetTarget(next);}
            if(Input.GetMouseButton(0)||Input.touchCount>0)state.Reveal();
            state.Tick(Time.unscaledDeltaTime*1000);Render();
        }
        private void Render()
        {
            opacity.alpha=state.Alpha;
            var canvas=root.parent as RectTransform;
            var scale=canvas!=null?canvas.rect.width/400f:1f;root.localScale=new Vector3(scale,scale,1);
            var end=(RectTransform)widgets[1].transform;end.anchoredPosition=new Vector2(state.EndX+3,Y[1]);
            var fill=(RectTransform)widgets[2].transform;fill.sizeDelta=new Vector2(state.GaugeWidth,8);
            for(var i=0;i<5;i++)
            {
                widgets[i+3].texture=textures[state.Hearts[i]?6:5];
                var heart = (RectTransform)widgets[i+3].transform;
                heart.localScale = new Vector3(state.HeartScales[i],1,1);
                // 246c98 shifts by half the lost width: a flip stays centered.
                heart.anchoredPosition = new Vector2(X[i+3] + Widths[i+3] * (1-state.HeartScales[i]) * .5f, Y[i+3]);
            }
        }
        //7e1904 children and7e18bc orientation1 parent offsets, translated by
        //(200,-108) only to the port's top-left overlay origin. Outer scale adapts portrait.
        private static readonly string[] Names={"GaugeBaseEmpty","GaugePartsBeginning","GaugePartsEnd","GaugePartsJoint","HeadTxt","HeartOff","HeartOn"};
        private static readonly int[] TextureIndex={1,2,3,5,5,5,5,5,0,4};
        private static readonly float[] X={3,4,6,5,22,39,56,73,3,0};
        private static readonly float[] Y={0,0,0,-9,-9,-9,-9,-9,0,12};
        private static readonly float[] Widths={6,6,2,16,16,16,16,16,90,64};
        private static readonly float[] Heights={8,8,8,16,16,16,16,16,8,16};
    }
}
