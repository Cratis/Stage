// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import type { EffectiveNavItem } from '@cratis/scene.engine';
import type { ComponentRegistry } from '@cratis/scene.react';

export interface StageCustomizationRegistrar {
    components(registry: ComponentRegistry): void;
    navigation(isVisible: (item: EffectiveNavItem) => boolean): void;
}

export type StageCustomize = (stage: StageCustomizationRegistrar) => void | Promise<void>;

export interface StageCustomizations {
    components: ComponentRegistry;
    isVisible?: (item: EffectiveNavItem) => boolean;
}

export async function loadStageCustomizations(modules: Record<string, () => Promise<unknown>>): Promise<StageCustomizations> {
    const entries = Object.entries(modules);
    const customizations: StageCustomizations = { components: {} };
    if (entries.length === 0) return customizations;
    if (entries.length > 1) {
        throw new Error(`Only one Stage customizations entry point is allowed: ${Object.keys(modules).join(', ')}`);
    }

    const module = await entries[0][1]();
    const customize = customizationExport(module);
    if (!customize) {
        throw new Error('Customizations/index.ts(x) must export a function named customize');
    }

    await customize({
        components(registry) { customizations.components = { ...customizations.components, ...registry }; },
        navigation(isVisible) { customizations.isVisible = isVisible; },
    });
    return customizations;
}

function customizationExport(module: unknown): StageCustomize | undefined {
    if (typeof module !== 'object' || module === null) return undefined;
    if ('customize' in module && typeof module.customize === 'function') return module.customize as StageCustomize;
    if ('default' in module && typeof module.default === 'function') return module.default as StageCustomize;
    return undefined;
}
