// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { QueryFor, QueryResult } from '@cratis/arc/queries';
import { PrimeReactProvider } from '@primereact/core/config';
import { Arc } from '@cratis/arc.react';
import { createStageDictionaryLocale } from '@cratis/stage.runtime';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { App, type StageSceneApplication } from './App';
import { StageSourceProvider, staticStageSource } from './stageSource';
import { stageTheme } from './stageTheme';
import { element } from './testElements';
import { registerTestQueries } from './testing/queries';
import { act, fireEvent, render, screen, waitFor, within } from './testing/render';

const query = 'ProjectForScreenTitle';
const routes = { commands: {}, queries: { [query]: '/project-for-title' } };
const scene: StageSceneApplication = {
    layouts: [], screenTemplates: [],
    screens: [{
        name: 'Details', layout: 'AppShell', forms: [], contributions: [],
        slotContent: { content: [
            element('heading', 'core:title', { text: 'Project details' }),
            element('data', 'core:data', { query, typeName: 'Project', by: 'projectId', titleFrom: 'customer.name' }),
            element('section', 'core:section', {}, { content: [element('section-title', 'core:title', { text: 'More information' })] }),
        ] },
    }],
};

const sectionScene: StageSceneApplication = {
    ...scene,
    screens: [{
        ...scene.screens[0],
        slotContent: { content: [
            element('heading', 'core:section', {}, { content: [element('heading-title', 'core:title', { text: 'Project details' })] }),
            element('data', 'core:data', { query, typeName: 'Project', by: 'projectId', titleFrom: 'customer.name' }),
            element('section', 'core:section', {}, { content: [element('section-title', 'core:title', { text: 'More information' })] }),
        ] },
    }],
};

const template = {
    name: 'Record', slots: [{ name: 'main' }], fitsSlot: 'content', content: {}, behaviors: [],
    arrangement: { root: { kind: 'column', children: [{ kind: 'slot', slotName: 'main' }] } },
};

function templatedScreen(name: string, title: string, typeName: string, heading: string) {
    return {
        name, layout: 'AppShell', screenTemplate: 'Record', title, forms: [], contributions: [],
        slotContent: { main: [
            element(`${name}-heading`, 'core:title', { text: heading }),
            element(`${name}-data`, 'core:data', { query, typeName, by: 'projectId', titleFrom: 'customer.name' }),
        ] },
    };
}

const application = (...screens: unknown[]) => ({ layouts: [], screenTemplates: [template], screens }) as unknown as StageSceneApplication;

function showTranslated(shown: StageSceneApplication) {
    globalThis.history.replaceState(null, '', '/#/Details?projectId=one');
    registerTestQueries(routes.queries);
    const source = staticStageSource({ scene: shown, routes });
    const locale = createStageDictionaryLocale(['en'], async () => ({ 'project.heading': 'Project file' }));
    render(<PrimeReactProvider theme={stageTheme}><Arc locale={locale}><StageSourceProvider source={source}><App /></StageSourceProvider></Arc></PrimeReactProvider>);
}

function pendingReply() {
    let resolve!: (value: QueryResult<Record<string, unknown>[]>) => void;
    const promise = new Promise<QueryResult<Record<string, unknown>[]>>(complete => { resolve = complete; });
    return { promise, resolve };
}

function showDetails(application: StageSceneApplication = scene, address = 'Details') {
    globalThis.history.replaceState(null, '', `/#/${address}?projectId=one`);
    registerTestQueries(routes.queries);
    const source = staticStageSource({ scene: application, routes });
    render(<PrimeReactProvider theme={stageTheme}><StageSourceProvider source={source}><App /></StageSourceProvider></PrimeReactProvider>);
}

async function expectTitle(title: string) {
    await waitFor(() => {
        expect(screen.getByRole('heading', { name: title })).toBeDefined();
        expect(within(screen.getByRole('navigation', { name: 'Breadcrumb' })).getByText(title)).toBeDefined();
    });
}

describe('an item bound to a screen title', () => {
    afterEach(() => {
        vi.restoreAllMocks();
        globalThis.history.replaceState(null, '', '/');
    });

    it.each([
        { rows: [{ customer: { name: '  Northwind  ' } }], title: 'Northwind' },
        { rows: [{ customer: { name: 0 } }], title: '0' },
        { rows: [{ customer: { name: true } }], title: 'Yes' },
        { rows: [{ customer: { name: false } }], title: 'No' },
        { rows: [{ customer: { name: null } }] },
        { rows: [] },
        { rows: [{ customer: {} }] },
        { rows: [{ customer: { name: '' } }] },
        { rows: [{ customer: { name: '  ' } }] },
    ])('uses the loaded item only when it supplies a title ($rows)', async ({ rows, title = 'Project details' }) => {
        const reply = pendingReply();
        const perform = vi.spyOn(QueryFor.prototype, 'perform').mockReturnValue(reply.promise);
        showDetails();

        await screen.findByRole('heading', { name: 'Project details' });
        await expectTitle('Project details');
        await waitFor(() => expect(perform).toHaveBeenCalledWith({ projectId: 'one' }));
        await act(() => reply.resolve(QueryResult.empty(rows)));

        await expectTitle(title);
        expect(screen.getByRole('link', { name: 'Project details' })).toBeDefined();
        expect(screen.getByRole('heading', { name: 'More information' })).toBeDefined();
        expect(perform).toHaveBeenCalledTimes(1);
    });

    it('drops the old title when the same screen opens for a different item', async () => {
        const reply = pendingReply();
        const perform = vi.spyOn(QueryFor.prototype, 'perform')
            .mockResolvedValueOnce(QueryResult.empty([{ customer: { name: 'Northwind' } }]))
            .mockReturnValue(reply.promise);
        showDetails();
        await screen.findByRole('heading', { name: 'Northwind' });

        act(() => { globalThis.location.hash = '#/Details?projectId=two'; });
        await waitFor(() => expect(perform).toHaveBeenLastCalledWith({ projectId: 'two' }));
        await expectTitle('Project details');
        await act(() => reply.resolve(QueryResult.empty([{ customer: { name: 'Contoso' } }])));

        await expectTitle('Contoso');
        expect(perform).toHaveBeenCalledTimes(2);
    });

    it('updates a bound title the model places inside a section, and leaves another section title alone', async () => {
        vi.spyOn(QueryFor.prototype, 'perform').mockResolvedValue(QueryResult.empty([{ customer: { name: 'Northwind' } }]));
        showDetails(sectionScene);

        await expectTitle('Northwind');
        expect(screen.queryByRole('heading', { name: 'Project details' })).toBeNull();
        expect(screen.getByRole('heading', { name: 'More information' })).toBeDefined();
    });

    it('shows a declared title beside a template until the data in its slot loads, leaving the slot heading', async () => {
        const reply = pendingReply();
        vi.spyOn(QueryFor.prototype, 'perform').mockReturnValue(reply.promise);
        showTranslated(application(templatedScreen('Details', '$strings.project.heading', 'Project', 'Overview')));

        await expectTitle('Project file');
        expect(screen.getByRole('heading', { name: 'Overview' })).toBeDefined();
        await act(() => reply.resolve(QueryResult.empty([{ customer: { name: 'Northwind' } }])));

        await expectTitle('Northwind');
        expect(screen.queryByRole('heading', { name: 'Project file' })).toBeNull();
        expect(screen.getByRole('heading', { name: 'Overview' })).toBeDefined();
    });

    it('titles a screen in a routed slot from its own data, leaving the page heading and breadcrumb', async () => {
        vi.spyOn(QueryFor.prototype, 'perform').mockResolvedValue(QueryResult.empty([{ customer: { name: 'Northwind' } }]));
        const page = { name: 'Details', layout: 'AppShell', forms: [], contributions: [], slotContent: { content: [
            element('page-heading', 'core:title', { text: 'Projects' }),
            element('pane', 'core:slot', { name: 'side', shows: 'Record', routed: true }),
        ] } };
        const routed = { ...template, name: 'Side', slots: [{ name: 'side', routed: true }] };
        const shown = application(page, templatedScreen('Record', 'Project file', 'Customer', 'Overview'));
        showDetails({ ...shown, screenTemplates: [...shown.screenTemplates, routed] } as StageSceneApplication, 'Details/@side');

        const pane = await waitFor(() => {
            const found = document.querySelector<HTMLElement>('[data-scene-slot="side"]');
            expect(found).not.toBeNull();
            return found!;
        });
        expect(await within(pane).findByRole('heading', { name: 'Northwind' })).toBeDefined();
        expect(within(pane).getByRole('heading', { name: 'Overview' })).toBeDefined();
        await expectTitle('Projects');
        expect(screen.getAllByRole('heading', { name: 'Northwind' })).toHaveLength(1);
    });

    describe('of a screen placed in a slot without a route', () => {
        const pageQuery = 'ProjectForPage';
        const placedRoutes = { commands: {}, queries: { ...routes.queries, [pageQuery]: '/project-for-page' } };

        // The page and the placed screen read the same read model, each with its own query.
        const page = {
            ...templatedScreen('Details', 'Projects', 'Project', 'Page overview'),
            path: ['Work', 'Projects'],
            slotContent: { main: [
                element('page-data', 'core:data', { query: pageQuery, typeName: 'Project', titleFrom: 'customer.name' }),
                element('page-summary', 'core:summary', { typeName: 'Project' }, { fields: [element('owner', 'core:field', { property: 'owner', label: 'Owner' })] }),
            ] },
        };
        const record = {
            ...templatedScreen('Record', 'Project file', 'Project', 'Overview'),
            path: ['Work', 'Records'],
            slotContent: { main: [
                element('record-heading', 'core:title', { text: 'Overview' }),
                element('record-data', 'core:data', { query, typeName: 'Project', titleFrom: 'customer.name' }),
            ] },
        };
        const shown = {
            ...application(page, record),
            layouts: [{ name: 'AppShell', slots: [{ name: 'topbar' }, { name: 'navigation' }, { name: 'content' }, { name: 'side' }] }],
            structure: { modules: [{ id: 'Work', name: 'Work', features: [
                { id: 'Projects', name: 'Projects', features: [], slices: [] },
                { id: 'Records', name: 'Records', features: [], slices: [] },
            ] }] },
            navigation: { application: { outlets: [{ name: 'sidebar', kind: 'navigation', defaults: [
                { kind: 'navigation', id: 'record', title: 'Open record', target: { module: 'Work', feature: 'Records' }, slot: 'side' },
            ] }] }, modules: [] },
        } as unknown as StageSceneApplication;

        async function openRecord(rows: Record<string, unknown>[]) {
            const reply = pendingReply();
            const perform = vi.spyOn(QueryFor.prototype, 'perform').mockImplementation(function (this: { route: string }) {
                return this.route === placedRoutes.queries[pageQuery]
                    ? Promise.resolve(QueryResult.empty([{ owner: 'Ada', customer: { name: 'Fabrikam' } }]))
                    : reply.promise;
            } as never);
            globalThis.history.replaceState(null, '', '/#/Details');
            registerTestQueries(placedRoutes.queries);
            const source = staticStageSource({ scene: shown, routes: placedRoutes });
            render(<PrimeReactProvider theme={stageTheme}><StageSourceProvider source={source}><App /></StageSourceProvider></PrimeReactProvider>);
            await expectTitle('Fabrikam');

            fireEvent.click(within(await screen.findByRole('navigation', { name: 'Sidebar' })).getByText('Open record'));
            const pane = await waitFor(() => {
                const found = document.querySelector<HTMLElement>('[data-scene-slot="side"][data-scene-slot-screen="Record"]');
                expect(found).not.toBeNull();
                return found!;
            });
            await within(pane).findByRole('heading', { name: 'Project file' });
            return { pane, perform, answer: () => act(async () => reply.resolve(QueryResult.empty(rows))) };
        }

        it('shows the loaded title in the pane only, leaving the rows, heading and breadcrumb of the page', async () => {
            const { pane, answer } = await openRecord([{ owner: 'Grace', customer: { name: 'Northwind' } }]);
            await expectTitle('Fabrikam');
            expect(screen.getByText('Owner').nextElementSibling?.textContent).toBe('Ada');
            await answer();

            expect(await within(pane).findByRole('heading', { name: 'Northwind' })).toBeDefined();
            expect(within(pane).getByRole('heading', { name: 'Overview' })).toBeDefined();
            expect(within(pane).queryByRole('heading', { name: 'Project file' })).toBeNull();
            await expectTitle('Fabrikam');
            expect(screen.getByText('Owner').nextElementSibling?.textContent).toBe('Ada');
            expect(screen.queryByText('Grace')).toBeNull();
        });

        it('keeps the authored title when there is no data', async () => {
            const { pane, perform, answer } = await openRecord([]);
            await waitFor(() => expect(perform).toHaveBeenCalledTimes(2));
            await answer();

            expect(within(pane).getByRole('heading', { name: 'Project file' })).toBeDefined();
            await expectTitle('Fabrikam');
        });
    });
});
