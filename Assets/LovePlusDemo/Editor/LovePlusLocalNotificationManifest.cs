#if UNITY_EDITOR && UNITY_ANDROID
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor.Android;

namespace LovePlus.Demo.Editor
{
    /// <summary>
    /// Registers local notification permissions and BroadcastReceiver for L+ Mode
    /// background alarm and timer notifications on Android.
    /// </summary>
    public sealed class LovePlusLocalNotificationManifest : IPostGenerateGradleAndroidProject
    {
        private const string ReceiverClass = "dev.loveplus.content.LocalNotifications$Receiver";

        public int callbackOrder => 22;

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

            EnsurePermission(root, android, "android.permission.POST_NOTIFICATIONS");
            EnsurePermission(root, android, "android.permission.SCHEDULE_EXACT_ALARM");
            EnsurePermission(root, android, "android.permission.WAKE_LOCK");

            var application = root.Element("application");
            if (application != null)
            {
                var receiver = application.Elements("receiver")
                    .FirstOrDefault(node => (string)node.Attribute(android + "name") == ReceiverClass);
                if (receiver == null)
                {
                    receiver = new XElement("receiver",
                        new XAttribute(android + "name", ReceiverClass),
                        new XAttribute(android + "exported", "false"));
                    application.Add(receiver);
                }
                else
                {
                    receiver.SetAttributeValue(android + "exported", "false");
                }
            }

            document.Save(file);
        }

        private static void EnsurePermission(XElement root, XNamespace android, string permissionName)
        {
            var exists = root.Elements("uses-permission")
                .Any(value => (string)value.Attribute(android + "name") == permissionName);
            if (!exists)
            {
                root.Add(new XElement("uses-permission",
                    new XAttribute(android + "name", permissionName)));
            }
        }
    }
}
#endif
