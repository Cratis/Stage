// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { OutletKind } from '@cratis/scene.model';
import { OutletFiltersView, SceneRouterProvider, useSceneRouter } from '@cratis/scene.react';
import { effectiveOutlet } from '@cratis/scene.engine';
import { StageOutletsScope, stageOutletsOf, type StageOutletsSource } from './stageOutlets';

const source = {
    layouts: [{
        name: 'AppShell',
        slots: [],
        outlets: [{ name: 'filters', kind: OutletKind.Filters, defaults: [{ kind: 'filter', id: 'category', title: 'Category', control: 'choice', sets: { query: 'GearCatalog', parameter: 'category' } }] }],
    }],
    screenTemplates: [],
    screens: [{ name: 'Gear', layout: 'AppShell', forms: [], contributions: [], slotContent: {} }],
    filterValues: { 'GearCatalog.category': ['rope', 'helmet'] },
} as unknown as StageOutletsSource;

const written = vi.fn();

function Filters() {
    const router = useSceneRouter();
    written(router.state.query.category);
    return <OutletFiltersView outlet={effectiveOutlet(stageOutletsOf(source, 'Gear').chain, 'filters')} />;
}

describe('an outlet filter on an enumeration parameter', () => {
    afterEach(cleanup);

    it('offers the declared values and writes and clears the chosen one', () => {
        render(<SceneRouterProvider><StageOutletsScope source={source} screen='Gear'><Filters /></StageOutletsScope></SceneRouterProvider>);

        expect(screen.getAllByRole('button').map(button => button.textContent)).toHaveLength(2);
        const chip = screen.getByRole('button', { name: /helmet/i });

        fireEvent.click(chip);
        expect(written).toHaveBeenLastCalledWith('helmet');

        fireEvent.click(chip);
        expect(written).toHaveBeenLastCalledWith(undefined);
    });
});
