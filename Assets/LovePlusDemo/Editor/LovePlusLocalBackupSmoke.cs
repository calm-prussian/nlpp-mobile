using System;
using System.IO;
using System.IO.Compression;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusLocalBackupSmoke
    {
        static void Check(bool ok) { if (!ok) throw new Exception("Local save test failed"); }
        public static void Run()
        {
            string folder = Path.GetFullPath("Builds/tmp/save-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string src = Path.Combine(folder, "source");
                string dst = Path.Combine(folder, "target");
                string zip = Path.Combine(folder, "export.zip");
                var store = new LovePlusJsonSaveStore(src);
                foreach (var name in new[]{"save01","save06"})
                {
                    var session = new LovePlusPersistentSession(store,name);
                    session.StartNewGame();
                    session.Save(); session.Save();
                }
                File.Delete(Path.Combine(src, "save06.json"));
                var original = new LovePlusPersistentSession(new LovePlusJsonSaveStore(dst),"save02");
                original.StartNewGame(); original.Save();
                Directory.CreateDirectory(Path.Combine(src,"photographs/save01"));
                File.WriteAllText(Path.Combine(src,"photographs/save01/photo.bin"),"photo-test");
                File.WriteAllText(Path.Combine(src,"save01.tmp"),"bad temporary");
                Check(LovePlusLocalBackup.Export(src,zip) == "01、06");
                Check(LovePlusLocalBackup.Prepare(dst,zip) == "01、06");
                LovePlusLocalBackup.Cancel(dst);
                Check(!LovePlusLocalBackup.Pending(dst) && File.Exists(Path.Combine(dst,"save02.json")));
                LovePlusLocalBackup.Prepare(dst,zip);
                LovePlusLocalBackup.Confirm(dst);
                Check(File.Exists(Path.Combine(dst,"save02.json")));
                Check(LovePlusLocalBackup.Activate(dst));
                var restored = new LovePlusJsonSaveStore(dst);
                Check(restored.TryLoad("save01",out _) && restored.TryLoad("save06",out _) && !restored.TryLoad("save02",out _));
                Check(!File.Exists(Path.Combine(dst,"save01.tmp")) && File.ReadAllText(Path.Combine(dst,"photographs/save01/photo.bin")) == "photo-test");
                var undo = Path.Combine(folder,"undo.zip");
                LovePlusLocalBackup.Export(LovePlusLocalBackup.Previous(dst),undo);
                LovePlusLocalBackup.Prepare(dst,undo);
                LovePlusLocalBackup.Confirm(dst);
                Directory.Move(dst,Path.Combine(dst+".ready","old"));
                Check(LovePlusLocalBackup.Activate(dst) && restored.TryLoad("save02",out _));
                LovePlusLocalBackup.Prepare(dst,zip);
                LovePlusLocalBackup.Confirm(dst);
                File.WriteAllText(Path.Combine(dst+".ready","data/save01.json"),"bad");
                try { LovePlusLocalBackup.Activate(dst); throw new Exception("Accepted damaged save"); }
                catch (InvalidDataException) { }
                Check(restored.TryLoad("save02",out _));
                foreach (var bad in new[]{"saves/../escape","saves//absolute","saves/save01.json"})
                {
                    var corrupt = Path.Combine(folder,Guid.NewGuid().ToString("N")+".zip");
                    File.Copy(zip,corrupt);
                    using (var file=File.Open(corrupt,FileMode.Open,FileAccess.ReadWrite))
                    using (var archive=new ZipArchive(file,ZipArchiveMode.Update))
                        archive.CreateEntry(bad);
                    try { LovePlusLocalBackup.Prepare(dst,corrupt); throw new Exception("Invalid archive accepted"); }
                    catch (InvalidDataException) { }
                    Check(!LovePlusLocalBackup.Pending(dst) && restored.TryLoad("save02",out _));
                }
                Debug.Log("LOCAL_SAVE_TRANSFER_OK");
            }
            finally { Directory.Delete(folder,true); }
        }
    }
}
