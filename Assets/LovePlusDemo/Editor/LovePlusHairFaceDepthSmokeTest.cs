using System;
using LovePlus.Models;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusHairFaceDepthSmokeTest
    {
        // Forehead hair cards can sit fractionally behind the curved face after
        // skinning. At 3DS resolution that overlap covered a pixel; portrait
        // Android exposes the buried card as a detached tip.
        public static void RunFromCommandLine()
        {
            var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false, true)
            {
                name = "Textures__m_00_000_ha1"
            };
            texture.SetPixel(0, 0, Color.white);
            texture.Apply();
            var hairMaterial = new Material(Shader.Find("LovePlus/Character Unlit Hair"));
            hairMaterial.mainTexture = texture;
            hairMaterial.SetTexture("_HairSpecTex", Texture2D.blackTexture);
            hairMaterial.SetColor("_HairColor", Color.black);
            hairMaterial.SetColor("_HairFragmentPrimary", Color.white);
            hairMaterial.SetColor("_HairFragmentSecondary", Color.clear);
            hairMaterial.SetFloat("_HairCameraOffset", 0.002f);
            var faceMaterial = new Material(Shader.Find("Unlit/Color"));
            faceMaterial.color = new Color(1f, .65f, .55f, 1f);
            var face = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var hair = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var cameraObject = new GameObject("Hair face depth camera", typeof(Camera));
            var target = new RenderTexture(16, 16, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(16, 16, TextureFormat.RGBA32, false, true);
            var previous = RenderTexture.active;
            try
            {
                face.layer = hair.layer = 31;
                face.transform.position = new Vector3(0, 0, -.001f);
                hair.transform.position = Vector3.zero;
                face.GetComponent<Renderer>().sharedMaterial = faceMaterial;
                hair.GetComponent<Renderer>().sharedMaterial = hairMaterial;
                var camera = cameraObject.GetComponent<Camera>();
                camera.cullingMask = 1 << 31;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.magenta;
                camera.orthographic = true;
                camera.orthographicSize = .5f;
                camera.transform.position = new Vector3(0, 0, -2);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 16, 16), 0, 0);
                pixels.Apply();
                var center = pixels.GetPixel(8, 8);
                if (center.r > .08f || center.g > .08f || center.b > .08f)
                    throw new InvalidOperationException(
                        $"Forehead hair remained buried behind the face: {center}");
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(texture);
                UnityEngine.Object.DestroyImmediate(hairMaterial);
                UnityEngine.Object.DestroyImmediate(faceMaterial);
                UnityEngine.Object.DestroyImmediate(face);
                UnityEngine.Object.DestroyImmediate(hair);
                UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
            Debug.Log("LOVEPLUS_HAIR_FACE_DEPTH_OK");
        }
    }
}
