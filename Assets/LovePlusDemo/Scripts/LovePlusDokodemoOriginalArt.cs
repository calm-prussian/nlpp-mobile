using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Loads original 3DS DateEdit (どこでもデート) UI icons, 46 pose grid icons, 46 heroine silhouette
    /// guides, and TRB text tables (0xc000 / 0xc001) directly from the player's installed ROM archive
    /// (<c>rom/images/all</c> + <c>rom/images/patch-overlay</c> + <c>rom/raw-archive</c>), with zero
    /// copyrighted assets committed to the repository.
    /// </summary>
    public static class LovePlusDokodemoOriginalArt
    {
        // Active 3DS top-screen 400x240 region inside every 512x256 GUIDE_*.png (right 112px & bottom 16px are clamp padding).
        public static readonly Rect GuideActiveUvRect = new Rect(0f, 16f / 256f, 400f / 512f, 240f / 256f);

        // Exact 46-entry 1-based guide -> original Package_04082..04127 GUIDE_*.png mapping matching guide01..46 & TRB 0xc000[61..106].
        private static readonly string[] GuideSilhouetteKeys =
        {
            "Package_04110/GUIDE_STAND_01.png",          // 1
            "Package_04111/GUIDE_STAND_02.png",          // 2
            "Package_04112/GUIDE_STAND_KASA.png",        // 3
            "Package_04124/GUIDE_YOKO_SUWARI_01.png",    // 4
            "Package_04125/GUIDE_YOKO_SUWARI_02.png",    // 5
            "Package_04126/GUIDE_YUKA_SUWARI_01.png",    // 6
            "Package_04127/GUIDE_YUKA_SUWARI_02.png",    // 7
            "Package_04098/GUIDE_NESOBERI_01.png",       // 8
            "Package_04099/GUIDE_NESOBERI_02.png",       // 9
            "Package_04096/GUIDE_KOSHIKAKE_01.png",      // 10
            "Package_04097/GUIDE_KOSHIKAKE_02.png",      // 11
            "Package_04113/GUIDE_TAIMEN_SUWARI_01.png",  // 12
            "Package_04114/GUIDE_TAIMEN_SUWARI_02.png",  // 13
            "Package_04103/GUIDE_POLE_A_01.png",         // 14
            "Package_04104/GUIDE_POLE_A_02.png",         // 15
            "Package_04105/GUIDE_POLE_B_01.png",         // 16
            "Package_04106/GUIDE_POLE_B_02.png",         // 17
            "Package_04088/GUIDE_CHAIR_01.png",          // 18
            "Package_04089/GUIDE_CHAIR_02.png",          // 19
            "Package_04094/GUIDE_KOSHIKAKEDAI_01.png",   // 20
            "Package_04095/GUIDE_KOSHIKAKEDAI_02.png",   // 21
            "Package_04091/GUIDE_KAIDAN_01.png",         // 22
            "Package_04092/GUIDE_KAIDAN_02.png",         // 23
            "Package_04093/GUIDE_KAIDAN_03.png",         // 24
            "Package_04118/GUIDE_WALL_01.png",           // 25
            "Package_04119/GUIDE_WALL_02.png",           // 26
            "Package_04120/GUIDE_WALL_LONG_01.png",      // 27
            "Package_04121/GUIDE_WALL_LONG_02.png",      // 28
            "Package_04082/GUIDE_BALANCE_01.png",        // 29
            "Package_04083/GUIDE_BALANCE_02.png",        // 30
            "Package_04084/GUIDE_BALANCE_03.png",        // 31
            "Package_04085/GUIDE_BALANCE_04.png",        // 32
            "Package_04086/GUIDE_BALANCE_05.png",        // 33
            "Package_04107/GUIDE_SKY_01.png",            // 34
            "Package_04108/GUIDE_SKY_02.png",            // 35
            "Package_04109/GUIDE_SKY_03.png",            // 36
            "Package_04123/GUIDE_WINDOW_MIDLE.png",      // 37
            "Package_04122/GUIDE_WINDOW_LONG.png",       // 38
            "Package_04100/GUIDE_OBJECT_LOW.png",        // 39
            "Package_04101/GUIDE_OBJECT_MIDLE.png",      // 40
            "Package_04102/GUIDE_OBJECT_TALL.png",       // 41
            "Package_04115/GUIDE_WALK_01.png",           // 42
            "Package_04116/GUIDE_WALK_02.png",           // 43
            "Package_04117/GUIDE_WALK_03.png",           // 44
            "Package_04090/GUIDE_FOOD.png",              // 45
            "Package_04087/GUIDE_BENTOU.png",            // 46
        };

        // Original UI texture keys inside rom/images/all/index.json
        public const string CameraShadow = "Package_04180/DateEdit01/timg/De_Camera_shadow.png";
        public const string CameraBase = "Package_04180/DateEdit01/timg/De_Camera_base.png";
        public const string CameraIcon = "Package_04180/DateEdit01/timg/De_Camera_icon.png";
        public const string ToggleBase = "Package_04180/DateEdit01/timg/De_btn_base.png";
        public const string ToggleOn = "Package_04180/DateEdit01/timg/De_btn_on.png";
        public const string ToggleLite = "Package_04180/DateEdit01/timg/De_btn_lite.png";
        public const string GuideTitleText = "Package_04180/DateEdit01/timg/De_0100_Txt.png";

        public const string SquareBtnShadow = "Package_04180/DateEdit01/timg/Com_M_Sel_Btn_Shadow.png";
        public const string SquareBtnBase = "Package_04180/DateEdit01/timg/Com_M_Sel_Btn_Base.png";
        public const string SquareBtnGloss = "Package_04180/DateEdit01/timg/Com_M_Sel_Btn_Gloss.png";
        public const string SquareBtnEffect = "Package_04180/DateEdit01/timg/Com_M_Sel_Btn_Efe01.png";

        public const string RoundBtnShadow = "Package_04181/DateEdit02/timg/De_btn_02_shadow.png";
        public const string RoundBtnBase = "Package_04181/DateEdit02/timg/De_btn_02_base.png";
        public const string RoundBtnGloss = "Package_04181/DateEdit02/timg/De_btn_02_gloss.png";
        public const string RoundBtnEffect = "Package_04181/DateEdit02/timg/De_btn_02_effect.png";

        public const string IconPoseList = "Package_04180/DateEdit01/timg/De_btn_gd_list.png";
        public const string IconPoseHelp = "Package_04180/DateEdit01/timg/De_btn_gd_se.png";
        public const string IconSort50On = "Package_04187/DateEditBase03/timg/De_btn_50on.png";
        public const string IconSortDate = "Package_04187/DateEditBase03/timg/De_btn_hiduke.png";
        public const string IconMaskPencil = "Package_04181/DateEdit02/timg/De_btn_musk.png";
        public const string IconPhotoInfo = "Package_04181/DateEdit02/timg/De_btn_info.png";
        public const string IconPhotoDelete = "Package_04181/DateEdit02/timg/De_btn_photodel.png";
        public const string IconPhotoChange = "Package_04182/DateEdit03/timg/De_btn_change.png";

        public const string ArrowCircleLeft = "Package_04181/DateEdit02/timg/Com_Btn_Arrow01_L.png";
        public const string StarOn = "Package_04181/DateEdit02/timg/De_Star_On.png";
        public const string StarOff = "Package_04181/DateEdit02/timg/De_Star_Off.png";
        public const string DividerLine = "Package_04181/DateEdit02/timg/De_0210_line.png";
        public const string DividerLineShadow = "Package_04181/DateEdit02/timg/De_0210_line_shadow.png";

        public const string GuideTileShadow = "Package_04180/DateEdit01/timg/Guide_Base_S.png";
        public const string GuideTileBase = "Package_04180/DateEdit01/timg/Guide_Base.png";
        public const string GuideTileFlare = "Package_04180/DateEdit01/timg/DE_0100_flare.png";

        public const string TimelineNoPhoto = "Package_04182/DateEdit03/timg/De_0310_nophoto.png";
        public const string TimelineSlotShadow = "Package_04182/DateEdit03/timg/De_0310_p_sdw.png";
        public const string TimelineArrow = "Package_04182/DateEdit03/timg/De_0310_Ar1.png";

        public const string EditPillShadow = "Package_04182/DateEdit03/timg/De_Btn_he_shadow.png";
        public const string EditPillBase = "Package_04182/DateEdit03/timg/De_Btn_he_base.png";
        public const string EditPillFlare = "Package_04182/DateEdit03/timg/De_Btn_he_flare.png";

        public const string StepperShadow = "Package_04182/DateEdit03/timg/De_Btn_RL_shadow.png";
        public const string StepperBase = "Package_04182/DateEdit03/timg/De_Btn_RL_base.png";
        public const string StepperGloss = "Package_04182/DateEdit03/timg/De_Btn_RL_gloss.png";
        public const string StepperLeft = "Package_04182/DateEdit03/timg/De_Btn_L.png";
        public const string StepperRight = "Package_04182/DateEdit03/timg/De_Btn_R.png";

        public const string CourseThumbFlare = "Package_04182/DateEdit03/timg/DE_0311_flare.png";

        public const string MaskToolSave = "Package_04189/DateEditMaskEdit/timg/DE_ture_100.png";
        public const string MaskToolBucket = "Package_04189/DateEditMaskEdit/timg/DE_ture_251.png";
        public const string MaskToolClearAll = "Package_04189/DateEditMaskEdit/timg/DE_ture_252.png";
        public const string MaskToolReset = "Package_04189/DateEditMaskEdit/timg/DE_ture_253.png";
        public const string MaskToolUndo = "Package_04189/DateEditMaskEdit/timg/DE_ture_300.png";
        public const string MaskToolRedo = "Package_04189/DateEditMaskEdit/timg/DE_ture_400.png";
        public const string MaskToolGuideOn = "Package_04189/DateEditMaskEdit/timg/DE_ture_501.png";
        public const string MaskToolGuideOff = "Package_04189/DateEditMaskEdit/timg/DE_ture_502.png";

        public const string FileIconManaka = "Package_05227/NCommon/timg/Com_Ficon_M01.png";
        public const string FileIconRinko = "Package_05227/NCommon/timg/Com_Ficon_R01.png";
        public const string FileIconNene = "Package_05227/NCommon/timg/Com_Ficon_N01.png";
        public const string FileIconNoData = "Package_05227/NCommon/timg/Com_Ficon_ND01.png";

        public static string GuideSilhouetteKey(int guideId) =>
            GuideSilhouetteKeys[Mathf.Clamp(guideId, 1, GuideSilhouetteKeys.Length) - 1];

        public static string GuideIconKey(int guideId) =>
            $"Package_04180/DateEdit01/timg/guide{Mathf.Clamp(guideId, 1, 46):00}.png";

        public static string PageDigitKey(int glyphIndex) =>
            $"Package_04180/DateEdit01/timg/0100_num{Mathf.Clamp(glyphIndex, 0, 10):00}_obj.png";

        public static string MaskPenIconKey(int sizeIndex) =>
            $"Package_04189/DateEditMaskEdit/timg/DE_ture_21{Mathf.Clamp(sizeIndex, 0, 4) + 1}.png";

        public static string MaskEraserIconKey(int sizeIndex) =>
            $"Package_04189/DateEditMaskEdit/timg/DE_ture_22{Mathf.Clamp(sizeIndex, 0, 4) + 1}.png";

        public static string MaskLineIconKey(int sizeIndex) =>
            $"Package_04189/DateEditMaskEdit/timg/DE_ture_23{Mathf.Clamp(sizeIndex, 0, 4) + 1}.png";

        public static string MaskShapeIconKey(bool ellipse, bool filled)
        {
            var code = !ellipse && !filled ? 241 : ellipse && !filled ? 242 : !ellipse ? 243 : 244;
            return $"Package_04189/DateEditMaskEdit/timg/DE_ture_{code}.png";
        }

        public static string MaskBrushDotKey(int sizeIndex) =>
            $"Package_04189/DateEditMaskEdit/timg/DE_ture_26{Mathf.Clamp(sizeIndex, 0, 4) + 1}.png";

        public static string GirlFileIconKey(int girlId) => girlId switch
        {
            0 => FileIconManaka,
            1 => FileIconRinko,
            2 => FileIconNene,
            _ => FileIconNoData,
        };

        private static readonly Dictionary<string, Texture2D> TextureCache =
            new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private static readonly HashSet<string> MissingKeys = new HashSet<string>(StringComparer.Ordinal);
        private static string cachedRomRoot;

        public static Texture2D LoadTexture(string key, bool bilinear = true)
        {
            if (string.IsNullOrEmpty(key)) return null;
            var romRoot = LovePlusResources.ActiveRomDirectoryPath;
            if (string.IsNullOrEmpty(romRoot)) return null;
            if (!string.Equals(cachedRomRoot, romRoot, StringComparison.Ordinal))
            {
                ClearTextureCache();
                cachedRomRoot = romRoot;
            }
            if (TextureCache.TryGetValue(key, out var cached) && cached != null)
                return cached;
            if (MissingKeys.Contains(key))
                return null;

            if (!LovePlusInventoryPanelUi.TryReadPicture(romRoot, key, out var pngBytes) || pngBytes == null)
            {
                MissingKeys.Add(key);
                return null;
            }

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(pngBytes, markNonReadable: true))
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(tex);
                else UnityEngine.Object.DestroyImmediate(tex);
                MissingKeys.Add(key);
                return null;
            }
            tex.name = Path.GetFileNameWithoutExtension(key);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = bilinear ? FilterMode.Bilinear : FilterMode.Point;
            TextureCache[key] = tex;
            return tex;
        }

        public static Texture2D LoadGuideSilhouette(int guideId) => LoadTexture(GuideSilhouetteKey(guideId), bilinear: true);
        public static Texture2D LoadGuideIcon(int guideId) => LoadTexture(GuideIconKey(guideId), bilinear: true);

        public static void ClearTextureCache()
        {
            foreach (var kv in TextureCache)
            {
                if (kv.Value == null) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(kv.Value);
                else UnityEngine.Object.DestroyImmediate(kv.Value);
            }
            TextureCache.Clear();
            MissingKeys.Clear();
            cachedRomRoot = null;
        }

        // ---- Original TRB (STRI/STRB/CDEI/CDEB/INDX) text table loader for 0xc000 / 0xc001 ----
        private static bool trbLoaded;
        private static string[] trbTableC000;
        private static string[] trbTableC001;

        public static void ResetTrbCache()
        {
            trbLoaded = false;
            trbTableC000 = null;
            trbTableC001 = null;
        }

        private static void EnsureTrbLoaded()
        {
            if (trbLoaded) return;
            trbLoaded = true;
            byte[] data = null;
            if (!LovePlusResources.TryReadRawRomBytes("romfs/SystemData/TextResource/textresource_jpn.trb", out data) ||
                data == null || data.Length < 64)
            {
                LovePlusResources.TryReadRawRomBytes("romfs-base/SystemData/TextResource/textresource_jpn.trb", out data);
            }
            if (data == null || data.Length < 64) return;
            try
            {
                var reader = new TrbReader(data);
                trbTableC000 = reader.ReadTable(0xc000);
                trbTableC001 = reader.ReadTable(0xc001);
            }
            catch (Exception error)
            {
                Debug.LogWarning("LOVEPLUS_DOKODEMO_TRB_LOAD_FAILED: " + error.Message);
            }
        }

        public static string GetSystemText(int indexC000, string fallback)
        {
            EnsureTrbLoaded();
            if (trbTableC000 != null && indexC000 >= 0 && indexC000 < trbTableC000.Length &&
                !string.IsNullOrEmpty(trbTableC000[indexC000]))
            {
                return trbTableC000[indexC000];
            }
            return fallback;
        }

        public static string GetGuideName(int guideId)
        {
            var clamped = Mathf.Clamp(guideId, 1, 46);
            return GetSystemText(60 + clamped, $"姿势 {clamped}");
        }

        public static string GetGuideDescription(int guideId)
        {
            var clamped = Mathf.Clamp(guideId, 1, 46);
            return GetSystemText(3 + clamped, $"姿势 #{clamped} 拍摄引导。");
        }

        public static string GetOptionLabel(int indexC001, string fallback)
        {
            EnsureTrbLoaded();
            if (trbTableC001 != null && indexC001 >= 0 && indexC001 < trbTableC001.Length &&
                !string.IsNullOrEmpty(trbTableC001[indexC001]))
            {
                return trbTableC001[indexC001];
            }
            return fallback;
        }

        private sealed class TrbReader
        {
            private readonly byte[] data;
            private readonly Dictionary<string, (int Offset, int Length)> chunks =
                new Dictionary<string, (int, int)>(StringComparer.Ordinal);

            public TrbReader(byte[] raw)
            {
                data = raw;
                var cursor = 0;
                while (cursor + 8 <= data.Length)
                {
                    var tag = Encoding.ASCII.GetString(data, cursor, 4);
                    var len = BitConverter.ToInt32(data, cursor + 4);
                    var end = cursor + 8 + len;
                    if (len < 0 || end > data.Length) break;
                    chunks[tag] = (cursor + 8, len);
                    cursor = end;
                    if (tag == "INDX") break;
                }
            }

            public string[] ReadTable(int category)
            {
                if (!chunks.TryGetValue("INDX", out var indx) ||
                    !chunks.TryGetValue("STRI", out var stri) ||
                    !chunks.TryGetValue("STRB", out var strb) ||
                    !chunks.TryGetValue("CDEI", out var cdei) ||
                    !chunks.TryGetValue("CDEB", out var cdeb))
                {
                    return null;
                }

                var groupPtrPos = indx.Offset + (category >> 8) * 4;
                if (groupPtrPos + 4 > indx.Offset + indx.Length) return null;
                var group = BitConverter.ToInt32(data, groupPtrPos);
                if (group <= 0 || group + 4 > indx.Length) return null;
                var count = BitConverter.ToInt32(data, indx.Offset + group);
                var low = category & 255;
                if (low >= count) return null;
                var rel = BitConverter.ToInt32(data, indx.Offset + group + 4 + low * 4);
                var tablePos = indx.Offset + group + rel;
                if (tablePos + 4 > indx.Offset + indx.Length) return null;
                var length = BitConverter.ToInt32(data, tablePos);
                if (length < 0 || tablePos + 4 + length * 2 > indx.Offset + indx.Length) return null;

                var result = new string[length];
                for (var i = 0; i < length; i++)
                {
                    var sid = BitConverter.ToUInt16(data, tablePos + 4 + i * 2);
                    result[i] = DecodeString(sid, stri, strb, cdei, cdeb);
                }
                return result;
            }

            private string DecodeString(
                int stringId,
                (int Offset, int Length) stri,
                (int Offset, int Length) strb,
                (int Offset, int Length) cdei,
                (int Offset, int Length) cdeb)
            {
                var metaPos = stri.Offset + stringId * 8;
                if (metaPos + 8 > stri.Offset + stri.Length) return string.Empty;
                var offset = BitConverter.ToInt32(data, metaPos);
                var flag = BitConverter.ToUInt16(data, metaPos + 6);
                if (flag == 2) return string.Empty;

                var poolStart = strb.Offset + offset;
                var poolEnd = strb.Offset + strb.Length;
                if (poolStart < strb.Offset || poolStart >= poolEnd) return string.Empty;

                if (flag == 1)
                {
                    var zero = Array.IndexOf(data, (byte)0, poolStart, poolEnd - poolStart);
                    if (zero < 0) zero = poolEnd;
                    return Encoding.UTF8.GetString(data, poolStart, zero - poolStart);
                }
                if (flag != 0) return string.Empty;

                var sb = new StringBuilder(32);
                var p = poolStart;
                while (p < poolEnd && data[p] != 0)
                {
                    int code = data[p++];
                    if ((code & 128) != 0)
                    {
                        if (p >= poolEnd) break;
                        code = ((code & 127) << 8) | data[p++];
                    }
                    var glyphPos = cdei.Offset + code * 2;
                    if (glyphPos + 2 > cdei.Offset + cdei.Length) break;
                    var glyphOff = BitConverter.ToUInt16(data, glyphPos);
                    var gStart = cdeb.Offset + glyphOff;
                    var gEnd = cdeb.Offset + cdeb.Length;
                    if (gStart >= gEnd) break;
                    var gZero = Array.IndexOf(data, (byte)0, gStart, gEnd - gStart);
                    if (gZero < 0) gZero = gEnd;
                    sb.Append(Encoding.UTF8.GetString(data, gStart, gZero - gStart));
                }
                return sb.ToString();
            }
        }

        // ---- Original 3DS Composite Widget Builders (with press visual shift keeping fixed hit rect) ----

        public sealed class PressOffsetVisual : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
        {
            public RectTransform Visual;
            public Vector2 Offset = new Vector2(1.5f, -1.5f);
            private Vector2 restPos;
            private bool initialized;

            private void EnsureRest()
            {
                if (!initialized && Visual != null)
                {
                    restPos = Visual.anchoredPosition;
                    initialized = true;
                }
            }

            public void OnPointerDown(PointerEventData eventData)
            {
                EnsureRest();
                if (Visual != null) Visual.anchoredPosition = restPos + Offset;
            }

            public void OnPointerUp(PointerEventData eventData)
            {
                if (initialized && Visual != null) Visual.anchoredPosition = restPos;
            }

            public void OnPointerExit(PointerEventData eventData)
            {
                if (initialized && Visual != null) Visual.anchoredPosition = restPos;
            }

            private void OnDisable()
            {
                if (initialized && Visual != null) Visual.anchoredPosition = restPos;
            }
        }

        public static RawImage AddRawLayer(
            Transform parent, string name, Texture2D tex, Vector2 pos, Vector2 size,
            Color? tint = null, bool flipX = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
            if (flipX) rect.localScale = new Vector3(-1f, 1f, 1f);
            var raw = go.GetComponent<RawImage>();
            raw.texture = tex;
            raw.color = tint ?? Color.white;
            raw.raycastTarget = false;
            return raw;
        }

        private static (Button Button, RectTransform Visual) CreateButtonHost(
            Transform parent, string name, Vector2 pos, Vector2 hitSize, Action onClick, bool interactable = true)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = pos;
            rect.sizeDelta = hitSize;

            var hit = go.GetComponent<Image>();
            hit.color = Color.clear;
            hit.raycastTarget = true;

            var btn = go.GetComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.interactable = interactable;
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            var visGo = new GameObject("Visual", typeof(RectTransform));
            visGo.transform.SetParent(go.transform, false);
            var visRect = (RectTransform)visGo.transform;
            visRect.anchorMin = visRect.anchorMax = visRect.pivot = new Vector2(0.5f, 0.5f);
            visRect.anchoredPosition = Vector2.zero;
            visRect.sizeDelta = hitSize;

            if (interactable)
            {
                var press = go.AddComponent<PressOffsetVisual>();
                press.Visual = visRect;
            }
            return (btn, visRect);
        }

        /// <summary>Original Lyt_De0100 camera shutter button (De_Camera_shadow + De_Camera_base + charcoal De_Camera_icon).</summary>
        public static Button CreateCameraShutterButton(
            Transform parent, Font font, string name, Vector2 pos, float size, Action onClick)
        {
            var (btn, vis) = CreateButtonHost(parent, name, pos, new Vector2(size, size), onClick);
            var sh = LoadTexture(CameraShadow);
            var ba = LoadTexture(CameraBase);
            var ic = LoadTexture(CameraIcon);
            if (ba != null && ic != null)
            {
                if (sh != null) AddRawLayer(vis, "Shadow", sh, Vector2.zero, new Vector2(size, size));
                AddRawLayer(vis, "Base", ba, Vector2.zero, new Vector2(size, size));
                // Original Pic_Cr_icon uses dark charcoal vertex tint over white alpha-masked camera icon.
                AddRawLayer(vis, "Icon", ic, Vector2.zero, new Vector2(size, size), new Color32(52, 52, 52, 255));
            }
            else
            {
                // Fallback only when ROM images/all is absent (e.g., offline smoke test).
                var card = LovePlusWindowFrame.Create(vis, "ShutterFallback", LovePlusWindowStyle.ItemPopupPlus, Vector2.zero, new Vector2(size, size));
                card.raycastTarget = false;
                var lblGo = new GameObject("FallbackLabel", typeof(RectTransform), typeof(Text));
                lblGo.transform.SetParent(vis, false);
                var lr = (RectTransform)lblGo.transform;
                lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = Vector2.zero; lr.offsetMax = Vector2.zero;
                var txt = lblGo.GetComponent<Text>();
                LovePlusFonts.Bind(txt, font);
                txt.text = "撮影する";
                txt.fontSize = 13;
                txt.alignment = TextAnchor.MiddleCenter;
                txt.color = LovePlusTitleBar.TitleColor;
                txt.raycastTarget = false;
            }
            return btn;
        }

        /// <summary>Original Lyt_De0100 ON | OFF guide toggle (De_btn_base + sliding De_btn_on + De_btn_lite).</summary>
        public static Button CreateGuideToggle(
            Transform parent, Font font, string name, Vector2 pos, Vector2 size, bool isOn, Action onToggle)
        {
            var (btn, vis) = CreateButtonHost(parent, name, pos, size, onToggle);
            var ba = LoadTexture(ToggleBase);
            var onTex = LoadTexture(ToggleOn);
            var lite = LoadTexture(ToggleLite);
            if (ba != null && onTex != null && lite != null)
            {
                AddRawLayer(vis, "Base", ba, Vector2.zero, size);
                var pillW = size.x * (46f / 102f);
                var pillH = size.y * (22f / 30f);
                var pillOffsetX = size.x * (24f / 102f);
                AddRawLayer(vis, "OnPill", onTex, new Vector2(isOn ? -pillOffsetX : pillOffsetX, 0f), new Vector2(pillW, pillH));
                AddRawLayer(vis, "LiteText", lite, Vector2.zero, size);
            }
            else
            {
                var bg = vis.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                bg.Configure(4f);
                bg.color = Color.white;
                bg.raycastTarget = false;
                var pillGo = new GameObject("Pill", typeof(RectTransform), typeof(LovePlusRoundedRectGraphic));
                pillGo.transform.SetParent(vis, false);
                var pr = (RectTransform)pillGo.transform;
                pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(0.5f, 0.5f);
                pr.sizeDelta = new Vector2(size.x * 0.46f, size.y - 4f);
                pr.anchoredPosition = new Vector2(isOn ? -size.x * 0.24f : size.x * 0.24f, 0f);
                var pg = pillGo.GetComponent<LovePlusRoundedRectGraphic>();
                pg.Configure(3f);
                pg.color = new Color32(132, 224, 228, 255);
                pg.raycastTarget = false;
                var lblGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
                lblGo.transform.SetParent(vis, false);
                var lr = (RectTransform)lblGo.transform;
                lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = Vector2.zero; lr.offsetMax = Vector2.zero;
                var txt = lblGo.GetComponent<Text>();
                LovePlusFonts.Bind(txt, font);
                txt.text = "ON    OFF";
                txt.fontSize = 11;
                txt.alignment = TextAnchor.MiddleCenter;
                txt.color = LovePlusTitleBar.TitleColor;
                txt.raycastTarget = false;
            }
            return btn;
        }

        /// <summary>Original Com_M_Sel_Btn_* cyan rounded-square icon button (pose list, pose help, 50音/日付, mask tools).</summary>
        public static Button CreateSquareIconButton(
            Transform parent, Font font, string name, Vector2 pos, float size,
            string iconKey, string fallbackLabel, Action onClick, bool selected = false, bool interactable = true)
        {
            var (btn, vis) = CreateButtonHost(parent, name, pos, new Vector2(size, size), onClick, interactable);
            var tint = interactable ? Color.white : (Color)new Color32(185, 185, 185, 180);
            var sh = LoadTexture(SquareBtnShadow);
            var ba = LoadTexture(SquareBtnBase);
            var gl = LoadTexture(SquareBtnGloss);
            var ef = LoadTexture(SquareBtnEffect);
            var ic = LoadTexture(iconKey);
            if (ba != null && ic != null)
            {
                // Original Com_M_Sel_Btn is 48x48 with 32x32 centered icon; Shadow opaque core (8..36) aligns behind Base (10..38) at (+2, -2).
                var scale = size / 36f;
                var frameSz = 48f * scale;
                var iconSz = 32f * scale;
                var shTint = new Color(tint.r, tint.g, tint.b, tint.a * 0.52f);
                if (sh != null) AddRawLayer(vis, "Shadow", sh, new Vector2(2f * scale, -2f * scale), new Vector2(frameSz, frameSz), shTint);
                if (selected && ef != null) AddRawLayer(vis, "Effect", ef, Vector2.zero, new Vector2(frameSz * 1.08f, frameSz * 1.08f), new Color32(119, 255, 255, 255));
                AddRawLayer(vis, "Base", ba, Vector2.zero, new Vector2(frameSz, frameSz), tint);
                AddRawLayer(vis, "Icon", ic, Vector2.zero, new Vector2(iconSz, iconSz), tint);
                if (gl != null) AddRawLayer(vis, "Gloss", gl, Vector2.zero, new Vector2(frameSz, frameSz), tint);
            }
            else
            {
                var bg = vis.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                bg.Configure(4f);
                bg.color = selected ? LovePlusTexturedButton.HighlightBorderColor : (Color)new Color32(158, 210, 216, 255);
                bg.raycastTarget = false;
                var lblGo = new GameObject("Fallback", typeof(RectTransform), typeof(Text));
                lblGo.transform.SetParent(vis, false);
                var lr = (RectTransform)lblGo.transform;
                lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = Vector2.zero; lr.offsetMax = Vector2.zero;
                var txt = lblGo.GetComponent<Text>();
                LovePlusFonts.Bind(txt, font);
                txt.text = fallbackLabel;
                txt.fontSize = 10;
                txt.alignment = TextAnchor.MiddleCenter;
                txt.color = Color.white;
                txt.raycastTarget = false;
            }
            return btn;
        }

        /// <summary>Updates interactable state and visual tint in-place (e.g. Mask Editor Undo/Redo buttons).</summary>
        public static void SetSquareButtonInteractable(Button btn, bool interactable)
        {
            if (btn == null) return;
            btn.interactable = interactable;
            var tint = interactable ? Color.white : (Color)new Color32(185, 185, 185, 180);
            var shTint = new Color(tint.r, tint.g, tint.b, tint.a * 0.52f);
            var raws = btn.GetComponentsInChildren<RawImage>(includeInactive: true);
            for (var i = 0; i < raws.Length; i++)
            {
                var r = raws[i];
                if (r == null) continue;
                r.color = string.Equals(r.gameObject.name, "Shadow", StringComparison.Ordinal) ? shTint : tint;
            }
            var press = btn.GetComponent<PressOffsetVisual>();
            if (interactable && press == null)
            {
                var vis = btn.transform.Find("Visual") as RectTransform;
                if (vis != null)
                {
                    press = btn.gameObject.AddComponent<PressOffsetVisual>();
                    press.Visual = vis;
                }
            }
            if (press != null) press.enabled = interactable;
        }

        /// <summary>Original De_btn_02_* cyan glossy circular icon button (Photo Action & Timeline Spot popups).</summary>
        public static Button CreateRoundIconButton(
            Transform parent, Font font, string name, Vector2 pos, float size,
            string iconKey, string fallbackLabel, Action onClick)
        {
            var (btn, vis) = CreateButtonHost(parent, name, pos, new Vector2(size, size), onClick);
            var sh = LoadTexture(RoundBtnShadow);
            var ba = LoadTexture(RoundBtnBase);
            var gl = LoadTexture(RoundBtnGloss);
            var ic = LoadTexture(iconKey);
            if (ba != null && ic != null)
            {
                if (sh != null) AddRawLayer(vis, "Shadow", sh, new Vector2(0.5f, -0.5f), new Vector2(size, size), new Color32(255, 255, 255, 130));
                AddRawLayer(vis, "Base", ba, Vector2.zero, new Vector2(size, size));
                var iconSz = size * (30f / 38f);
                AddRawLayer(vis, "Icon", ic, Vector2.zero, new Vector2(iconSz, iconSz));
                if (gl != null) AddRawLayer(vis, "Gloss", gl, Vector2.zero, new Vector2(size, size));
            }
            else
            {
                var bg = vis.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                bg.Configure(size * 0.5f);
                bg.color = new Color32(158, 210, 216, 255);
                bg.raycastTarget = false;
                var lblGo = new GameObject("Fallback", typeof(RectTransform), typeof(Text));
                lblGo.transform.SetParent(vis, false);
                var lr = (RectTransform)lblGo.transform;
                lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = Vector2.zero; lr.offsetMax = Vector2.zero;
                var txt = lblGo.GetComponent<Text>();
                LovePlusFonts.Bind(txt, font);
                txt.text = fallbackLabel;
                txt.fontSize = 10;
                txt.alignment = TextAnchor.MiddleCenter;
                txt.color = Color.white;
                txt.raycastTarget = false;
            }
            return btn;
        }

        /// <summary>
        /// Resolution-independent HD redrawn circular arrow (<see cref="LovePlusGalleryArrowGraphic"/>) when HD UI
        /// is enabled, automatically falling back to the original 3DS <c>Com_Btn_Arrow01_L</c> texture when disabled.
        /// </summary>
        public static Button CreateCircularArrowButton(
            Transform parent, string name, Vector2 pos, float size, bool right, Action onClick, bool interactable = true)
        {
            var hitSz = Mathf.Max(size, 28f);
            var (btn, vis) = CreateButtonHost(parent, name, pos, new Vector2(hitSz, hitSz), onClick, interactable);
            var origTex = LoadTexture(ArrowCircleLeft);

            RawImage origImg = null;
            if (origTex != null)
                origImg = AddRawLayer(vis, "OriginalArrow", origTex, Vector2.zero, new Vector2(size, size), Color.white, flipX: right);

            var hdGo = new GameObject("HDArrow", typeof(RectTransform), typeof(CanvasRenderer), typeof(LovePlusGalleryArrowGraphic));
            hdGo.transform.SetParent(vis, false);
            var hdRect = (RectTransform)hdGo.transform;
            hdRect.anchorMin = hdRect.anchorMax = hdRect.pivot = new Vector2(0.5f, 0.5f);
            hdRect.anchoredPosition = Vector2.zero;
            hdRect.sizeDelta = new Vector2(size, size);
            var hdGraphic = hdGo.GetComponent<LovePlusGalleryArrowGraphic>();
            hdGraphic.Configure(right);
            hdGraphic.raycastTarget = false;

            var visualState = btn.gameObject.AddComponent<CircularArrowVisual>();
            visualState.Initialize(btn, origImg, hdGraphic, interactable);
            return btn;
        }

        private sealed class CircularArrowVisual : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
        {
            private Button button;
            private RawImage original;
            private LovePlusGalleryArrowGraphic highDefinition;
            private bool isInteractable;
            private bool pressed;

            public void Initialize(Button owner, RawImage orig, LovePlusGalleryArrowGraphic hd, bool interactable)
            {
                button = owner;
                original = orig;
                highDefinition = hd;
                isInteractable = interactable;
                Refresh();
            }

            public void OnPointerDown(PointerEventData eventData) { pressed = button != null && button.IsInteractable(); Refresh(); }
            public void OnPointerUp(PointerEventData eventData) { pressed = false; Refresh(); }
            public void OnPointerExit(PointerEventData eventData) { pressed = false; Refresh(); }
            private void OnEnable() { LovePlusHighDefinitionUi.Changed += Refresh; Refresh(); }
            private void OnDisable() { LovePlusHighDefinitionUi.Changed -= Refresh; pressed = false; }

            private void Refresh()
            {
                if (highDefinition == null) return;
                var useHd = LovePlusHighDefinitionUi.Enabled || original == null;
                if (original != null) original.gameObject.SetActive(!useHd);
                highDefinition.gameObject.SetActive(useHd);
                var alpha = isInteractable ? 1f : 0.37f;
                var tint = pressed ? new Color(0.65f, 0.88f, 0.94f, alpha) : new Color(1f, 1f, 1f, alpha);
                if (original != null) original.color = tint;
                highDefinition.color = tint;
            }
        }

        /// <summary>Original De_Btn_RL_* cyan square stepper button (< / >) used in PhotoInfo & CourseMeta.</summary>
        public static Button CreateCyanStepperButton(
            Transform parent, Font font, string name, Vector2 pos, float size, bool right, Action onClick)
        {
            var (btn, vis) = CreateButtonHost(parent, name, pos, new Vector2(size, size), onClick);
            var sh = LoadTexture(StepperShadow);
            var ba = LoadTexture(StepperBase);
            var gl = LoadTexture(StepperGloss);
            var ar = LoadTexture(right ? StepperRight : StepperLeft);
            if (ba != null && ar != null)
            {
                // Original De_Btn_RL_base/shadow/gloss are 30x30 with their 24x24 cyan button anchored at top-left (0..24, 0..24);
                // Lyt_De0210 places them at (+3, -3) so the 24x24 cyan face aligns pixel-center with De_Btn_L/R at (0, 0).
                var scale = size / 24f;
                var frameSz = 30f * scale;
                var frameOffset = new Vector2(3f * scale, -3f * scale);
                if (sh != null) AddRawLayer(vis, "Shadow", sh, frameOffset, new Vector2(frameSz, frameSz), new Color32(255, 255, 255, 165));
                AddRawLayer(vis, "Base", ba, frameOffset, new Vector2(frameSz, frameSz));
                AddRawLayer(vis, "Arrow", ar, Vector2.zero, new Vector2(14f * scale, 18f * scale));
                if (gl != null) AddRawLayer(vis, "Gloss", gl, frameOffset, new Vector2(frameSz, frameSz));
            }
            else
            {
                var bg = vis.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                bg.Configure(3f);
                bg.color = new Color32(158, 210, 216, 255);
                bg.raycastTarget = false;
                var lblGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
                lblGo.transform.SetParent(vis, false);
                var lr = (RectTransform)lblGo.transform;
                lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = Vector2.zero; lr.offsetMax = Vector2.zero;
                var txt = lblGo.GetComponent<Text>();
                LovePlusFonts.Bind(txt, font);
                txt.text = right ? ">" : "<";
                txt.fontSize = 11;
                txt.alignment = TextAnchor.MiddleCenter;
                txt.color = Color.white;
                txt.raycastTarget = false;
            }
            return btn;
        }

        /// <summary>Original De_Btn_he_* white pill button with blue '+' ornaments (used for 添加 & 编辑).</summary>
        public static Button CreateEditPillButton(
            Transform parent, Font font, string name, string label, Vector2 pos, Vector2 size, Action onClick, int fontSize = 11)
        {
            var (btn, vis) = CreateButtonHost(parent, name, pos, size, onClick);
            var sh = LoadTexture(EditPillShadow);
            var ba = LoadTexture(EditPillBase);
            if (ba != null)
            {
                // De_Btn_he_shadow is 78x38 whose opaque 64x24 core sits at (5..69, 5..29) = (-2, +2) from center;
                // shifting by (+2*sx, -2*sy) hides the dark core cleanly behind De_Btn_he_base leaving only soft bottom-right shadow.
                if (sh != null)
                {
                    var sx = size.x / 64f;
                    var sy = size.y / 24f;
                    AddRawLayer(vis, "Shadow", sh, new Vector2(2f * sx, -2f * sy),
                        new Vector2(78f * sx, 38f * sy), new Color32(255, 255, 255, 165));
                }
                AddRawLayer(vis, "Base", ba, Vector2.zero, size);
            }
            else
            {
                var bg = vis.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                bg.Configure(3f);
                bg.color = Color.white;
                bg.raycastTarget = false;
            }

            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            lblGo.transform.SetParent(vis, false);
            var lr = (RectTransform)lblGo.transform;
            lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one;
            lr.offsetMin = new Vector2(2f, 0f); lr.offsetMax = new Vector2(-2f, 0f);
            var txt = lblGo.GetComponent<Text>();
            LovePlusFonts.Bind(txt, font);
            txt.text = label;
            txt.fontSize = fontSize;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = LovePlusTitleBar.TitleColor;
            txt.raycastTarget = false;
            return btn;
        }

        /// <summary>Original 0100_num00..10_obj page counter (e.g. "1/6" or "01/25") with dot shadow.</summary>
        public static GameObject CreatePageCounter(
            Transform parent, Font font, string name, string text, Vector2 pos, float glyphSize = 20f)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = pos;
            rect.sizeDelta = new Vector2(100f, glyphSize);

            var testZero = LoadTexture(PageDigitKey(0));
            if (testZero != null)
            {
                var chars = text.Replace(" ", string.Empty);
                var step = glyphSize * 0.42f;
                var startX = -((chars.Length - 1) * step) * 0.5f;
                for (var i = 0; i < chars.Length; i++)
                {
                    var ch = chars[i];
                    var idx = ch >= '0' && ch <= '9' ? ch - '0' : ch == '/' ? 10 : -1;
                    if (idx < 0) continue;
                    var tex = LoadTexture(PageDigitKey(idx));
                    if (tex != null)
                        AddRawLayer(go.transform, $"Glyph_{i}", tex, new Vector2(startX + i * step, 0f), new Vector2(glyphSize, glyphSize));
                }
            }
            else
            {
                var lbl = go.AddComponent<Text>();
                LovePlusFonts.Bind(lbl, font);
                lbl.text = text;
                lbl.fontSize = 11;
                lbl.alignment = TextAnchor.MiddleCenter;
                lbl.color = LovePlusTitleBar.TitleColor;
                lbl.raycastTarget = false;
            }
            return go;
        }
    }
}
