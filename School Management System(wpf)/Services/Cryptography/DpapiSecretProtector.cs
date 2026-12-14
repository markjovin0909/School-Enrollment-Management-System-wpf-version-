using System;
using System.Security.Cryptography;
using System.Text;

namespace School_Management_System.Services.Cryptography
{
    /// <summary>
    /// Provides cryptographic protection for local configuration secrets and connection strings
    /// using the Windows Data Protection API (DPAPI).
    /// </summary>
    internal static class DpapiSecretProtector
    {
        public const string DpapiPrefix = "DPAPI:";

        /// <summary>
        /// Encrypts plaintext data using DPAPI and returns a prefixed base64 string.
        /// </summary>
        public static string? Protect(
            string? plainText,
            DataProtectionScope scope = DataProtectionScope.CurrentUser,
            byte[]? optionalEntropy = null)
        {
            if (string.IsNullOrWhiteSpace(plainText))
            {
                return plainText;
            }

            // If already protected, return as is
            if (IsProtected(plainText))
            {
                return plainText;
            }

            try
            {
                var plainBytes = Encoding.UTF8.GetBytes(plainText);
                var encryptedBytes = ProtectedData.Protect(plainBytes, optionalEntropy, scope);
                return $"{DpapiPrefix}{Convert.ToBase64String(encryptedBytes)}";
            }
            catch (PlatformNotSupportedException)
            {
                // Fallback on non-Windows platforms if any
                return plainText;
            }
            catch (Exception ex)
            {
                throw new CryptographicException("Failed to protect secret using DPAPI.", ex);
            }
        }

        /// <summary>
        /// Decrypts DPAPI-protected base64 string. If the value does not have the DPAPI prefix,
        /// returns it as-is for transparent backward compatibility.
        /// </summary>
        public static string? Unprotect(
            string? cipherText,
            DataProtectionScope scope = DataProtectionScope.CurrentUser,
            byte[]? optionalEntropy = null)
        {
            if (string.IsNullOrWhiteSpace(cipherText))
            {
                return cipherText;
            }

            // Backward compatibility: If not prefixed with DPAPI:, treat as legacy plaintext
            if (!IsProtected(cipherText))
            {
                return cipherText;
            }

            try
            {
                var base64Part = cipherText[DpapiPrefix.Length..];
                var encryptedBytes = Convert.FromBase64String(base64Part);
                var decryptedBytes = ProtectedData.Unprotect(encryptedBytes, optionalEntropy, scope);
                return Encoding.UTF8.GetString(decryptedBytes);
            }
            catch (PlatformNotSupportedException)
            {
                return cipherText;
            }
            catch (Exception ex)
            {
                throw new CryptographicException("Failed to unprotect secret using DPAPI.", ex);
            }
        }

        /// <summary>
        /// Returns true if the string is prefixed with the DPAPI marker.
        /// </summary>
        public static bool IsProtected(string? value)
        {
            return !string.IsNullOrWhiteSpace(value) &&
                   value.StartsWith(DpapiPrefix, StringComparison.OrdinalIgnoreCase);
        }
    }
}

