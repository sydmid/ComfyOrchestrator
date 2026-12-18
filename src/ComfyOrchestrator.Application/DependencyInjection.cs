using ComfyOrchestrator.Application.Features.Organization;
using ComfyOrchestrator.Application.Features.Presets;
using ComfyOrchestrator.Application.Features.Reels;
using ComfyOrchestrator.Application.Features.Server;
using ComfyOrchestrator.Application.Features.Templates;
using Microsoft.Extensions.DependencyInjection;

namespace ComfyOrchestrator.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<OrganizationService>();
        services.AddScoped<PresetService>();
        services.AddScoped<ServerService>();
        services.AddScoped<TemplateService>();
        services.AddScoped<ReelCueSheetGenerator>();
        return services;
    }
}
