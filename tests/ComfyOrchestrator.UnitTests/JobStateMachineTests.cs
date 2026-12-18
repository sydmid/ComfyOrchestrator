using System.Text.Json.Nodes;
using ComfyOrchestrator.Api.Features.Batches;
using ComfyOrchestrator.Api.Features.Queue;
using ComfyOrchestrator.Api.Infrastructure.Persistence;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using ComfyOrchestrator.Domain.Services;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.UnitTests;

[Trait("Category", "Unit")]
public sealed class JobStateMachineTests
{
    [Fact]
    public void Legal_Transitions_Succeed_And_Illegal_Throw()
    {
        var tp = TimeProvider.System;
        var job = new Job { Id = Guid.CreateVersion7(), State = JobState.Pending };

        JobStateMachine.Transition(job, JobState.PreparingAssets, tp);
        job.State.ShouldBe(JobState.PreparingAssets);
        job.StartedAt.ShouldNotBeNull();

        JobStateMachine.Transition(job, JobState.Submitted, tp);
        JobStateMachine.Transition(job, JobState.Running, tp);
        JobStateMachine.Transition(job, JobState.Ingesting, tp);
        JobStateMachine.Transition(job, JobState.Completed, tp);
        job.CompletedAt.ShouldNotBeNull();

        Should.Throw<InvalidOperationException>(() =>
            JobStateMachine.Transition(job, JobState.Pending, tp));
    }

    [Fact]
    public void BatchMatrixExpander_Cartesian_2x3x2_Produces_12_Materialized_Jobs()
    {
        var a1 = Guid.CreateVersion7();
        var a2 = Guid.CreateVersion7();

        var req = new BatchMatrixRequest
        {
            TemplateId = Guid.CreateVersion7(),
            Mode = "cartesian",
            Order = "interleave-seeds",
            Base = new Dictionary<string, JsonNode?> { ["steps"] = JsonValue.Create(10) },
            Axes = new BatchAxes
            {
                Prompt = ["prompt A", "prompt B"],
                Seed = new BatchSeedAxis { Random = 3 },
                Assets = new Dictionary<string, List<Guid>> { ["start_image"] = [a1, a2] }
            }
        };

        BatchMatrixExpander.ComputeTotalCount(req).ShouldBe(12);
        var specs = BatchMatrixExpander.Expand(req, 500, new Random(42));
        specs.Count.ShouldBe(12);
        specs.All(s => s.Params.ContainsKey("seed") && s.Params["seed"] is not null).ShouldBeTrue();
        specs.All(s => s.Assets["start_image"].Count == 1).ShouldBeTrue();
    }
}
