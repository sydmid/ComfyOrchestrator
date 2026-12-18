using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Abstractions.Comfy;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Common;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ComfyOrchestrator.Application.Features.Templates;

public sealed class TemplateService(
    IStudioDbContext db,
    IComfyGateway comfy,
    TimeProvider timeProvider)
{
    public string GetSchema() => TemplateDescriptorSchema.V1;

    public ValidateTemplateResponse Validate(ImportTemplateRequest req)
    {
        var res = TemplateValidator.Validate(req.WorkflowJson, req.DescriptorJson);
        return new ValidateTemplateResponse(res.IsValid, res.Errors, res.Warnings);
    }

    public async Task<Result<TemplateDto>> ImportAsync(ImportTemplateRequest req, CancellationToken ct = default)
    {
        var res = TemplateValidator.Validate(req.WorkflowJson, req.DescriptorJson);
        if (!res.IsValid || res.Descriptor is null)
        {
            return Result<TemplateDto>.Validation(
                "Template validation failed",
                payload: new
                {
                    error = "Template validation failed",
                    errors = res.Errors,
                    warnings = res.Warnings
                });
        }

        var desc = res.Descriptor;
        var sha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(req.WorkflowJson)));

        var existingVersions = await db.WorkflowTemplates
            .Where(t => t.Key == desc.Key)
            .ToListAsync(ct);

        var nextVersion = existingVersions.Count == 0 ? 1 : existingVersions.Max(t => t.Version) + 1;
        if (req.Activate)
        {
            foreach (var old in existingVersions.Where(t => t.IsActive))
                old.IsActive = false;
        }

        var kind = desc.Kind.ToLowerInvariant() switch
        {
            "t2v" => TemplateKind.T2v,
            "i2v" => TemplateKind.I2v,
            "r2v" => TemplateKind.R2v,
            _ => TemplateKind.Other
        };

        var entity = new WorkflowTemplate
        {
            Id = Guid.CreateVersion7(),
            Key = desc.Key,
            Version = nextVersion,
            Kind = kind,
            DisplayName = desc.DisplayName ?? desc.Key,
            WorkflowJson = req.WorkflowJson,
            WorkflowSha256 = sha,
            DescriptorJson = req.DescriptorJson,
            DescriptorSchemaVersion = desc.SchemaVersion,
            IsActive = req.Activate,
            Notes = req.Notes,
            CreatedAt = timeProvider.GetUtcNow()
        };

        db.WorkflowTemplates.Add(entity);
        await db.SaveChangesAsync(ct);

        return Result<TemplateDto>.Ok(ToDto(entity, res.Warnings));
    }

    public async Task<IReadOnlyList<TemplateDto>> ListAsync(bool? activeOnly, bool includeInactive = false, CancellationToken ct = default)
    {
        var q = db.WorkflowTemplates.AsNoTracking();
        if (activeOnly == true || !includeInactive) q = q.Where(t => t.IsActive);
        var list = await q.OrderBy(t => t.Key).ThenByDescending(t => t.Version).ToListAsync(ct);
        return list.Select(t => ToDto(t, null)).ToList();
    }

    public async Task<Result<SetTemplateActiveResponse>> SetActiveAsync(Guid id, SetTemplateActiveRequest req, CancellationToken ct = default)
    {
        var target = await db.WorkflowTemplates.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (target is null) return Result<SetTemplateActiveResponse>.NotFound("");

        if (target.IsActive != req.IsActive)
        {
            target.IsActive = req.IsActive;
            await db.SaveChangesAsync(ct);
        }

        return Result<SetTemplateActiveResponse>.Ok(new SetTemplateActiveResponse(target.Id, target.IsActive, timeProvider.GetUtcNow()));
    }

    public async Task<Result<TemplateDetailDto>> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var t = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return t is null ? Result<TemplateDetailDto>.NotFound("") : Result<TemplateDetailDto>.Ok(ToDetailDto(t));
    }

    public async Task<Result<TemplateDto>> ActivateAsync(Guid id, CancellationToken ct = default)
    {
        var target = await db.WorkflowTemplates.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (target is null) return Result<TemplateDto>.NotFound("");

        var siblings = await db.WorkflowTemplates.Where(x => x.Key == target.Key && x.IsActive).ToListAsync(ct);
        foreach (var s in siblings) s.IsActive = false;
        target.IsActive = true;
        await db.SaveChangesAsync(ct);
        return Result<TemplateDto>.Ok(ToDto(target, null));
    }

    public async Task<Result<DryRunTemplateResponse>> DryRunAsync(Guid id, DryRunTemplateRequest req, CancellationToken ct = default)
    {
        var t = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null) return Result<DryRunTemplateResponse>.NotFound("");

        var wf = JsonNode.Parse(t.WorkflowJson)!.AsObject();
        var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(t.DescriptorJson, TemplateJsonOptions.Default)!;

        var mediaRefs = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        if (req.Assets is not null)
        {
            var allIds = req.Assets.Values.SelectMany(x => x).Distinct().ToList();
            var assets = await db.Assets.AsNoTracking()
                .Where(a => allIds.Contains(a.Id) && a.DeletedAt == null)
                .ToDictionaryAsync(a => a.Id, ct);

            foreach (var (role, ids) in req.Assets)
            {
                var names = new List<string>();
                foreach (var aid in ids)
                {
                    if (!assets.TryGetValue(aid, out var asset))
                        return Result<DryRunTemplateResponse>.Validation($"Asset {aid} not found.");
                    var ext = Path.GetExtension(asset.OriginalFileName);
                    names.Add($"{asset.Sha256[..16]}{ext}");
                }
                mediaRefs[role] = names;
            }
        }

        try
        {
            var bound = TemplateBinder.Bind(wf, desc, req.Parameters, mediaRefs);
            return Result<DryRunTemplateResponse>.Ok(new DryRunTemplateResponse(
                bound.Workflow,
                bound.Writes.Select(w => new DryRunWriteDto(w.Address, w.OldValue, w.NewValue)).ToList(),
                bound.ResolvedParams));
        }
        catch (TemplateBindException ex)
        {
            return Result<DryRunTemplateResponse>.Validation(ex.Message);
        }
    }

    public async Task<Result<CheckServerTemplateResponse>> CheckServerAsync(Guid id, CancellationToken ct = default)
    {
        var t = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null) return Result<CheckServerTemplateResponse>.NotFound("");

        var wf = JsonNode.Parse(t.WorkflowJson)!.AsObject();
        var objInfo = await comfy.GetObjectInfoAsync(ct);

        var requiredClasses = wf.Select(kv => kv.Value?["class_type"]?.GetValue<string>())
            .Where(c => !string.IsNullOrEmpty(c))
            .Distinct(StringComparer.Ordinal)
            .Cast<string>()
            .ToList();

        var missing = requiredClasses.Where(c => !objInfo.ContainsKey(c)).ToList();
        return Result<CheckServerTemplateResponse>.Ok(new CheckServerTemplateResponse(
            missing.Count == 0,
            requiredClasses,
            missing));
    }

    private static TemplateDto ToDto(WorkflowTemplate t, IReadOnlyList<string>? warnings)
    {
        var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(t.DescriptorJson, TemplateJsonOptions.Default);
        return new TemplateDto(
            t.Id,
            t.Key,
            t.Version,
            t.Kind.ToString().ToLowerInvariant(),
            t.DisplayName,
            t.IsActive,
            t.Notes,
            t.CreatedAt,
            desc,
            warnings);
    }

    private static TemplateDetailDto ToDetailDto(WorkflowTemplate t)
    {
        var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(t.DescriptorJson, TemplateJsonOptions.Default);
        return new TemplateDetailDto(
            t.Id,
            t.Key,
            t.Version,
            t.Kind.ToString().ToLowerInvariant(),
            t.DisplayName,
            t.IsActive,
            t.Notes,
            t.CreatedAt,
            t.WorkflowSha256,
            JsonNode.Parse(t.WorkflowJson),
            desc);
    }
}
