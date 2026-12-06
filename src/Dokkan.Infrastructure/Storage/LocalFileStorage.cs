using Dokkan.Application.Common.Interfaces;
using Microsoft.Extensions.Options;

namespace Dokkan.Infrastructure.Storage;

public sealed class FileStorageOptions
{
    public const string SectionName = "FileStorage";

    /// <summary>Folder for local files. Relative paths are resolved from the API's content root.</summary>
    public string LocalRoot { get; set; } = "App_Data/files";
}

/// <summary>Stores files on local disk. Swap for an Azure Blob implementation of <see cref="IFileStorage"/> later.</summary>
public sealed class LocalFileStorage(IOptions<FileStorageOptions> options) : IFileStorage
{
    private readonly string _root = Path.GetFullPath(options.Value.LocalRoot);

    public async Task<string> SaveAsync(Stream content, string fileName, string folder, CancellationToken cancellationToken = default)
    {
        var safeFolder = string.Concat(folder.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_'));
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var relative = Path.Combine(safeFolder, DateTime.UtcNow.ToString("yyyy/MM", System.Globalization.CultureInfo.InvariantCulture), $"{Guid.NewGuid():N}{extension}")
            .Replace('\\', '/');

        var fullPath = Resolve(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await using var file = File.Create(fullPath);
        await content.CopyToAsync(file, cancellationToken);
        return relative;
    }

    public Task<Stream> OpenReadAsync(string path, CancellationToken cancellationToken = default) =>
        Task.FromResult<Stream>(File.OpenRead(Resolve(path)));

    public Task DeleteAsync(string path, CancellationToken cancellationToken = default)
    {
        var fullPath = Resolve(path);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    private string Resolve(string relative)
    {
        var fullPath = Path.GetFullPath(Path.Combine(_root, relative));
        if (!fullPath.StartsWith(_root, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Invalid file path.");
        }

        return fullPath;
    }
}
