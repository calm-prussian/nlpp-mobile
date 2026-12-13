#if UNITY_EDITOR && UNITY_ANDROID
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor.Android;

namespace LovePlus.Demo.Editor
{
    /// <summary>API26-28 MediaStore needs a declared permission before the runtime prompt.</summary>
    public sealed class LovePlusPhotoGalleryManifest : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 10;
        public void OnPostGenerateGradleAndroidProject(string path)
        {
            var file = Path.Combine(path, "src/main/AndroidManifest.xml");
            var document = XDocument.Load(file);
            XNamespace android = "http://schemas.android.com/apk/res/android";
            var permission = document.Root.Elements("uses-permission")
                .FirstOrDefault(value => (string)value.Attribute(android + "name") == "android.permission.WRITE_EXTERNAL_STORAGE");
            if (permission == null)
            {
                permission = new XElement("uses-permission", new XAttribute(android + "name", "android.permission.WRITE_EXTERNAL_STORAGE"));
                document.Root.Add(permission);
            }
            permission.SetAttributeValue(android + "maxSdkVersion", "28");
            document.Save(file);
        }
    }
}
#endif
