// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { describe, expect, it } from 'vitest';
import { loadStageCustomizations, type StageCustomize } from './stageCustomizations';

const typescript = '../Customizations/index.ts';
const tsx = '../Customizations/index.tsx';
const first = () => null;
const second = () => null;

const load = (module: unknown) => loadStageCustomizations({ [typescript]: async () => module });

describe('loadStageCustomizations', () => {
    it('leaves the application uncustomized without a module', async () => {
        await expect(loadStageCustomizations({})).resolves.toEqual({ components: {} });
    });

    it('prefers the named export and keeps the latest registration for each component and the navigation filter', async () => {
        const isVisible = () => false;
        const customize: StageCustomize = stage => {
            stage.components({ chart: first, badge: first });
            stage.components({ chart: second });
            stage.navigation(() => true);
            stage.navigation(isVisible);
        };

        await expect(load({ customize, default: () => { throw new Error(); } })).resolves.toEqual({
            components: { chart: second, badge: first },
            isVisible,
        });
    });

    it('uses the default function when there is no named function', async () => {
        const customize: StageCustomize = stage => stage.components({ chart: first });

        await expect(load({ default: customize })).resolves.toEqual({ components: { chart: first } });
    });

    it('reports both paths when two entry points exist', async () => {
        const result = loadStageCustomizations({ [typescript]: async () => ({}), [tsx]: async () => ({}) });

        await expect(result).rejects.toThrow(typescript);
        await expect(result).rejects.toThrow(tsx);
    });

    it.each([{}, { customize: 1, default: 'not a function' }])('rejects a module without a function export (%j)', async module => {
        await expect(load(module)).rejects.toThrow(Error);
    });

    it('waits for an async customization', async () => {
        const customize: StageCustomize = async stage => {
            await Promise.resolve();
            stage.components({ chart: first });
        };

        await expect(load({ customize })).resolves.toEqual({ components: { chart: first } });
    });

    it.each(['import', 'customize'] as const)('propagates the failure from %s', async source => {
        const failure = new Error();
        const fail = () => { throw failure; };
        const importer = source === 'import' ? fail : async () => ({ customize: fail });

        await expect(loadStageCustomizations({ [typescript]: importer })).rejects.toBe(failure);
    });
});
