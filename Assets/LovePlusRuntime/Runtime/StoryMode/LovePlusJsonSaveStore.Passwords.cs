using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusJsonSaveStore
    {
        private static readonly object PasswordClaimsLock = new object();
        private string PasswordClaimsPath => Path.Combine(rootDirectory, "common-password-claims.json");

        //Original3575c4/357600 use53 bits at common password owner+c.
        //A missing file is the pre-feature portable state. Existing corrupt
        //records require their valid backup and never become empty claims.
        public byte[] LoadPasswordClaims()
        {
            lock (PasswordClaimsLock) return ReadPasswordClaims();
        }

        private byte[] ReadPasswordClaims()
        {
            foreach (var path in new[] { PasswordClaimsPath, PasswordClaimsPath + ".bak" })
                if (TryReadPasswordClaims(path, out var claims)) return claims;
            if (File.Exists(PasswordClaimsPath) || File.Exists(PasswordClaimsPath + ".bak"))
                throw new FormatException("No valid common password claims remain.");
            return new byte[7];
        }

        public bool TryClaimPassword(int index)
        {
            if (index < 0 || index >= 53) throw new ArgumentOutOfRangeException(nameof(index));
            lock (PasswordClaimsLock)
            {
                Directory.CreateDirectory(rootDirectory);
                using (new FileStream(PasswordClaimsPath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                {
                    var claims = ReadPasswordClaims();
                    var mask = 1 << (index & 7);
                    if ((claims[index >> 3] & mask) != 0) return false;
                    claims[index >> 3] |= (byte)mask;
                    WritePasswordClaims(claims);
                    return true;
                }
            }
        }

        private static bool TryReadPasswordClaims(string path, out byte[] claims)
        {
            claims = null;
            if (!File.Exists(path)) return false;
            try
            {
                var document = JObject.Parse(File.ReadAllText(path));
                if ((string)document["schema"] != "loveplus-common-password-v1") return false;
                var values = document["claims"] as JArray;
                if (values == null || values.Count != 7) return false;
                var result = new byte[7];
                for (var i = 0; i < result.Length; i++)
                {
                    if (values[i].Type != JTokenType.Integer) return false;
                    var value = (int)values[i];
                    if (value < 0 || value > 255) return false;
                    result[i] = (byte)value;
                }
                if ((result[6] & 0xe0) != 0) return false;
                claims = result;
                return true;
            }
            catch (Exception error) when (error is JsonException || error is IOException || error is OverflowException)
            { return false; }
        }

        private void WritePasswordClaims(byte[] claims)
        {
            var values = new JArray();
            foreach (var value in claims) values.Add(value);
            var document = new JObject { ["schema"] = "loveplus-common-password-v1", ["claims"] = values };
            var primary = PasswordClaimsPath;
            var backup = primary + ".bak";
            var temporary = primary + ".tmp";
            if (Directory.Exists(primary) || Directory.Exists(backup) || Directory.Exists(temporary))
                throw new IOException("A password claims path is occupied by a directory.");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                { writer.Write(document.ToString(Formatting.None)); writer.Flush(); stream.Flush(true); }
                if (TryReadPasswordClaims(primary, out _)) File.Copy(primary, backup, true);
                if (File.Exists(primary)) File.Replace(temporary, primary, null);
                else File.Move(temporary, primary);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
}
