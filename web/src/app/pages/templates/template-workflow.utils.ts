export interface WorkflowInputInfo {
  key: string;
  ref: string;
  isLink: boolean;
  valuePreview: string;
}

export interface WorkflowNodeInfo {
  id: string;
  classType: string;
  title?: string;
  inputs: WorkflowInputInfo[];
}

export interface BindableRefOption {
  ref: string;
  label: string;
  classType: string;
  inputKey: string;
}

export interface WorkflowParseResult {
  status: 'empty' | 'invalid_json' | 'ui_format' | 'invalid_api_format' | 'valid';
  error?: string;
  nodes: WorkflowNodeInfo[];
  allBindableRefs: BindableRefOption[];
}

export interface ParsedDescriptorModel {
  schemaVersion: number;
  key: string;
  kind: 't2v' | 'i2v' | 'r2v' | 'other';
  displayName?: string;
  mediaRefFormat?: 'name' | 'subfolder/name';
  defaultsSource?: 'workflow' | 'descriptor';
  bindings: EditableBinding[];
  outputs: EditableOutput[];
  [extra: string]: unknown;
}

export interface EditableBinding {
  name: string;
  label?: string;
  type: 'string' | 'text' | 'int' | 'float' | 'bool' | 'enum' | 'seed' | 'media';
  required?: boolean;
  default?: unknown;
  constraints?: {
    min?: number;
    max?: number;
    step?: number;
    maxLength?: number;
    values?: unknown[];
    pattern?: string;
  };
  media?: {
    accepts: ('Image' | 'Video' | 'Audio')[];
    cardinality?: { min: number; max: number };
  };
  targets?: { ref?: string; jsonPath?: string; from?: string; index?: number }[];
  ui?: {
    group?: string;
    order?: number;
    multiline?: boolean;
    unit?: string;
  };
  [extra: string]: unknown;
}

export interface EditableOutput {
  name: string;
  mediaType: 'Video' | 'Image' | 'Audio';
  node?: { id?: string; classType?: string; title?: string };
  extensions?: string[];
  type?: string;
  pick?: string;
  primary?: boolean;
  [extra: string]: unknown;
}

export interface StarterPreset {
  id: string;
  label: string;
  description: string;
  descriptor: ParsedDescriptorModel;
}

export interface TemplateLibraryItem {
  id: string;
  title: string;
  kind: string;
  bindingCount: number;
  source: 'builtin' | 'saved';
  notes?: string;
  workflowJson: string;
  descriptorJson: string;
}

export interface BindingTemplateSpec {
  type: EditableBinding['type'];
  summary: string;
  example: EditableBinding;
  schemaFields: SchemaFieldDoc[];
}

export interface SchemaFieldDoc {
  name: string;
  type: string;
  required?: boolean;
  defaultVal?: string;
  enumValues?: string[];
  constraints?: string;
  description: string;
  children?: SchemaFieldDoc[];
}

const LIBRARY_STORAGE_KEY = 'comfy_orchestrator_template_library_v1';

export const BUILTIN_TEMPLATE_LIBRARY: TemplateLibraryItem[] = [
  {
    id: 'builtin-mock-t2v',
    title: 'Mock MiniMax H3 T2V',
    kind: 't2v',
    bindingCount: 6,
    source: 'builtin',
    workflowJson: JSON.stringify(
      {
        '1': { class_type: 'MockTextEncode', inputs: { text: 'a cinematic drone shot over neon Tokyo streets' } },
        '2': { class_type: 'MockEmptyLatentVideo', inputs: { width: 544, height: 960, length: 121 } },
        '3': { class_type: 'MockSampler', inputs: { seed: 42, steps: 10, positive: ['1', 0], latent: ['2', 0] } },
        '5': { class_type: 'MockSaveVideo', inputs: { filename_prefix: 'orch', video: ['3', 0] } },
      },
      null,
      2
    ),
    descriptorJson: JSON.stringify(
      {
        schemaVersion: 1,
        key: 'mock-t2v',
        kind: 't2v',
        displayName: 'Mock MiniMax H3 T2V',
        mediaRefFormat: 'name',
        constants: [{ ref: '5.filename_prefix', value: 'orch' }],
        bindings: [
          {
            name: 'prompt',
            label: 'Prompt',
            type: 'text',
            required: true,
            constraints: { maxLength: 2000 },
            targets: [{ ref: '1.text' }],
            ui: { group: 'Prompt', order: 1, multiline: true },
          },
          {
            name: 'seed',
            label: 'Seed',
            type: 'seed',
            required: true,
            targets: [{ ref: '3.seed' }],
            ui: { group: 'Sampler', order: 2 },
          },
          {
            name: 'steps',
            label: 'Steps',
            type: 'int',
            default: 10,
            constraints: { min: 1, max: 100 },
            targets: [{ ref: '3.steps' }],
            ui: { group: 'Sampler', order: 3 },
          },
          {
            name: 'duration',
            label: 'Duration',
            type: 'float',
            default: 5,
            constraints: { min: 1, max: 15, step: 0.5 },
            targets: [],
            ui: { group: 'Video', order: 4, unit: 's' },
          },
          {
            name: 'aspect_ratio',
            label: 'Aspect Ratio',
            type: 'enum',
            default: '9:16',
            constraints: { values: ['9:16', '16:9', '1:1', '4:5'] },
            targets: [],
            ui: { group: 'Video', order: 5 },
          },
          {
            name: 'megapixels',
            label: 'Megapixels',
            type: 'float',
            default: 0.5,
            constraints: { min: 0.1, max: 2.0, step: 0.1 },
            targets: [],
            ui: { group: 'Video', order: 6, unit: 'MP' },
          },
        ],
        computed: [
          {
            name: 'frame_count',
            op: 'frames',
            inputs: { duration: 'duration' },
            args: { fps: 24, snapMultiple: 8, plus: 1 },
            targets: [{ ref: '2.length', from: 'frames' }],
          },
          {
            name: 'dims',
            op: 'size',
            inputs: { aspect: 'aspect_ratio', megapixels: 'megapixels' },
            args: { multipleOf: 16 },
            targets: [
              { ref: '2.width', from: 'width' },
              { ref: '2.height', from: 'height' },
            ],
          },
        ],
        outputs: [
          {
            name: 'video',
            mediaType: 'Video',
            node: { id: '5' },
            historyKeys: ['videos', 'images', 'gifs'],
            extensions: ['.mp4', '.webm', '.mov'],
            type: 'output',
            pick: 'last',
            primary: true,
          },
        ],
      },
      null,
      2
    ),
  },
  {
    id: 'builtin-mock-i2v',
    title: 'Mock MiniMax H3 I2V',
    kind: 'i2v',
    bindingCount: 8,
    source: 'builtin',
    workflowJson: JSON.stringify(
      {
        '1': { class_type: 'MockTextEncode', inputs: { text: 'gentle camera push in, cinematic lighting' } },
        '2': { class_type: 'MockEmptyLatentVideo', inputs: { width: 544, height: 960, length: 121 } },
        '4': { class_type: 'MockLoadImage', inputs: { image: 'start.png' } },
        '6': { class_type: 'MockLoadImage', inputs: { image: 'end.png' } },
        '3': {
          class_type: 'MockSampler',
          inputs: {
            seed: 42,
            steps: 10,
            positive: ['1', 0],
            latent: ['2', 0],
            start_image: ['4', 0],
            end_image: ['6', 0],
          },
        },
        '5': { class_type: 'MockSaveVideo', inputs: { filename_prefix: 'orch', video: ['3', 0] } },
      },
      null,
      2
    ),
    descriptorJson: JSON.stringify(
      {
        schemaVersion: 1,
        key: 'mock-i2v',
        kind: 'i2v',
        displayName: 'Mock MiniMax H3 I2V',
        mediaRefFormat: 'name',
        constants: [{ ref: '5.filename_prefix', value: 'orch' }],
        bindings: [
          {
            name: 'prompt',
            label: 'Prompt',
            type: 'text',
            required: true,
            constraints: { maxLength: 2000 },
            targets: [{ ref: '1.text' }],
            ui: { group: 'Prompt', order: 1, multiline: true },
          },
          {
            name: 'start_image',
            label: 'Start Image',
            type: 'media',
            required: true,
            media: { accepts: ['Image'], cardinality: { min: 1, max: 1 } },
            targets: [{ ref: '4.image' }],
            ui: { group: 'Frames', order: 2 },
          },
          {
            name: 'end_image',
            label: 'End Image',
            type: 'media',
            required: false,
            media: { accepts: ['Image'], cardinality: { min: 0, max: 1 } },
            targets: [{ ref: '6.image' }],
            ui: { group: 'Frames', order: 3 },
          },
          {
            name: 'seed',
            label: 'Seed',
            type: 'seed',
            required: true,
            targets: [{ ref: '3.seed' }],
            ui: { group: 'Sampler', order: 4 },
          },
          {
            name: 'steps',
            label: 'Steps',
            type: 'int',
            default: 10,
            constraints: { min: 1, max: 100 },
            targets: [{ ref: '3.steps' }],
            ui: { group: 'Sampler', order: 5 },
          },
          {
            name: 'duration',
            label: 'Duration',
            type: 'float',
            default: 5,
            constraints: { min: 1, max: 15, step: 0.5 },
            targets: [],
            ui: { group: 'Video', order: 6, unit: 's' },
          },
          {
            name: 'aspect_ratio',
            label: 'Aspect Ratio',
            type: 'enum',
            default: '9:16',
            constraints: { values: ['9:16', '16:9', '1:1', '4:5'] },
            targets: [],
            ui: { group: 'Video', order: 7 },
          },
          {
            name: 'megapixels',
            label: 'Megapixels',
            type: 'float',
            default: 0.5,
            constraints: { min: 0.1, max: 2.0, step: 0.1 },
            targets: [],
            ui: { group: 'Video', order: 8, unit: 'MP' },
          },
        ],
        computed: [
          {
            name: 'frame_count',
            op: 'frames',
            inputs: { duration: 'duration' },
            args: { fps: 24, snapMultiple: 8, plus: 1 },
            targets: [{ ref: '2.length', from: 'frames' }],
          },
          {
            name: 'dims',
            op: 'size',
            inputs: { aspect: 'aspect_ratio', megapixels: 'megapixels' },
            args: { multipleOf: 16 },
            targets: [
              { ref: '2.width', from: 'width' },
              { ref: '2.height', from: 'height' },
            ],
          },
        ],
        outputs: [
          {
            name: 'video',
            mediaType: 'Video',
            node: { id: '5' },
            historyKeys: ['videos', 'images', 'gifs'],
            extensions: ['.mp4', '.webm', '.mov'],
            type: 'output',
            pick: 'last',
            primary: true,
          },
        ],
      },
      null,
      2
    ),
  },
  {
    id: 'builtin-mock-t2i',
    title: 'Mock Concept Still (Image)',
    kind: 'other',
    bindingCount: 5,
    source: 'builtin',
    workflowJson: JSON.stringify(
      {
        '1': { class_type: 'MockTextEncode', inputs: { text: 'moody chiaroscuro interior concept still' } },
        '2': { class_type: 'MockEmptyLatentVideo', inputs: { width: 1280, height: 720, length: 1 } },
        '3': { class_type: 'MockSampler', inputs: { seed: 42, steps: 8, positive: ['1', 0], latent: ['2', 0] } },
        '5': { class_type: 'MockSaveImage', inputs: { filename_prefix: 'concept', images: ['3', 0] } },
      },
      null,
      2
    ),
    descriptorJson: JSON.stringify(
      {
        schemaVersion: 1,
        key: 'mock-t2i-image',
        kind: 'other',
        displayName: 'Mock Concept Still (T2I)',
        mediaRefFormat: 'name',
        constants: [{ ref: '5.filename_prefix', value: 'concept' }],
        bindings: [
          {
            name: 'prompt',
            label: 'Prompt',
            type: 'text',
            required: true,
            constraints: { maxLength: 2000 },
            targets: [{ ref: '1.text' }],
            ui: { group: 'Prompt', order: 1, multiline: true },
          },
          {
            name: 'seed',
            label: 'Seed',
            type: 'seed',
            required: true,
            targets: [{ ref: '3.seed' }],
            ui: { group: 'Sampler', order: 2 },
          },
          {
            name: 'steps',
            label: 'Steps',
            type: 'int',
            default: 8,
            constraints: { min: 1, max: 100 },
            targets: [{ ref: '3.steps' }],
            ui: { group: 'Sampler', order: 3 },
          },
          {
            name: 'aspect_ratio',
            label: 'Aspect Ratio',
            type: 'enum',
            default: '16:9',
            constraints: { values: ['16:9', '2.39:1', '9:16', '1:1'] },
            targets: [],
            ui: { group: 'Frame', order: 4 },
          },
          {
            name: 'megapixels',
            label: 'Megapixels',
            type: 'float',
            default: 1.0,
            constraints: { min: 0.2, max: 4.0, step: 0.1 },
            targets: [],
            ui: { group: 'Frame', order: 5, unit: 'MP' },
          },
        ],
        computed: [
          {
            name: 'dims',
            op: 'size',
            inputs: { aspect: 'aspect_ratio', megapixels: 'megapixels' },
            args: { multipleOf: 16 },
            targets: [
              { ref: '2.width', from: 'width' },
              { ref: '2.height', from: 'height' },
            ],
          },
        ],
        outputs: [
          {
            name: 'image',
            mediaType: 'Image',
            node: { id: '5' },
            historyKeys: ['images'],
            extensions: ['.png', '.jpg', '.jpeg', '.webp'],
            type: 'output',
            pick: 'last',
            primary: true,
          },
        ],
      },
      null,
      2
    ),
  },
];

export function loadSavedLibrary(): TemplateLibraryItem[] {
  try {
    const raw = localStorage.getItem(LIBRARY_STORAGE_KEY);
    if (!raw) return [];
    const parsed = JSON.parse(raw);
    return Array.isArray(parsed) ? parsed : [];
  } catch {
    return [];
  }
}

export function saveToLibrary(item: Omit<TemplateLibraryItem, 'id' | 'source'>): TemplateLibraryItem[] {
  const existing = loadSavedLibrary();
  const nextItem: TemplateLibraryItem = {
    ...item,
    id: `saved-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`,
    source: 'saved',
  };
  const updated = [nextItem, ...existing];
  try {
    localStorage.setItem(LIBRARY_STORAGE_KEY, JSON.stringify(updated));
  } catch {
    /* ignore storage quota errors */
  }
  return updated;
}

export function deleteFromLibrary(id: string): TemplateLibraryItem[] {
  const updated = loadSavedLibrary().filter(x => x.id !== id);
  try {
    localStorage.setItem(LIBRARY_STORAGE_KEY, JSON.stringify(updated));
  } catch {
    /* ignore */
  }
  return updated;
}

export const BINDING_TYPE_TEMPLATES: BindingTemplateSpec[] = [
  {
    type: 'text',
    summary: 'Multiline prompt or descriptive text input.',
    example: {
      name: 'prompt',
      label: 'Prompt',
      type: 'text',
      required: true,
      constraints: { maxLength: 2000 },
      targets: [{ ref: '1.text' }],
      ui: { group: 'Prompt', order: 1, multiline: true },
    },
    schemaFields: [
      { name: 'name', type: 'string', required: true, constraints: '^[a-z][a-z0-9_]{0,40}$', description: 'Unique parameter key used in Compose/Dry-Run payloads.' },
      { name: 'type', type: 'enum', required: true, enumValues: ['text'], description: 'Renders a multiline textarea in Compose.' },
      { name: 'constraints.maxLength', type: 'integer', description: 'Maximum character count.' },
      { name: 'ui.multiline', type: 'boolean', defaultVal: 'true', description: 'Renders a multiline editor.' },
      { name: 'targets', type: 'array[object]', required: true, description: 'Node input refs, e.g. [{ "ref": "1.text" }].' },
    ],
  },
  {
    type: 'string',
    summary: 'Single-line string parameter (e.g. filename prefix, style tag).',
    example: {
      name: 'style_tag',
      label: 'Style Tag',
      type: 'string',
      required: false,
      default: 'cinematic',
      constraints: { maxLength: 120, pattern: '^[a-zA-Z0-9 _-]+$' },
      targets: [{ ref: '1.style' }],
      ui: { group: 'General', order: 2 },
    },
    schemaFields: [
      { name: 'name', type: 'string', required: true, constraints: '^[a-z][a-z0-9_]{0,40}$', description: 'Unique parameter key.' },
      { name: 'type', type: 'enum', required: true, enumValues: ['string'], description: 'Single-line text input.' },
      { name: 'constraints.maxLength', type: 'integer', description: 'Max character length.' },
      { name: 'constraints.pattern', type: 'string', description: 'Optional regex validation pattern.' },
      { name: 'targets', type: 'array[object]', required: true, description: 'Target node input refs.' },
    ],
  },
  {
    type: 'int',
    summary: 'Whole integer parameter (steps, width, height, frame count).',
    example: {
      name: 'steps',
      label: 'Steps',
      type: 'int',
      required: false,
      default: 20,
      constraints: { min: 1, max: 150, step: 1 },
      targets: [{ ref: '3.steps' }],
      ui: { group: 'Sampler', order: 3 },
    },
    schemaFields: [
      { name: 'name', type: 'string', required: true, description: 'Unique parameter key.' },
      { name: 'type', type: 'enum', required: true, enumValues: ['int'], description: 'Integer number input.' },
      { name: 'default', type: 'integer', description: 'Default integer value.' },
      { name: 'constraints.min / max / step', type: 'number', description: 'Numeric bounds and step increment.' },
      { name: 'targets', type: 'array[object]', required: true, description: 'Target node input refs.' },
    ],
  },
  {
    type: 'float',
    summary: 'Decimal number parameter (CFG scale, denoise, duration, megapixels).',
    example: {
      name: 'cfg',
      label: 'CFG Scale',
      type: 'float',
      required: false,
      default: 7.0,
      constraints: { min: 1.0, max: 30.0, step: 0.5 },
      targets: [{ ref: '3.cfg' }],
      ui: { group: 'Sampler', order: 4 },
    },
    schemaFields: [
      { name: 'name', type: 'string', required: true, description: 'Unique parameter key.' },
      { name: 'type', type: 'enum', required: true, enumValues: ['float'], description: 'Floating-point number input.' },
      { name: 'default', type: 'number', description: 'Default decimal value.' },
      { name: 'constraints.min / max / step', type: 'number', description: 'Numeric bounds and decimal step.' },
      { name: 'ui.unit', type: 'string', description: 'Optional unit suffix shown in UI (e.g. "s", "MP").' },
    ],
  },
  {
    type: 'bool',
    summary: 'Boolean toggle parameter.',
    example: {
      name: 'enable_upscale',
      label: 'Enable Upscale',
      type: 'bool',
      required: false,
      default: false,
      targets: [{ ref: '7.enabled' }],
      ui: { group: 'Post', order: 5 },
    },
    schemaFields: [
      { name: 'name', type: 'string', required: true, description: 'Unique parameter key.' },
      { name: 'type', type: 'enum', required: true, enumValues: ['bool'], description: 'Checkbox / toggle input.' },
      { name: 'default', type: 'boolean', defaultVal: 'false', description: 'Initial toggle state.' },
      { name: 'targets', type: 'array[object]', required: true, description: 'Target node input refs.' },
    ],
  },
  {
    type: 'enum',
    summary: 'Dropdown selection from a fixed list of allowed values.',
    example: {
      name: 'aspect_ratio',
      label: 'Aspect Ratio',
      type: 'enum',
      required: false,
      default: '9:16',
      constraints: { values: ['9:16', '16:9', '1:1', '4:5'] },
      targets: [],
      ui: { group: 'Video', order: 6 },
    },
    schemaFields: [
      { name: 'name', type: 'string', required: true, description: 'Unique parameter key.' },
      { name: 'type', type: 'enum', required: true, enumValues: ['enum'], description: 'Dropdown selector.' },
      { name: 'constraints.values', type: 'array', required: true, description: 'Allowed options shown in the dropdown.' },
      { name: 'default', type: 'any', description: 'Must match one of constraints.values.' },
      { name: 'targets', type: 'array[object]', required: true, description: 'Direct node refs (or [] if used by computed).' },
    ],
  },
  {
    type: 'seed',
    summary: 'Randomizable integer seed for samplers.',
    example: {
      name: 'seed',
      label: 'Seed',
      type: 'seed',
      required: true,
      targets: [{ ref: '3.seed' }],
      ui: { group: 'Sampler', order: 2 },
    },
    schemaFields: [
      { name: 'name', type: 'string', required: true, description: 'Unique parameter key.' },
      { name: 'type', type: 'enum', required: true, enumValues: ['seed'], description: 'Integer seed with randomize control in Compose.' },
      { name: 'required', type: 'boolean', defaultVal: 'false', description: 'Mark true if sampler requires a seed.' },
      { name: 'targets', type: 'array[object]', required: true, description: 'Target sampler seed ref, e.g. [{ "ref": "3.seed" }].' },
    ],
  },
  {
    type: 'media',
    summary: 'Library asset picker (Image, Video, or Audio) uploaded to ComfyUI.',
    example: {
      name: 'start_image',
      label: 'Start Image',
      type: 'media',
      required: true,
      media: { accepts: ['Image'], cardinality: { min: 1, max: 1 } },
      targets: [{ ref: '4.image' }],
      ui: { group: 'Frames', order: 2 },
    },
    schemaFields: [
      { name: 'name', type: 'string', required: true, description: 'Asset role key used in Compose & Dry-Run assets map.' },
      { name: 'type', type: 'enum', required: true, enumValues: ['media'], description: 'Renders a Library asset picker.' },
      { name: 'media.accepts', type: 'array[enum]', required: true, enumValues: ['Image', 'Video', 'Audio'], description: 'Accepted media types (minItems: 1).' },
      { name: 'media.cardinality', type: 'object', description: '{ min: 0|1, max: 1+ } asset count bounds.' },
      { name: 'targets', type: 'array[object]', required: true, description: 'Target LoadImage/LoadVideo input ref, e.g. [{ "ref": "4.image" }].' },
    ],
  },
];

export const DESCRIPTOR_SCHEMA_TREE: SchemaFieldDoc[] = [
  { name: 'schemaVersion', type: 'integer', required: true, enumValues: ['1'], description: 'Descriptor schema version (must be 1).' },
  { name: 'key', type: 'string', required: true, constraints: '^[a-z0-9][a-z0-9-]{1,62}$', description: 'Unique slug identifier across versions.' },
  { name: 'kind', type: 'enum', required: true, enumValues: ['t2v', 'i2v', 'r2v', 'other'], description: 'Workflow category shown in Compose and Reel Factory.' },
  { name: 'displayName', type: 'string', constraints: 'maxLength: 100', description: 'Human-friendly template name shown in UI.' },
  { name: 'mediaRefFormat', type: 'enum', defaultVal: '"name"', enumValues: ['name', 'subfolder/name'], description: 'How uploaded media filenames are formatted when bound.' },
  { name: 'defaultsSource', type: 'enum', defaultVal: '"workflow"', enumValues: ['workflow', 'descriptor'], description: 'Whether missing optional params fall back to workflow values or descriptor defaults.' },
  {
    name: 'bindings',
    type: 'array[object]',
    required: true,
    constraints: 'minItems: 1',
    description: 'User-editable parameters exposed in Compose and Dry-Run.',
    children: [
      { name: 'name', type: 'string', required: true, constraints: '^[a-z][a-z0-9_]{0,40}$', description: 'Parameter key.' },
      { name: 'label', type: 'string', description: 'Display label.' },
      { name: 'type', type: 'enum', required: true, enumValues: ['string', 'text', 'int', 'float', 'bool', 'enum', 'seed', 'media'], description: 'Input control & validation type.' },
      { name: 'required', type: 'boolean', defaultVal: 'false', description: 'Whether parameter is mandatory.' },
      { name: 'default', type: 'any', description: 'Default value when omitted.' },
      { name: 'constraints', type: 'object', description: 'Validation bounds: min, max, step, maxLength, values[], pattern.' },
      { name: 'media', type: 'object', description: 'Required when type="media": { accepts: ["Image"|"Video"|"Audio"], cardinality: { min, max } }.' },
      { name: 'targets', type: 'array[object]', required: true, description: 'Where the value is written: [{ ref: "nodeId.inputKey" }] or jsonPath.' },
      { name: 'ui', type: 'object', description: 'Optional UI hints: { group, order, multiline, unit }.' },
    ],
  },
  {
    name: 'outputs',
    type: 'array[object]',
    required: true,
    constraints: 'minItems: 1',
    description: 'Defines which ComfyUI node outputs are harvested as Clips.',
    children: [
      { name: 'name', type: 'string', required: true, description: 'Logical output name (e.g. "video", "image").' },
      { name: 'mediaType', type: 'enum', required: true, enumValues: ['Video', 'Audio', 'Image'], description: 'Expected output media type.' },
      { name: 'node', type: 'object', description: 'Node selector: { id?, classType?, title? }.' },
      { name: 'historyKeys', type: 'array[string]', defaultVal: '["videos","images","gifs","audio"]', description: 'ComfyUI /history keys to inspect.' },
      { name: 'extensions', type: 'array[string]', defaultVal: '[".mp4",".webm",".mov"]', description: 'Allowed output file extensions.' },
      { name: 'type', type: 'enum', defaultVal: '"output"', enumValues: ['output', 'temp'], description: 'ComfyUI output folder type.' },
      { name: 'pick', type: 'enum', defaultVal: '"last"', enumValues: ['first', 'last', 'all'], description: 'Which file(s) to harvest if node emits multiple.' },
      { name: 'primary', type: 'boolean', defaultVal: 'true', description: 'Marks primary output clip.' },
    ],
  },
];

export const STARTER_DESCRIPTORS: StarterPreset[] = [
  {
    id: 'minimal-t2v',
    label: 'Minimal T2V',
    description: 'Text-to-video with prompt, seed, steps, and video output',
    descriptor: {
      schemaVersion: 1,
      key: 'custom-t2v',
      kind: 't2v',
      displayName: 'Custom T2V Workflow',
      mediaRefFormat: 'name',
      defaultsSource: 'workflow',
      bindings: [
        {
          name: 'prompt',
          label: 'Prompt',
          type: 'text',
          required: true,
          constraints: { maxLength: 2000 },
          targets: [{ ref: '1.text' }],
          ui: { group: 'Prompt', order: 1, multiline: true },
        },
        {
          name: 'seed',
          label: 'Seed',
          type: 'seed',
          required: true,
          targets: [{ ref: '3.seed' }],
          ui: { group: 'Sampler', order: 2 },
        },
        {
          name: 'steps',
          label: 'Steps',
          type: 'int',
          default: 8,
          constraints: { min: 1, max: 100 },
          targets: [{ ref: '3.steps' }],
          ui: { group: 'Sampler', order: 3 },
        },
      ],
      outputs: [
        {
          name: 'video',
          mediaType: 'Video',
          node: { id: '5' },
          extensions: ['.mp4', '.webm'],
          type: 'output',
          pick: 'last',
          primary: true,
        },
      ],
    },
  },
  {
    id: 'i2v-start-end',
    label: 'I2V with Start/End Image',
    description: 'Image-to-video with required start image, optional end image, prompt, and seed',
    descriptor: {
      schemaVersion: 1,
      key: 'custom-i2v',
      kind: 'i2v',
      displayName: 'Custom I2V Workflow',
      mediaRefFormat: 'name',
      defaultsSource: 'workflow',
      bindings: [
        {
          name: 'prompt',
          label: 'Prompt',
          type: 'text',
          required: true,
          constraints: { maxLength: 2000 },
          targets: [{ ref: '1.text' }],
          ui: { group: 'Prompt', order: 1, multiline: true },
        },
        {
          name: 'start_image',
          label: 'Start Image',
          type: 'media',
          required: true,
          media: { accepts: ['Image'], cardinality: { min: 1, max: 1 } },
          targets: [{ ref: '4.image' }],
          ui: { group: 'Frames', order: 2 },
        },
        {
          name: 'end_image',
          label: 'End Image',
          type: 'media',
          required: false,
          media: { accepts: ['Image'], cardinality: { min: 0, max: 1 } },
          targets: [{ ref: '6.image' }],
          ui: { group: 'Frames', order: 3 },
        },
        {
          name: 'seed',
          label: 'Seed',
          type: 'seed',
          required: true,
          targets: [{ ref: '3.seed' }],
          ui: { group: 'Sampler', order: 4 },
        },
      ],
      outputs: [
        {
          name: 'video',
          mediaType: 'Video',
          node: { id: '5' },
          extensions: ['.mp4', '.webm'],
          type: 'output',
          pick: 'last',
          primary: true,
        },
      ],
    },
  },
  {
    id: 'image-t2i',
    label: 'Image T2I',
    description: 'Text-to-image with prompt, seed, steps, and PNG/WEBP output',
    descriptor: {
      schemaVersion: 1,
      key: 'custom-t2i',
      kind: 'other',
      displayName: 'Custom T2I Workflow',
      mediaRefFormat: 'name',
      defaultsSource: 'workflow',
      bindings: [
        {
          name: 'prompt',
          label: 'Prompt',
          type: 'text',
          required: true,
          constraints: { maxLength: 2000 },
          targets: [{ ref: '1.text' }],
          ui: { group: 'Prompt', order: 1, multiline: true },
        },
        {
          name: 'seed',
          label: 'Seed',
          type: 'seed',
          required: true,
          targets: [{ ref: '3.seed' }],
          ui: { group: 'Sampler', order: 2 },
        },
        {
          name: 'steps',
          label: 'Steps',
          type: 'int',
          default: 20,
          constraints: { min: 1, max: 150 },
          targets: [{ ref: '3.steps' }],
          ui: { group: 'Sampler', order: 3 },
        },
      ],
      outputs: [
        {
          name: 'image',
          mediaType: 'Image',
          node: { id: '5' },
          extensions: ['.png', '.jpg', '.webp'],
          type: 'output',
          pick: 'last',
          primary: true,
        },
      ],
    },
  },
];

function formatValuePreview(val: unknown): string {
  if (Array.isArray(val)) return `link → #${val[0]}`;
  if (typeof val === 'string') {
    const trimmed = val.replace(/\s+/g, ' ').trim();
    return trimmed.length > 36 ? `"${trimmed.slice(0, 36)}…"` : `"${trimmed}"`;
  }
  if (val === null || val === undefined) return 'null';
  return String(val);
}

export function parseWorkflowApiJson(raw: string): WorkflowParseResult {
  const trimmed = raw.trim();
  if (!trimmed) {
    return { status: 'empty', nodes: [], allBindableRefs: [] };
  }

  let parsed: unknown;
  try {
    parsed = JSON.parse(trimmed);
  } catch (e) {
    return {
      status: 'invalid_json',
      error: e instanceof Error ? e.message : 'Invalid JSON syntax',
      nodes: [],
      allBindableRefs: [],
    };
  }

  if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
    return {
      status: 'invalid_api_format',
      error: 'Workflow must be a JSON object keyed by node ID.',
      nodes: [],
      allBindableRefs: [],
    };
  }

  const obj = parsed as Record<string, unknown>;
  if ('nodes' in obj || 'links' in obj) {
    return {
      status: 'ui_format',
      error: 'ComfyUI UI workflow format detected ("nodes" / "links"). Export via Settings → Enable Dev Mode → Save (API Format).',
      nodes: [],
      allBindableRefs: [],
    };
  }

  const entries = Object.entries(obj);
  if (entries.length === 0) {
    return {
      status: 'invalid_api_format',
      error: 'Workflow JSON object has no nodes.',
      nodes: [],
      allBindableRefs: [],
    };
  }

  const nodes: WorkflowNodeInfo[] = [];
  const allBindableRefs: BindableRefOption[] = [];

  for (const [id, nodeVal] of entries) {
    if (!nodeVal || typeof nodeVal !== 'object' || Array.isArray(nodeVal)) {
      return {
        status: 'invalid_api_format',
        error: `Node "${id}" is not a valid node object.`,
        nodes: [],
        allBindableRefs: [],
      };
    }

    const nodeObj = nodeVal as Record<string, unknown>;
    const classType = typeof nodeObj['class_type'] === 'string' ? nodeObj['class_type'] : '';
    const inputsObj = nodeObj['inputs'];
    if (!classType || !inputsObj || typeof inputsObj !== 'object' || Array.isArray(inputsObj)) {
      return {
        status: 'invalid_api_format',
        error: `Node "${id}" must have "class_type" and "inputs".`,
        nodes: [],
        allBindableRefs: [],
      };
    }

    const meta = nodeObj['_meta'];
    const title =
      meta && typeof meta === 'object' && !Array.isArray(meta) && typeof (meta as Record<string, unknown>)['title'] === 'string'
        ? ((meta as Record<string, unknown>)['title'] as string)
        : undefined;

    const inputs: WorkflowInputInfo[] = Object.entries(inputsObj as Record<string, unknown>).map(([key, val]) => {
      const isLink = Array.isArray(val);
      const ref = `${id}.${key}`;
      if (!isLink) {
        allBindableRefs.push({
          ref,
          label: `${ref} (${title ?? classType})`,
          classType,
          inputKey: key,
        });
      }
      return {
        key,
        ref,
        isLink,
        valuePreview: formatValuePreview(val),
      };
    });

    nodes.push({ id, classType, title, inputs });
  }

  nodes.sort((a, b) => {
    const na = Number(a.id);
    const nb = Number(b.id);
    if (!Number.isNaN(na) && !Number.isNaN(nb)) return na - nb;
    return a.id.localeCompare(b.id);
  });

  return { status: 'valid', nodes, allBindableRefs };
}

export function generateDraftDescriptor(nodes: WorkflowNodeInfo[]): ParsedDescriptorModel {
  const bindings: EditableBinding[] = [];
  const outputs: EditableOutput[] = [];
  const usedNames = new Set<string>();
  let order = 1;

  const uniqueName = (base: string): string => {
    if (!usedNames.has(base)) {
      usedNames.add(base);
      return base;
    }
    let idx = 2;
    while (usedNames.has(`${base}_${idx}`)) idx++;
    const name = `${base}_${idx}`;
    usedNames.add(name);
    return name;
  };

  let hasImageInput = false;
  let hasVideoOutput = false;

  for (const node of nodes) {
    const ct = node.classType;
    const titleLower = (node.title ?? '').toLowerCase();
    const scalarKeys = new Set(node.inputs.filter(i => !i.isLink).map(i => i.key));

    // Prompt / text encoders
    if (/CLIPTextEncode|TextEncode|Prompt/i.test(ct) && !titleLower.includes('negative')) {
      const textKey = scalarKeys.has('text') ? 'text' : scalarKeys.has('prompt') ? 'prompt' : null;
      if (textKey) {
        bindings.push({
          name: uniqueName('prompt'),
          label: node.title ?? 'Prompt',
          type: 'text',
          required: bindings.length === 0,
          constraints: { maxLength: 2000 },
          targets: [{ ref: `${node.id}.${textKey}` }],
          ui: { group: 'Prompt', order: order++, multiline: true },
        });
      }
    }

    // Media loaders
    if (/LoadImage/i.test(ct) && scalarKeys.has('image')) {
      hasImageInput = true;
      const isFirst = !usedNames.has('start_image');
      bindings.push({
        name: uniqueName(isFirst ? 'start_image' : 'end_image'),
        label: node.title ?? (isFirst ? 'Start Image' : 'End Image'),
        type: 'media',
        required: isFirst,
        media: { accepts: ['Image'], cardinality: { min: isFirst ? 1 : 0, max: 1 } },
        targets: [{ ref: `${node.id}.image` }],
        ui: { group: 'Media', order: order++ },
      });
    } else if (/LoadVideo/i.test(ct)) {
      const vKey = scalarKeys.has('video') ? 'video' : scalarKeys.has('file') ? 'file' : null;
      if (vKey) {
        bindings.push({
          name: uniqueName('input_video'),
          label: node.title ?? 'Input Video',
          type: 'media',
          required: true,
          media: { accepts: ['Video'], cardinality: { min: 1, max: 1 } },
          targets: [{ ref: `${node.id}.${vKey}` }],
          ui: { group: 'Media', order: order++ },
        });
      }
    }

    // Samplers
    if (/KSampler|Sampler/i.test(ct)) {
      const seedKey = scalarKeys.has('seed') ? 'seed' : scalarKeys.has('noise_seed') ? 'noise_seed' : null;
      if (seedKey) {
        bindings.push({
          name: uniqueName('seed'),
          label: 'Seed',
          type: 'seed',
          required: true,
          targets: [{ ref: `${node.id}.${seedKey}` }],
          ui: { group: 'Sampler', order: order++ },
        });
      }
      if (scalarKeys.has('steps')) {
        bindings.push({
          name: uniqueName('steps'),
          label: 'Steps',
          type: 'int',
          default: 20,
          constraints: { min: 1, max: 150 },
          targets: [{ ref: `${node.id}.steps` }],
          ui: { group: 'Sampler', order: order++ },
        });
      }
      if (scalarKeys.has('cfg')) {
        bindings.push({
          name: uniqueName('cfg'),
          label: 'CFG Scale',
          type: 'float',
          default: 7,
          constraints: { min: 1, max: 30, step: 0.5 },
          targets: [{ ref: `${node.id}.cfg` }],
          ui: { group: 'Sampler', order: order++ },
        });
      }
    }

    // Outputs
    if (/VHS_VideoCombine|SaveVideo/i.test(ct)) {
      hasVideoOutput = true;
      outputs.push({
        name: uniqueName('video'),
        mediaType: 'Video',
        node: { id: node.id },
        extensions: ['.mp4', '.webm'],
        type: 'output',
        pick: 'last',
        primary: outputs.length === 0,
      });
    } else if (/SaveImage|SaveAnimatedWEBP/i.test(ct)) {
      outputs.push({
        name: uniqueName('image'),
        mediaType: 'Image',
        node: { id: node.id },
        extensions: ['.png', '.jpg', '.webp'],
        type: 'output',
        pick: 'last',
        primary: outputs.length === 0,
      });
    }
  }

  // Fallback binding if none matched
  if (bindings.length === 0) {
    const firstScalar = nodes.flatMap(n => n.inputs.filter(i => !i.isLink))[0];
    bindings.push({
      name: 'param_1',
      label: 'Parameter 1',
      type: 'string',
      required: true,
      targets: firstScalar ? [{ ref: firstScalar.ref }] : [],
      ui: { group: 'General', order: 1 },
    });
  }

  // Fallback output if none matched
  if (outputs.length === 0) {
    const lastNode = nodes[nodes.length - 1];
    outputs.push({
      name: 'output',
      mediaType: 'Video',
      node: lastNode ? { id: lastNode.id } : { classType: 'SaveImage' },
      type: 'output',
      pick: 'last',
      primary: true,
    });
  }

  const kind: ParsedDescriptorModel['kind'] = hasVideoOutput
    ? hasImageInput
      ? 'i2v'
      : 't2v'
    : hasImageInput
      ? 'i2v'
      : 'other';

  return {
    schemaVersion: 1,
    key: `draft-${kind}`,
    kind,
    displayName: `Draft ${kind.toUpperCase()} Template`,
    mediaRefFormat: 'name',
    defaultsSource: 'workflow',
    bindings,
    outputs,
  };
}

export function classifyValidationRule(message: string): { badge: string; text: string } {
  const match = message.match(/^(V\d+)(?:\s*\([^)]+\))?:\s*(.*)$/);
  if (!match) return { badge: 'Error', text: message };
  const code = match[1];
  const labels: Record<string, string> = {
    V1: 'V1 Workflow',
    V2: 'V2 Schema',
    V3: 'V3 Names',
    V4: 'V4 Targets',
    V5: 'V5 Media',
    V6: 'V6 Computed',
    V7: 'V7 Outputs',
    V8: 'V8 Constants',
    V9: 'V9 Size',
  };
  return { badge: labels[code] ?? code, text: match[2] || message };
}

export function extractBindingNamesFromJson(descriptorJson: string): string[] {
  try {
    const parsed = JSON.parse(descriptorJson) as { bindings?: { name?: string }[] };
    if (!Array.isArray(parsed?.bindings)) return [];
    return parsed.bindings.map(b => b.name).filter((n): n is string => typeof n === 'string' && n.length > 0);
  } catch {
    return [];
  }
}

export function createBindingForWorkflowInput(node: WorkflowNodeInfo, input: WorkflowInputInfo): EditableBinding {
  const key = input.key;
  const ct = node.classType;
  const safeName = key.toLowerCase().replace(/[^a-z0-9_]/g, '_').replace(/^[^a-z]+/, '') || 'param';

  if (/LoadImage/i.test(ct) || key === 'image') {
    return {
      name: safeName === 'image' ? 'start_image' : safeName,
      label: node.title ? `${node.title}` : 'Image',
      type: 'media',
      required: true,
      media: { accepts: ['Image'], cardinality: { min: 1, max: 1 } },
      targets: [{ ref: input.ref }],
    };
  }
  if (/LoadVideo/i.test(ct) || key === 'video') {
    return {
      name: 'input_video',
      label: 'Input Video',
      type: 'media',
      required: true,
      media: { accepts: ['Video'], cardinality: { min: 1, max: 1 } },
      targets: [{ ref: input.ref }],
    };
  }
  if (key === 'seed' || key === 'noise_seed') {
    return { name: 'seed', label: 'Seed', type: 'seed', required: true, targets: [{ ref: input.ref }] };
  }
  if (key === 'text' || key === 'prompt') {
    return {
      name: 'prompt',
      label: node.title ?? 'Prompt',
      type: 'text',
      required: true,
      constraints: { maxLength: 2000 },
      targets: [{ ref: input.ref }],
      ui: { multiline: true },
    };
  }
  if (input.valuePreview === 'true' || input.valuePreview === 'false') {
    return { name: safeName, label: key, type: 'bool', default: input.valuePreview === 'true', targets: [{ ref: input.ref }] };
  }
  const num = Number(input.valuePreview);
  if (!Number.isNaN(num) && input.valuePreview !== 'null' && !input.valuePreview.startsWith('"')) {
    const isInt = Number.isInteger(num);
    return {
      name: safeName,
      label: key,
      type: isInt ? 'int' : 'float',
      default: num,
      targets: [{ ref: input.ref }],
    };
  }
  return { name: safeName, label: key, type: 'string', targets: [{ ref: input.ref }] };
}

export function highlightJsonHtml(json: string): string {
  const escaped = json
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;');
  return escaped.replace(
    /("(\\u[a-zA-Z0-9]{4}|\\[^u]|[^\\"])*"(\s*:)?|\b(true|false|null)\b|-?\d+(?:\.\d*)?(?:[eE][+\-]?\d+)?)/g,
    match => {
      if (match.startsWith('"')) {
        if (match.endsWith(':')) {
          return `<span class="jk">${match}</span>`;
        }
        return `<span class="js">${match}</span>`;
      }
      if (match === 'true' || match === 'false') {
        return `<span class="jb">${match}</span>`;
      }
      if (match === 'null') {
        return `<span class="jnull">${match}</span>`;
      }
      return `<span class="jn">${match}</span>`;
    }
  );
}
