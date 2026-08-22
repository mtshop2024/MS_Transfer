using Microsoft.Data.Sqlite;
using MSTransfer.Server.Models;

namespace MSTransfer.Server.Data;

public sealed class TransferRepository(string connectionString)
{
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS Devices (
              DeviceId TEXT PRIMARY KEY, ComputerName TEXT NOT NULL,
              ReceiverTokenHash TEXT NOT NULL, CreatedAt TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS Pairings (
              Id TEXT PRIMARY KEY, DeviceId TEXT NOT NULL, TokenHash TEXT NOT NULL UNIQUE,
              Status TEXT NOT NULL, ExpiresAt TEXT NOT NULL, CreatedAt TEXT NOT NULL,
              FOREIGN KEY(DeviceId) REFERENCES Devices(DeviceId));
            CREATE TABLE IF NOT EXISTS Senders (
              TokenHash TEXT PRIMARY KEY, DeviceId TEXT NOT NULL, ExpiresAt TEXT NOT NULL,
              CreatedAt TEXT NOT NULL, FOREIGN KEY(DeviceId) REFERENCES Devices(DeviceId));
            CREATE TABLE IF NOT EXISTS Files (
              Id TEXT PRIMARY KEY, DeviceId TEXT NOT NULL, OriginalName TEXT NOT NULL,
              InternalName TEXT NOT NULL UNIQUE, ContentType TEXT NOT NULL, Size INTEGER NOT NULL,
              UploadedAt TEXT NOT NULL, FOREIGN KEY(DeviceId) REFERENCES Devices(DeviceId));
            CREATE INDEX IF NOT EXISTS IX_Files_DeviceId ON Files(DeviceId, UploadedAt);
            """;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<bool> DeviceExistsAsync(string deviceId, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        var command = CreateCommand(connection, "SELECT COUNT(1) FROM Devices WHERE DeviceId=$id", ("$id", deviceId));
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct)) > 0;
    }

    public async Task AddDeviceAsync(string deviceId, string computerName, string tokenHash, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        var command = CreateCommand(connection,
            "INSERT INTO Devices(DeviceId,ComputerName,ReceiverTokenHash,CreatedAt) VALUES($id,$name,$hash,$now)",
            ("$id", deviceId), ("$name", computerName), ("$hash", tokenHash), ("$now", DateTimeOffset.UtcNow.ToString("O")));
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<DeviceRecord?> FindReceiverAsync(string tokenHash, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        var command = CreateCommand(connection,
            "SELECT DeviceId,ComputerName,ReceiverTokenHash FROM Devices WHERE ReceiverTokenHash=$hash", ("$hash", tokenHash));
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new(reader.GetString(0), reader.GetString(1), reader.GetString(2)) : null;
    }

    public async Task AddPairingAsync(PairingRecord pairing, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        var command = CreateCommand(connection,
            "INSERT INTO Pairings(Id,DeviceId,TokenHash,Status,ExpiresAt,CreatedAt) VALUES($id,$device,$hash,$status,$expires,$now)",
            ("$id", pairing.Id.ToString()), ("$device", pairing.DeviceId), ("$hash", pairing.TokenHash),
            ("$status", pairing.Status), ("$expires", pairing.ExpiresAt.ToString("O")), ("$now", DateTimeOffset.UtcNow.ToString("O")));
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<PairingRecord?> FindPairingByTokenAsync(string tokenHash, CancellationToken ct) =>
        await FindPairingAsync("TokenHash=$value", tokenHash, ct);

    public async Task<PairingRecord?> FindPairingByIdAsync(Guid id, CancellationToken ct) =>
        await FindPairingAsync("Id=$value", id.ToString(), ct);

    private async Task<PairingRecord?> FindPairingAsync(string clause, string value, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        var command = CreateCommand(connection,
            $"SELECT Id,DeviceId,TokenHash,Status,ExpiresAt FROM Pairings WHERE {clause}", ("$value", value));
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new(Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.GetString(2),
            reader.GetString(3), DateTimeOffset.Parse(reader.GetString(4))) : null;
    }

    public async Task ClaimPairingAsync(Guid pairingId, string senderTokenHash, DateTimeOffset senderExpiresAt, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var deviceCommand = CreateCommand(connection, "SELECT DeviceId FROM Pairings WHERE Id=$id", ("$id", pairingId.ToString()));
        deviceCommand.Transaction = (SqliteTransaction)transaction;
        var deviceId = (string?)await deviceCommand.ExecuteScalarAsync(ct) ?? throw new InvalidOperationException("Pairing not found.");
        var senderCommand = CreateCommand(connection,
            "INSERT INTO Senders(TokenHash,DeviceId,ExpiresAt,CreatedAt) VALUES($hash,$device,$expires,$now)",
            ("$hash", senderTokenHash), ("$device", deviceId), ("$expires", senderExpiresAt.ToString("O")),
            ("$now", DateTimeOffset.UtcNow.ToString("O")));
        senderCommand.Transaction = (SqliteTransaction)transaction;
        await senderCommand.ExecuteNonQueryAsync(ct);
        var pairingCommand = CreateCommand(connection, "UPDATE Pairings SET Status='Claimed' WHERE Id=$id AND Status='Pending'", ("$id", pairingId.ToString()));
        pairingCommand.Transaction = (SqliteTransaction)transaction;
        if (await pairingCommand.ExecuteNonQueryAsync(ct) != 1) throw new InvalidOperationException("Pairing is no longer available.");
        await transaction.CommitAsync(ct);
    }

    public async Task<SenderRecord?> FindSenderAsync(string tokenHash, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        var command = CreateCommand(connection, "SELECT DeviceId,TokenHash,ExpiresAt FROM Senders WHERE TokenHash=$hash", ("$hash", tokenHash));
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new(reader.GetString(0), reader.GetString(1), DateTimeOffset.Parse(reader.GetString(2))) : null;
    }

    public async Task AddFileAsync(StoredFileRecord file, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        var command = CreateCommand(connection,
            "INSERT INTO Files(Id,DeviceId,OriginalName,InternalName,ContentType,Size,UploadedAt) VALUES($id,$device,$name,$internal,$type,$size,$at)",
            ("$id", file.Id.ToString()), ("$device", file.DeviceId), ("$name", file.OriginalName),
            ("$internal", file.InternalName), ("$type", file.ContentType), ("$size", file.Size), ("$at", file.UploadedAt.ToString("O")));
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<StoredFileRecord>> ListFilesAsync(string deviceId, CancellationToken ct)
    {
        var results = new List<StoredFileRecord>();
        await using var connection = await OpenAsync(ct);
        var command = CreateCommand(connection,
            "SELECT Id,DeviceId,OriginalName,InternalName,ContentType,Size,UploadedAt FROM Files WHERE DeviceId=$device ORDER BY UploadedAt DESC",
            ("$device", deviceId));
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) results.Add(ReadFile(reader));
        return results;
    }

    public async Task<StoredFileRecord?> FindFileAsync(Guid id, string deviceId, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        var command = CreateCommand(connection,
            "SELECT Id,DeviceId,OriginalName,InternalName,ContentType,Size,UploadedAt FROM Files WHERE Id=$id AND DeviceId=$device",
            ("$id", id.ToString()), ("$device", deviceId));
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadFile(reader) : null;
    }

    public async Task DeleteFileAsync(Guid id, string deviceId, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        var command = CreateCommand(connection, "DELETE FROM Files WHERE Id=$id AND DeviceId=$device", ("$id", id.ToString()), ("$device", deviceId));
        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken ct)
    {
        var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(ct);
        var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys=ON;";
        await pragma.ExecuteNonQueryAsync(ct);
        return connection;
    }

    private static SqliteCommand CreateCommand(SqliteConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var parameter in parameters) command.Parameters.AddWithValue(parameter.Name, parameter.Value);
        return command;
    }

    private static StoredFileRecord ReadFile(SqliteDataReader reader) => new(Guid.Parse(reader.GetString(0)), reader.GetString(1),
        reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetInt64(5), DateTimeOffset.Parse(reader.GetString(6)));
}

