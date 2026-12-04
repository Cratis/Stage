// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { createContext, createElement, useContext, type ReactNode } from 'react';
import type { StageRoutes } from './stageRoutes';
import type { StageSceneApplication } from './App';
import type { StageNotesState } from './stageNotes';
import type { SandboxActingUserState } from './sandboxActingUser';

/** The content supplied by the host of a Stage application. */
export interface StageSource {
    scene(signal: AbortSignal): Promise<StageSceneApplication>;
    routes(signal: AbortSignal): Promise<StageRoutes | undefined>;

    /**
     * @deprecated The runtime no longer reads this: the languages are those of the Arc locale root the application is
     * mounted in. Render the application again to move its strings to catalogs.
     */
    locales?(signal: AbortSignal): Promise<string[]>;

    /**
     * @deprecated The runtime no longer reads this: `$strings` references resolve through the Arc locale root the
     * application is mounted in. Render the application again to move its strings to catalogs.
     */
    strings?(locale: string, signal: AbortSignal): Promise<Record<string, string>>;

    /** What the host says about feedback: whether Notes is served, and the model references. A source with nothing to say omits it. */
    notes?(signal: AbortSignal): Promise<StageNotesState>;

    /** A live sandbox's host-gated caller selection. Never supplied by a static application. */
    actingUser?(signal: AbortSignal): Promise<SandboxActingUserState | undefined>;
    selectActingUser?(name: string | null): Promise<void>;
}

/** What a generated application already holds when it is built. */
export interface StageStaticContent {
    scene: StageSceneApplication;
    routes: StageRoutes;

    /**
     * @deprecated The runtime no longer reads this: the strings are the catalogs the Arc locale root loads. An
     * application rendered before that still supplies it and compiles; render it again to move its strings to catalogs.
     */
    strings?: Record<string, Record<string, string>>;
}

/** Serves the document and routes built into an application. Its strings are catalogs the Arc locale root loads. */
export function staticStageSource(content: StageStaticContent): StageSource {
    return {
        scene: async () => content.scene,
        routes: async () => content.routes,
    };
}

/** Relative endpoint names shared with the live host's transport. */
export const stageEndpoints = {
    scene: 'stage/scene',
    routes: 'stage/routes',
    locales: 'stage/locales',
    modelReferences: 'stage/model-references',
    actingUser: 'stage/sandbox/acting-user',
    strings: (locale: string) => `stage/strings/${encodeURIComponent(locale)}`,
};

const StageSourceContext = createContext<StageSource | undefined>(undefined);

/** Supplies the source the runtime below reads from. Transport belongs to the host. */
export function StageSourceProvider({ source, children }: { source: StageSource; children?: ReactNode }) {
    return createElement(StageSourceContext.Provider, { value: source }, children);
}

/** The source the runtime reads from. */
export function useStageSource(): StageSource {
    const source = useContext(StageSourceContext);
    if (!source) throw new Error('A StageSourceProvider is required to render a Stage application.');
    return source;
}
