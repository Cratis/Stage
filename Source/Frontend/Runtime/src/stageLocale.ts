// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { useMemo } from 'react';
import { useLocale } from '@cratis/arc.react';
import { createLocale, type LanguageStore } from '@cratis/arc/localization';
import { createCatalogRegistry, type CatalogRegistration, type MessageCatalog } from '@cratis/arc/localization/catalog';
import type { StringsDictionary } from '@cratis/scene.engine';

/** The language policy a rendered application carries in its `localization.json`. */
export interface StageLocalizationPolicy {
    /** The language a message falls back to, and the one the application starts in. */
    default: string;

    /** Every language the application has catalogs for. */
    languages: readonly string[];
}

/** The loaders Arc's `localization()` Vite plugin generates in `generated/localization-loaders.ts`. */
export interface StageCatalogLoaders {
    catalogLoaders: Readonly<Record<string, CatalogRegistration>>;
    overrideLoaders?: CatalogRegistration;
    packLoaders?: { readonly arc?: CatalogRegistration };
}

/** What the runtime reads of the active locale: the languages on offer, the active one and its messages by `$strings` key. */
export interface StageStrings {
    /** Every language the Arc locale root supports; empty without one. */
    locales: string[];

    /** The active language, or an empty string when the application is not localized. */
    locale: string;

    /** Switches the active language through the Arc locale store. */
    setLocale: (locale: string) => void;

    /** The active language's messages by `$strings` key - empty until its catalogs have loaded. */
    dictionary: StringsDictionary;
}

type Translate = (id: string) => string | undefined;

/**
 * The message ID of a `$strings` key - the one the renderer writes into the catalogs: a dotted key keeps its first
 * segment as the catalog namespace, a single-segment key belongs to the shared `common` catalog.
 */
export function stageMessageId(key: string): string {
    return key.includes('.') ? `app.${key}` : `app.common.${key}`;
}

const isLoaders = (registration: CatalogRegistration | undefined): registration is CatalogRegistration =>
    registration !== undefined && Object.keys(registration).length > 0;

/**
 * Creates the Arc locale store of a rendered application from its language policy and the loaders Arc generated for
 * its catalogs. An application without strings has neither, and renders without a locale.
 */
export function createStageLocale(policy?: StageLocalizationPolicy, loaders?: StageCatalogLoaders): LanguageStore | undefined {
    if (!policy) return undefined;
    // Later registrations win: the application's own catalogs over its overrides of platform messages, over Arc's packs.
    const catalog = [loaders?.packLoaders?.arc, loaders?.overrideLoaders, ...Object.values(loaders?.catalogLoaders ?? {})].filter(isLoaders);
    return createLocale({
        supported: policy.languages,
        defaultLocale: policy.default,
        catalogRegistry: createCatalogRegistry({ default: policy.default, catalog }),
    });
}

/**
 * Creates an Arc locale store from dictionaries keyed by `$strings` key, which is what a live Stage serves for the
 * model it previews. The first locale is the one the preview starts in. Without locales there is no store.
 */
export function createStageDictionaryLocale(locales: readonly string[], load: (locale: string) => Promise<StringsDictionary>): LanguageStore | undefined {
    if (locales.length === 0) return undefined;
    const loaders = Object.fromEntries(locales.map(locale => [locale, async (): Promise<MessageCatalog> =>
        Object.fromEntries(Object.entries(await load(locale)).map(([key, value]) => [stageMessageId(key), value]))]));
    try {
        return createLocale({
            supported: locales,
            defaultLocale: locales[0],
            catalogRegistry: createCatalogRegistry({ default: locales[0], catalog: [loaders] }),
        });
    } catch (reason) {
        // A file named for something that is not a language tag leaves the preview unlocalized rather than unrendered.
        console.warn('The Stage strings could not be offered as languages.', reason);
        return undefined;
    }
}

// The engine resolves a `$strings.<key>` reference by looking the key up in a dictionary. Arc owns the catalogs and
// formats a message on request, so the dictionary is a view over its translator rather than a copy of the catalogs.
function dictionaryOf(translate: Translate): StringsDictionary {
    const message = (key: string | symbol) => typeof key === 'string' ? translate(stageMessageId(key)) : undefined;
    return new Proxy<StringsDictionary>({}, {
        get: (_, key) => message(key),
        has: (_, key) => message(key) !== undefined,
        getOwnPropertyDescriptor: (_, key) => {
            const value = message(key);
            return value === undefined ? undefined : { value, enumerable: true, configurable: true, writable: false };
        },
    });
}

const noStrings: StageStrings = { locales: [], locale: '', setLocale: () => undefined, dictionary: {} };

/** Reads the active locale of the Arc root the application is mounted in. */
export function useStageStrings(): StageStrings {
    const locale = useLocale();
    return useMemo(() => locale
        ? {
            locales: [...locale.supported],
            locale: locale.locale,
            setLocale: locale.setLocale,
            dictionary: locale.t ? dictionaryOf(locale.t) : {},
        }
        : noStrings, [locale]);
}
