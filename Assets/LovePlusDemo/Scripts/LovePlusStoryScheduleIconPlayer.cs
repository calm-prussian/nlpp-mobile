using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using LovePlus.UiAnimation;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed class LovePlusStoryScheduleIconPlayer : MonoBehaviour
    {
        private const string ExternalRelativeRoot = "ui/story-schedule";
        private const string AnimationTextureRoot = "LovePlusDemo/UI/Schedule/Animated/";
        private const int ConfirmedOutingIconId = 15;
        private const float AnimationFramesPerSecond = 60f;
        private static readonly byte[] OriginalCategoryIconIds =
        {
            38, 39, 13, 9, 10, 11, 12, 1, 2, 3, 4, 5, 6, 7, 8, 16,
            17, 18, 19, 20, 21, 22, 23, 24, 25, 27, 27, 28, 29, 30,
            31, 32, 33, 34, 35, 35, 35, 35, 45, 46, 44
        };
        private static readonly Dictionary<int, IconAsset> Assets = new Dictionary<int, IconAsset>();
        private static readonly HashSet<int> ReportedMissingIcons = new HashSet<int>();

        private Image target;
        private Image eventMarker;
        private IconAsset asset;
        private LovePlusUiAnimationClock clock;
        private int iconId = -1;
        private bool selected;
        private Color presentationColor = Color.white;

        public void Initialize(Image image, Image marker = null)
        {
            target = image != null ? image : throw new ArgumentNullException(nameof(image));
            target.preserveAspect = true;
            eventMarker = marker;
            if (eventMarker != null)
            {
                eventMarker.preserveAspect = true;
                eventMarker.raycastTarget = false;
                eventMarker.gameObject.SetActive(false);
            }
        }

        public void SetPresentationColor(Color color)
        {
            presentationColor = color;
            if (target != null && asset != null)
            {
                target.color = presentationColor;
            }
        }

        public void Show(LovePlusScheduleCandidate candidate, bool animate, bool confirmedOuting = false)
        {
            var nextIconId = confirmedOuting ? ConfirmedOutingIconId : IconIdFor(candidate);
            var changed = nextIconId != iconId;
            if (changed)
            {
                iconId = nextIconId;
                asset = LoadIcon(iconId);
                clock = asset == null
                    ? null
                    : new LovePlusUiAnimationClock(asset.FrameCount, asset.Loop);
            }

            if (target == null)
            {
                target = GetComponent<Image>();
            }
            RefreshEventMarker(candidate);
            if (asset == null || target == null)
            {
                if (target != null)
                {
                    target.sprite = null;
                    target.color = new Color(0.35f, 0.55f, 0.56f, 0.28f);
                }
                selected = animate;
                return;
            }

            target.color = presentationColor;
            if (changed || animate != selected)
            {
                if (animate)
                {
                    clock.Restart();
                }
                else
                {
                    clock.Pause();
                    clock.Seek(0f);
                }
            }
            selected = animate;
            ApplyFrame();
        }

        public void HideEventMarker()
        {
            if (eventMarker != null)
            {
                eventMarker.gameObject.SetActive(false);
            }
        }

        public static int IconIdFor(LovePlusScheduleCandidate candidate)
        {
            if (candidate == null)
            {
                throw new ArgumentNullException(nameof(candidate));
            }

            var category = candidate.Action.Category;
            var variant = candidate.Action.Variant;
            int iconId;
            if (category == 0x02 && variant >= 1 && variant <= 3)
            {
                iconId = 12 + variant;
            }
            else if (category == 0x22 && variant >= 4 && variant <= 6)
            {
                iconId = 31 + variant;
            }
            else if (category < OriginalCategoryIconIds.Length)
            {
                iconId = OriginalCategoryIconIds[category];
            }
            else
            {
                return -1;
            }

            // The original UI skips two intentionally transparent resource slots.
            if (iconId == 13)
            {
                return 14;
            }
            return iconId == 35 ? 36 : iconId;
        }

        // Native 0x310818 -> 0x545c90(category, 0) -> 0x007c4c2c[category] for static
        // Package_05246/Schedule (Calendar/Diary) icons: Scd_Acticon_L_13 is the outing
        // runner and Scd_Acticon_L_35 is ToDo, with no CmdJudge slot-skip remapping.
        public static int StaticDiaryIconIdFor(byte category) =>
            category < OriginalCategoryIconIds.Length ? OriginalCategoryIconIds[category] : -1;

        public static string EventFaceResourceFor(LovePlusScheduleCandidate candidate)
        {
            if (candidate == null)
            {
                throw new ArgumentNullException(nameof(candidate));
            }

            // FUN_006ce904 overrides the computed face marker for the four
            // selectable part-quest categories: 0x22 has no corner marker,
            // while 0x23/0x24/0x25 are always M/R/N respectively. The event's
            // resolved heroine is deliberately ignored at this UI boundary.
            switch (candidate.Action.Category)
            {
                case 0x22: return null;
                case 0x23: return "Scd_TimeLine_FaceIcon_M";
                case 0x24: return "Scd_TimeLine_FaceIcon_R";
                case 0x25: return "Scd_TimeLine_FaceIcon_N";
            }
            switch (candidate.EventState.SchedulePreviewMarker)
            {
                case 0: return "Scd_TimeLine_FaceIcon_M";
                case 1: return "Scd_TimeLine_FaceIcon_R";
                case 2: return "Scd_TimeLine_FaceIcon_N";
                case 3: return "Scd_TimeLine_FaceIcon_Q";
                default: return null;
            }
        }

        private void RefreshEventMarker(LovePlusScheduleCandidate candidate)
        {
            if (eventMarker == null)
            {
                return;
            }
            var resource = candidate.EventState.IsEvent
                ? EventFaceResourceFor(candidate)
                : null;
            eventMarker.sprite = string.IsNullOrWhiteSpace(resource)
                ? null
                : LovePlus.Content.LovePlusResources.Load<Sprite>($"LovePlusDemo/UI/Schedule/{resource}");
            eventMarker.gameObject.SetActive(eventMarker.sprite != null);
        }

        private void Update()
        {
            if (asset == null || clock == null || !clock.Playing)
            {
                return;
            }
            clock.Advance(Time.unscaledDeltaTime * AnimationFramesPerSecond / 60f);
            ApplyFrame();
        }

        private void ApplyFrame()
        {
            if (asset == null || target == null || clock == null)
            {
                return;
            }
            var textureIndex = asset.TextureChannel == null ? 0 : Mathf.Clamp(
                Mathf.RoundToInt(LovePlusUiAnimationEvaluator.Evaluate(asset.TextureChannel, clock.Frame)),
                0, asset.Frames.Length - 1);
            var frame = asset.Frames[textureIndex];
            if (target.sprite == frame) return;
            // Resolve only the frame about to be drawn, before the Image
            // rebuild can submit a low-resolution placeholder.
            LovePlusHighDefinitionUi.Resolve(frame.texture);
            target.sprite = frame;
        }

        private static IconAsset LoadIcon(int id)
        {
            if (Assets.TryGetValue(id, out var cached))
            {
                return cached;
            }

            try
            {
                if (id == ConfirmedOutingIconId)
                {
                    // The original 決定 badge is a single texture, without a CLTP track.
                    var confirmed = new IconAsset(1, false, null, new[] { LoadFrame("Scd_Acticon_L_15_01.png", false) });
                    Assets[id] = confirmed;
                    return confirmed;
                }
                var animationPath = ResolveAnimationPath(id);
                if (!File.Exists(animationPath))
                {
                    ReportMissing(id, animationPath);
                    return null;
                }

                var document = JsonConvert.DeserializeObject<LovePlusBclanDocument>(
                    File.ReadAllText(animationPath));
                var pai = document?.sections?.pai1;
                var channel = pai?.entries?
                    .SelectMany(entry => entry.tags ?? Array.Empty<LovePlusBclanTag>())
                    .Where(tag => tag.tag == "CLTP")
                    .SelectMany(tag => tag.entries ?? Array.Empty<LovePlusBclanChannel>())
                    .FirstOrDefault();
                if (pai == null || pai.frame_size <= 0 || channel == null ||
                    pai.textures == null || pai.textures.Length == 0)
                {
                    throw new InvalidDataException(
                        $"Action icon {id:00} does not contain a playable CLTP sequence.");
                }

                var frames = pai.textures.Select(textureName =>
                    LoadFrame(Path.GetFileNameWithoutExtension(textureName) + ".png", id == 1)).ToArray();

                var loaded = new IconAsset(pai.frame_size, pai.loop, channel, frames);
                Assets[id] = loaded;
                return loaded;
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is JsonException ||
                exception is InvalidDataException ||
                exception is ArgumentException)
            {
                if (ReportedMissingIcons.Add(id))
                {
                    Debug.LogWarning(
                        $"LOVEPLUS_STORY_SCHEDULE_ICON_UNAVAILABLE: icon={id:00}, " +
                        $"error={exception.Message}");
                }
                return null;
            }
        }

        private static Sprite LoadFrame(string pngName, bool flask)
        {
            var pngPath = ResolveTexturePath(pngName);
            if (!File.Exists(pngPath))
            {
                throw new FileNotFoundException(
                    $"Action icon texture is missing: {pngPath}", pngPath);
            }
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                name = Path.GetFileNameWithoutExtension(pngName),
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            if (!texture.LoadImage(File.ReadAllBytes(pngPath), true))
            {
                throw new InvalidDataException(
                    $"Action icon texture cannot be decoded: {pngPath}");
            }
            LovePlusHighDefinitionUi.RegisterExternalSource(texture, AnimationTextureRoot + texture.name);
            return Sprite.Create(
                texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f),
                texture.width);
        }

        private static string ResolveAnimationPath(int id)
        {
            var fileName = $"Pts_Action_Ico_{id:00}_Tag_Act00.bclan.json";
#if UNITY_EDITOR
            var romPath = Path.GetFullPath(Path.Combine(
                Application.dataPath,
                "..",
                "resource",
                "rom",
                ExternalRelativeRoot,
                "animations",
                fileName));
            if (File.Exists(romPath)) return romPath;
            var externalPath = Path.Combine(
                LovePlusExternalContentRoot.DefaultPath,
                ExternalRelativeRoot,
                "animations",
                fileName);
            if (File.Exists(externalPath)) return externalPath;
            var legacyPath = Path.GetFullPath(Path.Combine(
                Application.dataPath,
                "..",
                "resource",
                "ui",
                "animations",
                "partition0",
                "romfs",
                "Image",
                "Package_04172",
                "CmdJudge",
                "anim",
                fileName));
            return File.Exists(legacyPath) ? legacyPath : romPath;
#else
            return Path.Combine(
                LovePlusExternalContentRoot.DefaultPath,
                ExternalRelativeRoot,
                "animations",
                fileName);
#endif
        }

        private static string ResolveTexturePath(string pngName)
        {
#if UNITY_EDITOR
            var romPath = Path.GetFullPath(Path.Combine(
                Application.dataPath,
                "..",
                "resource",
                "rom",
                ExternalRelativeRoot,
                "textures",
                pngName));
            if (File.Exists(romPath)) return romPath;
            var externalPath = Path.Combine(
                LovePlusExternalContentRoot.DefaultPath,
                ExternalRelativeRoot,
                "textures",
                pngName);
            if (File.Exists(externalPath)) return externalPath;
            var legacyPath = Path.GetFullPath(Path.Combine(
                Application.dataPath,
                "..",
                "resource",
                "textures",
                "converted",
                "partition0",
                "romfs",
                "Image",
                "Package_04172",
                "CmdJudge",
                "timg",
                pngName));
            return File.Exists(legacyPath) ? legacyPath : romPath;
#else
            return Path.Combine(
                LovePlusExternalContentRoot.DefaultPath,
                ExternalRelativeRoot,
                "textures",
                pngName);
#endif
        }

        private static void ReportMissing(int id, string path)
        {
            if (ReportedMissingIcons.Add(id))
            {
                Debug.LogWarning(
                    $"LOVEPLUS_STORY_SCHEDULE_ICON_UNAVAILABLE: icon={id:00}, path={path}");
            }
        }

        private sealed class IconAsset
        {
            public IconAsset(
                int frameCount,
                bool loop,
                LovePlusBclanChannel textureChannel,
                Sprite[] frames)
            {
                FrameCount = frameCount;
                Loop = loop;
                TextureChannel = textureChannel;
                Frames = frames;
            }

            public int FrameCount { get; }
            public bool Loop { get; }
            public LovePlusBclanChannel TextureChannel { get; }
            public Sprite[] Frames { get; }
        }
    }
}
