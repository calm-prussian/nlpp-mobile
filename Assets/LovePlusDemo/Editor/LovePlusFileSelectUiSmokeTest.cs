using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusFileSelectUiSmokeTest
    {
        private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        private static T Get<T>(object owner,string name)=>(T)owner.GetType().GetField(name,Private).GetValue(owner);
        private static void Set(object owner,string name,object value)=>owner.GetType().GetField(name,Private).SetValue(owner,value);
        private static void Call(object owner,string name,params object[] args)=>owner.GetType().GetMethod(name,Private).Invoke(owner,args);
        private static void Need(bool condition,string message) {if(!condition)throw new InvalidOperationException(message);}

        public static void Check(LovePlusDemoBootstrap host,Action<string> capture)
        {
            LovePlusFileSelectArtPreprocessor.Check();
            var docs=Get<LovePlusSaveDocument[]>(host,"saveSlotDocuments");var old=docs.ToArray();
            var now=new DateTime(2026,11,17,10,0,0);
            LovePlusPersistentSession Fixture(string name)=>new(new LovePlusJsonSaveStore(
                Path.Combine(Environment.GetEnvironmentVariable("LOVEPLUS_TITLE_STORY_OUTPUT"),"isolated-fixtures")),name,()=>now);
            var friend=Fixture("friend");friend.StartNewGame(new LovePlusPlayerProfile("相川","太郎","あいかわ","たろう",5,19),now);
            var lover=Fixture("lover");lover.StartNewGame(new LovePlusPlayerProfile("相川","太郎","あいかわ","たろう",5,19),now);
            lover.Progression.FriendMode.Complete(0);
            lover.Progression.LoverMode.CompleteConfession(0,lover.Progression.Relationship(0),lover.Progression.Calendar.OriginalDate);
            lover.ScenarioState.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey,7);
            lover.ScenarioState.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey+1,9);
            docs[0]=LovePlusSaveCodec.Capture(friend.Progression,friend.ScenarioState,1,now,friend.StoryMode);
            docs[1]=LovePlusSaveCodec.Capture(lover.Progression,lover.ScenarioState,1,now,lover.StoryMode);docs[2]=null;
            Array.Clear(docs, 3, docs.Length - 3);
            var ui=Get<LovePlusFileSelectNativeUi>(host,"saveSelectNativeUi");
            var panel=Get<LovePlusFileSelectInformationPanel>(host,"saveInformationPanel");
            var button=(LovePlusFileSelectModeButton)Get<Button>(host,"saveSelectModeButton");
            var labels=Get<Text[]>(panel,"labels");var values=Get<Text[]>(panel,"values");
            Set(host,"selectedSaveSlot",0);Set(host,"previousSaveSlot",0);Set(host,"saveSlotTransition",1f);
            Call(host,"RefreshSaveSelect");ui.Reset(false,false);
            var transition = Get<LovePlusFileSelectTransition>(host, "saveSelectTransition");
            var slotCards = Get<RectTransform[]>(host, "saveSlotCards");
            var clip = (RectTransform)panel.transform.parent;
            CaptureMotionPreview(host, transition);
            transition.Open();
            Call(host, "UpdateSaveSelectAnimation", .1f);
            Need(slotCards[0].anchoredPosition == slotCards[1].anchoredPosition &&
                clip.rect.width > 0 && clip.rect.width < 256f, "Paper must open while the circles are stacked.");
            Call(host, "ChangeSaveSlot", 1);
            Call(host, "ConfirmSaveSlot");
            Need(Get<int>(host,"selectedSaveSlot") == 0 && Get<Coroutine>(host,"saveSlotLoadCoroutine") == null,
                "Opening accepted a slot change or confirmation.");
            capture("file-select-unfolding");
            Call(host, "UpdateSaveSelectAnimation", .18f);
            Need(slotCards[0].anchoredPosition == slotCards[5].anchoredPosition &&
                Mathf.Approximately(slotCards[0].localScale.x, slotCards[0].localScale.y),
                "The center face must open before its neighbors spread.");
            capture("file-select-stacked");
            Call(host, "UpdateSaveSelectAnimation", .32f);
            Need(slotCards[5].anchoredPosition.x < 0 && slotCards[1].anchoredPosition.x > 0 &&
                slotCards[1].anchoredPosition.x < 106f, "Adjacent slots did not fan out across the wrap.");
            capture("file-select-spreading");
            Call(host, "UpdateSaveSelectAnimation", .4f);
            Need(transition.IsOpen && slotCards[1].anchoredPosition.x == 106f, "Page did not settle.");
            Need(labels[0].color!=values[0].color,"Record labels and values share a color.");
            Need(values[0].text=="01", "Selected save number is missing above the update date.");
            Need(values[2].text=="相川\n太郎" && values[3].text=="あいかわ\nたろう","Name/reading were flattened into one row.");
            Need(labels[8].text=="经过日数：" && !labels[9].gameObject.activeSelf,"Friend information has Lover-only rows.");
            Need(!button.gameObject.activeSelf,"Friend slot shows a Lover mode icon.");
            Need(panel.GetComponentInChildren<LovePlusFileSelectDividers>()!=null,"Missing row dividers.");
            capture("friend");
            var peekingCard=Get<RectTransform[]>(host,"saveSlotCards")[1];
            Need(peekingCard.GetComponentInChildren<Button>()!=null,
                "Peeking save card has no selection-only touch target; the old central rectangle can confirm an edge tap.");
            var arrows=Get<GameObject>(host,"saveSelectForegroundRoot").GetComponentsInChildren<Image>()
                .Where(image=>image.name=="D_Select_arrow_c").ToArray();
            var alpha=arrows[0].color.a;ui.Advance(.25f);
            Need(arrows.Length==2 && Math.Abs(alpha-arrows[0].color.a)>.01,"Native arrow highlight is static.");
            Click(host,peekingCard.GetComponentInChildren<Button>());
            Need(Get<int>(host,"selectedSaveSlot")==1 && Get<Coroutine>(host,"saveSlotLoadCoroutine")==null,
                "Clicking a side card confirmed a load instead of selecting its slot.");
            var movingCards=Get<RectTransform[]>(host,"saveSlotCards");
            Need(movingCards.Length==6 && movingCards.Count(card=>card.GetComponent<CanvasGroup>().alpha==1)==4 &&
                movingCards[5].GetComponent<CanvasGroup>().alpha==1,
                "The six-slot carousel lost its incoming or outgoing card during movement.");
            var current=Get<RectTransform[]>(host,"saveSlotCards")[1].GetComponentInChildren<Button>();
            ExecuteEvents.Execute(current.gameObject,new PointerEventData(EventSystem.current),ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(current.gameObject,new PointerEventData(EventSystem.current),ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(current.gameObject,new PointerEventData(EventSystem.current),ExecuteEvents.pointerClickHandler);
            Need(Get<Coroutine>(host,"saveSlotLoadCoroutine")==null,"A moving card accepted confirmation.");
            Call(host,"UpdateSaveSelectAnimation",.33f);
            Need(ui.ModeRoot.gameObject.activeSelf,"Selecting a Lover did not start its mode circle.");
            Call(host,"UpdateSaveSelectAnimation",.16f);
            var ring=ui.ModeRoot.Find("Pts_Dsel_Mode/RootPane/Nul_Dsel_Mode");
            Need(ring.localScale.x>0 && ring.localScale.x<1,"Lover circle did not expand between endpoints.");
            capture("lover-entering");Call(host,"UpdateSaveSelectAnimation",.25f);
            Need(values[0].text=="02" && labels[8].text=="交往时间：" && values[8].text=="9日" && labels[9].gameObject.activeSelf,
                "Lover information lacks its original clock/relationship title rows.");
            Need(values[9].text!="—" && Get<Image[]>(panel,"medals")[0].gameObject.activeSelf,"Missing native title or medal.");
            Need(button.interactable && button.Icon.sprite.name=="D_Select_b_btn_r01_a","Mode icon did not finish entering.");
            Canvas.ForceUpdateCanvases();
            var point=RectTransformUtility.WorldToScreenPoint(Get<Canvas>(host,"canvas").worldCamera,button.Icon.transform.position);
            var hits=new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=point},hits);
            Need(hits.Count>0 && ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject)==button.gameObject,
                "Visible mode icon center falls outside its touch target.");
            var pointer=new PointerEventData(EventSystem.current);
            ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerDownHandler);
            Need(button.Icon.sprite.name=="D_Select_b_btn_r01_b","Mode pressed pixels missing.");
            capture("mode-pressed");ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerUpHandler);
            capture("lover-realtime");
            Call(host,"ChangeSavePlayMode");Call(host,"UpdateSaveSelectAnimation",.15f);
            Need(!Get<bool>(host,"selectedSaveRetrospect"),"Mode published before the circle collapsed.");
            Call(host,"UpdateSaveSelectAnimation",.19f);
            Need(Get<bool>(host,"selectedSaveRetrospect"),"Mode did not publish at original frame20.");
            Call(host,"UpdateSaveSelectAnimation",.35f);
            Need(button.interactable && button.Icon.sprite.name=="D_Select_b_btn_r01_c","Retrospect icon did not restore after transition.");
            var caption=ui.ModeRoot.GetComponentsInChildren<Image>().Single(image=>image.name=="Pic_D_Sel_Mtxt");
            Need(caption.sprite.name=="D_Select_mode_Txt02","Retrospect circle still displays the realtime caption.");
            capture("lover-retrospect");
            lover.ScenarioState.WriteU8Flag(0x0400083b,1);
            docs[1]=LovePlusSaveCodec.Capture(lover.Progression,lover.ScenarioState,1,now,lover.StoryMode);
            Call(host,"RefreshSaveSelect");
            Need(!button.interactable && button.Icon.sprite.name=="D_Select_b_btn_r01_d","Native travel lock lost its disabled icon.");
            Call(host,"ChangeSavePlayMode");
            Need(Get<bool>(host,"selectedSaveRetrospect"),"Locked slot changed its selected mode.");
            Call(host,"ChangeSaveSlot",1);Call(host,"UpdateSaveSelectAnimation",.16f);
            Need(ui.ModeRoot.gameObject.activeSelf && ring.localScale.x>0 && ring.localScale.x<1,"Outgoing circle did not contract.");
            Call(host,"UpdateSaveSelectAnimation",.3f);
            var empty=Get<Text>(host,"saveSlotInformationText");
            Need(empty.gameObject.activeSelf && empty.text=="NO DATA" && empty.fontSize==16,"Empty slot lacks the larger NO DATA text.");
            Need(!ui.ModeRoot.gameObject.activeSelf && !button.gameObject.activeSelf,"Empty slot retains Lover mode UI.");
            capture("no-data");
            var cards=Get<RectTransform[]>(host,"saveSlotCards");
            Click(host,cards[1].GetComponentInChildren<Button>());Settle(host);
            Need(Get<int>(host,"selectedSaveSlot")==1 && Get<Coroutine>(host,"saveSlotLoadCoroutine")==null,"Left edge click did not only select.");
            Click(host,cards[0].GetComponentInChildren<Button>());Settle(host);
            Need(Get<int>(host,"selectedSaveSlot")==0 && Get<Coroutine>(host,"saveSlotLoadCoroutine")==null,"Repeated left edge click loaded a save.");
            var side=cards[1].GetComponentInChildren<Button>();
            var held=new PointerEventData(EventSystem.current);
            ExecuteEvents.Execute(side.gameObject,held,ExecuteEvents.pointerDownHandler);
            Call(host,"ChangeSaveSlot",1);Settle(host);
            ExecuteEvents.Execute(side.gameObject,held,ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(side.gameObject,held,ExecuteEvents.pointerClickHandler);
            Need(Get<Coroutine>(host,"saveSlotLoadCoroutine")==null,"A press begun on a side card became a central confirmation after movement.");
            Set(host,"selectedSaveSlot",0);Set(host,"previousSaveSlot",0);Set(host,"saveSlotTransition",1f);
            Call(host,"RefreshSaveSelect");Call(host,"ChangeSaveSlot",-1);Settle(host);
            Need(Get<int>(host,"selectedSaveSlot")==5 &&
                cards[5].Find("New Slot Badge/Badge Number").GetComponent<Image>().sprite?.name=="D_Select_slot_number06" &&
                cards.Count(card=>card.GetComponent<CanvasGroup>().blocksRaycasts)==3,
                "Slot 1 did not wrap to the newly numbered slot 6.");
            Need(!Get<GameObject>(host, "saveSelectRoot").GetComponentsInChildren<Transform>(true)
                .Any(node => node.name == "Save Slot Number"), "Extra save-slot counter is still visible.");
            Call(host,"ChangeSaveSlot",1);Settle(host);
            Need(Get<int>(host,"selectedSaveSlot")==0,"Slot 6 did not wrap to slot 1.");
            var colors = new System.Collections.Generic.HashSet<Color>(cards.Take(3)
                .Select(card => card.Find("Rotating DATA Orbit/Original DATA Label").GetComponent<Image>().color));
            for (var index = 3; index < cards.Length; index++)
            {
                Set(host, "selectedSaveSlot", index);
                Set(host, "previousSaveSlot", index);
                Call(host, "RefreshSaveSelect");
                var orbit = cards[index].Find("Rotating DATA Orbit");
                var label = orbit.Find("Original DATA Label").GetComponent<Image>();
                Need(label.enabled && label.sprite?.name == $"D_Select_big_data_t{index + 1:00}" &&
                    orbit.Find("New DATA Label") == null && colors.Add(label.color),
                    $"Slot {index + 1} must use its own curved artwork and color.");
                var before = orbit.localEulerAngles.z;
                Call(host, "UpdateSaveSelectAnimation", .2f);
                Need(Mathf.Abs(Mathf.DeltaAngle(before, orbit.localEulerAngles.z)) > 1f, "Slot label is not orbiting.");
                capture($"slot-{index + 1:00}");
            }
            Array.Copy(old,docs,docs.Length);Set(host,"selectedSaveSlot",0);Set(host,"previousSaveSlot",0);
            Set(host,"selectedSaveRetrospect",false);Set(host,"saveSlotTransition",1f);
            Call(host,"RefreshSaveSelect");ui.Reset(false,false);Call(host,"RefreshSavePlayMode");
            Debug.Log("LOVEPLUS_FILE_SELECT_REFINEMENT_OK: friend/lover/empty, original animations and pressed icon");
        }

        private static void CaptureMotionPreview(LovePlusDemoBootstrap host, LovePlusFileSelectTransition transition)
        {
            var folder = Environment.GetEnvironmentVariable("LOVEPLUS_FILE_SELECT_MOTION_FRAMES");
            if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            transition.Open();
            for (var frame = 0; frame < 65; frame++)
            {
                if (frame == 48) transition.Close(null);
                Call(host, "UpdateSaveSelectAnimation", frame == 0 ? 0f : 1f / 25f);
                LovePlusScenarioCapture.Capture(host, folder, frame.ToString("D3"), 540, 1200);
            }
        }

        private static void Settle(LovePlusDemoBootstrap host)
        {
            Call(host,"UpdateSaveSelectAnimation",.4f);Call(host,"UpdateSaveSelectAnimation",.4f);
        }

        private static void Click(LovePlusDemoBootstrap host,Button target)
        {
            Canvas.ForceUpdateCanvases();
            // The neighboring circles peek in from the viewport edges. Tap inside the visible arc.
            var side = Mathf.Sign(((RectTransform)target.transform.parent).anchoredPosition.x);
            var raycaster = Get<Canvas>(host,"canvas").GetComponent<GraphicRaycaster>();
            var pointer = new PointerEventData(EventSystem.current);
            var hits=new System.Collections.Generic.List<RaycastResult>();
            var taps = new[] { new Vector2(-side * 34, 0), new Vector2(-side * 52, 17), new Vector2(-side * 52, -17), Vector2.zero };
            var touched = false;
            foreach (var tap in taps)
            {
                pointer.position = RectTransformUtility.WorldToScreenPoint(raycaster.eventCamera, target.transform.TransformPoint(tap));
                EventSystem.current.RaycastAll(pointer,hits);
                touched = hits.Count > 0 && ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) == target.gameObject;
                if (touched) break;
            }
            Need(touched, "Card touch target is blocked: " + target.name + " at " + pointer.position + " / " +
                Screen.width + "x" + Screen.height + " / cull=" + target.targetGraphic.canvasRenderer.cull + " / " +
                string.Join(",",hits.Take(3).Select(hit=>hit.gameObject.name)));
            pointer.pressPosition = pointer.position;
            ExecuteEvents.Execute(target.gameObject,pointer,ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(target.gameObject,pointer,ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(target.gameObject,pointer,ExecuteEvents.pointerClickHandler);
        }
    }
}
