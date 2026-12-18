using ComfyOrchestrator.Application.Features.SequenceAssembly;
using ComfyOrchestrator.Domain.Enums;
using ComfyOrchestrator.Infrastructure.Persistence.Configurations;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.UnitTests;

[Trait("Category", "Unit")]
public sealed class AuditRegressionUnitTests
{
    [Theory]
    [InlineData("Succeeded", JobState.Completed)]
    [InlineData("succeeded", JobState.Completed)]
    [InlineData("Completed", JobState.Completed)]
    [InlineData("Pending", JobState.Pending)]
    [InlineData("Running", JobState.Running)]
    [InlineData("UnknownGarbage", JobState.Failed)]
    [InlineData("", JobState.Failed)]
    public void JobConfiguration_ParseJobState_Tolerates_Legacy_Succeeded_And_Unknown_Values(
        string raw,
        JobState expected)
    {
        JobConfiguration.ParseJobState(raw).ShouldBe(expected);
    }
    [Fact]
    public void EscapeDrawtextText_Escapes_Quotes_Colons_Backslashes_And_Percent()
    {
        var raw = "SC01 \"Hero\": 100% \\ O'Brien";
        var escaped = SequenceAssemblerService.EscapeDrawtextText(raw);

        escaped.ShouldBe("SC01 \"Hero\"\\: 100% \\\\ O'\\''Brien");
    }

    [Theory]
    [InlineData("9:16", true, 1080, 1920)]
    [InlineData("16:9", true, 1920, 1080)]
    [InlineData("2.39:1", true, 1920, 804)]
    [InlineData("1.85:1", true, 1920, 1038)]
    [InlineData("4:3", false, 0, 0)]
    [InlineData("invalid", false, 0, 0)]
    public void SequenceOutputProfile_TryResolve_Validates_Known_Profiles(
        string profileId,
        bool expectedOk,
        int expectedW,
        int expectedH)
    {
        var ok = SequenceOutputProfile.TryResolve(profileId, out var profile);
        ok.ShouldBe(expectedOk);
        if (expectedOk)
        {
            profile.ShouldNotBeNull();
            profile!.Width.ShouldBe(expectedW);
            profile.Height.ShouldBe(expectedH);
        }
        else
        {
            profile.ShouldBeNull();
        }
    }
}
