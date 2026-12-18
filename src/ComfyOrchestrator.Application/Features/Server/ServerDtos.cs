using ComfyOrchestrator.Application.Abstractions.Comfy;

namespace ComfyOrchestrator.Application.Features.Server;

public sealed record ReadyzDto(string Status, bool Db, bool Storage);

public sealed record ServerStatusResponseDto(
    string State,
    int? LatencyMs,
    long? VramTotal,
    long? VramFree,
    string? ComfyVersion,
    string Mode,
    DateTimeOffset? LastSeenAt,
    string? LastError,
    ComfyGatewayCapabilities Capabilities,
    bool QueuePaused,
    string? QueuePausedReason);

public sealed record FreeServerResponseDto(bool Freed);
