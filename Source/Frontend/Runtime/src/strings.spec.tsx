// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { Arc } from '@cratis/arc.react';
import { fireEvent, render, screen } from './testing/render';
import { ExternalComponent, HorizontalAlignment, VerticalAlignment, Visibility } from '@cratis/scene.model';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { PrimeReactProvider } from '@primereact/core/config';
import { stageTheme } from './stageTheme';
import { App, StageSceneApplication } from './App';
import { createStageDictionaryLocale, createStageLocale } from './stageLocale';
import { StageLocalizedComponents } from './StageLocalizedComponents';

function title(text: string): ExternalComponent {
    return {
        id: 'invoices-title',
        name: 'invoices-title',
        componentName: 'core:title',
        properties: { text },
        slots: {},
        visibility: Visibility.Visible,
        isEnabled: true,
        opacity: 1,
        size: {},
        zIndex: 0,
        minimumSize: {},
        maximumSize: {},
        margin: { left: 0, top: 0, right: 0, bottom: 0 },
        horizontalAlignment: HorizontalAlignment.Stretch,
        verticalAlignment: VerticalAlignment.Stretch,
        borderThickness: { left: 0, top: 0, right: 0, bottom: 0 },
        padding: { left: 0, top: 0, right: 0, bottom: 0 },
        tabIndex: 0,
    } as ExternalComponent;
}

function sceneWith(text: string): StageSceneApplication {
    return {
        layouts: [],
        screenTemplates: [],
        screens: [{
            name: 'Invoices',
            layout: 'AppShell',
            forms: [],
            contributions: [],
            slotContent: { content: [title(text)] },
        }],
    };
}

const dictionaries: Record<string, Record<string, string>> = {
    en: { 'invoice.listTitle': 'Invoices', 'invoice.note': "It''s '{'draft'}' today", untitled: 'Untitled' },
    nb: { 'invoice.listTitle': 'Fakturaer' },
};

function show(text: string, locale: ReturnType<typeof createStageDictionaryLocale>, localizedComponents = false) {
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url === 'stage/scene') return { ok: true, json: async () => sceneWith(text) };
        if (url === 'stage/routes') return { ok: true, json: async () => ({ commands: {} }) };
        return { ok: false, json: async () => ({}) };
    }));
    const app = localizedComponents ? <StageLocalizedComponents><App /></StageLocalizedComponents> : <App />;
    render(<PrimeReactProvider theme={stageTheme}><Arc locale={locale}>{app}</Arc></PrimeReactProvider>);
}

describe('resolving a $strings. reference at runtime', () => {
    let load: ReturnType<typeof vi.fn<(locale: string) => Promise<Record<string, string>>>>;

    beforeEach(() => { load = vi.fn(async (locale: string) => dictionaries[locale] ?? {}); });
    afterEach(() => vi.unstubAllGlobals());

    it.each([
        { locales: ['nb', 'en'], title: 'Fakturaer' },
        { locales: ['en', 'nb'], title: 'Invoices' },
    ])('starts live preview in the first offered language ($locales)', async ({ locales, title }) => {
        show('$strings.invoice.listTitle', createStageDictionaryLocale(locales, load));

        expect(await screen.findByRole('heading', { name: title })).toBeDefined();
    });

    it('prefers a requested regional language or its parent, then the live default before English', async () => {
        const labels: Record<string, Record<string, string>> = {
            nb: { 'invoice.listTitle': 'Fakturaer' },
            fr: { 'invoice.note': 'Brouillon' },
            en: { 'invoice.listTitle': 'Invoices', 'invoice.note': 'Draft' },
        };
        const locale = createStageDictionaryLocale(['nb', 'en', 'fr'], async tag => labels[tag] ?? {});

        expect(await locale?.setLanguage('fr-CA')).toBe(true);
        expect(locale?.getSnapshot().t?.('app.invoice.note')).toBe('Brouillon');
        expect(locale?.getSnapshot().t?.('app.invoice.listTitle')).toBe('Fakturaer');
    });

    it('shows the text of the Arc locale root, not the literal token', async () => {
        show('$strings.invoice.listTitle', createStageDictionaryLocale(['en'], load));

        expect(await screen.findByRole('heading', { name: 'Invoices' })).toBeDefined();
        expect(screen.queryByText('$strings.invoice.listTitle')).toBeNull();
    });

    it('shows quoted braces and apostrophes as the text they stand for', async () => {
        show('$strings.invoice.note', createStageDictionaryLocale(['en'], load));

        expect(await screen.findByRole('heading', { name: "It's {draft} today" })).toBeDefined();
    });

    it('reads a key without a namespace from the shared messages', async () => {
        show('$strings.untitled', createStageDictionaryLocale(['en'], load));

        expect(await screen.findByRole('heading', { name: 'Untitled' })).toBeDefined();
    });

    it('shows a message that needs arguments as its catalog wrote it', async () => {
        dictionaries.en['invoice.greeting'] = 'Hello {name}';
        show('$strings.invoice.greeting', createStageDictionaryLocale(['en'], load));

        expect(await screen.findByRole('heading', { name: 'Hello {name}' })).toBeDefined();
    });

    it('shows a message that needs arguments from the fallback language when the active one lacks it', async () => {
        const loaders = {
            catalogLoaders: {
                invoice: { en: async () => ({ default: { 'app.invoice.greeting': 'Hello {name}' } }), 'nb-NO': async () => ({ 'app.invoice.listTitle': 'Fakturaer' }) },
            },
        };
        show('$strings.invoice.greeting', createStageLocale({ default: 'nb-NO', languages: ['en', 'nb-NO'] }, loaders));

        expect(await screen.findByRole('heading', { name: 'Hello {name}' })).toBeDefined();
    });

    it('shows a message that needs arguments from a catalog written under a deprecated tag of the active language', async () => {
        const loaders = {
            catalogLoaders: {
                invoice: { en: async () => ({ 'app.invoice.listTitle': 'Invoices' }), iw: async () => ({ 'app.invoice.greeting': 'Shalom {name}' }) },
            },
        };
        show('$strings.invoice.greeting', createStageLocale({ default: 'he', languages: ['en', 'he'] }, loaders));

        expect(await screen.findByRole('heading', { name: 'Shalom {name}' })).toBeDefined();
    });

    it('shows a message that needs arguments from an English catalog given as data', async () => {
        const loaders = {
            catalogLoaders: {
                invoice: { 'nb-NO': async () => ({ 'app.invoice.listTitle': 'Fakturaer' }) },
                greetings: { 'app.invoice.greeting': 'Hello {name}' },
            },
        };
        show('$strings.invoice.greeting', createStageLocale({ default: 'nb-NO', languages: ['en', 'nb-NO'] }, loaders));

        expect(await screen.findByRole('heading', { name: 'Hello {name}' })).toBeDefined();
    });

    it('leaves a key no catalog has as written', async () => {
        show('$strings.invoice.missing', createStageDictionaryLocale(['en'], load));

        expect(await screen.findByRole('heading', { name: '$strings.invoice.missing' })).toBeDefined();
    });

    it('switches the language of the locale store from the locale switcher', async () => {
        const locale = createStageDictionaryLocale(['en', 'nb'], load);
        show('$strings.invoice.listTitle', locale);
        await screen.findByRole('heading', { name: 'Invoices' });

        fireEvent.change(screen.getByRole('combobox', { name: 'Select language' }), { target: { value: 'nb' } });

        expect(await screen.findByRole('heading', { name: 'Fakturaer' })).toBeDefined();
        expect(locale?.getSnapshot().locale).toBe('nb');
        expect(document.documentElement.lang).toBe('nb');
    });

    it('shows the text of Cratis Components in the active language, from the pack the application installs', async () => {
        const loaders = {
            catalogLoaders: {
                invoice: { en: async () => ({ 'app.invoice.listTitle': 'Invoices' }), nb: async () => ({ 'app.invoice.listTitle': 'Fakturaer' }) },
            },
            packLoaders: { arc: {}, components: { nb: async () => ({ 'components.languageSelector.label': 'Velg språk' }) } },
        };
        show('$strings.invoice.listTitle', createStageLocale({ default: 'en', languages: ['en', 'nb'] }, loaders), true);
        await screen.findByRole('heading', { name: 'Invoices' });

        fireEvent.change(screen.getByRole('combobox', { name: 'Select language' }), { target: { value: 'nb' } });

        expect(await screen.findByRole('combobox', { name: 'Velg språk' })).toBeDefined();
        expect(await screen.findByRole('heading', { name: 'Fakturaer' })).toBeDefined();
    });

    it('loads the catalogs Arc generated loaders for, under the language policy', async () => {
        const loaders = {
            catalogLoaders: {
                invoice: { en: async () => ({ 'app.invoice.listTitle': 'Invoices' }), 'nb-NO': async () => ({ 'app.invoice.listTitle': 'Fakturaer' }) },
            },
            overrideLoaders: {},
            packLoaders: { arc: {} },
        };
        show('$strings.invoice.listTitle', createStageLocale({ default: 'nb-NO', languages: ['en', 'nb-NO'] }, loaders));

        expect(await screen.findByRole('heading', { name: 'Fakturaer' })).toBeDefined();
    });

    it('renders an application without strings unlocalized', async () => {
        show('Invoices', createStageLocale(undefined, undefined));

        expect(await screen.findByRole('heading', { name: 'Invoices' })).toBeDefined();
        expect(screen.queryByRole('combobox')).toBeNull();
    });
});
