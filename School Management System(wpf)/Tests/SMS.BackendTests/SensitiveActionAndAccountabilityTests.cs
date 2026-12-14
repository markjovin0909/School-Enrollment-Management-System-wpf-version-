using System;
using School_Management_System.Models;
using School_Management_System.Services;
using Xunit;

namespace SMS.BackendTests
{
    public class SensitiveActionAndAccountabilityTests
    {
        [Fact]
        public void SessionContext_PreviousLoginAtUtc_StoredAndCleared()
        {
            try
            {
                var sampleTime = new DateTime(2026, 11, 15, 10, 30, 0, DateTimeKind.Utc);
                SessionContext.PreviousLoginAtUtc = sampleTime;

                Assert.Equal(sampleTime, SessionContext.PreviousLoginAtUtc);

                SessionContext.Clear();
                Assert.Null(SessionContext.PreviousLoginAtUtc);
                Assert.Null(SessionContext.CurrentUser);
            }
            finally
            {
                SessionContext.Clear();
            }
        }

        [Fact]
        public void SensitiveActionAuthService_VerifyAdminPassword_ValidatesCorrectly()
        {
            const string correctPassword = "AdminSecurePassword!2026";
            var testUser = new User
            {
                Id = 99999,
                Username = "test_admin",
                Role = UserRole.SUPERADMIN,
                PasswordHash = PasswordHasher.HashPassword(correctPassword)
            };

            // Correct password
            Assert.True(SensitiveActionAuthService.VerifyAdminPassword(testUser, correctPassword));

            // Incorrect password
            Assert.False(SensitiveActionAuthService.VerifyAdminPassword(testUser, "WrongPassword!999"));

            // Empty password
            Assert.False(SensitiveActionAuthService.VerifyAdminPassword(testUser, ""));
            Assert.False(SensitiveActionAuthService.VerifyAdminPassword(testUser, "   "));

            // Null user
            Assert.False(SensitiveActionAuthService.VerifyAdminPassword(null!, correctPassword));
        }

        [Fact]
        public void SensitiveActionAuthService_EnsureReAuthenticated_NoCurrentUser_ReturnsFalse()
        {
            SessionContext.Clear();
            var authorized = SensitiveActionAuthService.EnsureReAuthenticated("Database Restore");
            Assert.False(authorized);
        }

        [Fact]
        public void SensitiveActionAuthService_EnsureReAuthenticated_WithAuthorizerHook_ExecutesAndReturnsResult()
        {
            try
            {
                var testUser = new User
                {
                    Id = 88888,
                    Username = "test_admin_auth",
                    Role = UserRole.SUPERADMIN
                };
                SessionContext.CurrentUser = testUser;

                string? recordedAction = null;
                string? recordedEntity = null;
                long? recordedId = null;

                SensitiveActionAuthService.TestAuthorizer = (user, action, entity, entityId, _) =>
                {
                    recordedAction = action;
                    recordedEntity = entity;
                    recordedId = entityId;
                    return action == "Database Restore";
                };

                // Allowed action
                var allowResult = SensitiveActionAuthService.EnsureReAuthenticated("Database Restore", entity: "database", entityId: 101);
                Assert.True(allowResult);
                Assert.Equal("Database Restore", recordedAction);
                Assert.Equal("database", recordedEntity);
                Assert.Equal(101L, recordedId);

                // Denied action
                var denyResult = SensitiveActionAuthService.EnsureReAuthenticated("Unapproved Action", entity: "unknown");
                Assert.False(denyResult);
                Assert.Equal("Unapproved Action", recordedAction);
            }
            finally
            {
                SensitiveActionAuthService.TestAuthorizer = null;
                SessionContext.Clear();
            }
        }
    }
}

