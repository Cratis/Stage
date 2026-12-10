// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import type { StringsDictionary } from '@cratis/scene.engine';
import type { StageDictionaryResolution } from './StageDictionaryResolution';

export function canonicalLanguageTag(tag: string): string | undefined {
    try {
        return Intl.getCanonicalLocales(tag)[0];
    } catch {
        return undefined;
    }
}

export function initialStageDictionaryLocale(locales: readonly string[], requested?: string | null): string | undefined {
    const tag = requested?.toLowerCase();
    return locales.find(locale => locale.toLowerCase() === tag) ?? locales[0];
}

export function stageCatalogLanguage(locale: string): string | undefined {
    const tag = canonicalLanguageTag(locale);
    return tag && new Intl.Locale(tag).baseName;
}

export function stageDictionaryFallbacks(language: string, defaultLocale: string): string[] {
    const chain = new Set<string>();
    let tag = stageCatalogLanguage(language);
    while (tag) {
        chain.add(tag);
        const separator = tag.lastIndexOf('-');
        tag = separator === -1 ? undefined : tag.slice(0, separator);
    }
    const fallback = stageCatalogLanguage(defaultLocale);
    if (fallback) chain.add(fallback);
    return [...chain];
}

export function resolveStageDictionaryKey(
    locales: readonly string[],
    catalogs: Readonly<Record<string, StringsDictionary>>,
    requestedLocale: string,
    key: string,
): StageDictionaryResolution {
    const language = initialStageDictionaryLocale(locales, requestedLocale);
    if (language === undefined) return { text: key };

    const candidates = [...locales].reverse().filter(locale => Object.hasOwn(catalogs[locale] ?? {}, key));
    for (const tag of stageDictionaryFallbacks(language, locales[0])) {
        // The runtime registry gives the last catalog spelling priority when tags canonicalize to the same culture.
        const locale = candidates.find(locale => stageCatalogLanguage(locale) === tag);
        if (locale !== undefined) return { text: catalogs[locale][key], locale };
    }
    return { text: key };
}
