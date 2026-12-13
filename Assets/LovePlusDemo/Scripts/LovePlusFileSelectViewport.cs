using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Fit content above screen-anchored footer controls on short displays.</summary>
    public sealed class LovePlusFileSelectViewport : MonoBehaviour
    {
        public RectTransform Content;
        private void OnEnable()=>Canvas.preWillRenderCanvases+=Fit;
        private void OnDisable()=>Canvas.preWillRenderCanvases-=Fit;
        private void LateUpdate()=>Fit();
        private void OnRectTransformDimensionsChange()=>Fit();
        public void Fit()
        {
            if(Content==null)return;
            var viewport=((RectTransform)transform).rect;
            var scale=Mathf.Clamp(Mathf.Min((viewport.height-90)/435f,(viewport.width-16)/220f),.05f,1);
            var low=-viewport.height*.5f+80+189*scale;
            var high=viewport.height*.5f-10-246*scale;
            var y=Mathf.Clamp(0,low,Mathf.Max(low,high));
            Content.localScale=Vector3.one*scale;
            Content.anchoredPosition=new Vector2(0,y);
        }
    }
}
