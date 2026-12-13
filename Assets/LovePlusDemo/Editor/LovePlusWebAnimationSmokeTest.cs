using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.UiAnimation;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusWebAnimationSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root="unity-assets/content/LovePlusDemo/UI/Web/";
            var catalog=JObject.Parse(File.ReadAllText(root+"layouts.json"));
            var texture=new Texture2D(1,1);var sprites=new Dictionary<string,Sprite>();
            var parent=new GameObject("Original Web animation contract",typeof(RectTransform));
            try
            {
                foreach(var part in new[]{"Pts_Wea_Week","Pts_Wea_Today"})
                {
                    var layout=catalog["layouts"].Single(x=>(string)x["name"]==part)["layout"].ToObject<LovePlusUiLayoutDocument>();
                    var player=new LovePlusBclanPanePlayer{UseAuthoredPaneChannels=true};
                    var images=new List<Image>();
                    foreach(var pane in layout.panes.Where(x=>x.type=="pic1"))
                    {
                        var image=new GameObject(pane.name,typeof(RectTransform),typeof(Image)).GetComponent<Image>();
                        image.transform.SetParent(parent.transform,false);image.gameObject.SetActive(pane.visible);
                        image.rectTransform.anchoredPosition=new Vector2(pane.x,pane.y);images.Add(image);
                        player.RegisterAuthoredPane(pane.name,image.rectTransform,image,pane.alpha/255f,
                            new Color(pane.color_r/255f,pane.color_g/255f,pane.color_b/255f,pane.color_a/255f));
                    }
                    //Replay simple weather after compound weather as well, exercising reset.
                    foreach(var code in Enumerable.Range(0,28).Concat(new[]{0}))
                    {
                        var document=JsonConvert.DeserializeObject<LovePlusBclanDocument>(File.ReadAllText(root+part+"_Tag_"+code.ToString("00")+".bclan.json"));
                        foreach(var file in document.sections.pai1.textures)
                        {
                            var name=Path.GetFileNameWithoutExtension(file);
                            if(!sprites.TryGetValue(name,out var sprite))
                            {
                                sprite=Sprite.Create(texture,new Rect(0,0,1,1),Vector2.one*.5f);sprite.name=name;sprites.Add(name,sprite);
                            }
                            player.RegisterTexture(file,sprite);
                        }
                        Require(player.Play(document,true),"Original weather animation did not play.");
                        player.Advance((document.sections.pai1.frame_size-1)/60f);
                        var visible=images.Where(x=>x.gameObject.activeInHierarchy&&x.color.a>.01f).ToArray();
                        Require(visible.Length==(code<4?1:3),part+" code"+code+" has incorrect visible panes: "+
                            string.Join(",",images.Select(x=>x.name+" alpha="+x.color.a)));
                        Require(visible.All(x=>x.sprite!=null),"Visible weather pane has no texture.");
                        if(code>=4)
                        {
                            Require(visible.Count(x=>x.sprite.name=="Web_Wea_04"||x.sprite.name=="Web_Wea_05")==1,
                                "Expected one original compound-weather separator.");
                            Require(visible.Where(x=>x.name.EndsWith("_00")||x.name.EndsWith("_02")).Select(x=>x.sprite.name).Distinct().Count()==2,
                                "Compound weather must show two different original weather textures.");
                        }
                    }
                    foreach(var image in images)UnityEngine.Object.DestroyImmediate(image.gameObject);
                }
                Debug.Log("LovePlusWebAnimationSmokeTest PASS all56 original weather acts and2 compound-to-simple resets.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(parent);
                foreach(var sprite in sprites.Values)UnityEngine.Object.DestroyImmediate(sprite);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }
        private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    }
}
