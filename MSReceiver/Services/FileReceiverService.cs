using MSReceiver.Models;

namespace MSReceiver.Services;

public sealed class FileReceiverService
{
    private const long MaximumFileSize = 250L * 1024 * 1024;
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".png", ".pdf" };
    private readonly NotificationService _notifications;

    public FileReceiverService(NotificationService notifications) => _notifications = notifications;

    public async Task<ReceivedFile> ReceiveLocalFileAsync(
        string sourcePath, string destinationFolder, CancellationToken cancellationToken = default)
    {
        var source = new FileInfo(sourcePath);
        if (!source.Exists) throw new FileNotFoundException("The selected file does not exist.", sourcePath);
        if (!SupportedExtensions.Contains(source.Extension)) throw new InvalidDataException("Unsupported file type.");
        if (source.Length > MaximumFileSize) throw new InvalidDataException("The file exceeds the 250 MB limit.");

        Directory.CreateDirectory(destinationFolder);
        var safeName = GetSafeFileName(source.Name);
        var destination = GetAvailablePath(destinationFolder, safeName);
        await using var input = new FileStream(source.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        await input.CopyToAsync(output, cancellationToken);

        var result = FromFile(destination, DateTime.Now);
        _notifications.ShowNewDocument(result.FileName);
        return result;
    }

    public IReadOnlyList<ReceivedFile> LoadReceivedFiles(string folder)
    {
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder)
            .Where(path => SupportedExtensions.Contains(Path.GetExtension(path)))
            .Select(path => FromFile(path, File.GetCreationTime(path)))
            .OrderByDescending(file => file.ReceivedDate)
            .ToList();
    }

    private static ReceivedFile FromFile(string path, DateTime receivedDate)
    {
        var info = new FileInfo(path);
        return new ReceivedFile
        {
            FileName = info.Name,
            FullPath = info.FullName,
            Type = info.Extension.TrimStart('.').ToUpperInvariant(),
            SizeBytes = info.Length,
            ReceivedDate = receivedDate
        };
    }

    private static string GetSafeFileName(string input)
    {
        var fileName = Path.GetFileName(input);
        if (string.IsNullOrWhiteSpace(fileName) || fileName is "." or "..")
            return $"received-{Guid.NewGuid():N}";
        foreach (var character in Path.GetInvalidFileNameChars())
            fileName = fileName.Replace(character, '_');
        return fileName;
    }

    private static string GetAvailablePath(string folder, string fileName)
    {
        var initial = Path.Combine(folder, fileName);
        if (!File.Exists(initial)) return initial;
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        return Path.Combine(folder, $"{stem}-{Guid.NewGuid():N}{extension}");
    }
}

