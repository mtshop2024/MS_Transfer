using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using MSTransfer.Server.Configuration;
using MSTransfer.Server.Data;
using MSTransfer.Server.Models;
using MSTransfer.Server.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services.Configure<ServerOptions>(builder.Configuration.GetSection(ServerOptions.SectionName));
var options = builder.Configuration.GetSection(ServerOptions.SectionName).Get<ServerOptions>() ?? new ServerOptions();
var databasePath = Path.GetFullPath(options.DatabasePath, builder.Environment.ContentRootPath);
var storagePath = Path.GetFullPath(options.StoragePath, builder.Environment.ContentRootPath);
Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
Directory.CreateDirectory(storagePath);
builder.Services.Configure<FormOptions>(form => form.MultipartBodyLengthLimit = options.MaximumFileSizeBytes + 1_048_576);
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = options.MaximumFileSizeBytes + 1_048_576);
builder.Services.AddSingleton(new TransferRepository(new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString()));
builder.Services.AddSingleton<TokenService>();
builder.Services.AddSingleton<FileValidationService>();

var app = builder.Build();
await app.Services.GetRequiredService<TransferRepository>().InitializeAsync();
if (!app.Environment.IsDevelopment()) app.UseHttpsRedirection();

app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "MS Transfer Server" }));

app.MapPost("/api/v1/devices/register", async (RegisterDeviceRequest request, TransferRepository repository,
    TokenService tokens, CancellationToken ct) =>
{
    var deviceId = request.DeviceId?.ToUpperInvariant();
    if (deviceId is null || !Regex.IsMatch(deviceId, "^MSR-[A-F0-9]{12}$", RegexOptions.IgnoreCase) ||
        string.IsNullOrWhiteSpace(request.ComputerName) || request.ComputerName.Length > 100)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["device"] = ["Invalid device registration data."] });
    if (await repository.DeviceExistsAsync(deviceId, ct))
        return Results.Conflict(new { error = "Device is already registered. Its token cannot be retrieved again." });
    var receiverToken = tokens.GenerateToken();
    await repository.AddDeviceAsync(deviceId, request.ComputerName.Trim(), tokens.Hash(receiverToken), ct);
    return Results.Created($"/api/v1/devices/{deviceId}", new RegisterDeviceResponse(deviceId, receiverToken));
});

app.MapPost("/api/v1/pairings", async (HttpRequest request, TransferRepository repository, TokenService tokens,
    IOptions<ServerOptions> serverOptions, CancellationToken ct) =>
{
    var receiver = await AuthenticateReceiverAsync(request, repository, tokens, ct);
    if (receiver is null) return Results.Unauthorized();
    var rawToken = tokens.GenerateToken();
    var pairing = new PairingRecord(Guid.NewGuid(), receiver.DeviceId, tokens.Hash(rawToken), "Pending",
        DateTimeOffset.UtcNow.AddMinutes(serverOptions.Value.PairingLifetimeMinutes));
    await repository.AddPairingAsync(pairing, ct);
    var uri = $"ms-transfer://pair?token={Uri.EscapeDataString(rawToken)}";
    return Results.Ok(new CreatePairingResponse(pairing.Id, rawToken, uri, pairing.ExpiresAt));
});

app.MapGet("/api/v1/pairings/{id:guid}", async (Guid id, HttpRequest request, TransferRepository repository,
    TokenService tokens, CancellationToken ct) =>
{
    var receiver = await AuthenticateReceiverAsync(request, repository, tokens, ct);
    if (receiver is null) return Results.Unauthorized();
    var pairing = await repository.FindPairingByIdAsync(id, ct);
    if (pairing is null || pairing.DeviceId != receiver.DeviceId) return Results.NotFound();
    var status = pairing.ExpiresAt <= DateTimeOffset.UtcNow && pairing.Status == "Pending" ? "Expired" : pairing.Status;
    return Results.Ok(new PairingStatusResponse(pairing.Id, status, pairing.ExpiresAt));
});

app.MapPost("/api/v1/pairings/{pairingToken}/claim", async (string pairingToken, ClaimPairingRequest request,
    TransferRepository repository, TokenService tokens, IOptions<ServerOptions> serverOptions, CancellationToken ct) =>
{
    var pairing = await repository.FindPairingByTokenAsync(tokens.Hash(pairingToken), ct);
    if (pairing is null) return Results.NotFound(new { error = "Pairing not found." });
    if (pairing.Status != "Pending" || pairing.ExpiresAt <= DateTimeOffset.UtcNow)
        return Results.BadRequest(new { error = "Pairing is expired or already claimed." });
    var senderToken = tokens.GenerateToken();
    var senderExpires = DateTimeOffset.UtcNow.AddDays(serverOptions.Value.SenderTokenLifetimeDays);
    try { await repository.ClaimPairingAsync(pairing.Id, tokens.Hash(senderToken), senderExpires, ct); }
    catch (InvalidOperationException) { return Results.Conflict(new { error = "Pairing was already claimed." }); }
    return Results.Ok(new ClaimPairingResponse(pairing.DeviceId, senderToken, senderExpires));
});

app.MapPost("/api/v1/files", async (HttpRequest request, TransferRepository repository, TokenService tokens,
    FileValidationService validation, IOptions<ServerOptions> serverOptions, CancellationToken ct) =>
{
    var sender = await AuthenticateSenderAsync(request, repository, tokens, ct);
    if (sender is null) return Results.Unauthorized();
    if (!request.HasFormContentType) return Results.BadRequest(new { error = "multipart/form-data is required." });
    var form = await request.ReadFormAsync(ct);
    var upload = form.Files.GetFile("file");
    if (upload is null || upload.Length == 0) return Results.BadRequest(new { error = "A file is required." });
    if (upload.Length > serverOptions.Value.MaximumFileSizeBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
    string contentType;
    try { contentType = validation.ValidateNameAndType(upload.FileName); }
    catch (InvalidDataException ex) { return Results.BadRequest(new { error = ex.Message }); }
    var id = Guid.NewGuid();
    var internalName = id.ToString("N") + Path.GetExtension(upload.FileName).ToLowerInvariant();
    var finalPath = Path.Combine(storagePath, internalName);
    var temporaryPath = finalPath + ".upload";
    try
    {
        await using (var output = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            await upload.CopyToAsync(output, ct);
        await validation.ValidateSignatureAsync(temporaryPath, contentType, ct);
        File.Move(temporaryPath, finalPath);
        var record = new StoredFileRecord(id, sender.DeviceId, Path.GetFileName(upload.FileName), internalName,
            contentType, upload.Length, DateTimeOffset.UtcNow);
        await repository.AddFileAsync(record, ct);
        return Results.Created($"/api/v1/files/{id}", ToResponse(record));
    }
    catch (InvalidDataException ex) { File.Delete(temporaryPath); return Results.BadRequest(new { error = ex.Message }); }
    catch { File.Delete(temporaryPath); File.Delete(finalPath); throw; }
});

app.MapGet("/api/v1/files", async (HttpRequest request, TransferRepository repository, TokenService tokens, CancellationToken ct) =>
{
    var receiver = await AuthenticateReceiverAsync(request, repository, tokens, ct);
    if (receiver is null) return Results.Unauthorized();
    return Results.Ok((await repository.ListFilesAsync(receiver.DeviceId, ct)).Select(ToResponse));
});

app.MapGet("/api/v1/files/{id:guid}/download", async (Guid id, HttpRequest request, TransferRepository repository,
    TokenService tokens, CancellationToken ct) =>
{
    var receiver = await AuthenticateReceiverAsync(request, repository, tokens, ct);
    if (receiver is null) return Results.Unauthorized();
    var file = await repository.FindFileAsync(id, receiver.DeviceId, ct);
    if (file is null) return Results.NotFound();
    var path = Path.Combine(storagePath, file.InternalName);
    return File.Exists(path) ? Results.File(path, file.ContentType, file.OriginalName, enableRangeProcessing: true) : Results.NotFound();
});

app.MapDelete("/api/v1/files/{id:guid}", async (Guid id, HttpRequest request, TransferRepository repository,
    TokenService tokens, CancellationToken ct) =>
{
    var receiver = await AuthenticateReceiverAsync(request, repository, tokens, ct);
    if (receiver is null) return Results.Unauthorized();
    var file = await repository.FindFileAsync(id, receiver.DeviceId, ct);
    if (file is null) return Results.NotFound();
    await repository.DeleteFileAsync(id, receiver.DeviceId, ct);
    File.Delete(Path.Combine(storagePath, file.InternalName));
    return Results.NoContent();
});

app.Run();

static FileItemResponse ToResponse(StoredFileRecord file) =>
    new(file.Id, file.OriginalName, file.ContentType, file.Size, file.UploadedAt);

static string? GetBearer(HttpRequest request)
{
    var value = request.Headers.Authorization.ToString();
    return value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? value[7..].Trim() : null;
}

static async Task<DeviceRecord?> AuthenticateReceiverAsync(HttpRequest request, TransferRepository repository, TokenService tokens, CancellationToken ct)
{
    var bearer = GetBearer(request);
    return string.IsNullOrWhiteSpace(bearer) ? null : await repository.FindReceiverAsync(tokens.Hash(bearer), ct);
}

static async Task<SenderRecord?> AuthenticateSenderAsync(HttpRequest request, TransferRepository repository, TokenService tokens, CancellationToken ct)
{
    var bearer = GetBearer(request);
    if (string.IsNullOrWhiteSpace(bearer)) return null;
    var sender = await repository.FindSenderAsync(tokens.Hash(bearer), ct);
    return sender is not null && sender.ExpiresAt > DateTimeOffset.UtcNow ? sender : null;
}

public partial class Program;
