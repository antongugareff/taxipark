using System.Data;
using Microsoft.EntityFrameworkCore;

namespace TaxiPark.Bank;

public static class BankSchemaUpgrader
{
    public static void Ensure(BankDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        connection.Open();
        try
        {
            var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA table_info(\"Payments\")";
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    columns.Add(reader.GetString(1));
                }
            }

            if (columns.Count == 0)
            {
                return;
            }

            AddColumnIfMissing(connection, columns, "CapturedAmount", "TEXT NOT NULL DEFAULT '0'");
            AddColumnIfMissing(connection, columns, "AuthorizedAtUtc", "TEXT NULL");
            AddColumnIfMissing(connection, columns, "CapturedAtUtc", "TEXT NULL");
            AddColumnIfMissing(connection, columns, "VoidedAtUtc", "TEXT NULL");

            using var update = connection.CreateCommand();
            update.CommandText = """
                UPDATE Payments
                SET Status = 'Captured',
                    CapturedAmount = Amount,
                    AuthorizedAtUtc = COALESCE(PaidAtUtc, CreatedAtUtc),
                    CapturedAtUtc = COALESCE(PaidAtUtc, CreatedAtUtc)
                WHERE Status = 'Paid';
                """;
            update.ExecuteNonQuery();
        }
        finally
        {
            connection.Close();
        }
    }

    private static void AddColumnIfMissing(
        System.Data.Common.DbConnection connection,
        HashSet<string> columns,
        string column,
        string definition)
    {
        if (columns.Contains(column))
        {
            return;
        }

        using var command = connection.CreateCommand();
        command.CommandText = $"ALTER TABLE Payments ADD COLUMN \"{column}\" {definition}";
        command.ExecuteNonQuery();
        columns.Add(column);
    }
}
