using Npgsql;

namespace BrainArena.Infrastructure.Data;

public static class PostgresConnection
{
    /// <summary>
    /// Hosting panels hand out <c>postgresql://user:password@host/database</c> addresses, which Npgsql does not
    /// read. Converts one to Npgsql's format and returns anything else untouched. TLS is always on: names with a
    /// domain get VerifyFull; private single-label names, whose certificates cannot be verified, get Require.
    /// </summary>
    public static string? Normalize(string? value)
    {
        var text = value?.Trim();
        if (text is null || !(text.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase) ||
                              text.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)))
            return value;

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
            throw new FormatException("The PostgreSQL address is not valid.");
        // Dropping an option such as sslmode silently would be worse than refusing it.
        if (uri.Query.Length > 0 || uri.Fragment.Length > 0)
            throw new FormatException("The PostgreSQL address must not have options.");

        var user = uri.UserInfo.Split(':', 2);
        return new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort || uri.Port < 0 ? 5432 : uri.Port,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
            Username = Uri.UnescapeDataString(user[0]),
            Password = user.Length == 2 ? Uri.UnescapeDataString(user[1]) : null,
            SslMode = uri.Host.Contains('.') ? SslMode.VerifyFull : SslMode.Require,
            GssEncryptionMode = GssEncryptionMode.Disable
        }.ConnectionString;
    }
}
