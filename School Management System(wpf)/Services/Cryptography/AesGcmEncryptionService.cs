using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace School_Management_System.Services.Cryptography
{
    /// <summary>
    /// Provides hardware-accelerated, authenticated symmetric encryption (AES-256-GCM)
    /// and passphrase-based file encryption for database backups and sensitive data.
    /// </summary>
    internal static class AesGcmEncryptionService
    {
        public static readonly byte[] MagicHeader = Encoding.ASCII.GetBytes("SMSENC1"); // 7 bytes
        public const int SaltSizeBytes = 16;
        public const int NonceSizeBytes = 12; // 96 bits (standard for AES-GCM)
        public const int TagSizeBytes = 16;   // 128 bits
        public const int KeySizeBytes = 32;   // 256 bits
        public const int Pbkdf2Iterations = 100_000;
        public const string StringPrefix = "ENC:v1:";

        /// <summary>
        /// Derives a 256-bit AES key from a passphrase and salt using PBKDF2 with SHA-256.
        /// </summary>
        public static byte[] DeriveKey(string passphrase, byte[] salt)
        {
            if (string.IsNullOrEmpty(passphrase))
            {
                throw new ArgumentException("Passphrase cannot be empty.", nameof(passphrase));
            }

            if (salt == null || salt.Length < SaltSizeBytes)
            {
                throw new ArgumentException($"Salt must be at least {SaltSizeBytes} bytes.", nameof(salt));
            }

            using var pbkdf2 = new Rfc2898DeriveBytes(passphrase, salt, Pbkdf2Iterations, HashAlgorithmName.SHA256);
            return pbkdf2.GetBytes(KeySizeBytes);
        }

        /// <summary>
        /// Checks whether the specified file starts with the SMS encrypted backup header.
        /// </summary>
        public static bool IsEncryptedBackup(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return false;
            }

            try
            {
                var fileInfo = new FileInfo(filePath);
                var minHeaderSize = MagicHeader.Length + SaltSizeBytes + NonceSizeBytes + TagSizeBytes;
                if (fileInfo.Length < minHeaderSize)
                {
                    return false;
                }

                using var stream = File.OpenRead(filePath);
                var header = new byte[MagicHeader.Length];
                var bytesRead = stream.Read(header, 0, header.Length);
                if (bytesRead != header.Length)
                {
                    return false;
                }

                return CryptographicOperations.FixedTimeEquals(header, MagicHeader);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Validates that the provided passphrase successfully decrypts the given encrypted backup file.
        /// </summary>
        public static bool VerifyPassphrase(string filePath, string passphrase)
        {
            if (!IsEncryptedBackup(filePath) || string.IsNullOrEmpty(passphrase))
            {
                return false;
            }

            try
            {
                using var stream = File.OpenRead(filePath);
                stream.Seek(MagicHeader.Length, SeekOrigin.Begin);

                var salt = new byte[SaltSizeBytes];
                var nonce = new byte[NonceSizeBytes];
                var tag = new byte[TagSizeBytes];

                if (stream.Read(salt, 0, salt.Length) != salt.Length ||
                    stream.Read(nonce, 0, nonce.Length) != nonce.Length ||
                    stream.Read(tag, 0, tag.Length) != tag.Length)
                {
                    return false;
                }

                var cipherLength = (int)(stream.Length - stream.Position);
                var cipherBytes = new byte[cipherLength];
                if (stream.Read(cipherBytes, 0, cipherLength) != cipherLength)
                {
                    return false;
                }

                var key = DeriveKey(passphrase, salt);
                var plainBytes = new byte[cipherLength];

                using var aesGcm = new AesGcm(key, TagSizeBytes);
                aesGcm.Decrypt(nonce, cipherBytes, tag, plainBytes);
                return true;
            }
            catch (CryptographicException)
            {
                return false;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Encrypts a source file into a target file using AES-256-GCM and a passphrase.
        /// Target format: [Magic: 7B][Salt: 16B][Nonce: 12B][Tag: 16B][Ciphertext]
        /// </summary>
        public static void EncryptFileWithPassphrase(string sourcePath, string targetPath, string passphrase)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            {
                throw new FileNotFoundException("Source file to encrypt was not found.", sourcePath);
            }

            if (string.IsNullOrEmpty(passphrase))
            {
                throw new ArgumentException("Passphrase is required for encryption.", nameof(passphrase));
            }

            var plainBytes = File.ReadAllBytes(sourcePath);
            var salt = new byte[SaltSizeBytes];
            var nonce = new byte[NonceSizeBytes];
            var tag = new byte[TagSizeBytes];
            var cipherBytes = new byte[plainBytes.Length];

            RandomNumberGenerator.Fill(salt);
            RandomNumberGenerator.Fill(nonce);

            var key = DeriveKey(passphrase, salt);

            using (var aesGcm = new AesGcm(key, TagSizeBytes))
            {
                aesGcm.Encrypt(nonce, plainBytes, cipherBytes, tag);
            }

            var targetDir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrWhiteSpace(targetDir))
            {
                Directory.CreateDirectory(targetDir);
            }

            using (var outputStream = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                outputStream.Write(MagicHeader, 0, MagicHeader.Length);
                outputStream.Write(salt, 0, salt.Length);
                outputStream.Write(nonce, 0, nonce.Length);
                outputStream.Write(tag, 0, tag.Length);
                outputStream.Write(cipherBytes, 0, cipherBytes.Length);
            }
        }

        /// <summary>
        /// Decrypts an encrypted backup file to a target plain file using the passphrase.
        /// Throws CryptographicException if passphrase is invalid or file is corrupted.
        /// </summary>
        public static void DecryptFileWithPassphrase(string sourcePath, string targetPath, string passphrase)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            {
                throw new FileNotFoundException("Encrypted backup file was not found.", sourcePath);
            }

            if (string.IsNullOrEmpty(passphrase))
            {
                throw new ArgumentException("Passphrase is required for decryption.", nameof(passphrase));
            }

            using var inputStream = File.OpenRead(sourcePath);

            var header = new byte[MagicHeader.Length];
            if (inputStream.Read(header, 0, header.Length) != header.Length ||
                !CryptographicOperations.FixedTimeEquals(header, MagicHeader))
            {
                throw new InvalidDataException("The file is not a valid SMS encrypted backup.");
            }

            var salt = new byte[SaltSizeBytes];
            var nonce = new byte[NonceSizeBytes];
            var tag = new byte[TagSizeBytes];

            if (inputStream.Read(salt, 0, salt.Length) != salt.Length ||
                inputStream.Read(nonce, 0, nonce.Length) != nonce.Length ||
                inputStream.Read(tag, 0, tag.Length) != tag.Length)
            {
                throw new InvalidDataException("Corrupted encrypted backup file header.");
            }

            var cipherLength = (int)(inputStream.Length - inputStream.Position);
            var cipherBytes = new byte[cipherLength];
            if (inputStream.Read(cipherBytes, 0, cipherLength) != cipherLength)
            {
                throw new InvalidDataException("Failed to read ciphertext from encrypted backup file.");
            }

            var key = DeriveKey(passphrase, salt);
            var plainBytes = new byte[cipherLength];

            using (var aesGcm = new AesGcm(key, TagSizeBytes))
            {
                // Decrypt verifies the tag; throws CryptographicException on tag mismatch (wrong key / corrupted data)
                aesGcm.Decrypt(nonce, cipherBytes, tag, plainBytes);
            }

            var targetDir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrWhiteSpace(targetDir))
            {
                Directory.CreateDirectory(targetDir);
            }

            File.WriteAllBytes(targetPath, plainBytes);
        }

        /// <summary>
        /// Encrypts plaintext bytes using a 256-bit key. Envelope: [Nonce: 12B][Tag: 16B][Ciphertext]
        /// </summary>
        public static byte[] EncryptBytes(byte[] plainBytes, byte[] key)
        {
            if (plainBytes == null) throw new ArgumentNullException(nameof(plainBytes));
            if (key == null || key.Length != KeySizeBytes)
            {
                throw new ArgumentException($"Key must be {KeySizeBytes} bytes.", nameof(key));
            }

            var nonce = new byte[NonceSizeBytes];
            var tag = new byte[TagSizeBytes];
            var cipherBytes = new byte[plainBytes.Length];

            RandomNumberGenerator.Fill(nonce);

            using (var aesGcm = new AesGcm(key, TagSizeBytes))
            {
                aesGcm.Encrypt(nonce, plainBytes, cipherBytes, tag);
            }

            var payload = new byte[NonceSizeBytes + TagSizeBytes + cipherBytes.Length];
            Buffer.BlockCopy(nonce, 0, payload, 0, NonceSizeBytes);
            Buffer.BlockCopy(tag, 0, payload, NonceSizeBytes, TagSizeBytes);
            Buffer.BlockCopy(cipherBytes, 0, payload, NonceSizeBytes + TagSizeBytes, cipherBytes.Length);

            return payload;
        }

        /// <summary>
        /// Decrypts bytes produced by EncryptBytes using the same 256-bit key.
        /// </summary>
        public static byte[] DecryptBytes(byte[] payload, byte[] key)
        {
            if (payload == null) throw new ArgumentNullException(nameof(payload));
            if (key == null || key.Length != KeySizeBytes)
            {
                throw new ArgumentException($"Key must be {KeySizeBytes} bytes.", nameof(key));
            }

            var minPayloadSize = NonceSizeBytes + TagSizeBytes;
            if (payload.Length < minPayloadSize)
            {
                throw new ArgumentException("Payload is too short to be valid ciphertext.", nameof(payload));
            }

            var nonce = new byte[NonceSizeBytes];
            var tag = new byte[TagSizeBytes];
            var cipherLength = payload.Length - minPayloadSize;
            var cipherBytes = new byte[cipherLength];
            var plainBytes = new byte[cipherLength];

            Buffer.BlockCopy(payload, 0, nonce, 0, NonceSizeBytes);
            Buffer.BlockCopy(payload, NonceSizeBytes, tag, 0, TagSizeBytes);
            Buffer.BlockCopy(payload, NonceSizeBytes + TagSizeBytes, cipherBytes, 0, cipherLength);

            using (var aesGcm = new AesGcm(key, TagSizeBytes))
            {
                aesGcm.Decrypt(nonce, cipherBytes, tag, plainBytes);
            }

            return plainBytes;
        }

        /// <summary>
        /// Encrypts a plaintext string and returns a base64 string with the ENC:v1: prefix.
        /// </summary>
        public static string? EncryptString(string? plainText, byte[] key)
        {
            if (string.IsNullOrEmpty(plainText))
            {
                return plainText;
            }

            if (plainText.StartsWith(StringPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return plainText; // Already encrypted; prevent double-encryption
            }

            var plainBytes = Encoding.UTF8.GetBytes(plainText);
            var encrypted = EncryptBytes(plainBytes, key);
            return $"{StringPrefix}{Convert.ToBase64String(encrypted)}";
        }

        /// <summary>
        /// Decrypts an ENC:v1: prefixed base64 string. Returns legacy values unchanged if prefix is missing.
        /// </summary>
        public static string? DecryptString(string? cipherText, byte[] key)
        {
            if (string.IsNullOrEmpty(cipherText))
            {
                return cipherText;
            }

            if (!cipherText.StartsWith(StringPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return cipherText; // Backward compatibility fallback
            }

            var base64 = cipherText[StringPrefix.Length..];
            var encryptedBytes = Convert.FromBase64String(base64);
            var plainBytes = DecryptBytes(encryptedBytes, key);
            return Encoding.UTF8.GetString(plainBytes);
        }
    }
}

