// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { describe, expect, it } from 'vitest';
import type { ExternalComponent } from '@cratis/scene.model';
import { hostCommandSchemaOf } from './StageCommandForm';
import type { StageDataState } from './stageData';

const action = (properties: Record<string, unknown>) => ({ id: 'action', properties }) as unknown as ExternalComponent;
const routes = (commandSchemas: Record<string, string>) => ({ commandSchemas }) as unknown as StageDataState['routes'];

describe('when two modules share a command name', () => {
    const served = routes({ 'Sales.Orders.Register': '{"sales":true}', 'Billing.Accounts.Register': '{"billing":true}' });

    it('should find the schema of the command the action is bound to', () =>
        expect(hostCommandSchemaOf(action({ command: 'Register', typeName: 'Billing.Accounts.Register' }), served)).toBe('{"billing":true}'));

    it('should find no schema for the plain name alone', () =>
        expect(hostCommandSchemaOf(action({ command: 'Register' }), served)).toBeUndefined());
});

describe('when a command name is unique', () => {
    it('should find the schema by the plain name', () =>
        expect(hostCommandSchemaOf(action({ command: 'Ship' }), routes({ Ship: '{"ship":true}' }))).toBe('{"ship":true}'));
});
