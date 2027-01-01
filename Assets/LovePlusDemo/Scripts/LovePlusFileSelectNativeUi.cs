using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.UiAnimation;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>FileSelect's original arrow highlight and mode-circle BCLANs.</summary>
    public sealed class LovePlusFileSelectNativeUi : MonoBehaviour
    {
        private sealed class PartData
        {
            public string name;
            public LovePlusUiLayoutDocument layout;
            public Dictionary<string, LovePlusBclanDocument> acts;
        }
        private sealed class Pack { public PartData[] parts; }
        private static string cachedPackRoot;
        private static int cachedPackGeneration = -1;
        private static Pack cachedPack;
        private Pack pack;
        private int packGeneration = -1;
        private readonly List<LovePlusBclanPanePlayer> arrows = new();
        private readonly Dictionary<string, RectTransform> modePanes = new();
        private LovePlusBclanPanePlayer mode;
        private RectTransform modeRoot;
        private string modeAct;
        private float modeTime, openDelay = -1;
        private bool targetLover, swapPublished;
        private Action swap;
        public bool Busy => openDelay >= 0 || (modeAct != null && mode != null && !mode.Finished);
        public RectTransform ModeRoot => modeRoot;

        internal static void ClearCache()
        {
            cachedPack = null;
            cachedPackRoot = null;
            cachedPackGeneration = -1;
        }

        private PartData Data(string name)
        {
            var root = LovePlusResources.MountedRoot ?? string.Empty;
            var gen = LovePlusResources.MountGeneration;
            if (pack == null || packGeneration != gen || !string.Equals(cachedPackRoot, root, StringComparison.Ordinal))
            {
                if (cachedPack == null || cachedPackGeneration != gen || !string.Equals(cachedPackRoot, root, StringComparison.Ordinal))
                {
                    cachedPack = JsonConvert.DeserializeObject<Pack>(LovePlusResources.Load<TextAsset>(
                        "LovePlusDemo/UI/FileSelectNative/presentation").text);
                    cachedPackRoot = root;
                    cachedPackGeneration = gen;
                }
                pack = cachedPack;
                packGeneration = gen;
            }
            return pack.parts.Single(item => item.name == name);
        }

        private LovePlusBclanPanePlayer CreatePart(string name,Transform parent,Vector2 position,
            Vector2 scale,Dictionary<string,RectTransform> panes)
        {
            var source=Data(name);
            var root=LovePlusOriginalLayoutUi.Rect(name,parent,position,Vector2.zero);
            root.localScale=new Vector3(scale.x,scale.y,1);
            var player=new LovePlusBclanPanePlayer {UseAuthoredPaneChannels=true,UseParentPaneAlpha=true};
            foreach(var pane in source.layout.panes)
            {
                var owner=panes.TryGetValue(pane.parent ?? "",out var found)?found:root;
                var rect=LovePlusOriginalLayoutUi.Rect(pane.name,owner,new Vector2(pane.x,pane.y),new Vector2(pane.width,pane.height));
                rect.anchorMin=rect.anchorMax=owner.pivot;
                rect.pivot=new Vector2(pane.origin_x=="Left"?0:pane.origin_x=="Right"?1:.5f,
                    pane.origin_y=="Up"?1:pane.origin_y=="Down"?0:.5f);
                rect.localScale=new Vector3(pane.scale_x,pane.scale_y,1);
                rect.localEulerAngles=new Vector3(0,0,pane.rotation_z);
                rect.gameObject.SetActive(pane.visible);
                Image image=null;
                if(pane.type=="pic1" && !string.IsNullOrEmpty(pane.default_texture))
                {
                    image=rect.gameObject.AddComponent<LovePlusHighDefinitionUiImage>();
                    image.sprite=LovePlusFileSelectArt.Load(Path.GetFileNameWithoutExtension(pane.default_texture));
                    image.raycastTarget=false;
                }
                player.RegisterAuthoredPane(pane.name,rect,image,pane.alpha/255f,
                    new Color(pane.color_r/255f,pane.color_g/255f,pane.color_b/255f,pane.color_a/255f));
                panes.Add(pane.name,rect);
            }
            return player;
        }

        public void CreateArrow(Transform parent,bool left)
        {
            var player=CreatePart("Pts_Dsel_arrow",parent,Vector2.zero,new Vector2(left?-.6875f:.6875f,.6875f),new());
            player.Play(Data("Pts_Dsel_arrow").acts["00"],true);
            arrows.Add(player);
        }

        public void CreateMode(Transform parent)
        {
            modeRoot=LovePlusOriginalLayoutUi.Rect("Selected Lover Mode Circle",parent,new Vector2(0,-102),Vector2.zero);
            mode=CreatePart("Pts_Dsel_Mode",modeRoot,Vector2.zero,Vector2.one*.68f,modePanes);
            Reset(false,false);
        }

        public void SetLabel(bool retrospect) => mode.SetPaneSprite("Pic_D_Sel_Mtxt",
            LovePlusFileSelectArt.Load(retrospect?"D_Select_mode_Txt02":"D_Select_mode_Txt01"));

        private void Play(string act)
        {
            modeAct=act;modeTime=0;
            mode.Play(Data("Pts_Dsel_Mode").acts[act],true);
        }

        public void Reset(bool lover,bool retrospect)
        {
            swap=null;swapPublished=false;openDelay=-1;targetLover=lover;
            modeRoot.gameObject.SetActive(lover);SetLabel(retrospect);
            Play("01");if(!lover)modeAct=null;
        }

        public void SelectSlot(bool lover)
        {
            swap=null;targetLover=lover;
            if(modeRoot.gameObject.activeSelf) { Play("03");openDelay=0; }
            else if(lover) {openDelay=.32f;modeAct=null;}
        }

        public void SwitchMode(Action publish)
        {
            swap=publish;swapPublished=false;openDelay=-1;Play("04");
        }

        public void Advance(float seconds)
        {
            foreach(var arrow in arrows)arrow.Advance(seconds);
            modeTime+=seconds;
            if(modeAct!=null)mode.Advance(seconds);
            // At original frame20 the circle is invisible; only then swap the
            // face and label. Input remains blocked until frame40 is complete.
            if(modeAct=="04" && !swapPublished && modeTime>=20f/60f)
            {
                swapPublished=true;var callback=swap;swap=null;callback?.Invoke();
            }
            if(openDelay<0)return;
            if(modeAct=="03" && !mode.Finished)return;
            openDelay-=seconds;
            if(openDelay>0)return;
            openDelay=-1;modeRoot.gameObject.SetActive(targetLover);
            if(targetLover)Play("01");else modeAct=null;
        }

        private void OnDisable() {swap=null;openDelay=-1;modeAct=null;}
    }
}
