using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Application.Abstractions.Server;

public sealed record ServerStatusSnapshot(
    ServerConnectionState State,
    int? LatencyMs,
    long? VramTotal,
    long? VramFree,
    string? ComfyVersion,
    string Mode,
    DateTimeOffset? LastSeenAt,
    string? LastError);

public interface IServerStatusMonitor
{
    ServerStatusSnapshot Current { get; }
    bool Update(ServerStatusSnapshot next);
}
