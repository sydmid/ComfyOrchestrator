using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Comfy;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class ComfyUiClientContractTests : IAsyncLifetime
{
    private MockComfyServerHandle _mock = null!;
    private ServiceProvider _sp = null!;
    private IComfyUiClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _mock = await MockComfyServerHandle.StartAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.Configure<ComfyUiOptions>(o =>
        {
            o.Provider = "Http";
            o.BaseUrl = _mock.BaseUrl;
            o.RequestTimeoutSeconds = 10;
        });
        services.AddComfyClient();
        _sp = services.BuildServiceProvider();
        _client = _sp.GetRequiredService<IComfyUiClient>();
    }

    public async ValueTask DisposeAsync()
    {
        await _sp.DisposeAsync();
        await _mock.DisposeAsync();
    }

    private static JsonObject LoadWorkflow(string fileName)
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "fixtures", "workflows", fileName));
        if (!File.Exists(path))
            path = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "tests", "fixtures", "workflows", fileName));
        return JsonNode.Parse(File.ReadAllText(path))!.AsObject();
    }

    [Fact]
    public async Task Full_Lifecycle_Upload_Prompt_Ws_History_View_Free_Stats()
    {
        await _mock.ResetAsync();
        var ct = TestContext.Current.CancellationToken;

        var stats = await _client.GetSystemStatsAsync(ct);
        stats.Devices.Count.ShouldBeGreaterThan(0);
        stats.Devices[0].VramTotal.ShouldBeGreaterThan(0);

        var objInfo = await _client.GetObjectInfoAsync(ct);
        objInfo.ContainsKey("MockSampler").ShouldBeTrue();

        await using var uploadStream = new MemoryStream(Encoding.UTF8.GetBytes("fake-png-bytes"));
        var uploaded = await _client.UploadAsync(uploadStream, "test_frame.png", ct: ct);
        uploaded.Name.ShouldBe("test_frame.png");

        var clientId = Guid.NewGuid().ToString("N");
        var events = new List<ComfyEvent>();
        using var wsCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        wsCts.CancelAfter(TimeSpan.FromSeconds(15));

        var wsReady = new TaskCompletionSource();
        var wsDone = new TaskCompletionSource();
        var wsTask = Task.Run(async () =>
        {
            await foreach (var ev in _client.ConnectEventsAsync(clientId, wsCts.Token))
            {
                events.Add(ev);
                if (ev is ComfyStatusEvent) wsReady.TrySetResult();
                if (ev is ComfyExecutionSuccessEvent)
                {
                    wsDone.TrySetResult();
                    break;
                }
            }
        }, wsCts.Token);

        await wsReady.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);

        var wf = LoadWorkflow("mock_t2v.api.json");
        var submitted = await _client.SubmitPromptAsync(wf, clientId, ct: ct);
        submitted.PromptId.ShouldNotBeNullOrEmpty();

        await wsDone.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
        await wsTask;

        events.OfType<ComfyExecutionStartEvent>().ShouldNotBeEmpty();
        events.OfType<ComfyProgressEvent>().Count().ShouldBeGreaterThanOrEqualTo(6);
        events.OfType<ComfyExecutionSuccessEvent>().ShouldNotBeEmpty();

        var history = await _client.GetHistoryAsync(submitted.PromptId, ct);
        history.ShouldNotBeNull();
        history.Completed.ShouldBeTrue();
        history.Outputs.ContainsKey("5").ShouldBeTrue();
        var videoFile = history.Outputs["5"].MediaByKey["videos"].Single();

        await using var viewStream = await _client.ViewAsync(new ComfyViewFile(videoFile.Filename, videoFile.Subfolder, videoFile.Type), ct);
        using var ms = new MemoryStream();
        await viewStream.CopyToAsync(ms, ct);
        ms.Length.ShouldBeGreaterThan(1000);

        // Verify Range request works on /view
        using var rangeReq = new HttpRequestMessage(HttpMethod.Get,
            $"{_mock.BaseUrl}/view?filename={Uri.EscapeDataString(videoFile.Filename)}&type=output");
        rangeReq.Headers.Range = new RangeHeaderValue(0, 99);
        using var rangeResp = await _mock.AdminHttp.SendAsync(rangeReq, ct);
        rangeResp.StatusCode.ShouldBe(System.Net.HttpStatusCode.PartialContent);
        (await rangeResp.Content.ReadAsByteArrayAsync(ct)).Length.ShouldBe(100);

        await _client.FreeAsync(ct: ct);
        var state = await _mock.GetStateAsync();
        state["frees"]!.GetValue<int>().ShouldBe(1);
    }

    [Fact]
    public async Task NodeError_Throws_ComfyValidationException()
    {
        await _mock.ResetAsync();
        var ct = TestContext.Current.CancellationToken;
        var wf = LoadWorkflow("mock_t2v.api.json");
        wf["1"]!["inputs"]!["text"] = "[[mock:node_error]]";

        var ex = await Should.ThrowAsync<ComfyValidationException>(() =>
            _client.SubmitPromptAsync(wf, "cid", ct: ct));
        ex.NodeErrors.ShouldNotBeNull();
    }

    [Fact]
    public async Task OomMarker_Emits_ExecutionError_Event()
    {
        await _mock.ResetAsync();
        var ct = TestContext.Current.CancellationToken;
        var clientId = Guid.NewGuid().ToString("N");

        using var wsCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        wsCts.CancelAfter(TimeSpan.FromSeconds(10));

        ComfyExecutionErrorEvent? errEvent = null;
        var wsReady = new TaskCompletionSource();
        var wsTask = Task.Run(async () =>
        {
            await foreach (var ev in _client.ConnectEventsAsync(clientId, wsCts.Token))
            {
                if (ev is ComfyStatusEvent) wsReady.TrySetResult();
                if (ev is ComfyExecutionErrorEvent err)
                {
                    errEvent = err;
                    break;
                }
            }
        }, wsCts.Token);

        await wsReady.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);

        var wf = LoadWorkflow("mock_t2v.api.json");
        wf["1"]!["inputs"]!["text"] = "[[mock:oom]]";
        var res = await _client.SubmitPromptAsync(wf, clientId, ct: ct);

        await wsTask;
        errEvent.ShouldNotBeNull();
        errEvent.PromptId.ShouldBe(res.PromptId);
        errEvent.ExceptionType!.ShouldContain("OutOfMemory", Case.Insensitive);
        errEvent.ExceptionMessage!.ShouldContain("out of memory", Case.Insensitive);
    }

    [Fact]
    public async Task WsDropMarker_Closes_Socket_And_History_Still_Completes()
    {
        await _mock.ResetAsync();
        var ct = TestContext.Current.CancellationToken;
        var clientId = Guid.NewGuid().ToString("N");

        using var wsCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        wsCts.CancelAfter(TimeSpan.FromSeconds(10));

        var wsReady = new TaskCompletionSource();
        var wsTask = Task.Run(async () =>
        {
            try
            {
                await foreach (var ev in _client.ConnectEventsAsync(clientId, wsCts.Token))
                {
                    if (ev is ComfyStatusEvent) wsReady.TrySetResult();
                }
            }
            catch
            {
                // expected on ws_drop
            }
        }, wsCts.Token);

        await wsReady.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);

        var wf = LoadWorkflow("mock_t2v.api.json");
        wf["1"]!["inputs"]!["text"] = "[[mock:ws_drop@2]]";
        var res = await _client.SubmitPromptAsync(wf, clientId, ct: ct);

        // Wait for socket to drop cleanly
        await wsTask;

        // Reconnect with same clientId and poll history until completed
        HistoryEntryDto? hist = null;
        for (var i = 0; i < 40; i++)
        {
            hist = await _client.GetHistoryAsync(res.PromptId, ct);
            if (hist is { Completed: true }) break;
            await Task.Delay(50, ct);
        }
        hist.ShouldNotBeNull();
        hist.Completed.ShouldBeTrue();
    }
}
