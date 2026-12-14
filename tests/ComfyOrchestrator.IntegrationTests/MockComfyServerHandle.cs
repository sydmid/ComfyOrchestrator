using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Comfy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.IntegrationTests;

public sealed class MockComfyServerHandle : IAsyncDisposable
{
    public string BaseUrl { get; }
    public HttpClient AdminHttp { get; }

    private MockComfyServerHandle(string baseUrl)
    {
        BaseUrl = baseUrl;
        AdminHttp = new HttpClient { BaseAddress = new Uri(baseUrl) };
    }

    public static async Task<MockComfyServerHandle> StartAsync()
    {
        var port = GetFreePort();
        var url = $"http://127.0.0.1:{port}";

        // Launch MockComfy as a real Kestrel host on the ephemeral port
        var exeDir = Path.GetDirectoryName(typeof(MockComfyStateAccessor).Assembly.Location)!;
        var samplePath = Path.GetFullPath(Path.Combine(exeDir, "Fixtures", "sample.mp4"));
        if (!File.Exists(samplePath))
            samplePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sample.mp4"));

        // We can start the MockComfy assembly out-of-proc or host its endpoints; starting dotnet/exe is super clean,
        // OR even better, let's check if we can start the MockComfy.exe directly:
        var mockExe = Path.Combine(exeDir, OperatingSystem.IsWindows() ? "ComfyOrchestrator.MockComfy.exe" : "ComfyOrchestrator.MockComfy");
        var mockDll = Path.Combine(exeDir, "ComfyOrchestrator.MockComfy.dll");
        var useApphost = File.Exists(mockExe);
        var args = $"--urls={url} --Mock:StepDelayMs=10 --Mock:TotalSteps=6 --Mock:TimeScale=1.0";
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = useApphost ? mockExe : "dotnet",
            Arguments = useApphost ? args : $"\"{mockDll}\" {args}",
            WorkingDirectory = exeDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        var proc = System.Diagnostics.Process.Start(psi)
            ?? throw new InvalidOperationException("Failed to start MockComfy");

        var handle = new MockComfyServerHandle(url) { _process = proc };
        await handle.WaitUntilReadyAsync();
        return handle;
    }

    private System.Diagnostics.Process? _process;

    private async Task WaitUntilReadyAsync()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!cts.IsCancellationRequested)
        {
            try
            {
                using var resp = await AdminHttp.GetAsync("/system_stats", cts.Token);
                if (resp.IsSuccessStatusCode) return;
            }
            catch { /* retry */ }
            await Task.Delay(50, cts.Token);
        }
        throw new TimeoutException($"MockComfy at {BaseUrl} did not become ready in time.");
    }

    public async Task ResetAsync()
    {
        using var resp = await AdminHttp.PostAsync("/__mock/reset", null);
        resp.EnsureSuccessStatusCode();
    }

    public async Task SetOfflineAsync(int seconds)
    {
        using var resp = await AdminHttp.PostAsync($"/__mock/offline?seconds={seconds}", null);
        resp.EnsureSuccessStatusCode();
    }

    public async Task<JsonObject> GetStateAsync()
    {
        using var resp = await AdminHttp.GetAsync("/__mock/state");
        resp.EnsureSuccessStatusCode();
        var text = await resp.Content.ReadAsStringAsync();
        return JsonNode.Parse(text)!.AsObject();
    }

    public async ValueTask DisposeAsync()
    {
        AdminHttp.Dispose();
        if (_process is { HasExited: false })
        {
            try { _process.Kill(entireProcessTree: true); } catch { /* ignore */ }
            await _process.WaitForExitAsync();
        }
        _process?.Dispose();
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}

internal static class MockComfyStateAccessor
{
    public static Type Marker => typeof(ComfyOrchestrator.MockComfy.MockComfyState);
}
