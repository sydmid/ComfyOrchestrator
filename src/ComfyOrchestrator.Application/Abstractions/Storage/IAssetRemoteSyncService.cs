using System.Security.Cryptography;
using System.Text;
using ComfyOrchestrator.Domain.Entities;

namespace ComfyOrchestrator.Application.Abstractions.Storage;

public interface IAssetRemoteSyncService
{
    Task<string> EnsureRemoteCopyAsync(Asset asset, CancellationToken ct = default);
}

public static class ServerKeyHelper
{
    public static string ComputeServerKey(string baseUrl)
    {
        var normalized = baseUrl.Trim().TrimEnd('/').ToLowerInvariant();
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..16];
    }
}
