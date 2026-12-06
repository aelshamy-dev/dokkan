namespace Dokkan.Application.Common.Interfaces;

/// <summary>File storage (product images, PDFs, import files). Local disk now, Azure Blob later.</summary>
public interface IFileStorage
{
    /// <summary>Saves the stream and returns the relative path to store in the database.</summary>
    Task<string> SaveAsync(Stream content, string fileName, string folder, CancellationToken cancellationToken = default);

    Task<Stream> OpenReadAsync(string path, CancellationToken cancellationToken = default);

    Task DeleteAsync(string path, CancellationToken cancellationToken = default);
}
