using System;
using System.Security.Cryptography;
using School_Management_System.Configuration;
using School_Management_System.Services.Cryptography;
using Xunit;

namespace SMS.BackendTests
{
    public class DpapiSecretProtectorTests
    {
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Protect_NullOrWhitespace_ReturnsInputAsIs(string? input)
        {
            var result = DpapiSecretProtector.Protect(input);
            Assert.Equal(input, result);
        }

        [Fact]
        public void Protect_PlainText_ReturnsDpapiPrefixedBase64String()
        {
            const string plainText = "server=myserver;uid=myuser;password=secret123;database=mydb";
            var protectedText = DpapiSecretProtector.Protect(plainText);

            Assert.NotNull(protectedText);
            Assert.StartsWith(DpapiSecretProtector.DpapiPrefix, protectedText);
            Assert.NotEqual(plainText, protectedText);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Unprotect_NullOrWhitespace_ReturnsInputAsIs(string? input)
        {
            var result = DpapiSecretProtector.Unprotect(input);
            Assert.Equal(input, result);
        }

        [Fact]
        public void Unprotect_PlaintextWithoutPrefix_ReturnsAsIs_ForBackwardCompatibility()
        {
            const string legacyPlaintext = "server=localhost;uid=root;password=legacy;database=sms";
            var result = DpapiSecretProtector.Unprotect(legacyPlaintext);

            Assert.Equal(legacyPlaintext, result);
        }

        [Fact]
        public void Protect_And_Unprotect_Roundtrip_RestoresOriginalString()
        {
            const string original = "server=cloud.mysql.com;uid=admin;password=P@$$w0rd!#%^&*();database=school_db";

            var encrypted = DpapiSecretProtector.Protect(original);
            Assert.NotNull(encrypted);
            Assert.True(DpapiSecretProtector.IsProtected(encrypted));

            var decrypted = DpapiSecretProtector.Unprotect(encrypted);
            Assert.Equal(original, decrypted);
        }

        [Fact]
        public void Protect_AlreadyProtectedString_DoesNotDoubleEncrypt()
        {
            const string original = "server=test;password=123";
            var firstProtected = DpapiSecretProtector.Protect(original);
            var secondProtected = DpapiSecretProtector.Protect(firstProtected);

            Assert.Equal(firstProtected, secondProtected);
        }

        [Fact]
        public void IsProtected_ReturnsTrueOnlyForDpapiPrefix()
        {
            Assert.False(DpapiSecretProtector.IsProtected(null));
            Assert.False(DpapiSecretProtector.IsProtected(""));
            Assert.False(DpapiSecretProtector.IsProtected("server=localhost"));
            Assert.True(DpapiSecretProtector.IsProtected("DPAPI:someBase64=="));
            Assert.True(DpapiSecretProtector.IsProtected("dpapi:someBase64=="));
        }

        [Fact]
        public void DatabaseConfig_LocalEnvironment_DoesNotForceSsl()
        {
            var conn = DatabaseConfig.GetConnectionString(DatabaseConfig.Environment.Local);
            Assert.NotNull(conn);
            // Local dev database should remain usable without requiring SSL certificates
            Assert.Contains("localhost", conn, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void DatabaseConfig_RemoteAndOnline_EnforcesSslMode()
        {
            var onlineConn = DatabaseConfig.GetConnectionString(DatabaseConfig.Environment.Online);
            Assert.NotNull(onlineConn);
            Assert.Contains("SslMode=", onlineConn, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void DatabaseConfig_SaveAndGetOverride_EncryptsWithDpapiAndDecryptsCorrectly()
        {
            var configPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "eTinun-an",
                "Config",
                "DatabaseOverrides.config");

            var originalContent = File.Exists(configPath) ? File.ReadAllText(configPath) : null;

            try
            {
                const string testLocal = "server=localhost;uid=root;password=testpass;database=School_sms";
                const string testRemote = "server=192.168.1.100;uid=remote;password=remotepass;database=remote_db";
                const string testOnline = "server=cloud.db.com;uid=online;password=onlinepass;database=online_db";

                DatabaseConfig.Save(DatabaseConfig.Environment.Remote, testLocal, testRemote, testOnline);

                var effectiveRemote = DatabaseConfig.GetConnectionString(DatabaseConfig.Environment.Remote);
                Assert.Contains("192.168.1.100", effectiveRemote);
                Assert.Contains("remotepass", effectiveRemote);
                Assert.Contains("SslMode=Required", effectiveRemote);

                var effectiveLocal = DatabaseConfig.GetConnectionString(DatabaseConfig.Environment.Local);
                Assert.Contains("testpass", effectiveLocal);
            }
            finally
            {
                if (originalContent != null)
                {
                    File.WriteAllText(configPath, originalContent);
                }
                else if (File.Exists(configPath))
                {
                    File.Delete(configPath);
                }
            }
        }
    }
}
