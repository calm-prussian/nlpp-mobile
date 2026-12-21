using System;
using System.IO;
using System.IO.Compression;

namespace LovePlus.Content
{
    public static partial class LovePlusResources
    {
        // A separate, read-only archive. No entry is ever extracted to the file system.
        public sealed class TwinResourcePack : IDisposable
        {
            readonly ZipArchive archive;
            int remaining=4*1024*1024;
            public TwinResourcePack(string path)
            {
                if(new FileInfo(path).Length>4*1024*1024) throw new InvalidDataException("Oversized supplement");
                archive=ZipFile.OpenRead(path);
                if(archive.Entries.Count>256) { archive.Dispose(); throw new InvalidDataException("Too many entries"); }
            }
            public byte[] Read(string id)
            {
                var e=archive.GetEntry(id);
                if(e==null || e.Length<=0 || e.Length>256*1024 || e.Length>remaining)
                    throw new InvalidDataException("Missing or invalid "+id);
                int size=(int)e.Length;
                remaining-=size;
                using(var stream=e.Open())
                using(var reader=new BinaryReader(stream))
                {
                    var bytes=reader.ReadBytes(size);
                    if(bytes.Length!=size || stream.ReadByte()!=-1) throw new InvalidDataException(id);
                    return bytes;
                }
            }
            public void Dispose()=>archive.Dispose();
        }
    }
}
