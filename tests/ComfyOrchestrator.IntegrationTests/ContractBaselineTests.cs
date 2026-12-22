using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class ContractBaselineTests : IAsyncLifetime
{
    private string _tempRoot = null!;
    private WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint> _factory = null!;
    private HttpClient _http = null!;

    public ValueTask InitializeAsync()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"comfy_orch_contract_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);

        _factory = new WebApplicationFactory<ComfyOrchestrator.Api.ApiEntryPoint>()
            .WithWebHostBuilder(b =>
            {
                b.UseEnvironment("Testing");
                b.UseSetting("Storage:MediaRoot", _tempRoot);
                b.UseSetting("ComfyUi:Provider", "InMemoryFake");
                b.UseSetting("ComfyUi:HeartbeatSeconds", "60");
            });

        _http = _factory.CreateClient();
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _factory.DisposeAsync();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }

    [Fact]
    public async Task OpenApi_Document_Exposes_Exact_Baseline_Routes()
    {
        var ct = TestContext.Current.CancellationToken;
        var doc = await _http.GetFromJsonAsync<JsonObject>("/openapi/v1.json", ct);
        doc.ShouldNotBeNull();

        var paths = doc["paths"]?.AsObject();
        paths.ShouldNotBeNull();

        var actualRoutes = paths
            .SelectMany(p => p.Value!.AsObject().Select(m => $"{m.Key.ToUpperInvariant()} {p.Key}"))
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToArray();

        string[] expectedRoutes =
        [
            "DELETE /api/assets/{id}",
            "DELETE /api/clips/{id}",
            "DELETE /api/collections/{id}",
            "DELETE /api/film-sequences/{id}",
            "DELETE /api/jobs/{id}",
            "DELETE /api/material-kits/{id}",
            "DELETE /api/pipelines/{id}",
            "DELETE /api/presets/{id}",
            "DELETE /api/reels/recipes/{slug}",
            "DELETE /api/reels/{id}",
            "DELETE /api/scene-boards/lookbooks/{subjectId}",
            "DELETE /api/scene-boards/{id}",
            "DELETE /api/taxonomies/{groupKey}/{id}",
            "GET /api/assets",
            "GET /api/assets/{id}",
            "GET /api/assets/{id}/content",
            "GET /api/assets/{id}/thumb",
            "GET /api/batches/{id}",
            "GET /api/clips",
            "GET /api/clips/paged",
            "GET /api/clips/{id}",
            "GET /api/clips/{id}/media",
            "GET /api/clips/{id}/poster",
            "GET /api/clips/{id}/provenance",
            "GET /api/clips/{id}/video",
            "GET /api/collections",
            "GET /api/film-sequences",
            "GET /api/film-sequences/profiles",
            "GET /api/film-sequences/{id}",
            "GET /api/film-sequences/{id}/export-shotlist.json",
            "GET /api/film-sequences/{id}/export.edl",
            "GET /api/film-sequences/{id}/export.otio",
            "GET /api/film-sequences/{id}/video",
            "GET /api/healthz",
            "GET /api/jobs/{id}",
            "GET /api/material-kits",
            "GET /api/material-kits/import-template.csv",
            "GET /api/material-kits/{id}",
            "GET /api/pipeline-runs/{runId}",
            "GET /api/pipelines",
            "GET /api/pipelines/starters",
            "GET /api/pipelines/{id}",
            "GET /api/pipelines/{id}/export.json",
            "GET /api/pipelines/{id}/runs",
            "GET /api/presets",
            "GET /api/presets/export",
            "GET /api/projects",
            "GET /api/queue",
            "GET /api/readyz",
            "GET /api/reels",
            "GET /api/reels/recipes",
            "GET /api/reels/{id}",
            "GET /api/reels/{id}/cue-sheet",
            "GET /api/reels/{id}/video",
            "GET /api/scene-boards",
            "GET /api/scene-boards/lookbooks",
            "GET /api/scene-boards/{id}",
            "GET /api/server/status",
            "GET /api/tags",
            "GET /api/taxonomies",
            "GET /api/taxonomies/export",
            "GET /api/taxonomies/{groupKey}",
            "GET /api/templates",
            "GET /api/templates/schema",
            "GET /api/templates/server-catalog",
            "GET /api/templates/{id}",
            "PATCH /api/assets/{id}",
            "PATCH /api/clips/batch",
            "PATCH /api/clips/{id}",
            "PATCH /api/taxonomies/{groupKey}/{id}/active",
            "PATCH /api/templates/{id}/active",
            "POST /api/__test/reset",
            "POST /api/assets",
            "POST /api/assets/from-clip",
            "POST /api/assets/{id}/capture-frame",
            "POST /api/batches",
            "POST /api/batches/preview",
            "POST /api/batches/{id}/cancel",
            "POST /api/clips/bulk",
            "POST /api/clips/{id}/extract-frame",
            "POST /api/clips/{id}/promote-asset",
            "POST /api/clips/{id}/rerun",
            "POST /api/collections",
            "POST /api/film-sequences",
            "POST /api/film-sequences/{id}/assemble",
            "POST /api/film-sequences/{id}/upscale-shots",
            "POST /api/jobs",
            "POST /api/jobs/retry-failed",
            "POST /api/jobs/{id}/cancel",
            "POST /api/jobs/{id}/retry",
            "POST /api/material-kits",
            "POST /api/material-kits/enqueue-bulk",
            "POST /api/material-kits/import-csv",
            "POST /api/material-kits/{id}/enqueue-kit",
            "POST /api/pipeline-runs/{runId}/cancel",
            "POST /api/pipeline-runs/{runId}/resume-from/{nodeId}",
            "POST /api/pipelines",
            "POST /api/pipelines/import",
            "POST /api/pipelines/{id}/run",
            "POST /api/pipelines/{id}/validate",
            "POST /api/presets",
            "POST /api/presets/import",
            "POST /api/projects",
            "POST /api/queue/clear-pending",
            "POST /api/queue/pause",
            "POST /api/queue/reorder",
            "POST /api/queue/resume",
            "POST /api/queue/retry-and-resume",
            "POST /api/reels/auto-draft",
            "POST /api/reels/recipes",
            "POST /api/reels/{id}/assemble",
            "POST /api/reels/{id}/upscale-clips",
            "POST /api/scene-boards",
            "POST /api/scene-boards/{id}/enqueue-exploration",
            "POST /api/scene-boards/{id}/import-take",
            "POST /api/scene-boards/{id}/lookbooks",
            "POST /api/server/free",
            "POST /api/tags",
            "POST /api/taxonomies/import",
            "POST /api/taxonomies/seed-defaults",
            "POST /api/taxonomies/{groupKey}",
            "POST /api/templates/import",
            "POST /api/templates/validate",
            "POST /api/templates/{id}/activate",
            "POST /api/templates/{id}/check-server",
            "POST /api/templates/{id}/dry-run",
            "POST /api/templates/{id}/smoke-test",
            "PUT /api/film-sequences/{id}",
            "PUT /api/material-kits/{id}",
            "PUT /api/pipelines/{id}",
            "PUT /api/presets/{id}",
            "PUT /api/reels/recipes/{slug}",
            "PUT /api/reels/{id}/slots",
            "PUT /api/scene-boards/lookbooks/{subjectId}",
            "PUT /api/scene-boards/{id}",
            "PUT /api/taxonomies/{groupKey}/{id}"
        ];

        actualRoutes.ShouldBe(expectedRoutes);
    }

    [Fact]
    public async Task Organization_Endpoints_Preserve_Exact_Json_Property_Names()
    {
        var ct = TestContext.Current.CancellationToken;

        // 1. Projects
        var projects = await _http.GetFromJsonAsync<JsonArray>("/api/projects", ct);
        projects.ShouldNotBeNull();
        projects.Count.ShouldBeGreaterThan(0);
        var projectProps = projects[0]!.AsObject().Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        projectProps.ShouldBe(["archivedAt", "createdAt", "description", "id", "name"]);

        // 2. Collections (POST + GET)
        var createColResp = await _http.PostAsJsonAsync("/api/collections", new
        {
            name = "Baseline Collection",
            description = "Lock test",
            projectId = (Guid?)null
        }, ct);
        createColResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var createdCol = await createColResp.Content.ReadFromJsonAsync<JsonObject>(ct);
        createdCol.ShouldNotBeNull();
        var createdColProps = createdCol.Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        createdColProps.ShouldBe(["createdAt", "description", "id", "name", "project", "projectId", "sortOrder"]);

        var collections = await _http.GetFromJsonAsync<JsonArray>("/api/collections", ct);
        collections.ShouldNotBeNull();
        collections.Count.ShouldBeGreaterThan(0);
        var getColProps = collections[0]!.AsObject().Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        getColProps.ShouldBe(["createdAt", "description", "id", "name", "project", "projectId", "sortOrder"]);

        // 3. Tags (POST + GET)
        var createTagResp = await _http.PostAsJsonAsync("/api/tags", new
        {
            name = "baseline-tag",
            color = "#112233"
        }, ct);
        createTagResp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var createdTag = await createTagResp.Content.ReadFromJsonAsync<JsonObject>(ct);
        createdTag.ShouldNotBeNull();
        var createdTagProps = createdTag.Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        createdTagProps.ShouldBe(["color", "id", "name"]);

        var tags = await _http.GetFromJsonAsync<JsonArray>("/api/tags", ct);
        tags.ShouldNotBeNull();
        tags.Count.ShouldBeGreaterThan(0);
        var getTagProps = tags[0]!.AsObject().Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        getTagProps.ShouldBe(["color", "id", "name"]);
    }
}
