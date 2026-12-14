using System;
using System.Windows;
using School_Management_System.Models;
using School_Management_System.Services;

namespace School_Management_System.Views
{
    public partial class ReAuthenticationDialog : Window
    {
        private readonly User _user;
        private readonly string _actionDescription;
        private readonly string _entity;
        private readonly long? _entityId;

        public ReAuthenticationDialog(User user, string actionDescription, string entity = "system", long? entityId = null)
        {
            InitializeComponent();
            _user = user ?? throw new ArgumentNullException(nameof(user));
            _actionDescription = string.IsNullOrWhiteSpace(actionDescription) ? "Sensitive Operation" : actionDescription;
            _entity = entity;
            _entityId = entityId;

            txtActionDescription.Text = $"Action: {_actionDescription}";
            btnConfirm.Click += BtnConfirm_Click;
            btnCancel.Click += (_, _) => { DialogResult = false; Close(); };

            Loaded += (_, _) => txtPassword.Focus();
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            var password = txtPassword.Password;
            if (string.IsNullOrWhiteSpace(password))
            {
                ShowError("Password is required.");
                return;
            }

            var verified = SensitiveActionAuthService.VerifyAdminPassword(_user, password);
            if (verified)
            {
                AuditTrailService.LogWithActor(
                    _user.Id,
                    "SENSITIVE_ACTION_AUTHORIZED",
                    _entity,
                    _entityId,
                    null,
                    new { Action = _actionDescription, User = _user.Username });

                DialogResult = true;
                Close();
            }
            else
            {
                AuditTrailService.LogWithActor(
                    _user.Id,
                    "SENSITIVE_ACTION_DENIED",
                    _entity,
                    _entityId,
                    null,
                    new { Action = _actionDescription, User = _user.Username, Reason = "INCORRECT_PASSWORD" });

                ShowError("Incorrect password. Re-authentication failed.");
                txtPassword.SelectAll();
                txtPassword.Focus();
            }
        }

        private void ShowError(string message)
        {
            txtError.Text = message;
            borderError.Visibility = Visibility.Visible;
        }
    }
}

