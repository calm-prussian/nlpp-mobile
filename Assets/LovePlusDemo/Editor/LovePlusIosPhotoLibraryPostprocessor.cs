using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace LovePlus.Demo.Editor
{
    /// <summary>
    /// Ensures exported iOS Xcode projects contain the required Photo Library privacy usage
    /// descriptions so UIImageWriteToSavedPhotosAlbum never triggers an iOS TCC SIGABRT crash.
    /// </summary>
    public sealed class LovePlusIosPhotoLibraryPostprocessor : IPostprocessBuildWithReport
    {
        private const string PhotoUsageDescription = "需要访问您的相册以保存导出的游戏照片。";

        public int callbackOrder => 100;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report == null || report.summary.platform != BuildTarget.iOS)
                return;

            var plistPath = Path.Combine(report.summary.outputPath, "Info.plist");
            if (!File.Exists(plistPath))
                return;

            EnsurePhotoLibraryKeys(plistPath);
        }

        public static void EnsurePhotoLibraryKeys(string plistPath)
        {
            var document = XDocument.Load(plistPath);
            var dict = document.Root?.Element("dict");
            if (dict == null)
                return;

            if (document.DocumentType != null && string.IsNullOrEmpty(document.DocumentType.InternalSubset))
                document.DocumentType.InternalSubset = null;

            SetStringKey(dict, "NSPhotoLibraryAddUsageDescription", PhotoUsageDescription);
            SetStringKey(dict, "NSPhotoLibraryUsageDescription", PhotoUsageDescription);

            var settings = new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                Indent = true,
                IndentChars = "  ",
            };
            using (var writer = XmlWriter.Create(plistPath, settings))
            {
                document.Save(writer);
            }
        }

        private static void SetStringKey(XElement dict, string key, string value)
        {
            var elements = dict.Elements().ToList();
            for (var i = 0; i < elements.Count; i++)
            {
                if (elements[i].Name.LocalName != "key" || elements[i].Value != key)
                    continue;
                if (i + 1 < elements.Count && elements[i + 1].Name.LocalName == "string")
                {
                    if (string.IsNullOrWhiteSpace(elements[i + 1].Value))
                        elements[i + 1].Value = value;
                    return;
                }
            }

            dict.Add(new XElement("key", key));
            dict.Add(new XElement("string", value));
        }
    }
}
