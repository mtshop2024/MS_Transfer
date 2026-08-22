namespace MSTransfer.Server.Services;

public sealed class FileValidationService
{
    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg",
        [".png"] = "image/png", [".pdf"] = "application/pdf"
    };

    public string ValidateNameAndType(string fileName)
    {
        var name = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(name) || name != fileName || name is "." or "..")
            throw new InvalidDataException("Invalid file name.");
        var extension = Path.GetExtension(name);
        if (!Types.TryGetValue(extension, out var contentType))
            throw new InvalidDataException("Unsupported file type.");
        return contentType;
    }

    public async Task ValidateSignatureAsync(string path, string expectedType, CancellationToken cancellationToken)
    {
        var header = new byte[8];
        await using var stream = File.OpenRead(path);
        var read = await stream.ReadAsync(header, cancellationToken);
        var valid = expectedType switch
        {
            "image/jpeg" => read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            "image/png" => read >= 8 && header.SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            "application/pdf" => read >= 5 && header.AsSpan(0, 5).SequenceEqual("%PDF-"u8),
            _ => false
        };
        if (!valid) throw new InvalidDataException("The file content does not match its extension.");
    }
}

