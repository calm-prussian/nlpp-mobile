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
        internal string RootDirectory => rootDirectory;

        //Original3575c4/357600 use53 bits at common password owner+c, plus
        //savedata5+0x29 (owner+0x14) i32 legacy LV nickname voice override.
        //A missing file is the pre-feature portable state. Existing corrupt
        //records require their valid backup and never become empty claims.
        public byte[] LoadPasswordClaims()
        {
            lock (PasswordClaimsLock) return ReadPasswordClaims(out _);
        }

        public int LoadLegacyPasswordVoiceCode()
        {
            lock (PasswordClaimsLock)
            {
                ReadPasswordClaims(out var legacyVoiceCode);
                return legacyVoiceCode;
            }
        }

        private byte[] ReadPasswordClaims(out int legacyVoiceCode)
        {
            foreach (var path in new[] { PasswordClaimsPath, PasswordClaimsPath + ".bak" })
                if (TryReadPasswordClaims(path, out var claims, out legacyVoiceCode)) return claims;
            if (File.Exists(PasswordClaimsPath) || File.Exists(PasswordClaimsPath + ".bak"))
                throw new FormatException("No valid common password claims remain.");
            legacyVoiceCode = -1;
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
                    var claims = ReadPasswordClaims(out var legacyVoiceCode);
                    var mask = 1 << (index & 7);
                    if ((claims[index >> 3] & mask) != 0) return false;
                    claims[index >> 3] |= (byte)mask;
                    WritePasswordClaims(claims, legacyVoiceCode);
                    return true;
                }
            }
        }

        // Original 003db548: every valid LV password claims ordinary index 24 (0x18, boar umbrella)
        // and, when mapped in EVSDB, updates owner+0x14 (savedata5+0x29) to the normalized voice code.
        public void ClaimLegacyPassword(int legacyVoiceCode)
        {
            lock (PasswordClaimsLock)
            {
                Directory.CreateDirectory(rootDirectory);
                using (new FileStream(PasswordClaimsPath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                {
                    var claims = ReadPasswordClaims(out var currentLegacyVoiceCode);
                    claims[24 >> 3] |= (byte)(1 << (24 & 7));
                    var updatedVoice = legacyVoiceCode >= 0 ? legacyVoiceCode : currentLegacyVoiceCode;
                    WritePasswordClaims(claims, updatedVoice);
                }
            }
        }

        internal void MergeImportedPasswordClaims(byte[] importedClaims, int importedLegacyVoiceCode)
        {
            if (importedClaims == null || importedClaims.Length < 7) return;
            lock (PasswordClaimsLock)
            {
                var hasAnyBit = importedLegacyVoiceCode >= 0;
                for (var i = 0; i < 7 && !hasAnyBit; i++)
                {
                    var masked = i == 6 ? (byte)(importedClaims[6] & 0x1f) : importedClaims[i];
                    if (masked != 0) hasAnyBit = true;
                }
                if (!hasAnyBit) return;

                byte[] claims;
                int currentLegacyVoice;
                try
                {
                    claims = ReadPasswordClaims(out currentLegacyVoice);
                }
                catch (FormatException)
                {
                    return; // Preserve damaged file rather than overwriting it.
                }

                var changed = false;
                for (var i = 0; i < 7; i++)
                {
                    var add = i == 6 ? (byte)(importedClaims[6] & 0x1f) : importedClaims[i];
                    var merged = (byte)(claims[i] | add);
                    if (merged != claims[i]) { claims[i] = merged; changed = true; }
                }
                if (currentLegacyVoice < 0 && importedLegacyVoiceCode >= 0)
                {
                    currentLegacyVoice = importedLegacyVoiceCode;
                    changed = true;
                }
                if (!changed) return;

                Directory.CreateDirectory(rootDirectory);
                using (new FileStream(PasswordClaimsPath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                {
                    WritePasswordClaims(claims, currentLegacyVoice);
                }
            }
        }

        private static bool TryReadPasswordClaims(string path, out byte[] claims, out int legacyVoiceCode)
        {
            claims = null;
            legacyVoiceCode = -1;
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
                var legacyToken = document["legacy_voice_code"];
                if (legacyToken != null && legacyToken.Type != JTokenType.Null)
                {
                    if (legacyToken.Type != JTokenType.Integer) return false;
                    legacyVoiceCode = (int)legacyToken;
                }
                claims = result;
                return true;
            }
            catch (Exception error) when (error is JsonException || error is IOException || error is OverflowException)
            { return false; }
        }

        private void WritePasswordClaims(byte[] claims, int legacyVoiceCode)
        {
            var values = new JArray();
            foreach (var value in claims) values.Add(value);
            var document = new JObject { ["schema"] = "loveplus-common-password-v1", ["claims"] = values };
            if (legacyVoiceCode >= 0) document["legacy_voice_code"] = legacyVoiceCode;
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
                if (TryReadPasswordClaims(primary, out _, out _)) File.Copy(primary, backup, true);
                if (File.Exists(primary)) File.Replace(temporary, primary, null);
                else File.Move(temporary, primary);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
}
