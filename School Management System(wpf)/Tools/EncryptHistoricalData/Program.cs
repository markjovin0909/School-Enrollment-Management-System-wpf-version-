using System;
using System.Collections.Generic;
using MySql.Data.MySqlClient;
using School_Management_System.Configuration;
using School_Management_System.Services.Cryptography;

Console.WriteLine("=========================================================");
Console.WriteLine("  eTinun-an Historical Database Encryption Migration");
Console.WriteLine("=========================================================");

try
{
    // Parse target environment from command line args (defaulting to Local)
    var targetEnv = DatabaseConfig.Environment.Local;
    for (int i = 0; i < args.Length; i++)
    {
        if ((args[i] == "--env" || args[i] == "-e") && i + 1 < args.Length)
        {
            if (Enum.TryParse<DatabaseConfig.Environment>(args[i + 1], ignoreCase: true, out var parsed))
            {
                targetEnv = parsed;
            }
        }
    }

    var connectionString = DatabaseConfig.GetConnectionString(targetEnv);
    var masterKey = EncryptionKeyProvider.GetMasterKey();
    var keyPath = EncryptionKeyProvider.GetLocalKeyFilePath();

    Console.WriteLine($"Target Environment: {targetEnv}");
    Console.WriteLine($"Master Key:        Resolved (32 bytes / 256 bits)");
    Console.WriteLine($"Key Path:          {keyPath}");
    Console.WriteLine("Connecting to database...");

    using var connection = new MySqlConnection(connectionString);
    connection.Open();
    Console.WriteLine($"Connected to MySQL database ({connection.Database}) on {connection.DataSource}");
    Console.WriteLine();

    // 1. Migrate Students
    Console.WriteLine("--- Migrating Students (contact_no, guardian_contact, address) ---");
    int studentsUpdated = 0;
    var studentRows = new List<(long Id, string? Contact, string? Guardian, string? Address)>();

    using (var cmd = new MySqlCommand(
        "SELECT Id, contact_no, guardian_contact, address FROM students " +
        "WHERE (contact_no IS NOT NULL AND contact_no != '' AND contact_no NOT LIKE 'ENC:v1:%') " +
        "   OR (guardian_contact IS NOT NULL AND guardian_contact != '' AND guardian_contact NOT LIKE 'ENC:v1:%') " +
        "   OR (address IS NOT NULL AND address != '' AND address NOT LIKE 'ENC:v1:%');", connection))
    using (var reader = cmd.ExecuteReader())
    {
        while (reader.Read())
        {
            var id = reader.GetInt64(0);
            var contact = reader.IsDBNull(1) ? null : reader.GetString(1);
            var guardian = reader.IsDBNull(2) ? null : reader.GetString(2);
            var address = reader.IsDBNull(3) ? null : reader.GetString(3);
            studentRows.Add((id, contact, guardian, address));
        }
    }

    foreach (var row in studentRows)
    {
        var encContact = AesGcmEncryptionService.EncryptString(row.Contact, masterKey);
        var encGuardian = AesGcmEncryptionService.EncryptString(row.Guardian, masterKey);
        var encAddress = AesGcmEncryptionService.EncryptString(row.Address, masterKey);

        using var updateCmd = new MySqlCommand(
            "UPDATE students SET contact_no = @c, guardian_contact = @g, address = @a WHERE Id = @id;", connection);
        updateCmd.Parameters.AddWithValue("@c", (object?)encContact ?? DBNull.Value);
        updateCmd.Parameters.AddWithValue("@g", (object?)encGuardian ?? DBNull.Value);
        updateCmd.Parameters.AddWithValue("@a", (object?)encAddress ?? DBNull.Value);
        updateCmd.Parameters.AddWithValue("@id", row.Id);
        updateCmd.ExecuteNonQuery();
        studentsUpdated++;
    }
    Console.WriteLine($"  -> Successfully encrypted {studentsUpdated} student record(s).");

    // 2. Migrate Teachers
    Console.WriteLine("--- Migrating Teachers (contact_no) ---");
    int teachersUpdated = 0;
    var teacherRows = new List<(long Id, string? Contact)>();

    using (var cmd = new MySqlCommand(
        "SELECT Id, contact_no FROM teachers " +
        "WHERE contact_no IS NOT NULL AND contact_no != '' AND contact_no NOT LIKE 'ENC:v1:%';", connection))
    using (var reader = cmd.ExecuteReader())
    {
        while (reader.Read())
        {
            var id = reader.GetInt64(0);
            var contact = reader.IsDBNull(1) ? null : reader.GetString(1);
            teacherRows.Add((id, contact));
        }
    }

    foreach (var row in teacherRows)
    {
        var encContact = AesGcmEncryptionService.EncryptString(row.Contact, masterKey);

        using var updateCmd = new MySqlCommand(
            "UPDATE teachers SET contact_no = @c WHERE Id = @id;", connection);
        updateCmd.Parameters.AddWithValue("@c", (object?)encContact ?? DBNull.Value);
        updateCmd.Parameters.AddWithValue("@id", row.Id);
        updateCmd.ExecuteNonQuery();
        teachersUpdated++;
    }
    Console.WriteLine($"  -> Successfully encrypted {teachersUpdated} teacher record(s).");

    // 3. Migrate Archive Records
    Console.WriteLine("--- Migrating Archive Records (payload) ---");
    int archiveUpdated = 0;
    var archiveRows = new List<(long Id, string? Payload)>();

    using (var cmd = new MySqlCommand(
        "SELECT Id, payload FROM archive_records " +
        "WHERE payload IS NOT NULL AND payload != '' AND payload NOT LIKE 'ENC:v1:%';", connection))
    using (var reader = cmd.ExecuteReader())
    {
        while (reader.Read())
        {
            var id = reader.GetInt64(0);
            var payload = reader.IsDBNull(1) ? null : reader.GetString(1);
            archiveRows.Add((id, payload));
        }
    }

    foreach (var row in archiveRows)
    {
        var encPayload = AesGcmEncryptionService.EncryptString(row.Payload, masterKey);

        using var updateCmd = new MySqlCommand(
            "UPDATE archive_records SET payload = @p WHERE Id = @id;", connection);
        updateCmd.Parameters.AddWithValue("@p", (object?)encPayload ?? DBNull.Value);
        updateCmd.Parameters.AddWithValue("@id", row.Id);
        updateCmd.ExecuteNonQuery();
        archiveUpdated++;
    }
    Console.WriteLine($"  -> Successfully encrypted {archiveUpdated} archive record(s).");

    // 4. Migrate Audit Logs
    Console.WriteLine("--- Migrating Audit Logs (payload) ---");
    int auditUpdated = 0;
    var auditRows = new List<(long Id, string? Payload)>();

    using (var cmd = new MySqlCommand(
        "SELECT Id, payload FROM audit_logs " +
        "WHERE payload IS NOT NULL AND payload != '' AND payload NOT LIKE 'ENC:v1:%';", connection))
    using (var reader = cmd.ExecuteReader())
    {
        while (reader.Read())
        {
            var id = reader.GetInt64(0);
            var payload = reader.IsDBNull(1) ? null : reader.GetString(1);
            auditRows.Add((id, payload));
        }
    }

    foreach (var row in auditRows)
    {
        var encPayload = AesGcmEncryptionService.EncryptString(row.Payload, masterKey);

        using var updateCmd = new MySqlCommand(
            "UPDATE audit_logs SET payload = @p WHERE Id = @id;", connection);
        updateCmd.Parameters.AddWithValue("@p", (object?)encPayload ?? DBNull.Value);
        updateCmd.Parameters.AddWithValue("@id", row.Id);
        updateCmd.ExecuteNonQuery();
        auditUpdated++;
    }
    Console.WriteLine($"  -> Successfully encrypted {auditUpdated} audit log(s).");

    Console.WriteLine();
    Console.WriteLine("=========================================================");
    Console.WriteLine("  Migration Completed Successfully");
    Console.WriteLine($"  Total records encrypted across all tables: {studentsUpdated + teachersUpdated + archiveUpdated + auditUpdated}");
    Console.WriteLine("=========================================================");
}
catch (Exception ex)
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"\n[ERROR] Migration failed: {ex.Message}");
    Console.WriteLine(ex.StackTrace);
    Console.ResetColor();
    Environment.Exit(1);
}

