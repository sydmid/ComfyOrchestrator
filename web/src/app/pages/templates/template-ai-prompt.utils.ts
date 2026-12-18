import { STARTER_DESCRIPTORS, parseWorkflowApiJson } from './template-workflow.utils';

const DEFAULT_BINDING_TYPES = ['string', 'text', 'int', 'float', 'bool', 'enum', 'seed', 'media'];
const DEFAULT_KINDS = ['t2v', 'i2v', 'r2v', 'other'];

export type AiPromptMode = 'scratch' | 'map';

export interface BuildAiPromptInput {
  schema: Record<string, unknown>;
  workflowJson?: string;
  descriptorJson?: string;
  modeOverride?: AiPromptMode;
}

export interface BuildAiPromptResult {
  prompt: string;
  mode: AiPromptMode;
  hasValidWorkflow: boolean;
}

function extractStringEnum(node: unknown): string[] | null {
  if (!node || typeof node !== 'object') return null;
  const arr = (node as { enum?: unknown }).enum;
  if (!Array.isArray(arr) || arr.length === 0) return null;
  const strs = arr.filter((v): v is string => typeof v === 'string');
  return strs.length > 0 ? strs : null;
}

function deriveAllowedBindingTypes(schema: Record<string, unknown>): string[] {
  const defs = schema['$defs'] as Record<string, unknown> | undefined;
  const binding = defs?.['binding'] as Record<string, unknown> | undefined;
  const props = binding?.['properties'] as Record<string, unknown> | undefined;
  return extractStringEnum(props?.['type']) ?? DEFAULT_BINDING_TYPES;
}

function deriveAllowedKinds(schema: Record<string, unknown>): string[] {
  const props = schema['properties'] as Record<string, unknown> | undefined;
  return extractStringEnum(props?.['kind']) ?? DEFAULT_KINDS;
}

function resolveExampleDescriptorJson(descriptorJson?: string): string {
  const trimmed = descriptorJson?.trim() ?? '';
  if (trimmed) {
    try {
      const parsed = JSON.parse(trimmed) as Record<string, unknown>;
      if (parsed && typeof parsed === 'object' && !Array.isArray(parsed)) {
        return JSON.stringify(parsed, null, 2);
      }
    } catch {
      /* fall back to built-in valid example */
    }
  }
  return JSON.stringify(STARTER_DESCRIPTORS[0].descriptor, null, 2);
}

export function buildExternalAiTemplatePrompt(input: BuildAiPromptInput): BuildAiPromptResult {
  const allowedBindingTypes = deriveAllowedBindingTypes(input.schema).map(t => `\`${t}\``).join(', ');
  const allowedKinds = deriveAllowedKinds(input.schema).map(k => `\`${k}\``).join(', ');
  const liveSchemaJson = JSON.stringify(input.schema, null, 2);
  const exampleDescriptorJson = resolveExampleDescriptorJson(input.descriptorJson);

  const rawWorkflow = input.workflowJson?.trim() ?? '';
  const wfParse = parseWorkflowApiJson(rawWorkflow);
  const hasValidWorkflow = wfParse.status === 'valid';

  const mode: AiPromptMode = input.modeOverride ?? (hasValidWorkflow ? 'map' : 'scratch');

  let prettyWorkflow = '';
  if (hasValidWorkflow) {
    try {
      prettyWorkflow = JSON.stringify(JSON.parse(rawWorkflow), null, 2);
    } catch {
      prettyWorkflow = rawWorkflow;
    }
  }

  const modeAndWorkflowBlock =
    mode === 'map'
      ? [
          '- **Mode:** Map the Workflow API JSON I pasted below (you may omit Section 1 `Workflow API JSON` in your output unless you suggest node changes).',
          ...(prettyWorkflow
            ? ['', '```json', prettyWorkflow, '```']
            : ['', '_No valid Workflow API JSON is currently pasted in Step 1._']),
        ].join('\n')
      : [
          '- **Mode:** Generate BOTH a ComfyUI Workflow API JSON and its Descriptor JSON from scratch.',
          '- **Existing Workflow API JSON:** None provided yet.',
        ].join('\n');

  const fence = '```';
  const prompt = `You are helping me create an importable workflow template for **ComfyOrchestrator**, an app that turns a ComfyUI API workflow into a reusable web form (called \`/compose\`).

You do NOT have access to my codebase, so follow the exact contract below strictly.

### 1. What a ComfyOrchestrator Template Is
A template always consists of **two separate JSON objects**:

1. **\`Workflow API JSON\`** — A ComfyUI workflow exported in **API Format** (NOT the default ComfyUI UI graph format).
   - Must be a flat JSON object keyed by string node IDs, e.g. \`{ "1": { "class_type": "CLIPTextEncode", "inputs": { "text": "..." } } }\`.
   - Must NOT contain top-level \`"nodes"\` or \`"links"\` arrays.
2. **\`Descriptor JSON\` (v1)** — Maps inputs inside the Workflow API JSON to user-editable fields in \`/compose\`, computes derived node inputs, applies hidden constants, and declares output/progress nodes.
   - **Core top-level fields:** \`schemaVersion\` (\`1\`), \`key\`, \`kind\` (${allowedKinds}), \`displayName\`, \`mediaRefFormat\` (\`"name"\` | \`"subfolder/name"\`), \`defaultsSource\` (\`"workflow"\` | \`"descriptor"\`), \`constants[]\`, \`bindings[]\`, \`computed[]\`, \`outputs[]\`, \`progress\`.
   - **Identifier rules (strict — do NOT mix these up):**
     - Top-level **\`key\`**: lowercase letters, digits, and **hyphens only (NO underscores)**, 2–63 chars (\`^[a-z0-9][a-z0-9-]{1,62}$\`), e.g. \`minimax-h3-i2v\`.
     - **\`bindings[].name\`**: starts with a lowercase letter, lowercase letters, digits, and **underscores only (NO hyphens)**, 1–41 chars (\`^[a-z][a-z0-9_]{0,40}$\`), e.g. \`start_image\`.
   - **\`bindings[]\`**: \`name\`, \`label\`, \`type\` (${allowedBindingTypes}), \`required\`, \`default\`, \`constraints\`, \`media\` (\`{ "accepts": ["Image"|"Video"|"Audio"], "cardinality": { "min", "max" } }\`), \`targets[]\` (1-to-many fan-out via \`{ "ref": "<nodeId>.<inputKey>" }\` or \`{ "jsonPath": "$.<nodeId>.inputs.<inputKey>" }\`, optional \`from\`, \`index\`, \`transforms[]\`), and \`ui\` (\`{ "group", "order", "multiline", "unit" }\`).
   - **\`constants[]\`**: Hidden runtime node overrides (fixed presets, LoRA weights, filename prefixes) via \`{ "ref" | "jsonPath", "value" }\`.
   - **\`transforms[]\` & \`computed[]\`**: Per-target value transformations (\`transforms[]\`) and multi-input derived values (\`computed[]\` for frame counts, snapped dimensions, formatted strings).
   - **\`outputs[]\`**: Multi-output & batch harvesting (\`name\`, \`mediaType\`: \`"Video"\`|\`"Audio"\`|\`"Image"\`, \`node\`: \`{ "id"?, "classType"?, "title"? }\`, \`historyKeys\`, \`extensions\`, \`type\`: \`"output"\`|\`"temp"\`, \`pick\`: \`"first"\`|\`"last"\`|\`"all"\`, \`primary\`).
   - **\`progress\`**: Optional \`{ "primaryNodes": ["<nodeId>", ...] }\` to track primary sampler/execution nodes.

### 2. Authoritative Schema & Working Example (Strict Source of Truth)
Obey the exact property names, required fields, enums, and nested structures defined here—do NOT invent undocumented keys:

#### Live JSON Schema (\`GET /api/templates/schema\`)
${fence}json
${liveSchemaJson}
${fence}

#### Exact Operator & Advanced Fields Contract
The JSON Schema leaves \`transforms[].args\`, \`computed.inputs\`, and \`computed.args\` as generic objects—follow the exact keys in this contract and do not invent others.

**Supported \`transforms[].op\` & exact \`args\` keys:**
- \`scale\`: \`{ "by": <number> }\` (default \`1.0\`) — multiplies numeric value by \`by\`.
- \`offset\`: \`{ "by": <number> }\` (default \`0.0\`) — adds \`by\` to numeric value.
- \`round\` / \`floor\` / \`ceil\`: no \`args\` — rounds/floors/ceils to integer.
- \`clamp\`: \`{ "min"?: <number>, "max"?: <number> }\` — clamps numeric value.
- \`snap\`: \`{ "multipleOf": <number>, "plus"?: <number>, "mode"?: "round" | "floor" | "ceil" }\` — snaps to multiple, adds \`plus\`, returns integer.
- \`map\`: \`{ "table": { "<key>": <value> }, "default"?: <value> }\` — maps stringified input via \`table\`, falling back to \`default\`.
- \`format\`: \`{ "template": "<string with {value}>" }\` — replaces \`{value}\` with stringified input.
- \`toString\` / \`toInt\` / \`toFloat\` / \`toBool\`: no \`args\` — type conversion.

**Supported \`computed[].op\` & exact \`inputs\` / \`args\` / \`targets[].from\` keys:**
- \`frames\`: \`inputs: { "duration": "<bindingName>" }\`, \`args: { "fps"?: <number> (default 24), "snapMultiple"?: <int> (default 1), "plus"?: <int> (default 0) }\` → produces \`from: "frames"\`.
- \`size\`: \`inputs: { "aspect": "<bindingName>", "megapixels": "<bindingName>" }\`, \`args: { "multipleOf"?: <int> (default 16) }\` → produces \`from: "width"\` and \`from: "height"\`. Note: \`aspect\` MUST be a \`"W:H"\` ratio string of two positive numbers separated by \`:\` (e.g. \`"16:9"\`, \`"9:16"\`, \`"1:1"\`, \`"2.39:1"\`).
- \`format\`: \`inputs: { "<placeholder>": "<bindingName>", ... }\`, \`args: { "template": "<string with {placeholder}>" }\` → produces \`from: "<computed.name>"\` (or omit \`from\`).
- **Driver bindings:** Non-\`media\` bindings used only as inputs to \`computed[]\` (e.g. \`duration\`, \`aspect_ratio\`, \`megapixels\`) MUST still include \`"targets": []\` (because \`targets\` is required on every binding, whereas \`media\` bindings require ≥ 1 target).

**Minimal valid snippet (real root keys: \`constants\`, \`bindings\`, \`computed\`):**
${fence}json
{
  "constants": [{ "ref": "5.filename_prefix", "value": "orch" }],
  "bindings": [
    {
      "name": "start_image", "label": "Start Image", "type": "media", "required": true,
      "media": { "accepts": ["Image"], "cardinality": { "min": 1, "max": 1 } },
      "targets": [{ "ref": "4.image" }]
    },
    {
      "name": "aspect_ratio", "label": "Aspect Ratio", "type": "enum", "default": "9:16",
      "constraints": { "values": ["9:16", "16:9", "1:1"] },
      "targets": []
    },
    {
      "name": "megapixels", "label": "Megapixels", "type": "float", "default": 0.4,
      "constraints": { "min": 0.2, "max": 2.0, "step": 0.05 },
      "targets": []
    }
  ],
  "computed": [
    {
      "name": "dims", "op": "size",
      "inputs": { "aspect": "aspect_ratio", "megapixels": "megapixels" },
      "args": { "multipleOf": 16 },
      "targets": [{ "ref": "2.width", "from": "width" }, { "ref": "2.height", "from": "height" }]
    }
  ]
}
${fence}

#### Full Working Example Descriptor
${fence}json
${exampleDescriptorJson}
${fence}

### 3. Hard Validation Rules
- Output **strict, valid JSON only** (no comments, no trailing commas, no markdown inside strings).
- Obey \`additionalProperties: false\` on root, \`binding\`, \`constraints\`, \`media\`, and \`progress\`.
- Enforce identifier regexes: \`key\` uses **hyphens only** (\`^[a-z0-9][a-z0-9-]{1,62}$\`); \`bindings[].name\` uses **underscores only** (\`^[a-z][a-z0-9_]{0,40}$\`). All binding, computed, and output names must be unique.
- Kind sanity: \`t2v\` requires a \`prompt\` binding; \`i2v\` requires a \`start_image\` binding; \`r2v\` requires at least one \`media\` binding. Include a \`seed\` binding when the workflow has a sampler seed.
- \`media\` bindings MUST include \`media.accepts\` (non-empty) and \`targets\` (non-empty). \`enum\` bindings MUST include \`constraints.values\`. Non-\`media\` bindings used only as inputs to \`computed[]\` must still include \`"targets": []\`.
- Every \`targets[].ref\` (\`<nodeId>.<inputKey>\`) or \`targets[].jsonPath\` (\`$.<nodeId>.inputs.<inputKey>\`) MUST resolve to exactly 1 literal input in \`Workflow API JSON\` (not a node link array \`["1", 0]\`).
- Every \`outputs[].node\` selector (\`id\`, \`classType\`, or \`title\`) MUST match at least 1 node in \`Workflow API JSON\`.
- Only use \`constraints\` properties allowed by the schema (\`min\`, \`max\`, \`step\`, \`maxLength\`, \`values\`, \`pattern\`).
- Set sensible defaults, labels, and \`ui.group\` / \`ui.order\` so \`/compose\` is clean. Recommend verifying with **Dry-Run** whenever \`transforms\` or \`computed\` are used.
- If generating a ComfyUI workflow from scratch (instead of mapping an existing one), clearly flag any custom node \`class_type\` names, checkpoint filenames, or LoRA names I should verify against my local ComfyUI server using **Check Server**.

### 4. What I Want You to Build
${modeAndWorkflowBlock}
- **Template Name & Key:** [e.g., MiniMax H3 Image-to-Video / \`minimax-h3-i2v\`]
- **Kind / Goal:** [e.g., \`t2v\`, \`i2v\`, \`r2v\`, or \`other\` — describe briefly what it produces]
- **Model / Custom Nodes (if known):** [e.g., checkpoint name, VHS_VideoCombine, SaveImage, etc.]
- **Parameters I Want Exposed in \`/compose\`:**
  - [e.g., prompt (text, required, max 2000)]
  - [e.g., start_image (media, required)]
  - [e.g., end_image (media, optional)]
  - [e.g., steps (int, default 20, min 1, max 50)]
  - [e.g., seed (seed)]
  - [e.g., duration or aspect_ratio (list allowed options)]
- **Optional Advanced Needs:** [e.g., audio/video inputs, hidden \`constants\`, \`computed\` dimensions/frames, \`transforms\`, or multiple \`outputs\`]
- **Expected Final Output:** [e.g., Video / Image / Audio]

### 5. Required Output Format
Respond with exactly these 4 sections:
1. **\`Workflow API JSON\`** (in one copyable \`json\` code block — omit if I asked for Descriptor only).
2. **\`Descriptor JSON\`** (in one copyable \`json\` code block ready to paste into ComfyOrchestrator).
3. **\`Version Notes\`** (1 short sentence I can paste into the Notes field).
4. **\`Binding Check Table\`** (\`Binding Name | Type | Required | Target Ref | Node class_type\`) confirming every ref maps cleanly to the workflow, plus any custom node/model warnings I should verify before activating.`;

  return { prompt, mode, hasValidWorkflow };
}

export async function copyTextWithFallback(text: string): Promise<boolean> {
  if (typeof navigator !== 'undefined' && navigator.clipboard?.writeText) {
    try {
      await navigator.clipboard.writeText(text);
      return true;
    } catch {
      /* fall through to textarea fallback */
    }
  }
  if (typeof document === 'undefined') return false;
  const ta = document.createElement('textarea');
  ta.value = text;
  ta.setAttribute('readonly', '');
  ta.style.position = 'fixed';
  ta.style.left = '-9999px';
  ta.style.top = '0';
  document.body.appendChild(ta);
  ta.select();
  try {
    return document.execCommand('copy');
  } catch {
    return false;
  } finally {
    document.body.removeChild(ta);
  }
}
