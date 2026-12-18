using ComfyOrchestrator.Application.Abstractions.Comfy;

namespace ComfyOrchestrator.Application.Abstractions.Storage;

public interface IAssetTransferStrategy
{
    string Name { get; }
    Task<ComfyUploadResult> TransferAsync(string localFilePath, string remoteFileName, CancellationToken ct = default);
}
