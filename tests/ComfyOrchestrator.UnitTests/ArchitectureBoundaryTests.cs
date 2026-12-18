using ComfyOrchestrator.Domain;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.UnitTests;

[Trait("Category", "Unit")]
public sealed class ArchitectureBoundaryTests
{
    [Fact]
    public void Domain_Has_Zero_External_Or_Layer_Dependencies()
    {
        var referenced = typeof(DomainAssemblyMarker).Assembly
            .GetReferencedAssemblies()
            .Select(a => a.Name)
            .Where(n => n is not null)
            .Cast<string>()
            .ToArray();

        referenced.ShouldNotContain("ComfyOrchestrator.Application");
        referenced.ShouldNotContain("ComfyOrchestrator.Infrastructure");
        referenced.ShouldNotContain("ComfyOrchestrator.Api");
        referenced.ShouldNotContain("ComfyOrchestrator.Comfy");
        referenced.ShouldNotContain(n => n.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.OrdinalIgnoreCase));
        referenced.ShouldNotContain(n => n.StartsWith("Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Application_Does_Not_Reference_Infrastructure_Api_Sqlite_Or_AspNetCore()
    {
        var referenced = typeof(ComfyOrchestrator.Application.DependencyInjection).Assembly
            .GetReferencedAssemblies()
            .Select(a => a.Name)
            .Where(n => n is not null)
            .Cast<string>()
            .ToArray();

        referenced.ShouldNotContain("ComfyOrchestrator.Infrastructure");
        referenced.ShouldNotContain("ComfyOrchestrator.Api");
        referenced.ShouldNotContain("ComfyOrchestrator.Comfy");
        referenced.ShouldNotContain("Microsoft.EntityFrameworkCore.Sqlite");
        referenced.ShouldNotContain(n => n.StartsWith("Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase));
    }
}
