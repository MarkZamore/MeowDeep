using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;


namespace MeowDeep
{
    [Serializable]
    internal sealed class JoinChallenge
    {
        public string protocol, nonce, salt;
        public bool locked;
    }

    [Serializable]
    internal sealed class JoinProof
    {
        public string id, name, modulus, passwordProof, signature;
    }

    internal sealed class NetworkIdentity : IDisposable
    {
        const int KeyBytes = 256;
        static readonly byte[] PublicExponent = { 1, 0, 1 };
        static readonly byte[] OpenRoom = new byte[32];
        readonly RSACryptoServiceProvider rsa;
        readonly string modulus;
        public readonly string Id;

        NetworkIdentity(RSACryptoServiceProvider key)
        {
            rsa = key;
            var publicKey = key.ExportParameters(false);
            modulus = Convert.ToBase64String(publicKey.Modulus);
            Id = IdentityOf(publicKey.Modulus);
        }

        internal static NetworkIdentity Load(string directory, string profile)
        {
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, profile + ".key");
            var key = new RSACryptoServiceProvider(2048) { PersistKeyInCsp = false };
            try
            {
                if (File.Exists(path)) key.FromXmlString(File.ReadAllText(path));
                else
                {
                    var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        File.WriteAllText(temporary, key.ToXmlString(true));
                        File.Move(temporary, path);
                    }
                    finally { if (File.Exists(temporary)) File.Delete(temporary); }
                }
                return new NetworkIdentity(key);
            }
            catch { key.Dispose(); throw; }
        }

        internal static string RandomToken()
        {
            var data = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(data);
            return Convert.ToBase64String(data);
        }

        static string IdentityOf(byte[] modulus)
        {
            using var sha = SHA256.Create();
            var bytes = new byte[16];
            Array.Copy(sha.ComputeHash(modulus), bytes, bytes.Length);
            return new Guid(bytes).ToString("D");
        }

        internal static byte[] RoomKey(string password, string salt)
        {
            if (string.IsNullOrEmpty(password)) return OpenRoom;
            using var kdf = new Rfc2898DeriveBytes(password, Convert.FromBase64String(salt), 60000,
                HashAlgorithmName.SHA256);
            return kdf.GetBytes(32);
        }

        static byte[] ProofBytes(JoinChallenge challenge, string name, string id)
        {
            // Fixed-size protocol fields and the name as the final field bind the proof to this attempt.
            return Encoding.UTF8.GetBytes(challenge.protocol + "/" + challenge.nonce + "/" + id + "/" + name);
        }

        internal JoinProof Answer(JoinChallenge challenge, string name, string password)
        {
            var data = ProofBytes(challenge, name, Id);
            using var mac = new HMACSHA256(RoomKey(challenge.locked ? password : "", challenge.salt));
            return new JoinProof
            {
                id = Id, name = name, modulus = modulus,
                passwordProof = Convert.ToBase64String(mac.ComputeHash(data)),
                signature = Convert.ToBase64String(rsa.SignData(data, "SHA256"))
            };
        }

        internal static bool ValidToken(string value)
        {
            if (value == null || value.Length != 44) return false;
            try { return Convert.FromBase64String(value).Length == 32; }
            catch (FormatException) { return false; }
        }

        internal static bool Verify(JoinChallenge challenge, JoinProof proof, byte[] roomKey)
        {
            if (proof == null || !Guid.TryParseExact(proof.id, "D", out _) ||
                proof.modulus?.Length != 344 || proof.signature?.Length != 344 ||
                !ValidToken(proof.passwordProof)) return false;
            try
            {
                var publicKey = Convert.FromBase64String(proof.modulus);
                var sig = Convert.FromBase64String(proof.signature);
                if (publicKey.Length != KeyBytes || sig.Length != KeyBytes || IdentityOf(publicKey) != proof.id)
                    return false;
                var data = ProofBytes(challenge, proof.name, proof.id);
                using var mac = new HMACSHA256(roomKey);
                var expected = mac.ComputeHash(data);
                var supplied = Convert.FromBase64String(proof.passwordProof);
                int diff = 0;
                for (int i = 0; i < expected.Length; i++) diff |= expected[i] ^ supplied[i];
                if (diff != 0) return false;
                using var verifier = new RSACryptoServiceProvider { PersistKeyInCsp = false };
                verifier.ImportParameters(new RSAParameters { Modulus = publicKey, Exponent = PublicExponent });
                return verifier.VerifyData(data, "SHA256", sig);
            }
            catch (FormatException) { return false; }
            catch (CryptographicException) { return false; }
        }

        public void Dispose() => rsa.Dispose();
    }
}
