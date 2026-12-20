// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { describe, expect, it } from 'vitest';
import { staticStageSource, type StageSource, type StageStaticContent } from './stageSource';

// An application rendered before its strings became Arc catalogs still supplies them. It must keep compiling against
// this runtime, which is what this file being type checked proves; the members themselves are no longer read.
const rendered: StageStaticContent = {
    scene: { layouts: [], screenTemplates: [], screens: [] },
    routes: { commands: {}, queries: {} },
    strings: { en: { greeting: 'Hello' } },
};

const hosted: StageSource = {
    scene: async () => rendered.scene,
    routes: async () => rendered.routes,
    locales: async () => ['en'],
    strings: async () => ({ greeting: 'Hello' }),
};

describe('supplying strings the way an earlier render did', () => {
    it('serves the document and routes of static content that still carries strings', async () => {
        const source = staticStageSource(rendered);
        const signal = new AbortController().signal;

        expect(await source.scene(signal)).toBe(rendered.scene);
        expect(await source.routes(signal)).toBe(rendered.routes);
    });

    it('accepts a source that still answers for locales and strings', async () => {
        expect(await hosted.locales?.(new AbortController().signal)).toEqual(['en']);
    });
});
