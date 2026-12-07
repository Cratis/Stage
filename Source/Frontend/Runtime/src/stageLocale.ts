// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { useContext, useMemo } from 'react';
import { ArcContext, useLocale } from '@cratis/arc.react';
import { createLocale, type LanguageStore } from '@cratis/arc/localization';
import { createCatalogRegistry, type CatalogRegistration, type MessageCatalog } from '@cratis/arc/localization/catalog';
import type { StringsDictionary, StringsResolver } from '@cratis/scene.engine';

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
    /** The platform language packs the application installs: Arc's own messages and those of Cratis Components. */
    packLoaders?: { readonly arc?: CatalogRegistration; readonly components?: CatalogRegistration };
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

    /** Formats inline notifications with their named values once the root's catalogs are ready. */
    resolveString?: StringsResolver;
}

type Translate = (id: string) => string | undefined;

/**
 * The message ID of a `$strings` key - the one the renderer writes into the catalogs: a dotted key keeps its first
 * segment as the catalog namespace, a single-segment key belongs to the shared `common` catalog.
 */
export function stageMessageId(key: string): string {
    return key.includes('.') ? `app.${key}` : `app.common.${key}`;
}

// The text of the application's messages as their catalogs wrote it, by language. Arc formats a message and keeps the
// template to itself, so the runtime remembers what each catalog held as Arc loads it.
interface WrittenMessages {
    readonly default: string;
    readonly byLanguage: Map<string, MessageCatalog[]>;
}

const writtenMessages = new WeakMap<object, WrittenMessages>();

// The tag Arc knows a language by. A catalog is written under the tag its author chose, such as `iw`, and Arc looks
// it up under the canonical one, `he`.
const canonical = (tag: string): string | undefined => {
    try {
        return Intl.getCanonicalLocales(tag)[0];
    } catch {
        return undefined;
    }
};

const remember = (written: WrittenMessages, language: string, catalog: unknown) => {
    const key = canonical(language);
    if (key === undefined || typeof catalog !== 'object' || catalog === null) return;
    written.byLanguage.set(key, [...written.byLanguage.get(key) ?? [], catalog as MessageCatalog]);
};

const isMessages = (registration: object) => Object.values(registration).every(value => typeof value === 'string');

// Hands Arc the same registration, noting what it holds: the messages of a catalog given as data, which Arc reads as
// English, and what each loader loaded. A pack holds platform messages rather than the application's, and is not noted.
function remembering(registration: CatalogRegistration, written: WrittenMessages): CatalogRegistration {
    const loaders = Object.entries(registration);
    if (!loaders.some(([, loader]) => typeof loader === 'function')) {
        if (isMessages(registration)) remember(written, 'en', registration);
        return registration;
    }
    return Object.fromEntries(loaders.map(([language, load]) => [language, typeof load !== 'function' ? load : async () => {
        const loaded = await (load as () => unknown)();
        const module = loaded as { default?: unknown };
        remember(written, language, typeof module?.default === 'object' ? module.default : loaded);
        return loaded;
    }])) as CatalogRegistration;
}

// The languages Arc falls back through: the language and its parents, then the default's, then English.
function fallbackChain(language: string, fallback: string): string[] {
    const parents = (tag: string) => (canonical(tag) ?? '').split('-').map((_, index, subtags) => subtags.slice(0, subtags.length - index).join('-'));
    return [...new Set([...parents(language), ...parents(fallback), 'en'])];
}

function writtenMessage(written: WrittenMessages, language: string, id: string): string | undefined {
    for (const tag of fallbackChain(language, written.default)) {
        for (const catalog of [...written.byLanguage.get(tag) ?? []].reverse()) {
            const text = catalog[id];
            if (typeof text === 'string') return text;
        }
    }
    return undefined;
}

const isLoaders = (registration: CatalogRegistration | undefined): registration is CatalogRegistration =>
    registration !== undefined && Object.keys(registration).length > 0;

/**
 * Creates the Arc locale store of a rendered application from its language policy and the loaders Arc generated for
 * its catalogs. An application without strings has neither, and renders without a locale.
 */
export function createStageLocale(policy?: StageLocalizationPolicy, loaders?: StageCatalogLoaders): LanguageStore | undefined {
    if (!policy) return undefined;
    // Later registrations win: the application's own catalogs over its overrides of platform messages, over the
    // platform's packs - Arc's, and those of Cratis Components for the text its components draw themselves.
    const written: WrittenMessages = { default: policy.default, byLanguage: new Map() };
    const application = Object.values(loaders?.catalogLoaders ?? {}).filter(isLoaders).map(registration => remembering(registration, written));
    const catalog = [...[loaders?.packLoaders?.arc, loaders?.packLoaders?.components, loaders?.overrideLoaders].filter(isLoaders), ...application];
    const store = createLocale({
        supported: policy.languages,
        defaultLocale: policy.default,
        catalogRegistry: createCatalogRegistry({ default: policy.default, catalog }),
    });
    writtenMessages.set(store, written);
    return store;
}

/**
 * Creates an Arc locale store from dictionaries keyed by `$strings` key, which is what a live Stage serves for the
 * model it previews. The first locale is the one the preview starts in. Without locales there is no store.
 */
export function createStageDictionaryLocale(locales: readonly string[], load: (locale: string) => Promise<StringsDictionary>): LanguageStore | undefined {
    if (locales.length === 0) return undefined;
    const written: WrittenMessages = { default: locales[0], byLanguage: new Map() };
    const loaders = remembering(Object.fromEntries(locales.map(locale => [locale, async (): Promise<MessageCatalog> =>
        Object.fromEntries(Object.entries(await load(locale)).map(([key, value]) => [stageMessageId(key), value]))])), written);
    try {
        const store = createLocale({
            supported: locales,
            defaultLocale: locales[0],
            catalogRegistry: createCatalogRegistry({ default: locales[0], catalog: [loaders] }),
        });
        writtenMessages.set(store, written);
        return store;
    } catch (reason) {
        // A file named for something that is not a language tag leaves the preview unlocalized rather than unrendered.
        console.warn('The Stage strings could not be offered as languages.', reason);
        return undefined;
    }
}

// Static `$strings.<key>` references carry no arguments. If Arc cannot format one, the dictionary shows the message
// as its catalog wrote it, placeholders included. Inline notifications with named values use the translator directly.
function dictionaryOf(translate: Translate, written: (id: string) => string | undefined): StringsDictionary {
    const message = (key: string | symbol) => {
        if (typeof key !== 'string') return undefined;
        const id = stageMessageId(key);
        return translate(id) ?? written(id);
    };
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
    const store = useContext(ArcContext).localeStore;
    return useMemo(() => {
        if (!locale) return noStrings;
        const written = store && writtenMessages.get(store);
        const translate = locale.t;
        const resolveString: StringsResolver | undefined = translate && ((key, values) => translate(stageMessageId(key), values));
        return {
            locales: [...locale.supported],
            locale: locale.locale,
            setLocale: locale.setLocale,
            dictionary: translate ? dictionaryOf(translate, id => written && writtenMessage(written, locale.locale, id)) : {},
            ...(resolveString && { resolveString }),
        };
    }, [locale, store]);
}
