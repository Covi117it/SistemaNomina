using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace backend.Services
{
    public class CryptoService : ICryptoService
    {
        private const string VersionPrefix = "v2:";
        private const int NonceSize = 12;
        private const int TagSize = 16;

        private readonly byte[] _key;

        public CryptoService(IConfiguration configuration, IHostEnvironment environment)
        {
            var secret = Environment.GetEnvironmentVariable("ENCRYPTION_SECRET_KEY")
                ?? configuration["Encryption:SecretKey"];

            if (string.IsNullOrWhiteSpace(secret))
            {
                if (!environment.IsDevelopment())
                {
                    throw new InvalidOperationException(
                        "Falta la variable de entorno obligatoria 'ENCRYPTION_SECRET_KEY' (o 'Encryption:SecretKey') en producción.");
                }

                // Solo en desarrollo si no se configuró user-secrets: clave efímera en memoria (nunca hardcodeada)
                _key = RandomNumberGenerator.GetBytes(32);
                return;
            }

            _key = SHA256.HashData(Encoding.UTF8.GetBytes(secret));
        }

        // Constructor auxiliar para pruebas unitarias deterministas
        public CryptoService(string secretKey)
        {
            if (string.IsNullOrWhiteSpace(secretKey))
                throw new ArgumentException("La clave de cifrado no puede estar vacía.", nameof(secretKey));

            _key = SHA256.HashData(Encoding.UTF8.GetBytes(secretKey));
        }

        public string Encrypt(string plainText)
        {
            if (string.IsNullOrEmpty(plainText)) return plainText;

            var plainBytes = Encoding.UTF8.GetBytes(plainText);
            var nonce = RandomNumberGenerator.GetBytes(NonceSize);
            var cipherBytes = new byte[plainBytes.Length];
            var tag = new byte[TagSize];

            using var aesGcm = new AesGcm(_key, TagSize);
            aesGcm.Encrypt(nonce, plainBytes, cipherBytes, tag);

            var payload = new byte[NonceSize + TagSize + cipherBytes.Length];
            Buffer.BlockCopy(nonce, 0, payload, 0, NonceSize);
            Buffer.BlockCopy(tag, 0, payload, NonceSize, TagSize);
            Buffer.BlockCopy(cipherBytes, 0, payload, NonceSize + TagSize, cipherBytes.Length);

            return VersionPrefix + Convert.ToBase64String(payload);
        }

        public string Decrypt(string cipherText)
        {
            if (string.IsNullOrEmpty(cipherText)) return cipherText;

            // Formato autenticado AES-256-GCM (v2)
            if (cipherText.StartsWith(VersionPrefix, StringComparison.Ordinal))
            {
                var payload = Convert.FromBase64String(cipherText[VersionPrefix.Length..]);
                if (payload.Length < NonceSize + TagSize)
                    throw new CryptographicException("El texto cifrado está corrupto o incompleto.");

                var nonce = payload.AsSpan(0, NonceSize);
                var tag = payload.AsSpan(NonceSize, TagSize);
                var cipherBytes = payload.AsSpan(NonceSize + TagSize);
                var plainBytes = new byte[cipherBytes.Length];

                using var aesGcm = new AesGcm(_key, TagSize);
                aesGcm.Decrypt(nonce, cipherBytes, tag, plainBytes);

                return Encoding.UTF8.GetString(plainBytes);
            }

            // Retrocompatibilidad de lectura para registros antiguos cifrados con AES-CBC
            return DecryptLegacyAesCbc(cipherText);
        }

        private string DecryptLegacyAesCbc(string cipherText)
        {
            var fullCipher = Convert.FromBase64String(cipherText);
            if (fullCipher.Length < 16)
                throw new CryptographicException("Formato de texto cifrado legacy inválido.");

            using var aes = Aes.Create();
            aes.Key = _key;

            var iv = new byte[16];
            Array.Copy(fullCipher, 0, iv, 0, 16);
            aes.IV = iv;

            using var decryptor = aes.CreateDecryptor();
            using var ms = new MemoryStream(fullCipher, 16, fullCipher.Length - 16);
            using var cs = new CryptoStream(ms, decryptor, CryptoStreamMode.Read);
            using var sr = new StreamReader(cs);

            return sr.ReadToEnd();
        }
    }
}
