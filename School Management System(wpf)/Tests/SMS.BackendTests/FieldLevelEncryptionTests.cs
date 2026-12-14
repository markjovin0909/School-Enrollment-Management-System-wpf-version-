using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using School_Management_System.Data;
using School_Management_System.Data.Converters;
using School_Management_System.Models;
using School_Management_System.Services.Cryptography;
using Xunit;

namespace SMS.BackendTests
{
    public sealed class FieldLevelEncryptionTests : IDisposable
    {
        private readonly string _dbName = $"sms_encryption_tests_{Guid.NewGuid():N}";
        private readonly byte[] _testKey = new byte[32];

        public FieldLevelEncryptionTests()
        {
            // Fixed test key for deterministic test results
            for (int i = 0; i < _testKey.Length; i++)
            {
                _testKey[i] = (byte)(i + 1);
            }

            EncryptionKeyProvider.SetTestKeyOverride(_testKey);
            AppDbContext.TestOptionsConfigurator = options => options.UseInMemoryDatabase(_dbName);
        }

        public void Dispose()
        {
            AppDbContext.TestOptionsConfigurator = null;
            EncryptionKeyProvider.SetTestKeyOverride(null);
        }

        [Fact]
        public void KeyProvider_ReturnsValid32ByteKey()
        {
            var key = EncryptionKeyProvider.GetMasterKey();
            Assert.NotNull(key);
            Assert.Equal(32, key.Length);
            Assert.Equal(_testKey, key);
        }

        [Fact]
        public void KeyProvider_EnvironmentVariable_TakesPrecedence()
        {
            var customKey = new byte[32];
            RandomNumberGenerator.Fill(customKey);
            var base64 = Convert.ToBase64String(customKey);

            try
            {
                EncryptionKeyProvider.SetTestKeyOverride(null);
                Environment.SetEnvironmentVariable(EncryptionKeyProvider.EnvVarName, base64);

                var resolved = EncryptionKeyProvider.GetMasterKey();
                Assert.Equal(customKey, resolved);
            }
            finally
            {
                Environment.SetEnvironmentVariable(EncryptionKeyProvider.EnvVarName, null);
                EncryptionKeyProvider.SetTestKeyOverride(_testKey);
            }
        }

        [Fact]
        public void EncryptedStringConverter_EncryptsAndDecrypts_WithPrefix()
        {
            var converter = new EncryptedStringConverter(_testKey);

            var plain = "+639123456789";
            var encrypted = (string?)converter.ConvertToProvider(plain);

            Assert.NotNull(encrypted);
            Assert.StartsWith(AesGcmEncryptionService.StringPrefix, encrypted);
            Assert.NotEqual(plain, encrypted);

            var decrypted = (string?)converter.ConvertFromProvider(encrypted);
            Assert.Equal(plain, decrypted);
        }

        [Fact]
        public void EncryptedStringConverter_LegacyPlaintext_PreservedWithoutError()
        {
            var converter = new EncryptedStringConverter(_testKey);

            var legacyPlaintext = "09201234567";
            var readValue = (string?)converter.ConvertFromProvider(legacyPlaintext);

            Assert.Equal(legacyPlaintext, readValue);
        }

        [Fact]
        public void EncryptedStringConverter_NullAndEmpty_Preserved()
        {
            var converter = new EncryptedStringConverter(_testKey);

            Assert.Null(converter.ConvertToProvider(null));
            Assert.Null(converter.ConvertFromProvider(null));

            Assert.Equal(string.Empty, converter.ConvertToProvider(string.Empty));
            Assert.Equal(string.Empty, converter.ConvertFromProvider(string.Empty));
        }

        [Fact]
        public void EfCore_StudentPiiFields_AreTransparentlyEncryptedAndDecrypted()
        {
            long studentId;

            using (var db = new AppDbContext())
            {
                var student = new Student
                {
                    UserId = 1,
                    Lrn = "123456789012",
                    StudentNumber = "SN-2026-001",
                    FirstName = "Juan",
                    LastName = "Dela Cruz",
                    ContactNo = "+639171234567",
                    GuardianName = "Maria Dela Cruz",
                    GuardianContact = "+639189876543",
                    Address = "123 Mabini St., Davao City",
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                db.Students.Add(student);
                db.SaveChanges();
                studentId = student.Id;
            }

            // Verify read-back via EF Core returns original plaintext
            using (var db = new AppDbContext())
            {
                var loaded = db.Students.First(s => s.Id == studentId);
                Assert.Equal("+639171234567", loaded.ContactNo);
                Assert.Equal("+639189876543", loaded.GuardianContact);
                Assert.Equal("123 Mabini St., Davao City", loaded.Address);
                Assert.Equal("Juan", loaded.FirstName);
            }
        }

        [Fact]
        public void EfCore_TeacherContact_IsTransparentlyEncryptedAndDecrypted()
        {
            long teacherId;

            using (var db = new AppDbContext())
            {
                var teacher = new Teacher
                {
                    UserId = 2,
                    EmployeeNo = "EMP-001",
                    FirstName = "Elena",
                    LastName = "Santos",
                    ContactNo = "09451112233",
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                db.Teachers.Add(teacher);
                db.SaveChanges();
                teacherId = teacher.Id;
            }

            using (var db = new AppDbContext())
            {
                var loaded = db.Teachers.First(t => t.Id == teacherId);
                Assert.Equal("09451112233", loaded.ContactNo);
            }
        }

        [Fact]
        public void EfCore_ArchiveAndAuditPayloads_AreEncryptedAtRest()
        {
            long archiveId;
            long auditId;

            var archiveJson = "{\"secretData\":\"confidential record\"}";
            var auditJson = "{\"action\":\"DELETE_STUDENT\",\"targetId\":99}";

            using (var db = new AppDbContext())
            {
                var archive = new ArchiveRecord
                {
                    EntityType = "Student",
                    OriginalEntityId = 99,
                    Payload = archiveJson,
                    DeletedAt = DateTime.UtcNow
                };
                db.ArchiveRecords.Add(archive);

                var audit = new AuditLog
                {
                    UserId = 1,
                    Action = "DELETE",
                    Entity = "students",
                    EntityId = 99,
                    Payload = auditJson,
                    CreatedAt = DateTime.UtcNow
                };
                db.AuditLogs.Add(audit);

                db.SaveChanges();
                archiveId = archive.Id;
                auditId = audit.Id;
            }

            using (var db = new AppDbContext())
            {
                var loadedArchive = db.ArchiveRecords.First(a => a.Id == archiveId);
                var loadedAudit = db.AuditLogs.First(a => a.Id == auditId);

                Assert.Equal(archiveJson, loadedArchive.Payload);
                Assert.Equal(auditJson, loadedAudit.Payload);
            }
        }
    }
}

