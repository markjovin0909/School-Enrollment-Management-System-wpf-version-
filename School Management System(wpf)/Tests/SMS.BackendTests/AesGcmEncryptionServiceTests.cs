using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using School_Management_System.Services;
using School_Management_System.Services.Cryptography;
using Xunit;

namespace SMS.BackendTests
{
    public class AesGcmEncryptionServiceTests : IDisposable
    {
        private readonly string _tempDirectory;

        public AesGcmEncryptionServiceTests()
        {
            _tempDirectory = Path.Combine(Path.GetTempPath(), $"sms_test_crypto_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_tempDirectory);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_tempDirectory))
                {
                    Directory.Delete(_tempDirectory, recursive: true);
                }
            }
            catch
            {
                // Best effort cleanup
            }
        }

        [Fact]
        public void DeriveKey_Returns256BitKey()
        {
            var salt = new byte[16];
            RandomNumberGenerator.Fill(salt);

            var key = AesGcmEncryptionService.DeriveKey("MasterAdminPassphrase!2026", salt);

            Assert.NotNull(key);
            Assert.Equal(32, key.Length);
        }

        [Fact]
        public void DeriveKey_DeterministicWithSameSaltAndPassphrase()
        {
            var salt = new byte[16];
            RandomNumberGenerator.Fill(salt);

            var key1 = AesGcmEncryptionService.DeriveKey("TestPassword123", salt);
            var key2 = AesGcmEncryptionService.DeriveKey("TestPassword123", salt);

            Assert.Equal(key1, key2);
        }

        [Fact]
        public void EncryptAndDecryptBytes_Roundtrip_RestoresOriginal()
        {
            var key = new byte[32];
            RandomNumberGenerator.Fill(key);
            var originalBytes = Encoding.UTF8.GetBytes("CONFIDENTIAL_STUDENT_RECORD_DATA_12345");

            var encryptedPayload = AesGcmEncryptionService.EncryptBytes(originalBytes, key);
            Assert.NotNull(encryptedPayload);
            Assert.NotEqual(originalBytes, encryptedPayload);

            var decryptedBytes = AesGcmEncryptionService.DecryptBytes(encryptedPayload, key);
            Assert.Equal(originalBytes, decryptedBytes);
        }

        [Fact]
        public void EncryptBytes_DifferentCallsProduceDifferentCiphertext()
        {
            var key = new byte[32];
            RandomNumberGenerator.Fill(key);
            var plain = Encoding.UTF8.GetBytes("Same Plaintext Repeated");

            var enc1 = AesGcmEncryptionService.EncryptBytes(plain, key);
            var enc2 = AesGcmEncryptionService.EncryptBytes(plain, key);

            // Because nonce is randomized, enc1 and enc2 must not match
            Assert.NotEqual(enc1, enc2);
        }

        [Fact]
        public void DecryptBytes_TamperedTag_ThrowsCryptographicException()
        {
            var key = new byte[32];
            RandomNumberGenerator.Fill(key);
            var plain = Encoding.UTF8.GetBytes("Sensitive Data");

            var payload = AesGcmEncryptionService.EncryptBytes(plain, key);

            // Tamper with the authentication tag (bytes 12..27)
            payload[15] ^= 0xFF;

            Assert.ThrowsAny<CryptographicException>(() =>
            {
                AesGcmEncryptionService.DecryptBytes(payload, key);
            });
        }

        [Fact]
        public void EncryptAndDecryptString_Roundtrip_RestoresOriginal()
        {
            var key = new byte[32];
            RandomNumberGenerator.Fill(key);
            const string original = "Juan Dela Cruz - +63 912 345 6789 - Metro Manila";

            var encrypted = AesGcmEncryptionService.EncryptString(original, key);
            Assert.NotNull(encrypted);
            Assert.StartsWith(AesGcmEncryptionService.StringPrefix, encrypted);

            var decrypted = AesGcmEncryptionService.DecryptString(encrypted, key);
            Assert.Equal(original, decrypted);
        }

        [Fact]
        public void DecryptString_WithoutPrefix_ReturnsLegacyValueAsIs()
        {
            var key = new byte[32];
            RandomNumberGenerator.Fill(key);
            const string legacy = "Plain unencrypted string";

            var result = AesGcmEncryptionService.DecryptString(legacy, key);
            Assert.Equal(legacy, result);
        }

        [Fact]
        public void EncryptAndDecryptFileWithPassphrase_Roundtrip_MatchesExactBytes()
        {
            var sourcePath = Path.Combine(_tempDirectory, "backup_sample.sql");
            var encryptedPath = Path.Combine(_tempDirectory, "backup_sample.smsenc");
            var restoredPath = Path.Combine(_tempDirectory, "backup_restored.sql");

            const string originalSql = "-- School SMS Sample Dump\nCREATE TABLE `users` (id INT);\nINSERT INTO `users` VALUES (1);";
            File.WriteAllText(sourcePath, originalSql, Encoding.UTF8);

            const string passphrase = "SuperStrongBackupPassword!2026";

            // Encrypt
            AesGcmEncryptionService.EncryptFileWithPassphrase(sourcePath, encryptedPath, passphrase);

            Assert.True(File.Exists(encryptedPath));
            Assert.True(AesGcmEncryptionService.IsEncryptedBackup(encryptedPath));

            // Verify passphrase check
            Assert.True(AesGcmEncryptionService.VerifyPassphrase(encryptedPath, passphrase));
            Assert.False(AesGcmEncryptionService.VerifyPassphrase(encryptedPath, "WrongPassword"));

            // Decrypt
            AesGcmEncryptionService.DecryptFileWithPassphrase(encryptedPath, restoredPath, passphrase);

            Assert.True(File.Exists(restoredPath));
            var restoredSql = File.ReadAllText(restoredPath, Encoding.UTF8);
            Assert.Equal(originalSql, restoredSql);
        }

        [Fact]
        public void DecryptFileWithPassphrase_WrongPassphrase_ThrowsCryptographicException()
        {
            var sourcePath = Path.Combine(_tempDirectory, "source.sql");
            var encryptedPath = Path.Combine(_tempDirectory, "encrypted.smsenc");
            var targetPath = Path.Combine(_tempDirectory, "output.sql");

            File.WriteAllText(sourcePath, "SELECT * FROM students;", Encoding.UTF8);

            AesGcmEncryptionService.EncryptFileWithPassphrase(sourcePath, encryptedPath, "CorrectPassword123");

            Assert.ThrowsAny<CryptographicException>(() =>
            {
                AesGcmEncryptionService.DecryptFileWithPassphrase(encryptedPath, targetPath, "IncorrectPassword");
            });
        }

        [Fact]
        public void IsEncryptedBackup_ReturnsFalseForRegularSqlOrZip()
        {
            var plainSql = Path.Combine(_tempDirectory, "plain.sql");
            File.WriteAllText(plainSql, "-- Plain SQL\nSELECT 1;");

            Assert.False(AesGcmEncryptionService.IsEncryptedBackup(plainSql));
            Assert.False(AesGcmEncryptionService.IsEncryptedBackup(null!));
            Assert.False(AesGcmEncryptionService.IsEncryptedBackup("C:\\nonexistent_file.sql"));
        }

        [Fact]
        public void BackupRestoreService_Preflight_BlocksEncryptedBackupWithoutPassphrase()
        {
            var service = new BackupRestoreService();
            var sourceSql = Path.Combine(_tempDirectory, "valid_dump.sql");
            var encBackup = Path.Combine(_tempDirectory, "valid_dump.smsenc");

            File.WriteAllText(sourceSql, "CREATE TABLE `users` (id INT);\nCREATE TABLE `students` (id INT);\nCREATE TABLE `teachers` (id INT);\nCREATE TABLE `enrollments` (id INT);\n");
            AesGcmEncryptionService.EncryptFileWithPassphrase(sourceSql, encBackup, "AdminSecretKey99");

            // Evaluate without passphrase
            var preflightNoPass = service.EvaluateRestorePreflight(new RestoreRequest
            {
                RestoreFilePath = encBackup,
                EncryptionPassphrase = null
            });

            Assert.False(preflightNoPass.Success);
            Assert.Contains("Passphrase", preflightNoPass.Summary, StringComparison.OrdinalIgnoreCase);

            // Evaluate with wrong passphrase
            var preflightWrongPass = service.EvaluateRestorePreflight(new RestoreRequest
            {
                RestoreFilePath = encBackup,
                EncryptionPassphrase = "WrongPassword!"
            });

            Assert.False(preflightWrongPass.Success);
            Assert.Contains("Invalid", preflightWrongPass.Summary, StringComparison.OrdinalIgnoreCase);

            // Evaluate with correct passphrase
            var preflightCorrect = service.EvaluateRestorePreflight(new RestoreRequest
            {
                RestoreFilePath = encBackup,
                EncryptionPassphrase = "AdminSecretKey99"
            });

            Assert.True(preflightCorrect.Success);
        }
    }
}
