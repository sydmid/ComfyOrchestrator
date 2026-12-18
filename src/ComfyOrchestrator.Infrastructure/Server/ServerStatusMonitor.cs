using ComfyOrchestrator.Application.Abstractions.Server;
using ComfyOrchestrator.Comfy;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Infrastructure.Server;

public sealed class ServerStatusMonitor(IOptionsMonitor<ComfyUiOptions> comfyOptions) : IServerStatusMonitor
{
    private readonly object _lock = new();
    private ServerStatusSnapshot _current = new(
        ServerConnectionState.Unknown,
        null,
        null,
        null,
        null,
        DetectMode(comfyOptions.CurrentValue.BaseUrl),
        null,
        null);

    public ServerStatusSnapshot Current
    {
        get { lock (_lock) return _current; }
    }

    public bool Update(ServerStatusSnapshot next)
    {
        lock (_lock)
        {
            var changed = _current.State != next.State;
            _current = next;
            return changed;
        }
    }

    public static string DetectMode(string baseUrl)
    {
        if (Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) &&
            (uri.IsLoopback || uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || uri.Host == "127.0.0.1"))
        {
            return uri.Port == 8189 ? "MockLocal" : "CoLocated";
        }
        return "RemoteLan";
    }
}
