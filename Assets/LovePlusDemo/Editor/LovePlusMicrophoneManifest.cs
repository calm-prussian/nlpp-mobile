#if UNITY_EDITOR && UNITY_ANDROID
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor.Android;

namespace LovePlus.Demo.Editor
{
    /// <summary>
    /// Declares RECORD_AUDIO permission and optional android.hardware.microphone feature
    /// so runtime microphone blowing and offline speech recognition work on Android devices
    /// while remaining installable on hardware without a microphone.
    /// </summary>
    public sealed class LovePlusMicrophoneManifest : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 11;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            var file = Path.Combine(path, "src/main/AndroidManifest.xml");
            if (!File.Exists(file))
                return;

            var document = XDocument.Load(file);
            var root = document.Root;
            if (root == null)
                return;

            XNamespace android = "http://schemas.android.com/apk/res/android";

            var permission = root.Elements("uses-permission")
                .FirstOrDefault(value => (string)value.Attribute(android + "name") == "android.permission.RECORD_AUDIO");
            if (permission == null)
            {
                root.Add(new XElement("uses-permission",
                    new XAttribute(android + "name", "android.permission.RECORD_AUDIO")));
            }

            var feature = root.Elements("uses-feature")
                .FirstOrDefault(value => (string)value.Attribute(android + "name") == "android.hardware.microphone");
            if (feature == null)
            {
                feature = new XElement("uses-feature",
                    new XAttribute(android + "name", "android.hardware.microphone"));
                root.Add(feature);
            }
            feature.SetAttributeValue(android + "required", "false");

            document.Save(file);
        }
    }
}
#endif
