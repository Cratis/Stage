// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { PrimeReactProvider } from '@primereact/core';
import { QueryFor, QueryResult } from '@cratis/arc/queries';
import { render, waitFor } from '@testing-library/react';
import type { ExternalComponent } from '@cratis/scene.model';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { StageTable } from './stageComponents';
import { StageDataProvider } from './stageData';
import { bindDataSources } from './stageDataSources';
import { StageQueryBindings } from './stageQueryBindings';
import { sessionIdentifierPrefix } from './stageSession';
import { element } from './testElements';
import { registerTestQueries } from './testing/queries';

const query = 'ListFixedFilterProjects';
const routes = { commands: {}, queries: { [query]: '/projects' } };
const sessionKey = `${sessionIdentifierPrefix}Archived`;

function projects(properties: Record<string, unknown>, argumentsOnTable?: Record<string, unknown>) {
    return element('projects', 'test:screen', {}, { content: [
        element('source', 'core:data', { query, typeName: 'Project', ...properties }),
        element('table', 'core:table', { typeName: 'Project', ...(argumentsOnTable && { queryArguments: argumentsOnTable }) }),
    ] });
}

describe.each(['table', 'screen data'] as const)('fixed filters sent by %s', reader => {
    afterEach(() => {
        globalThis.localStorage.removeItem(sessionKey);
        vi.restoreAllMocks();
    });

    it.each([
        { name: 'fixed only', properties: { filters: { archived: false } }, expected: { archived: false } },
        { name: 'fixed and by', properties: { by: 'ownerId', filters: { archived: false } }, parameters: { ownerId: 'owner' } as Record<string, string>, expected: { ownerId: 'owner', archived: false } },
        { name: 'fixed over an existing value, session and address', properties: { filters: { archived: false } }, parameters: { archived: 'true' } as Record<string, string>, session: 'true', existing: { archived: true }, expected: { archived: false } },
        { name: 'no fixed filter', properties: {}, expected: {} },
    ])('should send the modeled query arguments for $name', async ({ properties, expected, parameters, session, existing }) => {
        if (session) globalThis.localStorage.setItem(sessionKey, session);
        registerTestQueries(routes.queries);
        const perform = vi.spyOn(QueryFor.prototype, 'perform').mockResolvedValue(QueryResult.empty([]));
        const scene = projects(properties, existing);
        const bound = bindDataSources(scene) as ExternalComponent;
        render(<PrimeReactProvider><StageDataProvider routes={routes} parameters={parameters} locale='en' locales={['en']} screen='Projects'>
            {reader === 'table' ? <StageTable element={bound.slots.content[1] as ExternalComponent} slots={{}} /> : <StageQueryBindings element={scene} />}
        </StageDataProvider></PrimeReactProvider>);

        await waitFor(() => expect(perform).toHaveBeenCalledWith(expected));
        for (const [arguments_] of perform.mock.calls) expect(arguments_).toEqual(expected);
    });
});
