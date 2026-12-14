using System;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using School_Management_System.Services.Cryptography;

namespace School_Management_System.Data.Converters
{
    /// <summary>
    /// EF Core ValueConverter that transparently encrypts nullable strings on database writes
    /// and decrypts on reads using AES-256-GCM authenticated encryption.
    /// Backward-compatible with existing plaintext columns.
    /// </summary>
    internal class EncryptedStringConverter : ValueConverter<string?, string?>
    {
        public EncryptedStringConverter(ConverterMappingHints? mappingHints = null)
            : base(
                v => AesGcmEncryptionService.EncryptString(v, EncryptionKeyProvider.GetMasterKey()),
                v => AesGcmEncryptionService.DecryptString(v, EncryptionKeyProvider.GetMasterKey()),
                mappingHints)
        {
        }

        public EncryptedStringConverter(byte[] explicitKey, ConverterMappingHints? mappingHints = null)
            : base(
                v => AesGcmEncryptionService.EncryptString(v, explicitKey),
                v => AesGcmEncryptionService.DecryptString(v, explicitKey),
                mappingHints)
        {
        }
    }

    /// <summary>
    /// EF Core ValueConverter that transparently encrypts non-nullable strings on database writes
    /// and decrypts on reads using AES-256-GCM authenticated encryption.
    /// Backward-compatible with existing plaintext columns.
    /// </summary>
    internal class EncryptedRequiredStringConverter : ValueConverter<string, string>
    {
        public EncryptedRequiredStringConverter(ConverterMappingHints? mappingHints = null)
            : base(
                v => AesGcmEncryptionService.EncryptString(v, EncryptionKeyProvider.GetMasterKey()) ?? string.Empty,
                v => AesGcmEncryptionService.DecryptString(v, EncryptionKeyProvider.GetMasterKey()) ?? string.Empty,
                mappingHints)
        {
        }

        public EncryptedRequiredStringConverter(byte[] explicitKey, ConverterMappingHints? mappingHints = null)
            : base(
                v => AesGcmEncryptionService.EncryptString(v, explicitKey) ?? string.Empty,
                v => AesGcmEncryptionService.DecryptString(v, explicitKey) ?? string.Empty,
                mappingHints)
        {
        }
    }
}
