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
    public void Domain_References_Only_Bcl_Assemblies()
    {
        var referenced = typeof(DomainAssemblyMarker).Assembly
            .GetReferencedAssemblies()
            .Select(a => a.Name)
            .Where(n => n is not null)
            .Cast<string>()
            .ToArray();

        foreach (var name in referenced)
        {
            var isBcl = name.StartsWith("System.", StringComparison.Ordinal) ||
                        name == "System" ||
                        name == "netstandard" ||
                        name == "mscorlib" ||
                        name == "Microsoft.CSharp";
            isBcl.ShouldBeTrue($"Unexpected non-BCL reference in Domain: {name}");
        }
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

    [Fact]
    public void Infrastructure_Does_Not_Reference_Api_Or_AspNetCore()
    {
        var referenced = typeof(ComfyOrchestrator.Infrastructure.DependencyInjection).Assembly
            .GetReferencedAssemblies()
            .Select(a => a.Name)
            .Where(n => n is not null)
            .Cast<string>()
            .ToArray();

        referenced.ShouldNotContain("ComfyOrchestrator.Api");
        referenced.ShouldNotContain(n => n.StartsWith("Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Api_Does_Not_Reference_Comfy_Directly()
    {
        var referenced = typeof(ComfyOrchestrator.Api.ApiEntryPoint).Assembly
            .GetReferencedAssemblies()
            .Select(a => a.Name)
            .Where(n => n is not null)
            .Cast<string>()
            .ToArray();

        referenced.ShouldNotContain("ComfyOrchestrator.Comfy");
    }

    [Fact]
    public void Api_Endpoints_Do_Not_Touch_Persistence_Or_Comfy()
    {
        var repoRoot = FindRepoRoot();
        var featuresDir = Path.Combine(repoRoot, "src", "ComfyOrchestrator.Api", "Features");
        var endpointFiles = Directory.GetFiles(featuresDir, "*Endpoints.cs", SearchOption.AllDirectories);
        endpointFiles.Length.ShouldBe(14);

        string[] forbidden =
        [
            "StudioDbContext",
            "Microsoft.EntityFrameworkCore",
            "ComfyOrchestrator.Infrastructure.Persistence",
            "ComfyOrchestrator.Comfy"
        ];

        foreach (var file in endpointFiles)
        {
            var content = File.ReadAllText(file);
            foreach (var token in forbidden)
            {
                content.ShouldNotContain(token, Case.Sensitive,
                    $"Endpoint file {Path.GetRelativePath(repoRoot, file)} must not reference {token}");
            }
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ComfyOrchestrator.slnx")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate ComfyOrchestrator.slnx from AppContext.BaseDirectory.");
    }
}
