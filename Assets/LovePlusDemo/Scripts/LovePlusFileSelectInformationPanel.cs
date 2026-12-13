using System;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed class LovePlusFileSelectInformationPanel : MonoBehaviour
    {
        private readonly Text[] labels=new Text[10], values=new Text[10];
        private readonly Image[] medals=new Image[10];
        private static readonly float[] Centers={90,73,50.5f,23.5f,2,-14,-30,-46,-62,-78.5f};
        private static readonly string[] Titles={"存　　档：","数据更新：","名　　字：","读　　音：","H　　N：","生　　日：","血　　型：","出　　身：","经过日数：","称　　号："};
        private LovePlusFileSelectDividers dividers;
        public void Initialize(Font font)
        {
            for(var row=0;row<labels.Length;row++)
            {
                var height=row==2||row==3?27:16;
                labels[row]=Text("Label "+row,font,10,new Vector2(-70,Centers[row]),new Vector2(64,height),new Color(.48f,.65f,.70f));
                labels[row].text=Titles[row];
                if(row==4)
                {
                    // Latin advances differ from full-width Chinese glyphs.
                    // Give H/N/colon the same explicit cells as 读/音/colon.
                    labels[row].text="";
                    var parts=new[]{"H","N","："};
                    for(var column=0;column<parts.Length;column++)
                    {
                        var rect=LovePlusOriginalLayoutUi.Rect("HN Column "+column,labels[row].transform,
                            new Vector2(new[]{-27f,3f,13f}[column],0),new Vector2(10,height));
                        var cell=rect.gameObject.AddComponent<Text>();LovePlusFonts.Bind(cell,font);
                        cell.fontSize=10;cell.color=labels[row].color;cell.text=parts[column];
                        cell.alignment=TextAnchor.MiddleCenter;cell.raycastTarget=false;
                    }
                }
                values[row]=Text("Value "+row,font,10,new Vector2(34,Centers[row]),new Vector2(128,height),new Color(.12f,.14f,.15f));
            }
            var lines=LovePlusOriginalLayoutUi.Rect("Data Dividers",transform,Vector2.zero,new Vector2(202,192));
            dividers=lines.gameObject.AddComponent<LovePlusFileSelectDividers>();dividers.raycastTarget=false;
            for(var slot=0;slot<medals.Length;slot++)
            {
                var rect=LovePlusOriginalLayoutUi.Rect("Relationship Rank Star "+slot,transform,new Vector2(-90+slot*18,-94),new Vector2(18,18));
                var image=rect.gameObject.AddComponent<LovePlusHighDefinitionUiImage>();
                image.raycastTarget=false;image.gameObject.SetActive(false);medals[slot]=image;
            }
        }
        private Text Text(string name,Font font,int size,Vector2 position,Vector2 dimensions,Color color)
        {
            var rect=LovePlusOriginalLayoutUi.Rect(name,transform,position,dimensions);
            var text=rect.gameObject.AddComponent<Text>();LovePlusFonts.Bind(text,font);text.fontSize=size;
            text.color=color;text.alignment=TextAnchor.MiddleLeft;text.lineSpacing=1.1f;text.raycastTarget=false;
            text.horizontalOverflow=HorizontalWrapMode.Overflow;text.verticalOverflow=VerticalWrapMode.Truncate;
            return text;
        }
        public void ShowDocument(LovePlusSaveDocument document, LovePlusLoadedSave loaded = null, int slotNumber = 0)
        {
            if (document == null) { Clear(); return; }
            loaded ??= LovePlusSaveCodec.RestoreFileSelectInformation(document);
            var profile = loaded.StoryMode.Profile;
            var lover = loaded.Progression.LoverMode;
            var hasLover = lover.HasNativeRecord && lover.GirlId >= 0 && lover.GirlId < 3;
            var statistics = new LovePlusLoverStatisticsState(loaded.ScenarioState);
            var days = hasLover
                ? statistics.TryReadClockTotal(0x10, out var nativeDays) ? nativeDays.ToString() : "—"
                : Math.Max(1, loaded.Progression.Calendar.Day).ToString();
            var rank = hasLover && lover.Friendship.HasValue
                ? LovePlusPlayerActiveState.RelationshipLevel((uint)lover.Friendship.Value) : 0;
            var title = rank > 0 ? LovePlusFriendMailTextCatalog.LoadFromResources().Resolve(0x10a, rank) : "—";
            var date = DateTimeOffset.TryParse(document.saved_at_utc, out var savedAt)
                ? savedAt.ToLocalTime().ToString("yyyy/M/d") : "—";
            ShowRecord(new[] {
                slotNumber > 0 ? slotNumber.ToString("00") : "—", date, profile.FamilyName+"\n"+profile.GivenName,
                profile.FamilyNameReading+"\n"+profile.GivenNameReading, profile.HandleName,
                $"{profile.BirthMonth}/{profile.BirthDay}", LovePlusPlayerProfileCatalog.BloodTypeLabel(profile.BloodType),
                profile.Birthplace, days+"日", title
            }, hasLover, rank);
        }

        public void ShowSummary(LovePlusFileSelectSlotSummary summary, int slotNumber = 0)
        {
            if (summary == null || !summary.has_data) { Clear(); return; }
            var title = summary.rank > 0
                ? LovePlusFriendMailTextCatalog.LoadFromResources().Resolve(0x10a, summary.rank)
                : "—";
            var date = DateTimeOffset.TryParse(summary.saved_at_utc, out var savedAt)
                ? savedAt.ToLocalTime().ToString("yyyy/M/d")
                : "—";
            ShowRecord(new[] {
                slotNumber > 0 ? slotNumber.ToString("00") : "—", date,
                summary.family_name + "\n" + summary.given_name,
                summary.family_name_reading + "\n" + summary.given_name_reading,
                summary.handle_name,
                $"{summary.birth_month}/{summary.birth_day}",
                LovePlusPlayerProfileCatalog.BloodTypeLabel((LovePlusBloodType)summary.blood_type),
                summary.birthplace,
                summary.days_text + "日",
                title
            }, summary.info_has_lover, summary.rank);
        }

        public void ShowRecord(string[] data,bool lover,int rank)
        {
            for(var row=0;row<labels.Length;row++)
            {
                var active=row<9||lover;labels[row].gameObject.SetActive(active);values[row].gameObject.SetActive(active);
                values[row].text=data[row];
            }
            labels[8].text=lover?"交往时间：":"经过日数：";
            dividers.Lover=lover;dividers.SetAllDirty();dividers.gameObject.SetActive(true);
            ShowMedals(lover?rank:0);
        }
        public void Clear()
        {
            foreach(var text in labels)text.gameObject.SetActive(false);
            foreach(var text in values)text.gameObject.SetActive(false);
            dividers.gameObject.SetActive(false);ShowMedals(0);
        }
        public void ShowMedals(int rank)
        {
            for(var slot=0;slot<medals.Length;slot++)
            {
                medals[slot].gameObject.SetActive(slot<rank);
                if(slot<rank)medals[slot].sprite=LovePlusFileSelectArt.Load($"D_Select_icon{2+(rank-1-slot)/10:00}");
            }
        }
    }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusFileSelectDividers : MaskableGraphic
    {
        public bool Lover;
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var ys=new[]{81f,64f,37f,10f,-6f,-22f,-38f,-54f,-70f};
            for(var row=0;row<(Lover?9:8);row++)
            for(var x=-101f;x<101;x+=2)
            {
                var start=mesh.currentVertCount;var c=new Color32(170,205,224,170);
                mesh.AddVert(new Vector3(x,ys[row]-.25f),c,Vector2.zero);
                mesh.AddVert(new Vector3(x,ys[row]+.25f),c,Vector2.zero);
                mesh.AddVert(new Vector3(x+1,ys[row]+.25f),c,Vector2.zero);
                mesh.AddVert(new Vector3(x+1,ys[row]-.25f),c,Vector2.zero);
                mesh.AddTriangle(start,start+1,start+2);mesh.AddTriangle(start,start+2,start+3);
            }
        }
    }
}
