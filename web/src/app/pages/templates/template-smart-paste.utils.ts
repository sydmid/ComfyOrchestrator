export interface ParsedAiTemplateResponse {
  workflowJson?: string;
  descriptorJson?: string;
  notes?: string;
  warnings: string[];
  detected: { workflow: boolean; descriptor: boolean; notes: boolean };
}

interface FencedBlock {
  lang: string;
  content: string;
  heading: string;
}

function isPlainObject(val: unknown): val is Record<string, unknown> {
  return !!val && typeof val === 'object' && !Array.isArray(val);
}

function isDescriptorObject(obj: Record<string, unknown>): boolean {
  if ('schemaVersion' in obj) return true;
  if (Array.isArray(obj['bindings']) && Array.isArray(obj['outputs'])) return true;
  if (typeof obj['key'] === 'string' && typeof obj['kind'] === 'string') return true;
  return false;
}

function isWorkflowApiObject(obj: Record<string, unknown>): boolean {
  const vals = Object.values(obj);
  if (vals.length === 0) return false;
  return vals.some(v => {
    if (!isPlainObject(v)) return false;
    return typeof v['class_type'] === 'string' && isPlainObject(v['inputs']);
  });
}

function isWorkflowUiObject(obj: Record<string, unknown>): boolean {
  return Array.isArray(obj['nodes']) && Array.isArray(obj['links']);
}

function extractFencedBlocks(rawText: string): FencedBlock[] {
  const lines = rawText.split(/\r?\n/);
  const blocks: FencedBlock[] = [];
  let inFence = false;
  let fenceLang = '';
  let buf: string[] = [];
  let lastHeading = '';
  let blockHeading = '';

  for (const line of lines) {
    const trimmed = line.trim();
    if (!inFence) {
      const openMatch = trimmed.match(/^```([a-zA-Z0-9_-]*)\s*$/);
      if (openMatch) {
        inFence = true;
        fenceLang = (openMatch[1] ?? '').toLowerCase();
        buf = [];
        blockHeading = lastHeading;
      } else if (trimmed.length > 0) {
        if (/^(?:#{1,6}\s+|\d+\.\s+|\*\*)/.test(trimmed)) {
          lastHeading = trimmed.toLowerCase();
        }
      }
    } else {
      if (/^```\s*$/.test(trimmed)) {
        blocks.push({ lang: fenceLang, content: buf.join('\n').trim(), heading: blockHeading });
        inFence = false;
        fenceLang = '';
        buf = [];
      } else {
        buf.push(line);
      }
    }
  }

  return blocks;
}

function cleanExtractedNote(raw: string): string {
  let s = raw.trim();
  s = s.replace(/^[-*•]\s+/, '').trim();
  if ((s.startsWith('`') && s.endsWith('`')) || (s.startsWith('"') && s.endsWith('"')) || (s.startsWith("'") && s.endsWith("'"))) {
    s = s.slice(1, -1).trim();
  }
  return s;
}

function extractVersionNotes(rawText: string): string | undefined {
  const lines = rawText.split(/\r?\n/);
  for (let i = 0; i < lines.length; i++) {
    const trimmed = lines[i].trim();
    if (!/version\s*notes/i.test(trimmed)) continue;
    // Must look like a heading or bold/numbered label, not prose mentioning Version Notes
    if (!/^(?:#{1,6}\s+|\d+\.\s+|\*\*)/.test(trimmed)) continue;

    // Check inline note on the same line after ':'
    const colonIdx = trimmed.indexOf(':');
    if (colonIdx >= 0) {
      const after = trimmed.slice(colonIdx + 1).replace(/^\*+/, '').trim();
      if (after.length > 0) {
        const cleaned = cleanExtractedNote(after);
        if (cleaned) return cleaned;
      }
    }

    // Scan subsequent lines until next heading / section / table
    for (let j = i + 1; j < lines.length; j++) {
      const next = lines[j].trim();
      if (!next) continue;
      if (/^```/.test(next)) continue;
      if (/^(?:#{1,6}\s+|\d+\.\s+\*\*|binding\s+check\s+table|\|)/i.test(next)) break;
      const cleaned = cleanExtractedNote(next);
      if (cleaned) return cleaned;
    }
  }
  return undefined;
}

export function parseExternalAiResponse(rawText: string): ParsedAiTemplateResponse {
  const warnings: string[] = [];
  const trimmed = rawText.trim();
  if (!trimmed) {
    return { warnings, detected: { workflow: false, descriptor: false, notes: false } };
  }

  const blocks = extractFencedBlocks(trimmed);
  let workflowCandidate: { json: string; score: number } | undefined;
  let descriptorCandidate: { json: string; score: number } | undefined;

  const classifyAndStore = (parsed: unknown, heading: string) => {
    if (!isPlainObject(parsed)) return;
    if (isDescriptorObject(parsed)) {
      const score = heading.includes('descriptor') ? 2 : 1;
      if (!descriptorCandidate || score > descriptorCandidate.score) {
        descriptorCandidate = { json: JSON.stringify(parsed, null, 2), score };
      }
      return;
    }
    if (isWorkflowApiObject(parsed) || isWorkflowUiObject(parsed)) {
      const score = heading.includes('workflow') ? 2 : 1;
      if (!workflowCandidate || score > workflowCandidate.score) {
        workflowCandidate = { json: JSON.stringify(parsed, null, 2), score };
      }
    }
  };

  for (const b of blocks) {
    if (!b.content) continue;
    const looksLikeJson = b.lang === 'json' || b.content.startsWith('{') || b.content.startsWith('[');
    if (!looksLikeJson) continue;

    try {
      const parsed: unknown = JSON.parse(b.content);
      classifyAndStore(parsed, b.heading);
    } catch (e) {
      const msg = e instanceof Error ? e.message : 'Invalid JSON';
      warnings.push(`Skipped malformed JSON block: ${msg}`);
    }
  }

  // Raw JSON fallback when no fenced blocks yielded a result
  if (!workflowCandidate && !descriptorCandidate && blocks.length === 0) {
    try {
      const parsed: unknown = JSON.parse(trimmed);
      classifyAndStore(parsed, '');
    } catch {
      /* not raw JSON */
    }
  }

  const notes = extractVersionNotes(trimmed);
  const workflowJson = workflowCandidate?.json;
  const descriptorJson = descriptorCandidate?.json;

  return {
    workflowJson,
    descriptorJson,
    notes,
    warnings,
    detected: {
      workflow: !!workflowJson,
      descriptor: !!descriptorJson,
      notes: !!notes,
    },
  };
}

export async function readClipboardTextSafe(): Promise<{ ok: boolean; text: string }> {
  if (typeof navigator === 'undefined' || !navigator.clipboard?.readText) {
    return { ok: false, text: '' };
  }
  try {
    const text = await navigator.clipboard.readText();
    return { ok: true, text };
  } catch {
    return { ok: false, text: '' };
  }
}
