using System;
using System.Windows;
using School_Management_System.Data;
using School_Management_System.Models;
using School_Management_System.Views;

namespace School_Management_System.Services
{
    internal static class SensitiveActionAuthService
    {
        /// <summary>
        /// Optional authorizer hook for headless/automated unit testing.
        /// </summary>
        internal static Func<User, string, string, long?, Window?, bool>? TestAuthorizer { get; set; }

        /// <summary>
        /// Verifies whether the provided password matches the given user.
        /// </summary>
        public static bool VerifyAdminPassword(User user, string password)
        {
            if (user == null || string.IsNullOrWhiteSpace(password))
            {
                return false;
            }

            try
            {
                using var db = new AppDbContext();
                var dbUser = db.Users.Find(user.Id);
                if (dbUser != null && !string.IsNullOrWhiteSpace(dbUser.PasswordHash))
                {
                    return PasswordHasher.VerifyPassword(password, dbUser.PasswordHash);
                }
            }
            catch
            {
                // Fallback to in-memory hash if database query fails
            }

            if (!string.IsNullOrWhiteSpace(user.PasswordHash))
            {
                return PasswordHasher.VerifyPassword(password, user.PasswordHash);
            }

            return false;
        }

        /// <summary>
        /// Prompts the current administrator to re-authenticate before executing a sensitive action.
        /// Returns true if authentication succeeded; false if canceled or failed.
        /// </summary>
        public static bool EnsureReAuthenticated(
            string actionDescription,
            Window? owner = null,
            string entity = "system",
            long? entityId = null)
        {
            var currentUser = SessionContext.CurrentUser;
            if (currentUser == null)
            {
                return false;
            }

            if (TestAuthorizer != null)
            {
                return TestAuthorizer(currentUser, actionDescription, entity, entityId, owner);
            }

            var targetOwner = owner ?? Application.Current?.MainWindow;
            var dialog = new ReAuthenticationDialog(currentUser, actionDescription, entity, entityId)
            {
                Owner = targetOwner
            };

            return dialog.ShowDialog() == true;
        }
    }
}

