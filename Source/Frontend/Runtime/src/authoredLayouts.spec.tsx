// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { PrimeReactProvider } from '@primereact/core/config';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { App, type AppProps } from './App';
import rootedFlow from './fixtures/authored-layouts/rendered/rooted-flow.stage-scene.json';
import rootedFlowCompactWithoutPrimary from './fixtures/authored-layouts/rendered/rooted-flow-compact-without-primary.stage-scene.json';
import rootedFlowShadowedOverrides from './fixtures/authored-layouts/rendered/rooted-flow-shadowed-overrides.stage-scene.json';
import rootedFlowWithoutPrimary from './fixtures/authored-layouts/rendered/rooted-flow-without-primary.stage-scene.json';
import rootedFlowWithPackage from './fixtures/authored-layouts/rendered/rooted-flow-with-package.stage-scene.json';
import rootedUnarranged from './fixtures/authored-layouts/rendered/rooted-unarranged.stage-scene.json';
import unrootedFlow from './fixtures/authored-layouts/rendered/unrooted-flow.stage-scene.json';
import { stageTheme } from './stageTheme';
import { queryResult } from './testing/queries';
import { cleanup, fireEvent, render, screen, within } from './testing/render';

// Every scene is the one when_rendering_an_authored_layout emits for the model in fixtures/authored-layouts/authored.
function show(scene: unknown, route: string, props?: AppProps) {
    globalThis.history.replaceState(null, '', `#/${route}`);
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        if (url === 'stage/scene') return { ok: true, json: async () => scene };
        if (url === 'stage/routes') return { ok: true, json: async () => ({ commands: {}, queries: {} }) };
        return { ok: true, json: async () => queryResult({ data: [] }) };
    }));
    return render(<PrimeReactProvider theme={stageTheme}><App {...props} /></PrimeReactProvider>);
}

describe('when the model authors its own layout', () => {
    afterEach(() => {
        cleanup();
        globalThis.history.replaceState(null, '', '#/');
        globalThis.localStorage?.clear();
        vi.unstubAllGlobals();
    });

    it.each([
        ['is the root template and arranges its slots', rootedFlow],
        ['is the root template and declares no arrangement', rootedUnarranged],
        ['arranges its slots and no profile names it', unrootedFlow],
    ])('should show each screen when the layout %s', async (_, scene) => {
        for (const [route, column] of [['ParcelList', 'Parcel label'], ['CarrierList', 'Carrier name']]) {
            show(scene, route);

            expect(await screen.findByText(column)).toBeDefined();
            expect(document.body.textContent).not.toContain('Unresolved component');
            cleanup();
        }
    });

    it.each([
        ['is the root template and arranges its slots', rootedFlow],
        ['is the root template and declares no arrangement', rootedUnarranged],
        ['arranges its slots and no profile names it', unrootedFlow],
    ])('should reach the other screen from the slot its navigation outlet names when the layout %s', async (_, scene) => {
        const { container } = show(scene, 'ParcelList');
        await screen.findByText('Parcel label');

        const navigation = within(container.querySelector<HTMLElement>('[data-slot="nav"]')!);
        expect(navigation.getAllByRole('link').map(link => link.textContent)).toEqual(expect.arrayContaining(['Parcel list', 'Carrier list']));
        fireEvent.click(navigation.getByRole('link', { name: 'Carrier list' }));

        expect(await screen.findByText('Carrier name')).toBeDefined();
        expect(screen.queryByText('Parcel label')).toBeNull();
    });

    it('should say which layout cannot be drawn when its arrangement leaves the primary slot out', async () => {
        show(rootedFlowWithoutPrimary, 'ParcelList');

        expect(await screen.findByText(/Workbench/)).toBeDefined();
        expect(screen.queryByText('Parcel label')).toBeNull();
    });

    it.each([
        { membership: 'lists', scene: rootedFlowWithPackage, visibleText: 'Package workbench' },
        { membership: 'does not list', scene: rootedFlow, visibleText: 'Parcel label' },
    ])('should show the right shell when the rendered profile $membership the package', async ({ scene, visibleText }) => {
        show(scene, 'ParcelList', {
            components: { 'Acme:Workbench': () => <p>Package workbench</p> },
            packageCatalog: { Acme: ['Workbench'] },
        });

        expect(await screen.findByText(visibleText)).toBeDefined();
    });

    it('should still show the screen when a more specific compact override places it', async () => {
        const width = globalThis.innerWidth;
        try {
            globalThis.innerWidth = 400;
            show(rootedFlowShadowedOverrides, 'ParcelList');

            expect(await screen.findByText('Parcel label')).toBeDefined();
        } finally {
            globalThis.innerWidth = width;
        }
    });

    // What STAGE-SCENE-LAYOUT-001 reports for a size override: the layout is drawn as authored, without the screen at that size.
    it('should draw the layout without its screen only at the size whose override leaves the primary slot out', async () => {
        const width = globalThis.innerWidth;
        try {
            const regular = show(rootedFlowCompactWithoutPrimary, 'ParcelList');
            expect(await screen.findByText('Parcel label')).toBeDefined();
            expect(regular.container.querySelector('[data-slot="main"]')).not.toBeNull();
            cleanup();

            globalThis.innerWidth = 400;
            const { container } = show(rootedFlowCompactWithoutPrimary, 'ParcelList');
            await vi.waitFor(() => expect(container.querySelector('.scene-template')).not.toBeNull());
            expect(container.querySelector('[data-slot="main"]')).toBeNull();
            expect(screen.queryByText('Parcel label')).toBeNull();
            expect(document.body.textContent).not.toContain('Unresolved component');
        } finally {
            globalThis.innerWidth = width;
        }
    });
});
