using ComfyOrchestrator.Application.Abstractions.Comfy;
using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Comfy;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Infrastructure.Storage;

public sealed class HttpUploadStrategy(IComfyUiClient comfyClient) : IAssetTransferStrategy
{
    public string Name => "Http";

    public async Task<ComfyUploadResult> TransferAsync(string localFilePath, string remoteFileName, CancellationToken ct = default)
    {
        await using var fs = new FileStream(localFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true);
        var res = await comfyClient.UploadAsync(fs, remoteFileName, type: "input", subfolder: "", overwrite: true, ct);
        return new ComfyUploadResult(res.Name, res.Subfolder, res.Type);
    }
}

public sealed class SharedPathStrategy(IOptionsMonitor<ComfyUiOptions> comfyOptions) : IAssetTransferStrategy
{
    public string Name => "SharedPath";

    public async Task<ComfyUploadResult> TransferAsync(string localFilePath, string remoteFileName, CancellationToken ct = default)
    {
        var shareRoot = comfyOptions.CurrentValue.InputSharePath;
        if (string.IsNullOrWhiteSpace(shareRoot) || !Directory.Exists(shareRoot))
            throw new InvalidOperationException($"ComfyUi:InputSharePath '{shareRoot}' is not accessible.");

        var destPath = Path.Combine(shareRoot, remoteFileName);
        await using var src = new FileStream(localFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true);
        await using var dst = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true);
        await src.CopyToAsync(dst, ct);
        return new ComfyUploadResult(remoteFileName, "", "input");
    }
}
