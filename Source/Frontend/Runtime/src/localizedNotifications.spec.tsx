// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { Arc } from '@cratis/arc.react';
import { ObservableQuerySubscription } from '@cratis/arc/queries';
import { registerQueryIdentity } from '@cratis/scene.components';
import { PrimeReactProvider } from '@primereact/core/config';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import { AllWorkItems } from './for_stageNavigation/given/AllWorkItems';
import en from './fixtures/localized-notifications/rendered/Shell/messages.en.json';
import nb from './fixtures/localized-notifications/rendered/locales/nb/workItem.json';
import policy from './fixtures/localized-notifications/rendered/localization.json';
import scene from './fixtures/localized-notifications/rendered/src/stage-scene.json';
import { createStageLocale } from './stageLocale';
import { stageTheme } from './stageTheme';
import { queryResult } from './testing/queries';
import { fireEvent, render, waitFor, within } from './testing/render';

const key = 'workItem.closed';
const messageId = 'app.workItem.closed';
const privateTitle = 'Private fixture title';
const items = [
    { workItemId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', title: 'Alpha', status: 1 },
    { workItemId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', title: 'Bravo', status: 1 },
    { workItemId: 'cccccccc-cccc-cccc-cccc-cccccccccccc', title: privateTitle, status: 1 },
];

function mockTransport(document = scene) {
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url === 'stage/scene') return { ok: true, json: async () => document };
        if (url === 'stage/routes') return { ok: true, json: async () => ({ commands: {}, queries: {} }) };
        if (url.includes('/api/all-work-items')) return { ok: true, json: async () => queryResult({ data: items }) };
        return { ok: false, status: 404, json: async () => ({}) };
    }));
}

type FixtureComponent = (typeof scene.screens)[number]['slotContent']['content'][number];
type FixtureNotification = FixtureComponent['behaviors'][number]['bindings'][number]['otherwise'][number];

// Failure and no-argument controls exercise shapes separate from the compiler-produced fixture.
function withNotification(change: (notification: FixtureNotification) => void) {
    const document = structuredClone(scene);
    const table = document.screens[0].slotContent.content.find(component => component.componentName === 'core:table')!;
    change(table.behaviors[0].bindings[0].otherwise[0]);
    return document;
}

function show(locale?: ReturnType<typeof createStageLocale>) {
    const { container } = render(<PrimeReactProvider theme={stageTheme}><Arc locale={locale}><App /></Arc></PrimeReactProvider>);
    const root = within(container);
    return {
        language: () => root.getByRole('combobox', { name: 'Select language' }),
        activity: async () => (await root.findByRole('status')).textContent,
        notify: async (title: string) => {
            const row = (await root.findByText(title)).closest('tr')!;
            fireEvent.click(row);
            fireEvent.click(row);
            fireEvent.doubleClick(row);
        },
    };
}

function renderedLocale() {
    return createStageLocale(policy, { catalogLoaders: { workItem: { en: async () => en, nb: async () => nb } } })!;
}

function registryLocale(defaultLocale: string, templates: Record<string, string>, id = messageId) {
    const loaders = Object.fromEntries(Object.entries(templates).map(([tag, template]) => [tag, async () => ({ [id]: template })]));
    return createStageLocale({ default: defaultLocale, languages: ['en', 'nb', 'nb-NO', 'fr', 'fr-CA'] }, { catalogLoaders: { messages: loaders } })!;
}

async function readyIn(store: NonNullable<ReturnType<typeof createStageLocale>>, language: string) {
    await waitFor(() => {
        const { locale, t } = store.getSnapshot();
        expect(locale).toBe(language);
        expect(t).toBeDefined();
    });
}

describe('inline localized notifications', () => {
    beforeEach(() => {
        registerQueryIdentity('AllWorkItems', 'Workspaces.Tracking.WorkItemList.AllWorkItems', AllWorkItems);
        vi.spyOn(AllWorkItems.prototype, 'subscribe').mockImplementation(function (this: AllWorkItems, callback) {
            void this.perform().then(callback);
            return new ObservableQuerySubscription({ connect: vi.fn(), disconnect: vi.fn(), lastPingLatency: 0, averageLatency: 0 });
        });
        globalThis.history.replaceState(null, '', '#/WorkItemList');
        mockTransport();
    });

    afterEach(() => {
        globalThis.history.replaceState(null, '', '#');
        vi.unstubAllGlobals();
        vi.restoreAllMocks();
    });

    it('formats the rendered notification using the selected row and each root’s current language', async () => {
        const first = renderedLocale();
        const second = renderedLocale();
        await Promise.all([readyIn(first, 'en'), readyIn(second, 'en')]);
        const app = show(first);
        const independent = show(second);
        await app.notify('Alpha');
        expect(await app.activity()).toBe('Info: Alpha is closed');

        fireEvent.change(app.language(), { target: { value: 'nb' } });
        await readyIn(first, 'nb');
        await app.notify('Bravo');
        await waitFor(async () => expect(await app.activity()).toBe('Info: Bravo er lukket'));

        await independent.notify('Bravo');
        expect(await independent.activity()).toBe('Info: Bravo is closed');
    });

    it.each<{ layer: string; templates: Record<string, string>; expected: string }>([
        { layer: 'the active tag before its parent', templates: { 'nb-NO': 'Region: {title}', nb: 'Parent: {title}', 'fr-CA': 'Default: {title}', en: 'English: {title}' }, expected: 'Region: Alpha' },
        { layer: 'the active parent before the default', templates: { nb: 'Parent: {title}', 'fr-CA': 'Default: {title}', en: 'English: {title}' }, expected: 'Parent: Alpha' },
        { layer: 'the default before its parent', templates: { 'fr-CA': 'Default: {title}', fr: 'Default parent: {title}', en: 'English: {title}' }, expected: 'Default: Alpha' },
        { layer: 'the default parent before English', templates: { fr: 'Default parent: {title}', en: 'English: {title}' }, expected: 'Default parent: Alpha' },
        { layer: 'English when nothing else defines it', templates: { en: 'English: {title}' }, expected: 'English: Alpha' },
        { layer: 'the parent when the active template cannot format', templates: { 'nb-NO': 'Unavailable: {missing}', nb: 'Parent: {title}', en: 'English: {title}' }, expected: 'Parent: Alpha' },
    ])('formats $layer with the bound value', async ({ templates, expected }) => {
        const store = registryLocale('fr-CA', templates);
        await store.setLanguage('nb-NO');
        await readyIn(store, 'nb-NO');
        const app = show(store);
        await app.notify('Alpha');
        expect(await app.activity()).toBe(`Info: ${expected}`);
    });

    it.each(['absent from every catalog', 'missing a required value'])('shows only a safe finding when a keyed notification is %s', async failure => {
        const missingValue = failure === 'missing a required value';
        if (missingValue) {
            mockTransport(withNotification(notification => notification.arguments.push({ name: 'missing', value: { path: 'item.missing' } })));
        }
        const template = 'Private template {title} {missing}';
        const store = registryLocale('en', missingValue ? { en: template } : {});
        await readyIn(store, 'en');
        const app = show(store);
        await app.notify(privateTitle);

        const finding = await app.activity();
        expect(finding?.split(key)).toHaveLength(2);
        expect(finding).not.toMatch(/^Info:/);
        expect(finding).not.toContain('$strings.');
        expect(finding).not.toContain(privateTitle);
        expect(finding).not.toContain('Private template');
        expect(finding).not.toContain('{missing}');
    });

    it('can localize a notification with no arguments using a shared key', async () => {
        mockTransport(withNotification(notification => {
            notification.message.stringsKey = 'closed';
            notification.arguments = [];
        }));
        const store = registryLocale('en', { en: 'Closed' }, 'app.common.closed');
        await readyIn(store, 'en');
        const app = show(store);
        await app.notify('Alpha');
        expect(await app.activity()).toBe('Info: Closed');
    });

    it('keeps the bare key without a catalog root', async () => {
        const app = show();
        await app.notify('Alpha');
        expect(await app.activity()).toBe(`Info: ${key}`);
    });
});
