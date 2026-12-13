using System;
using System.IO;
using System.Security.Cryptography;

namespace LovePlus.Content
{
    /// <summary>An explicitly retained, validated document and its exact source bytes' identity.</summary>
    public sealed class LovePlusCatalogDocument<T>
    {
        public T Document { get; }
        private readonly byte[] digest;
        private readonly Func<TextReader, T> parser;

        private LovePlusCatalogDocument(T document, byte[] digest, Func<TextReader, T> parser)
        {
            Document = document;
            this.digest = digest;
            this.parser = parser;
        }

        public static LovePlusCatalogDocument<T> Read(string path, Func<TextReader, T> parse,
            LovePlusCatalogDocument<T> prepared = null)
        {
            using (var file = File.OpenRead(path)) return ReadStream(file, parse, prepared);
        }

        public static LovePlusCatalogDocument<T> Read(byte[] bytes, Func<TextReader, T> parse,
            LovePlusCatalogDocument<T> prepared = null)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            using (var stream = new MemoryStream(bytes, writable: false)) return ReadStream(stream, parse, prepared);
        }

        private static LovePlusCatalogDocument<T> ReadStream(Stream file, Func<TextReader, T> parse,
            LovePlusCatalogDocument<T> prepared)
        {
            // Neither filename, size nor modification time establishes
            // content identity. The new library still owns the new scan's
            // paths; only its validated document may be shared.
            if (prepared != null && Equals(prepared.parser, parse))
            {
                byte[] current;
                using (var check = SHA256.Create()) current = check.ComputeHash(file);
                var same = current.Length == prepared.digest.Length;
                for (var i = 0; same && i < current.Length; i++) same = current[i] == prepared.digest[i];
                if (same) return prepared;
                file.Position = 0;
            }
            using (var hash = SHA256.Create())
            using (var hashing = new CryptoStream(file, hash, CryptoStreamMode.Read))
            using (var reader = new StreamReader(hashing))
            {
                var document = parse(reader);
                // The production parsers validate additional content. Complete
                // the byte hash even for a reader with its own read-ahead buffer.
                hashing.CopyTo(Stream.Null);
                return new LovePlusCatalogDocument<T>(document, hash.Hash, parse);
            }
        }
    }
}
