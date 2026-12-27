// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { QueryFor, QueryResult } from '@cratis/arc/queries';
import { PrimeReactProvider } from '@primereact/core/config';
import type { SceneElement } from '@cratis/scene.model';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { App, type StageSceneApplication } from './App';
import { StageSourceProvider, staticStageSource } from './stageSource';
import { stageTheme } from './stageTheme';
import { element } from './testElements';
import { registerTestQueries } from './testing/queries';
import { fireEvent, render, screen, waitFor, within } from './testing/render';

const routes = { commands: {}, queries: { ProjectOfPage: '/project-of-page', ProjectOfPane: '/project-of-pane' } };
const rows: Record<string, Record<string, unknown>> = {
    [routes.queries.ProjectOfPage]: { owner: 'Ada', name: 'Fabrikam' },
    [routes.queries.ProjectOfPane]: { owner: 'Grace', name: 'Northwind' },
};
const heading = (text: string) => element(`${text}-heading`, 'core:title', { text });
const data = (query: string, by?: string) => element(`${query}-data`, 'core:data', { query, typeName: 'Project', titleFrom: 'name', ...(by && { by }) });
const summary = (id: string) => element(id, 'core:summary', { typeName: 'Project' }, { fields: [element(`${id}-owner`, 'core:field', { property: 'owner', label: 'Owner' })] });
const screenOf = (name: string, content: SceneElement[]) => ({ name, layout: 'AppShell', forms: [], contributions: [], path: ['Work', name], slotContent: { content } });

function show(page: SceneElement[], pane: SceneElement[], address: string, routed = false) {
    const shown = {
        layouts: [{ name: 'AppShell', slots: [{ name: 'topbar' }, { name: 'navigation' }, { name: 'content' }, { name: 'side', ...(routed && { routed }) }] }],
        screenTemplates: [],
        screens: [screenOf('Projects', page), screenOf('Record', pane)],
        structure: { modules: [{ id: 'Work', name: 'Work', features: ['Projects', 'Record'].map(id => ({ id, name: id, features: [], slices: [] })) }] },
        navigation: { application: { outlets: [{ name: 'sidebar', kind: 'navigation', defaults: [
            { kind: 'navigation', id: 'record', title: 'Open record', target: { module: 'Work', feature: 'Record' }, slot: 'side' },
        ] }] }, modules: [] },
    } as unknown as StageSceneApplication;
    const perform = vi.spyOn(QueryFor.prototype, 'perform').mockImplementation(function (this: { route: string }) {
        return Promise.resolve(QueryResult.empty([rows[this.route]]));
    } as never);
    globalThis.history.replaceState(null, '', `/#/${address}`);
    registerTestQueries(routes.queries);
    const source = staticStageSource({ scene: shown, routes });
    render(<PrimeReactProvider theme={stageTheme}><StageSourceProvider source={source}><App /></StageSourceProvider></PrimeReactProvider>);
    return perform;
}

async function pane() {
    return waitFor(() => {
        const found = document.querySelector<HTMLElement>('[data-scene-slot="side"][data-scene-slot-screen="Record"]');
        expect(found).not.toBeNull();
        return found!;
    });
}

const openRecord = async () => fireEvent.click(within(await screen.findByRole('navigation', { name: 'Sidebar' })).getByText('Open record'));

describe('a screen placed in a slot from the sidebar', () => {
    afterEach(() => {
        vi.restoreAllMocks();
        globalThis.history.replaceState(null, '', '/');
    });

    it('leaves the page the record it was opened with', async () => {
        show([heading('Projects'), data('ProjectOfPage', 'projectId')], [heading('Record')], 'Projects?projectId=one');
        await screen.findByRole('heading', { name: 'Fabrikam' });
        await openRecord();
        await pane();
        expect(screen.queryByRole('heading', { name: 'Fabrikam' })).not.toBeNull();
    });

    it('leaves the page its record when the pane is closed', async () => {
        show([heading('Projects'), data('ProjectOfPage', 'projectId')], [heading('Record')], 'Projects?projectId=one');
        await screen.findByRole('heading', { name: 'Fabrikam' });
        await openRecord();
        fireEvent.click(await within(await pane()).findByRole('button', { name: 'Close' }));
        await waitFor(() => expect(document.querySelector('[data-scene-slot-screen="Record"]')).toBeNull());
        expect(screen.queryByRole('heading', { name: 'Fabrikam' })).not.toBeNull();
    });

    it('shows a loaded title the screen carries in its body, without a route', async () => {
        show([heading('Projects')], [heading('Record'), data('ProjectOfPane')], 'Projects');
        await openRecord();
        expect(await within(await pane()).findByRole('heading', { name: 'Northwind' })).toBeDefined();
    });

    it('shows a loaded title the screen carries in its body, in a routed slot', async () => {
        show([heading('Projects'), element('pane', 'core:slot', { name: 'side', shows: 'Record', routed: true })], [heading('Record'), data('ProjectOfPane')], 'Projects/@side', true);
        const shown = await pane();
        await within(shown).findByRole('heading');
        expect(await within(shown).findByRole('heading', { name: 'Northwind' })).toBeDefined();
    });

    it('shows the data of its own query in its summary', async () => {
        show([heading('Projects'), data('ProjectOfPage')], [heading('Record'), data('ProjectOfPane'), summary('pane-summary')], 'Projects');
        await openRecord();
        const shown = await pane();
        await waitFor(() => expect(within(shown).getByText('Owner').nextElementSibling?.textContent).toBe('Grace'));
    });

    it('leaves the page its own rows of the same read model', async () => {
        show([heading('Projects'), data('ProjectOfPage'), summary('page-summary')], [heading('Record'), data('ProjectOfPane'), summary('pane-summary')], 'Projects');
        await openRecord();
        await waitFor(() => expect(screen.getAllByText('Owner').map(label => label.nextElementSibling?.textContent)).toEqual(['Ada', 'Grace']));
    });

    it('reads the record its own address names, and gives the page none of it', async () => {
        const perform = show([heading('Projects'), data('ProjectOfPage', 'projectId')], [heading('Record'), data('ProjectOfPane', 'projectId'), summary('pane-summary')], 'Record?projectId=two');
        const shown = await pane();
        await waitFor(() => expect(within(shown).getByText('Owner').nextElementSibling?.textContent).toBe('Grace'));
        expect(perform.mock.contexts.map(context => (context as unknown as { route: string }).route)).not.toContain(routes.queries.ProjectOfPage);
    });

    it('does not show the rows of the page when its own query has no value to read by', async () => {
        const perform = show([heading('Projects'), data('ProjectOfPage')], [heading('Record'), data('ProjectOfPane', 'recordId'), summary('pane-summary')], 'Projects');
        await screen.findByRole('heading', { name: 'Fabrikam' });
        await openRecord();
        expect(within(await pane()).getByText('Owner').nextElementSibling).toBeNull();
        expect(perform.mock.contexts.map(context => (context as unknown as { route: string }).route)).not.toContain(routes.queries.ProjectOfPane);
    });
});
