using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Abstractions.Events;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Data.Sqlite;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class ServerStatusIntegrationTests : IAsyncLifetime
{
    private MockComfyServerHandle _mock = null!;
    private string _tempRoot = null!;
    private WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint> _factory = null!;
    private HttpClient _http = null!;

    public async ValueTask InitializeAsync()
    {
        _mock = await MockComfyServerHandle.StartAsync();
        _tempRoot = Path.Combine(Path.GetTempPath(), $"comfy_orch_int_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);

        _factory = new WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint>()
            .WithWebHostBuilder(b =>
            {
                b.UseEnvironment("Testing");
                b.UseSetting("Storage:MediaRoot", _tempRoot);
                b.UseSetting("ComfyUi:BaseUrl", _mock.BaseUrl);
                b.UseSetting("ComfyUi:HeartbeatSeconds", "1");
            });

        _http = _factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _factory.DisposeAsync();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
        await _mock.DisposeAsync();
    }

    [Fact]
    public async Task ServerStatus_Returns_Connected_With_Vram_And_Recovers_After_Offline()
    {
        var ct = TestContext.Current.CancellationToken;

        // Connect SignalR client
        var receivedEvents = new List<ServerStatusEvent>();
        var connectedEv = new TaskCompletionSource();
        var disconnectedEv = new TaskCompletionSource();

        await using var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(_http.BaseAddress!, "/hubs/studio"), opts =>
            {
                opts.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
            })
            .Build();

        hub.On<ServerStatusEvent>("ServerStatus", ev =>
        {
            receivedEvents.Add(ev);
            if (ev.State == "Connected") connectedEv.TrySetResult();
            if (ev.State == "Disconnected") disconnectedEv.TrySetResult();
        });

        await hub.StartAsync(ct);

        // Wait for Connected status
        JsonObject? status = null;
        for (var i = 0; i < 30; i++)
        {
            status = await _http.GetFromJsonAsync<JsonObject>("/api/server/status", ct);
            if (status?["state"]?.GetValue<string>() == "Connected") break;
            await Task.Delay(150, ct);
        }

        status.ShouldNotBeNull();
        status["state"]!.GetValue<string>().ShouldBe("Connected");
        status["vramTotal"]!.GetValue<long>().ShouldBeGreaterThan(0);

        // Simulate offline -> heartbeat flips to Disconnected -> then recovers
        await _mock.SetOfflineAsync(30);
        await disconnectedEv.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);

        await _mock.SetOfflineAsync(0);
        JsonObject? recovered = null;
        for (var i = 0; i < 30; i++)
        {
            recovered = await _http.GetFromJsonAsync<JsonObject>("/api/server/status", ct);
            if (recovered?["state"]?.GetValue<string>() == "Connected") break;
            await Task.Delay(150, ct);
        }
        recovered!["state"]!.GetValue<string>().ShouldBe("Connected");
        receivedEvents.ShouldNotBeEmpty();
    }
}
