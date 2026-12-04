// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import type { StringsDictionary } from '@cratis/scene.engine';
import type { StageRoutes, StageSceneApplication, StageSource } from '@cratis/stage.runtime';

import { readStageNotes, readSandboxActingUser, writeSandboxActingUser, stageEndpoints } from '@cratis/stage.runtime';

/** The locales the `.strings` files next to the model declare; none when the host cannot say. */
export async function stageLocales(signal?: AbortSignal): Promise<string[]> {
    const response = await fetch(stageEndpoints.locales, { signal });
    return response.ok ? response.json() as Promise<string[]> : [];
}

/** The merged dictionary of one locale, by `$strings` key. A locale the host does not answer for fails, so its catalog is asked for again. */
export async function stageDictionary(locale: string): Promise<StringsDictionary> {
    const response = await fetch(stageEndpoints.strings(locale));
    if (!response.ok) throw new Error(`The Stage returned ${response.status} for the strings of '${locale}'.`);
    return response.json() as Promise<StringsDictionary>;
}

/** Reads everything from the endpoints a running Stage host serves. */
export const httpStageSource: StageSource = {
    scene: async signal => {
        const response = await fetch(stageEndpoints.scene, { signal });
        if (!response.ok) throw new Error(`The Stage returned ${response.status}.`);
        return response.json() as Promise<StageSceneApplication>;
    },
    routes: async signal => {
        const response = await fetch(stageEndpoints.routes, { signal });
        return response.ok ? response.json() as Promise<StageRoutes> : undefined;
    },
    notes: signal => readStageNotes(signal),
    actingUser: signal => readSandboxActingUser(signal),
    selectActingUser: name => writeSandboxActingUser(name),
};
