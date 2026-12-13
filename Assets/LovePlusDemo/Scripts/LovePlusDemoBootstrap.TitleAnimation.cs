using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private readonly LovePlusBclanPanePlayer[] titleMenuAnimationPlayers = new LovePlusBclanPanePlayer[6];
        private LovePlusBclanPanePlayer titleMenuHeadingPlayer;

        private void CreateTitleAnimatedMenuHeading(Transform parent)
        {
            var asset = titlePresentationPack?.menu?.heading;
            if (asset?.layout == null || asset.Act(2) == null)
            {
                AddTitleMenuImage("Main Menu Word", parent, "LovePlusDemo/UI/Title/Title_menu_word",
                    new Vector2(0f, 135f), new Vector2(100f, 20f));
                return;
            }
            var root = (RectTransform)CreateRectObject("Native Title menu-heading", parent).transform;
            SetRect(root, Vector2.zero, new Vector2(240f, 320f));
            titleMenuHeadingPlayer = CreateTitleLayoutPanes(asset.layout, root, "LovePlusDemo/UI/Title/",
                asset.acts.Values.ToArray());
            titleMenuHeadingPlayer.Prepare(asset.Act(0));
        }

        private RectTransform CreateTitleAnimatedMenuButton(Transform parent, int selection,
            Vector2 position, Action action, out Image effect)
        {
            var asset = titlePresentationPack?.menu?.button;
            var bindings = titlePresentationPack?.menu?.buttons;
            if (asset?.layout == null || asset.Act(6) == null || bindings?.Length != 6)
                return CreateOriginalTitleMenuButton(parent, selection, position, action, out effect);
            var root = (RectTransform)CreateRectObject($"Title Menu Button {selection + 1}", parent).transform;
            SetRect(root, position, new Vector2(160f, 38f));
            var player = CreateTitleLayoutPanes(asset.layout, root, "LovePlusDemo/UI/Title/", asset.acts.Values.ToArray());
            // MenuTitle02.dmst replaces these two maps on each reused layout.
            var binding = bindings[selection];
            player.SetPaneSprite("Pic_btn_icon", LoadTitleTextureSprite(
                "LovePlusDemo/UI/Title/" + Path.GetFileNameWithoutExtension(binding.icon)));
            player.SetPaneSprite("Pic_btn_text", LoadTitleTextureSprite(
                "LovePlusDemo/UI/Title/" + Path.GetFileNameWithoutExtension(binding.text)));
            player.Prepare(asset.Act(1));
            titleMenuAnimationPlayers[selection] = player;
            effect = root.GetComponentsInChildren<Image>(true).Single(image => image.name == "Pic_btn02_Efe");
            var button = AddTransparentButton("Button", root, Vector2.zero, new Vector2(160f, 38f));
            button.onClick.AddListener(() => action());
            BindButtonPointer(button, EventTriggerType.PointerDown, data =>
            {
                var pointer = (PointerEventData)data;
                if (pointer.button == PointerEventData.InputButton.Left)
                    titlePresentation.OnMenuPressed(selection, pointer.pointerId);
            });
            BindButtonPointer(button, EventTriggerType.PointerUp, data =>
            {
                var pointer = (PointerEventData)data;
                if (pointer.button == PointerEventData.InputButton.Left)
                    titlePresentation.OnMenuReleased(selection, pointer.pointerId);
            });
            return root;
        }

        private Image AddTitleMenuImage(string name, Transform parent, string resource,
            Vector2 position, Vector2 size)
        {
            var image = AddImage(name, parent, resource, position, size);
            LovePlusTitleMenuArt.Register(image.sprite, resource);
            if(resource=="LovePlusDemo/UI/Title/Com_btn_base")AddTitleMenuBorder(image);
            return image;
        }

        private static void AddTitleMenuBorder(Image image)
        {
            var outline=image.gameObject.AddComponent<LovePlusTitleCaptionOutline>();
            outline.PixelWidth=1;
            outline.effectColor=new Color32(160,160,160,255);
            outline.useGraphicAlpha=true;
            outline.RefreshPixelWidth();
        }

        private void RegisterTitleAnimatedControls(Button fullscreenTouch, Button touch)
        {
            titlePresentation.RegisterOriginalUiActs(titlePresentationPack, titleMenuAnimationPlayers, titleMenuHeadingPlayer);
            foreach (var button in new[] { fullscreenTouch, touch })
            {
                BindButtonPointer(button, EventTriggerType.PointerDown, data =>
                {
                    if (((PointerEventData)data).button == PointerEventData.InputButton.Left)
                        titlePresentation.OnTouchPressed();
                });
                BindButtonPointer(button, EventTriggerType.PointerUp, data =>
                {
                    var pointer = (PointerEventData)data;
                    if (pointer.button != PointerEventData.InputButton.Left) return;
                    titlePresentation.OnTouchReleased(RectTransformUtility.RectangleContainsScreenPoint(
                        (RectTransform)button.transform, pointer.position, pointer.pressEventCamera));
                });
                BindButtonPointer(button, EventTriggerType.PointerExit, _ => titlePresentation.OnTouchReleased(false));
            }
        }

        private static void BindButtonPointer(Button button, EventTriggerType type, UnityAction<BaseEventData> action)
        {
            var trigger = button.GetComponent<EventTrigger>() ?? button.gameObject.AddComponent<EventTrigger>();
            var entry = new EventTrigger.Entry { eventID = type };
            entry.callback.AddListener(action);
            trigger.triggers.Add(entry);
        }
    }
}
