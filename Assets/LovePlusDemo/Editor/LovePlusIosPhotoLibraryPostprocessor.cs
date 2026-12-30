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
    /// Ensures exported iOS Xcode projects contain required Photo Library privacy usage
    /// descriptions, Files app / Finder file sharing keys, and .lpk / .lpcontent UTType
    /// declarations so resource packs can be imported reliably across stock and sideloaded iOS.
    /// </summary>
    public sealed class LovePlusIosPhotoLibraryPostprocessor : IPostprocessBuildWithReport
    {
        private const string PhotoUsageDescription = "需要访问您的相册以保存导出的游戏照片。";
        private const string CameraUsageDescription = "需要使用相机以支持随时约会实景背景与二维码名片扫描。";
        private const string MicrophoneUsageDescription = "需要使用麦克风以支持吹气互动与本地离线语音识别（音频仅在本地设备处理，不会上传）。";
        public const string ResourcePackUti = "dev.yseternal.loveplus.lpk";
        public const string ResourcePackTypeName = "LovePlus Resource Package";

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
            SetStringKey(dict, "NSCameraUsageDescription", CameraUsageDescription);
            SetStringKey(dict, "NSMicrophoneUsageDescription", MicrophoneUsageDescription);

            // Enable 120Hz ProMotion frame rates when TargetFps > 60 on iPhone Pro and iPad Pro hardware.
            SetBooleanKey(dict, "CADisableMinimumFrameDurationOnPhone", true);
            SetBooleanKey(dict, "CADisableMinimumFrameDuration", true);

            // Expose Documents/ in iOS Files ("On My iPhone -> NLPP") and Finder/iTunes File Sharing,
            // while forcing copy-into-sandbox semantics for external "Open In" / AirDrop transfers.
            SetBooleanKey(dict, "UIFileSharingEnabled", true);
            SetBooleanKey(dict, "LSSupportsOpeningDocumentsInPlace", false);
            SetBooleanKey(dict, "UISupportsDocumentBrowser", false);

            // Keep Portrait first for normal gameplay while allowing runtime Landscape switching in minigames.
            EnsureSupportedInterfaceOrientations(dict, "UISupportedInterfaceOrientations");
            EnsureSupportedInterfaceOrientations(dict, "UISupportedInterfaceOrientations~ipad");

            // Adopt UIKit's UIScene lifecycle explicitly so iOS 26/27+ SDK builds do not
            // trap on launch in ___UIApplicationEvaluateRuntimeIssueForNoSceneLifecycleAdoption.
            EnsureSceneManifest(dict);

            EnsureImportedLpkUti(dict);
            EnsureDocumentTypeDeclaration(dict);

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
            var existing = FindKeyValueElement(dict, key);
            if (existing != null && existing.Name.LocalName == "string")
            {
                if (string.IsNullOrWhiteSpace(existing.Value))
                    existing.Value = value;
                return;
            }
            if (existing != null)
            {
                existing.ReplaceWith(new XElement("string", value));
                return;
            }

            dict.Add(new XElement("key", key));
            dict.Add(new XElement("string", value));
        }

        private static void SetBooleanKey(XElement dict, string key, bool value)
        {
            var tagName = value ? "true" : "false";
            var existing = FindKeyValueElement(dict, key);
            if (existing != null)
            {
                existing.ReplaceWith(new XElement(tagName));
                return;
            }

            dict.Add(new XElement("key", key));
            dict.Add(new XElement(tagName));
        }

        private static XElement EnsureArrayKey(XElement dict, string key)
        {
            var existing = FindKeyValueElement(dict, key);
            if (existing != null && existing.Name.LocalName == "array")
                return existing;

            var array = new XElement("array");
            if (existing != null)
            {
                existing.ReplaceWith(array);
                return array;
            }

            dict.Add(new XElement("key", key));
            dict.Add(array);
            return array;
        }

        private static void EnsureSupportedInterfaceOrientations(XElement rootDict, string key)
        {
            var array = EnsureArrayKey(rootDict, key);
            var existing = array.Elements("string").Select(e => e.Value).ToList();
            var required = new[]
            {
                "UIInterfaceOrientationPortrait",
                "UIInterfaceOrientationLandscapeLeft",
                "UIInterfaceOrientationLandscapeRight",
            };
            array.RemoveNodes();
            foreach (var orientation in required)
                array.Add(new XElement("string", orientation));
            foreach (var extra in existing)
            {
                if (!required.Contains(extra))
                    array.Add(new XElement("string", extra));
            }
        }

        private static void EnsureSceneManifest(XElement rootDict)
        {
            var manifest = new XElement("dict",
                new XElement("key", "UIApplicationSupportsMultipleScenes"),
                new XElement("false"),
                new XElement("key", "UISceneConfigurations"),
                new XElement("dict",
                    new XElement("key", "UIWindowSceneSessionRoleApplication"),
                    new XElement("array",
                        new XElement("dict",
                            new XElement("key", "UISceneConfigurationName"),
                            new XElement("string", "Default Configuration"),
                            new XElement("key", "UISceneDelegateClassName"),
                            new XElement("string", "LovePlusSceneDelegate")))));

            var existing = FindKeyValueElement(rootDict, "UIApplicationSceneManifest");
            if (existing != null)
            {
                existing.ReplaceWith(manifest);
                return;
            }

            rootDict.Add(new XElement("key", "UIApplicationSceneManifest"));
            rootDict.Add(manifest);
        }

        private static void EnsureImportedLpkUti(XElement rootDict)
        {
            var array = EnsureArrayKey(rootDict, "UTImportedTypeDeclarations");
            var entry = new XElement("dict",
                new XElement("key", "UTTypeIdentifier"),
                new XElement("string", ResourcePackUti),
                new XElement("key", "UTTypeDescription"),
                new XElement("string", ResourcePackTypeName),
                new XElement("key", "UTTypeConformsTo"),
                new XElement("array",
                    new XElement("string", "public.data"),
                    new XElement("string", "public.archive"),
                    new XElement("string", "public.item")),
                new XElement("key", "UTTypeTagSpecification"),
                new XElement("dict",
                    new XElement("key", "public.filename-extension"),
                    new XElement("array",
                        new XElement("string", "lpk"),
                        new XElement("string", "lpcontent")),
                    new XElement("key", "public.mime-type"),
                    new XElement("array",
                        new XElement("string", "application/octet-stream"),
                        new XElement("string", "application/zip"))));

            UpsertDictInArray(array, "UTTypeIdentifier", ResourcePackUti, entry);
        }

        private static void EnsureDocumentTypeDeclaration(XElement rootDict)
        {
            var array = EnsureArrayKey(rootDict, "CFBundleDocumentTypes");
            var entry = new XElement("dict",
                new XElement("key", "CFBundleTypeName"),
                new XElement("string", ResourcePackTypeName),
                new XElement("key", "CFBundleTypeRole"),
                new XElement("string", "Viewer"),
                new XElement("key", "LSHandlerRank"),
                new XElement("string", "Alternate"),
                new XElement("key", "LSItemContentTypes"),
                new XElement("array",
                    new XElement("string", ResourcePackUti)));

            UpsertDictInArray(array, "CFBundleTypeName", ResourcePackTypeName, entry);
        }

        private static void UpsertDictInArray(XElement array, string matchKey, string matchValue, XElement replacement)
        {
            foreach (var item in array.Elements("dict").ToList())
            {
                var valueElem = FindKeyValueElement(item, matchKey);
                if (valueElem != null && valueElem.Name.LocalName == "string" && valueElem.Value == matchValue)
                {
                    item.ReplaceWith(replacement);
                    return;
                }
            }

            array.Add(replacement);
        }

        private static XElement FindKeyValueElement(XElement dict, string key)
        {
            var elements = dict.Elements().ToList();
            for (var i = 0; i < elements.Count - 1; i++)
            {
                if (elements[i].Name.LocalName == "key" && elements[i].Value == key)
                    return elements[i + 1];
            }
            return null;
        }
    }
}
