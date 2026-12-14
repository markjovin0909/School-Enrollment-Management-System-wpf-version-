using System;
using System.IO;
using System.Security.Cryptography;

namespace School_Management_System.Services.Cryptography
{
    /// <summary>
    /// Provides the 256-bit application master key used for field-level encryption (PII)
    /// and secondary store encryption.
    /// Priority order:
    /// 1. Test key override (set programmatically by test suites).
    /// 2. Environment variable SMS_DATA_ENCRYPTION_KEY (base64 encoded 32 bytes).
    /// 3. DPAPI-protected key file in %LOCALAPPDATA%\eTinun-an\security\master.key (generated if missing).
    /// </summary>
    internal static class EncryptionKeyProvider
    {
        private static readonly object _syncLock = new();
        private static byte[]? _cachedKey;
        private static byte[]? _testKeyOverride;

        public const string EnvVarName = "SMS_DATA_ENCRYPTION_KEY";
        private const string KeyFileName = "master.key";
        private const string AppFolderName = "eTinun-an";
        private const string SecurityFolderName = "security";

        /// <summary>
        /// Allows automated test suites to supply an explicit key or clear overrides.
        /// </summary>
        public static void SetTestKeyOverride(byte[]? key)
        {
            lock (_syncLock)
            {
                if (key != null && key.Length != AesGcmEncryptionService.KeySizeBytes)
                {
                    throw new ArgumentException($"Key must be {AesGcmEncryptionService.KeySizeBytes} bytes.", nameof(key));
                }

                _testKeyOverride = key != null ? (byte[])key.Clone() : null;
                _cachedKey = null;
            }
        }

        /// <summary>
        /// Retrieves the 256-bit (32-byte) master encryption key.
        /// </summary>
        public static byte[] GetMasterKey()
        {
            lock (_syncLock)
            {
                if (_testKeyOverride != null)
                {
                    return (byte[])_testKeyOverride.Clone();
                }

                if (_cachedKey != null)
                {
                    return (byte[])_cachedKey.Clone();
                }

                // 1. Environment variable
                var envKey = Environment.GetEnvironmentVariable(EnvVarName);
                if (!string.IsNullOrWhiteSpace(envKey))
                {
                    try
                    {
                        var keyBytes = Convert.FromBase64String(envKey.Trim());
                        if (keyBytes.Length == AesGcmEncryptionService.KeySizeBytes)
                        {
                            _cachedKey = keyBytes;
                            return (byte[])_cachedKey.Clone();
                        }
                    }
                    catch
                    {
                        // Fall through to local key file
                    }
                }

                // 2. Local DPAPI-protected key file
                var keyPath = GetLocalKeyFilePath();
                try
                {
                    if (File.Exists(keyPath))
                    {
                        var rawData = File.ReadAllBytes(keyPath);
                        var unprotected = ProtectedData.Unprotect(rawData, null, DataProtectionScope.CurrentUser);
                        if (unprotected.Length == AesGcmEncryptionService.KeySizeBytes)
                        {
                            _cachedKey = unprotected;
                            return (byte[])_cachedKey.Clone();
                        }
                    }

                    // Key file missing or invalid; generate a fresh 256-bit key
                    var newKey = new byte[AesGcmEncryptionService.KeySizeBytes];
                    RandomNumberGenerator.Fill(newKey);

                    var directory = Path.GetDirectoryName(keyPath);
                    if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                    {
                        Directory.CreateDirectory(directory);
                    }

                    var protectedBytes = ProtectedData.Protect(newKey, null, DataProtectionScope.CurrentUser);
                    File.WriteAllBytes(keyPath, protectedBytes);

                    _cachedKey = newKey;
                    return (byte[])_cachedKey.Clone();
                }
                catch
                {
                    // Fallback to volatile in-memory key if disk or DPAPI is restricted (e.g. headless/sandbox)
                    if (_cachedKey == null)
                    {
                        _cachedKey = new byte[AesGcmEncryptionService.KeySizeBytes];
                        RandomNumberGenerator.Fill(_cachedKey);
                    }

                    return (byte[])_cachedKey.Clone();
                }
            }
        }

        public static string GetLocalKeyFilePath()
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(localAppData, AppFolderName, SecurityFolderName, KeyFileName);
        }
    }
}

