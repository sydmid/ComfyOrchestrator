import { describe, expect, it } from 'vitest';
import { buildExternalAiTemplatePrompt } from './template-ai-prompt.utils';

const MOCK_SCHEMA: Record<string, unknown> = {
  $schema: 'https://json-schema.org/draft/2020-12/schema',
  type: 'object',
  properties: {
    schemaVersion: { const: 1 },
    key: { type: 'string', pattern: '^[a-z0-9][a-z0-9-]{1,62}$' },
    kind: { enum: ['t2v', 'i2v', 'r2v', 'other'] },
  },
  $defs: {
    binding: {
      type: 'object',
      properties: {
        type: { enum: ['string', 'text', 'int', 'float', 'bool', 'enum', 'seed', 'media'] },
      },
    },
  },
};

const SAMPLE_WORKFLOW = JSON.stringify({
  '1': { class_type: 'CLIPTextEncode', inputs: { text: 'neon skyline' } },
  '3': { class_type: 'KSampler', inputs: { seed: 42, steps: 8 } },
});

function extractJsonBlocks(markdown: string): string[] {
  const matches = [...markdown.matchAll(/```json\r?\n([\s\S]*?)\r?\n```/g)];
  return matches.map(m => m[1]);
}

describe('buildExternalAiTemplatePrompt', () => {
  it('generates from-scratch mode with valid identifier rules, operator contracts, and no invalid key examples', () => {
    const res = buildExternalAiTemplatePrompt({ schema: MOCK_SCHEMA });

    expect(res.mode).toBe('scratch');
    expect(res.hasValidWorkflow).toBe(false);
    expect(res.prompt).not.toMatch(/\{\{[^}]+\}\}/);
    expect(res.prompt).not.toContain('minimax_h3_i2v');
    expect(res.prompt).not.toContain('underscores/hyphens');
    expect(res.prompt).not.toContain('mediaExample');
    expect(res.prompt).not.toContain('computedExample');
    expect(res.prompt).toContain('"targets": []');
    expect(res.prompt).toContain('"W:H"');

    // Identifier regexes side-by-side
    expect(res.prompt).toContain('^[a-z0-9][a-z0-9-]{1,62}$');
    expect(res.prompt).toContain('^[a-z][a-z0-9_]{0,40}$');
    expect(res.prompt).toContain('minimax-h3-i2v');

    // Advanced features & exact C# operator contract keys
    for (const term of [
      'constants',
      'computed',
      'transforms',
      'media',
      'jsonPath',
      'mediaRefFormat',
      'progress',
      'primaryNodes',
      '"by"',
      '"multipleOf"',
      '"table"',
      '"template"',
      '"snapMultiple"',
      '"megapixels"',
      '"width"',
      '"height"',
    ]) {
      expect(res.prompt).toContain(term);
    }

    expect(res.prompt).toContain('Generate BOTH a ComfyUI Workflow API JSON and its Descriptor JSON from scratch.');
    expect(res.prompt).toContain('`string`, `text`, `int`, `float`, `bool`, `enum`, `seed`, `media`');
    expect(res.prompt).toContain('`t2v`, `i2v`, `r2v`, `other`');

    const blocks = extractJsonBlocks(res.prompt);
    expect(blocks.length).toBe(3); // schema + advanced snippets + example descriptor
    for (const block of blocks) {
      expect(() => JSON.parse(block)).not.toThrow();
    }
    const snippet = JSON.parse(blocks[1]) as { bindings: { name: string; targets: unknown[] }[] };
    const names = snippet.bindings.map(b => b.name);
    expect(names).toContain('aspect_ratio');
    expect(names).toContain('megapixels');
    expect(snippet.bindings.find(b => b.name === 'megapixels')?.targets).toEqual([]);
  });

  it('generates map-workflow mode when valid API workflow JSON is provided', () => {
    const res = buildExternalAiTemplatePrompt({
      schema: MOCK_SCHEMA,
      workflowJson: SAMPLE_WORKFLOW,
    });

    expect(res.mode).toBe('map');
    expect(res.hasValidWorkflow).toBe(true);
    expect(res.prompt).not.toMatch(/\{\{[^}]+\}\}/);
    expect(res.prompt).not.toContain('minimax_h3_i2v');
    expect(res.prompt).toContain('Map the Workflow API JSON I pasted below');

    const blocks = extractJsonBlocks(res.prompt);
    expect(blocks.length).toBe(4); // schema + advanced snippets + example descriptor + workflow
    for (const block of blocks) {
      expect(() => JSON.parse(block)).not.toThrow();
    }
    expect(JSON.parse(blocks[3])).toHaveProperty('1.class_type', 'CLIPTextEncode');
  });

  it('uses current valid descriptor JSON as the embedded example when provided', () => {
    const customDescriptor = JSON.stringify({
      schemaVersion: 1,
      key: 'my-custom-tpl',
      kind: 'i2v',
      bindings: [{ name: 'prompt', type: 'text', targets: [{ ref: '1.text' }] }],
      outputs: [{ name: 'video', mediaType: 'Video', node: { id: '5' } }],
    });

    const res = buildExternalAiTemplatePrompt({
      schema: MOCK_SCHEMA,
      descriptorJson: customDescriptor,
    });

    const blocks = extractJsonBlocks(res.prompt);
    expect(JSON.parse(blocks[2])).toHaveProperty('key', 'my-custom-tpl');
  });
});
