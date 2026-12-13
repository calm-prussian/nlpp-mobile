using System;
using System.Collections;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed class LovePlusTownMapWeatherUi : MonoBehaviour
    {
        [Serializable] private sealed class Sky
        {
            public int light, weather, season, wind;
            public uint[] colors;
            public int[] stars, cloud, overcast;
            public int rain, snow;
        }
        [Serializable] private sealed class Catalog { public Sky[] sky; public float[] cloudSpeeds; }
        private Catalog catalog;
        private LovePlusOriginalWebUi original;
        private LovePlusOriginalWebUi windUi;
        private LovePlusOriginalWebUi precipUi;
        private Image background;
        private Material cloudMaterial;
        private RectTransform authored;
        private RectTransform horizonPane;
        private RectTransform effects;
        private RectTransform windCanvas;
        private RectTransform precipCanvas;
        private RectTransform precipPart;
        private string precipLayoutName;
        private RectTransform[] particles;
        private int windStrength;
        private int weatherKind;
        private Vector2 lastHeaderSize;
        private Vector2 lastForegroundSize;
        public Color HorizonColor { get; private set; } = Color.black;
        public Color SeamColor { get; private set; } = Color.black;

        public void Build(DateTime date, int weather, int wind, RectTransform foreground)
        {
            catalog = JsonConvert.DeserializeObject<Catalog>(LovePlusResources.Load<TextAsset>("LovePlusDemo/UI/TownMap/presentation").text);
            windStrength = wind; weatherKind = weather; effects = foreground;
            background = gameObject.AddComponent<Image>();
            background.color = Color.black; background.raycastTarget = false;
            var shader = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/UIAdditive");
            if (shader == null) throw new InvalidOperationException("Weather luminance shader is missing.");
            cloudMaterial = new Material(shader) { name = "Original Weather Luminance Mask" };
            cloudMaterial.SetFloat("_MaskGain", 1);
            var season = LovePlusFriendModeHomeRoomResolver.SeasonIndexForMonth(date.Month);
            var light = LovePlusTownMapPresentationRules.Lighting(date);
            var sky = catalog.sky.Single(value => value.light == light && value.weather == weather &&
                value.season == season && value.wind == (wind == 0 ? 0 : 1));
            var zenithColor = NativeColor(sky.colors[0]);
            HorizonColor = NativeColor(sky.colors[1]);
            var seam = Color.Lerp(zenithColor, HorizonColor, 0.45f);
            if (weather != 0)
                seam = Color.Lerp(seam, seam * 0.86f, 0.75f);
            if (light == 0 || light == 5 || light == 6)
                seam = Color.Lerp(seam, new Color(0.05f, 0.10f, 0.24f, 1f), 0.35f);
            seam.a = 1f;
            SeamColor = seam;
            background.color = SeamColor;
            authored = LovePlusOriginalWebUi.Rect("Original Weather Animation", transform, Vector2.zero, new Vector2(400, 240));
            original = CreateUi(authored);
            var skyBackground = original.Part("Pts_Weather_Bg01", authored, Vector2.zero);
            skyBackground.SetAsFirstSibling();
            original.Pane(skyBackground, "Pic_Bg01").GetComponent<Image>().color = zenithColor;
            horizonPane = original.Pane(skyBackground, "Pic_Bg02");
            var horizonTint = HorizonColor;
            horizonTint.a *= weather != 0 ? 0.55f : 0.80f;
            horizonPane.GetComponent<Image>().color = horizonTint;
            windCanvas = LovePlusOriginalWebUi.Rect("Portrait Weather Foreground", effects, Vector2.zero, new Vector2(400, 240));
            windUi = CreateUi(windCanvas);
            var clouds = season == 1 ? "Summer" : season == 2 ? "Autumn" : "Spring";
            var cloudSet = season == 1 ? 1 : season == 2 ? 2 : 0;
            if (weather == 0)
            {
                for (var layer = 0; layer < 3; layer++)
                {
                    var part = Layer("Pts_Weather_Cld_" + clouds + (layer + 1).ToString("00"), sky.cloud[0] / 255f);
                    //58dc7c applies the third-layer night mask only to the summer cloud set.
                    if (layer == 2 && cloudSet == 1) part.GetComponent<CanvasGroup>().alpha *= sky.cloud[2] / 255f;
                    var player = original.Play(part, part.name + "_Tag_Act00");
                    player.PlaybackSpeed = catalog.cloudSpeeds[cloudSet * 9 + wind * 3 + layer];
                }
            }
            else
            {
                for (var layer = 1; layer <= 4; layer++)
                {
                    var part = Layer("Pts_Weather_Cld_Cloudy" + layer.ToString("00"), sky.overcast[layer - 1] / 255f);
                    if (layer <= 3) original.Play(part, part.name + "_Tag_Act00");
                }
                if (weather == 2 || weather == 3)
                {
                    var precipAlpha = (weather == 2 ? sky.rain : sky.snow) / 255f;
                    var headerLayerCount = weather == 2 ? 2 : 3;
                    var headerPrecipAlpha = weather == 2 ? precipAlpha * 0.38f : precipAlpha * 0.65f;
                    for (var layer = 1; layer <= headerLayerCount; layer++)
                    {
                        var part = Layer("Pts_Weather_" + (weather == 2 ? "Rain" : "Snow") + layer.ToString("00"), headerPrecipAlpha);
                        original.Play(part, part.name + "_Tag_Act00");
                    }
                    // 0x58d6b8 -> 0x8a7d3c overlays Pts_Weather_Llcd_Rain / Snow across the 3D map foreground.
                    precipCanvas = LovePlusOriginalWebUi.Rect("Portrait Weather Precipitation", effects, Vector2.zero, new Vector2(400, 240));
                    precipUi = CreateUi(precipCanvas);
                    precipLayoutName = "Pts_Weather_Llcd_" + (weather == 2 ? "Rain" : "Snow");
                    precipPart = precipUi.Part(precipLayoutName, precipCanvas, Vector2.zero,
                        include: paneName => weather != 2 || paneName != "Pic_Rain03",
                        configure: (pane, rect) =>
                        {
                            if (pane.name == "Nul_Rain" || pane.name == "Nul_Snow")
                                rect.anchoredPosition = Vector2.zero;
                        });
                    precipPart.gameObject.AddComponent<CanvasGroup>().alpha = weather == 2 ? precipAlpha * 0.42f : precipAlpha * 0.80f;
                    foreach (var image in precipPart.GetComponentsInChildren<LovePlusTextureScrollImage>(true))
                        image.NativeUv = LovePlusTownMapWeatherUv.Get(precipLayoutName, image.name);
                    precipUi.Play(precipPart, precipLayoutName + "_Tag_Act00");
                }
            }
            var night = Layer("Pts_Weather_Night_Efe", 1);
            foreach (var pair in new[] { "Pic_Star01", "Pic_Star02", "Pic_Night_Efe01", "Pic_Night_Efe02" }.Select((name, index) => (name, index)))
            {
                var image = original.Pane(night, pair.name).GetComponent<Image>();
                var color = NativeColor(sky.colors[2]); color.a = sky.stars[pair.index] / 255f;
                image.color = color;
            }
            if (wind != 0 && weather < 2) StartCoroutine(Wind(season, wind, date));
            Resize();
        }

        private static LovePlusOriginalWebUi CreateUi(RectTransform root)
        {
            var ui = root.gameObject.AddComponent<LovePlusOriginalWebUi>();
            ui.ConfigureResourceRoot("LovePlusDemo/UI/TownMap/", true);
            return ui;
        }

        private static void Remove(RectTransform root)
        {
            if (root == null) return;
            root.gameObject.SetActive(false);
            Destroy(root.gameObject);
        }

        private IEnumerator Wind(int season, int strength, DateTime date)
        {
            var random = new ScenarioGameState(); random.BindRandomStream(ScenarioRandomStream.FromLocalClock(date));
            var texture = season == 0 ? "Weather_Llcd_Sakura" : season >= 2 ? "Weather_Llcd_DeadLeaf" : "Weather_Llcd_Leaf";
            // Native initializes all12; weak wind renders only the first6.
            particles = new RectTransform[12];
            for (var index = 0; index < particles.Length; index++)
            {
                particles[index] = windUi.Part("Pts_Weather_Llcd_Wind", windCanvas, Vector2.zero);
                for (var pane = 1; pane <= 3; pane++) windUi.SetTexture(particles[index], "Pic_Wind" + pane.ToString("00"), texture);
                particles[index].gameObject.SetActive(false);
            }
            Resize();
            var elapsedFrames = 0;
            var accumulated = 0f;
            while (isActiveAndEnabled)
            {
                accumulated += Time.unscaledDeltaTime;
                while (accumulated >= 1f / 60)
                {
                    accumulated -= 1f / 60;
                    elapsedFrames++;
                    //592fb0 samples its private threshold on every native tick,
                    // then59c048 initializes all12 objects, even with weak wind.
                    var threshold = 30 + random.NextRandom(15);
                    if (elapsedFrames / 60 < threshold) continue;
                    elapsedFrames = 0;
                    for (var index = 0; index < particles.Length; index++)
                    {
                        var delay = (index * 10 + random.NextRandom(17)) / 60f;
                        var variant = (int)random.NextRandom(3);
                        var speed = 1 + random.NextRandom(10) * .1f * 1.5f;
                        var angle = -15 * random.NextRandom(8);
                        if (strength != 1 || index < 6)
                            StartCoroutine(Gust(particles[index], delay, variant,
                                speed * (strength == 1 ? 1 : 1.5f), angle));
                    }
                }
                yield return null;
            }
        }

        private IEnumerator Gust(RectTransform part, float delay, int variant, float speed, float angle)
        {
            yield return new WaitForSecondsRealtime(delay);
            for (var pane = 0; pane < 3; pane++) windUi.SetVisible(part, "Pic_Wind" + (pane + 1).ToString("00"), pane == variant);
            part.gameObject.SetActive(true); part.localEulerAngles = new Vector3(0, 0, angle);
            var player = windUi.Play(part, "Pts_Weather_Llcd_Wind_Tag_Act0" + variant);
            player.PlaybackSpeed = speed;
            while (!player.Finished) yield return null;
            part.gameObject.SetActive(false);
        }

        private RectTransform Layer(string name, float alpha)
        {
            var part = original.Part(name, authored, Vector2.zero);
            part.gameObject.AddComponent<CanvasGroup>().alpha = alpha;
            foreach (var image in part.GetComponentsInChildren<LovePlusTextureScrollImage>(true))
            {
                image.NativeUv = LovePlusTownMapWeatherUv.Get(name, image.name);
                // Original grayscale cloud/star texels are intensity masks,
                // not opaque black-backed photographs. Rain/snow keep RGBA.
                if (name.StartsWith("Pts_Weather_Cld_", StringComparison.Ordinal) || name == "Pts_Weather_Night_Efe")
                    image.material = cloudMaterial;
            }
            return part;
        }
        private static Color NativeColor(uint value) => new Color32((byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24));
        public void Resize()
        {
            if (authored == null) return;
            var size = ((RectTransform)transform).rect.size;
            var fgSize = effects != null ? effects.rect.size : size;
            lastHeaderSize = size;
            lastForegroundSize = fgSize;
            if (size.x > 0 && size.y > 0)
            {
                // Top-align the 400x240 sky canvas inside the compact header banner so clouds/stars stay visible,
                // and fit the horizon gradient pane to the visible banner height.
                var weatherScale = Mathf.Max(size.x / 400f, size.y / 240f);
                authored.localScale = Vector3.one * weatherScale;
                authored.anchoredPosition = new Vector2(0f, (size.y - 240f * weatherScale) * 0.5f);
                if (horizonPane != null)
                {
                    var visibleAuthorHeight = Mathf.Clamp(size.y / weatherScale, 40f, 240f);
                    var horizonHeight = visibleAuthorHeight * 0.50f;
                    var bottomY = 120f - visibleAuthorHeight;
                    horizonPane.sizeDelta = new Vector2(400f, horizonHeight);
                    horizonPane.anchoredPosition = new Vector2(0f, bottomY + horizonHeight * 0.5f);
                }
            }
            if (fgSize.x <= 0) return;
            var scale = fgSize.x / 400f;
            if (precipCanvas != null && precipPart != null && fgSize.y > 0)
            {
                // Cover 100% of the 3D map viewport (with rotation margin) and space rain tiles naturally.
                precipCanvas.localScale = Vector3.one * scale;
                precipCanvas.anchoredPosition = Vector2.zero;
                var tilePitch = weatherKind == 2 ? 200f : 144f;
                var tileCols = weatherKind == 2 ? 2.5f : 3.5f;
                var logicalWidth = Mathf.Max(700f, fgSize.x / scale + 160f);
                var logicalHeight = fgSize.y / scale + 160f;
                var tileRows = Mathf.Max(4, Mathf.CeilToInt(logicalHeight / tilePitch));
                var paneHeight = tileRows * tilePitch;
                foreach (var image in precipPart.GetComponentsInChildren<LovePlusTextureScrollImage>(true))
                {
                    var baseUv = LovePlusTownMapWeatherUv.Get(precipLayoutName, image.name);
                    var targetSize = new Vector2(logicalWidth, paneHeight);
                    if (precipUi != null) precipUi.SetSize(precipPart, image.name, targetSize);
                    else image.rectTransform.sizeDelta = targetSize;
                    image.NativeUv = new Rect(baseUv.x, 1f - tileRows, tileCols, tileRows);
                }
            }
            if (windCanvas == null) return;
            // Keep each original 400x240 particle trajectory at width scale;
            // distribute origins vertically across the 3D map viewport.
            windCanvas.localScale = Vector3.one * scale;
            windCanvas.anchoredPosition = Vector2.zero;
            var travel = Mathf.Max(0, fgSize.y / scale - 240);
            if (particles != null)
                for (var index = 0; index < particles.Length; index++)
                    particles[index].anchoredPosition = new Vector2(0,
                        Mathf.Lerp(travel / 2, -travel / 2, index / (float)(windStrength == 1 ? 5 : 11)));
        }
        private void LateUpdate()
        {
            var size = ((RectTransform)transform).rect.size;
            var fgSize = effects != null ? effects.rect.size : size;
            if (size != lastHeaderSize || fgSize != lastForegroundSize)
                Resize();
        }
        private void OnRectTransformDimensionsChange() => Resize();
        private void OnDestroy()
        {
            Remove(windCanvas);
            Remove(precipCanvas);
            if (cloudMaterial != null) Destroy(cloudMaterial);
        }
    }
}
