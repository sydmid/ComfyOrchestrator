import { Asset, DescriptorBinding, WorkflowTemplate } from '../../core/models';

export interface TemplateBindingMatch {
  template: WorkflowTemplate;
  matchingSlots: DescriptorBinding[];
}

export function matchTemplatesForAsset(
  asset: Asset,
  templates: WorkflowTemplate[]
): TemplateBindingMatch[] {
  const results: TemplateBindingMatch[] = [];
  for (const tpl of templates) {
    if (!tpl.isActive) continue;
    const bindings = tpl.descriptor?.bindings ?? [];
    const matchingSlots = bindings.filter(b => {
      if (b.type !== 'media') return false;
      const accepts = b.media?.accepts;
      if (!accepts || accepts.length === 0) return true;
      return accepts.includes(asset.mediaType);
    });
    if (matchingSlots.length > 0) {
      results.push({ template: tpl, matchingSlots });
    }
  }
  return results;
}
