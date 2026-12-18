import { describe, expect, it } from 'vitest';
import { parseExternalAiResponse } from './template-smart-paste.utils';

const VALID_WORKFLOW = {
  '1': { class_type: 'CLIPTextEncode', inputs: { text: 'a neon city' } },
  '3': { class_type: 'KSampler', inputs: { seed: 42, steps: 8 } },
  '5': { class_type: 'SaveImage', inputs: { filename_prefix: 'orch', images: ['3', 0] } },
};

const VALID_DESCRIPTOR = {
  schemaVersion: 1,
  key: 'neon-t2i',
  kind: 'other',
  displayName: 'Neon T2I',
  bindings: [
    { name: 'prompt', type: 'text', required: true, targets: [{ ref: '1.text' }] },
  ],
  outputs: [
    { name: 'image', mediaType: 'Image', node: { id: '5' } },
  ],
};

describe('parseExternalAiResponse', () => {
  it('extracts Workflow API JSON, Descriptor JSON, and Version Notes from a full 4-section Markdown response', () => {
    const md = `
### 1. \`Workflow API JSON\`
\`\`\`json
${JSON.stringify(VALID_WORKFLOW)}
\`\`\`

### 2. \`Descriptor JSON\`
\`\`\`json
${JSON.stringify(VALID_DESCRIPTOR)}
\`\`\`

### 3. \`Version Notes\`
\`Initial 8-step Neon T2I template\`

### 4. \`Binding Check Table\`
| Binding Name | Type | Required | Target Ref | Node class_type |
|---|---|---|---|---|
| prompt | text | true | 1.text | CLIPTextEncode |
`;
    const res = parseExternalAiResponse(md);
    expect(res.detected).toEqual({ workflow: true, descriptor: true, notes: true });
    expect(res.warnings).toEqual([]);
    expect(JSON.parse(res.workflowJson!)).toEqual(VALID_WORKFLOW);
    expect(JSON.parse(res.descriptorJson!)).toEqual(VALID_DESCRIPTOR);
    expect(res.notes).toBe('Initial 8-step Neon T2I template');
  });

  it('handles mapping-mode response with Descriptor JSON and Version Notes only', () => {
    const md = `
2. **Descriptor JSON**
\`\`\`json
${JSON.stringify(VALID_DESCRIPTOR)}
\`\`\`

3. **Version Notes:** Mapped existing workflow with prompt binding.

4. **Binding Check Table**
| prompt | text | true | 1.text | CLIPTextEncode |
`;
    const res = parseExternalAiResponse(md);
    expect(res.workflowJson).toBeUndefined();
    expect(res.detected).toEqual({ workflow: false, descriptor: true, notes: true });
    expect(JSON.parse(res.descriptorJson!)).toEqual(VALID_DESCRIPTOR);
    expect(res.notes).toBe('Mapped existing workflow with prompt binding.');
  });

  it('handles reversed block order and untagged code fences', () => {
    const md = `
**Descriptor JSON**
\`\`\`
${JSON.stringify(VALID_DESCRIPTOR)}
\`\`\`

**Workflow API JSON**
\`\`\`
${JSON.stringify(VALID_WORKFLOW)}
\`\`\`
`;
    const res = parseExternalAiResponse(md);
    expect(res.detected).toEqual({ workflow: true, descriptor: true, notes: false });
    expect(JSON.parse(res.descriptorJson!)).toEqual(VALID_DESCRIPTOR);
    expect(JSON.parse(res.workflowJson!)).toEqual(VALID_WORKFLOW);
  });

  it('collects a warning for a malformed JSON block while still extracting valid sibling blocks', () => {
    const md = `
### 1. Workflow API JSON
\`\`\`json
{ "1": { "class_type": "Broken", invalid json }
\`\`\`

### 2. Descriptor JSON
\`\`\`json
${JSON.stringify(VALID_DESCRIPTOR)}
\`\`\`
`;
    const res = parseExternalAiResponse(md);
    expect(res.detected).toEqual({ workflow: false, descriptor: true, notes: false });
    expect(res.warnings.length).toBe(1);
    expect(res.warnings[0]).toContain('Skipped malformed JSON block');
    expect(JSON.parse(res.descriptorJson!)).toEqual(VALID_DESCRIPTOR);
  });

  it('routes ComfyUI UI-format JSON (nodes/links) to workflowJson so Step 1 inline warning triggers', () => {
    const uiWorkflow = { nodes: [{ id: 1, type: 'CLIPTextEncode' }], links: [] };
    const md = `
### 1. Workflow API JSON
\`\`\`json
${JSON.stringify(uiWorkflow)}
\`\`\`
`;
    const res = parseExternalAiResponse(md);
    expect(res.detected.workflow).toBe(true);
    expect(res.detected.descriptor).toBe(false);
    expect(JSON.parse(res.workflowJson!)).toEqual(uiWorkflow);
  });
});
