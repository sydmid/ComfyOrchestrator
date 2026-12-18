import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import {
  MATERIAL_CATEGORIES,
  SHOT_ARCHETYPES,
  TaxonomyGroupKey,
  TaxonomyItemDto,
} from './models';
import { StudioApiService } from './studio-api.service';

export interface ArchetypeOption {
  value: string;
  shortLabel: string;
  label: string;
  badgeColor?: string | null;
  isActive: boolean;
}

export interface CategoryOption {
  value: string;
  label: string;
  badgeColor?: string | null;
  isActive: boolean;
}

@Injectable({ providedIn: 'root' })
export class TaxonomyStoreService {
  private readonly api = inject(StudioApiService);

  readonly items = signal<TaxonomyItemDto[]>([]);
  readonly loaded = signal(false);
  readonly loading = signal(false);
  private inflight: Promise<void> | null = null;

  readonly shotArchetypes = computed<ArchetypeOption[]>(() => {
    const fromDb = this.byGroup('shot-archetype');
    if (fromDb.length === 0) {
      return SHOT_ARCHETYPES.map(a => ({ ...a, badgeColor: null, isActive: true }));
    }
    return fromDb.map(t => ({
      value: t.code,
      shortLabel: t.shortLabel || t.code,
      label: t.displayNameEn,
      badgeColor: t.badgeColor,
      isActive: t.isActive,
    }));
  });

  readonly activeShotArchetypes = computed<ArchetypeOption[]>(() =>
    this.shotArchetypes().filter(x => x.isActive)
  );

  readonly materialCategories = computed<CategoryOption[]>(() => {
    const fromDb = this.byGroup('material-category');
    if (fromDb.length === 0) {
      return MATERIAL_CATEGORIES.map(c => ({ ...c, badgeColor: null, isActive: true }));
    }
    return fromDb.map(t => ({
      value: t.code,
      label: t.displayNameEn,
      badgeColor: t.badgeColor,
      isActive: t.isActive,
    }));
  });

  readonly activeMaterialCategories = computed<CategoryOption[]>(() =>
    this.materialCategories().filter(x => x.isActive)
  );

  readonly presetCategories = computed<CategoryOption[]>(() => {
    const fromDb = this.byGroup('preset-category');
    if (fromDb.length === 0) {
      return [
        { value: 'Framing', label: 'Framing & Lens', isActive: true },
        { value: 'CameraMove', label: 'Camera Movement', isActive: true },
        { value: 'LightingStock', label: 'Lighting & Film Stock', isActive: true },
        { value: 'Custom', label: 'Custom', isActive: true },
      ];
    }
    return fromDb.map(t => ({
      value: t.code,
      label: t.displayNameEn,
      badgeColor: t.badgeColor,
      isActive: t.isActive,
    }));
  });

  readonly activePresetCategories = computed<CategoryOption[]>(() =>
    this.presetCategories().filter(x => x.isActive)
  );

  readonly lookbookKinds = computed<CategoryOption[]>(() => {
    const fromDb = this.byGroup('lookbook-kind');
    if (fromDb.length === 0) {
      return [
        { value: 'Character', label: 'Character', isActive: true },
        { value: 'Location', label: 'Location', isActive: true },
        { value: 'Prop', label: 'Prop', isActive: true },
        { value: 'LightingRig', label: 'Lighting Rig', isActive: true },
      ];
    }
    return fromDb.map(t => ({
      value: t.code,
      label: t.displayNameEn,
      badgeColor: t.badgeColor,
      isActive: t.isActive,
    }));
  });

  readonly activeLookbookKinds = computed<CategoryOption[]>(() =>
    this.lookbookKinds().filter(x => x.isActive)
  );

  async loadAll(force = false): Promise<void> {
    if (this.loaded() && !force) return;
    if (this.inflight && !force) return this.inflight;

    this.loading.set(true);
    const req = firstValueFrom(this.api.getTaxonomies({ includeInactive: true }))
      .then(list => {
        this.items.set(list);
        this.loaded.set(true);
      })
      .catch(() => {
        // Fallback arrays remain active if backend is temporarily unreachable
      })
      .finally(() => {
        this.loading.set(false);
        this.inflight = null;
      });

    this.inflight = req;
    return req;
  }

  byGroup(groupKey: TaxonomyGroupKey | string): TaxonomyItemDto[] {
    return this.items()
      .filter(i => i.groupKey === groupKey)
      .sort((a, b) => a.sortOrder - b.sortOrder || a.displayNameEn.localeCompare(b.displayNameEn));
  }

  labelFor(groupKey: TaxonomyGroupKey | string, code: string | null | undefined): string {
    if (!code) return '';
    const match = this.items().find(
      i => i.groupKey === groupKey && i.code.toLowerCase() === code.toLowerCase()
    );
    return match?.displayNameEn ?? code;
  }

  shortLabelFor(groupKey: TaxonomyGroupKey | string, code: string | null | undefined): string {
    if (!code) return '';
    const match = this.items().find(
      i => i.groupKey === groupKey && i.code.toLowerCase() === code.toLowerCase()
    );
    return match?.shortLabel || match?.displayNameEn || code;
  }
}
