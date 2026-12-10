// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { waitFor } from '@testing-library/react';
import { Children, isValidElement, type ComponentProps, type ReactNode } from 'react';
import { Arc } from '@cratis/arc.react';
import { afterEach, expect, it, vi } from 'vitest';
import { httpStageSource } from '../httpStageSource';

const render = vi.hoisted(() => vi.fn());
vi.mock('react-dom/client', () => ({ createRoot: () => ({ render }) }));
vi.mock('@cratis/stage.runtime', async importOriginal => ({ ...await importOriginal<typeof import('@cratis/stage.runtime')>(), App: () => null }));
vi.mock('../sharedModules', () => ({ registerSharedModules: vi.fn() }));
vi.mock('../stagePackages', () => ({
    loadStagePackages: async () => ({ components: {}, catalog: [], screenTemplates: [], dialogTemplates: [] }),
    StagePackagesFailed: class extends Error {},
}));

const prefix = '/api/play/17695861-60d0-4791-9e45-8b87c4c7aed4';

afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
    document.getElementById('root')?.remove();
    globalThis.history.replaceState(null, '', '/');
});

it("gives Arc the prefix the page is served under, so its own requests such as /.cratis/me reach the Stage", async () => {
    globalThis.history.replaceState(null, '', `${prefix}/?locale=nb#/PricingBoard`);
    const root = document.createElement('div');
    root.id = 'root';
    document.body.appendChild(root);
    vi.spyOn(httpStageSource, 'routes').mockResolvedValue({ commands: {}, queries: {} });
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
        if (input === 'stage/locales') return Response.json(['en', 'nb']);
        if (input === 'stage/strings/en') return Response.json({ title: 'Pricing' });
        if (input === 'stage/strings/nb') return Response.json({ title: 'Priser' });
        return new Response(null, { status: 404 });
    }));

    await import('../main');

    await waitFor(() => expect(render).toHaveBeenCalledOnce());
    const props = arcProps(render.mock.calls[0][0]);
    expect(props?.apiBasePath).toBe(prefix);
    const locale = props?.locale;
    if (!locale || !('getSnapshot' in locale)) throw new Error('Expected a live Stage locale store');
    await waitFor(() => expect(locale.getSnapshot().t?.('app.common.title')).toBe('Priser'));
});

function arcProps(tree: ReactNode): ComponentProps<typeof Arc> | undefined {
    for (const child of Children.toArray(tree)) {
        if (!isValidElement<ComponentProps<typeof Arc>>(child)) continue;
        const found = child.type === Arc ? child.props : arcProps(child.props.children);
        if (found !== undefined) return found;
    }
    return undefined;
}
