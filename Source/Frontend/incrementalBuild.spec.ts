// @vitest-environment node
// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { spawnSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, renameSync, rmSync, statSync, symlinkSync, utimesSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';

const frontend = fileURLToPath(new URL('.', import.meta.url));
const scratch = join(frontend, '../../.ai-work');
const runtimeDeclaration = 'Runtime/dist/src/index.d.ts';
const runtimeBundle = 'Runtime/dist/src/index.js';
const runtimeBuildInfo = 'node_modules/.tmp/runtime.tsbuildinfo';
const sharedOptions = { types: [], target: 'ES2022', lib: ['ES5'] };
const hostSource = 'declare const console: { log(value: string): void }; export const forRuntimeSpec: string = "host";';

let workspace: string;

function write(path: string, contents: string | object) {
    const target = join(workspace, path);
    mkdirSync(dirname(target), { recursive: true });
    writeFileSync(target, typeof contents === 'string' ? contents : JSON.stringify(contents));
}

function read(path: string) {
    return readFileSync(join(workspace, path), 'utf8');
}

function build(...args: string[]) {
    const result = spawnSync(process.execPath, ['scripts/build.mjs', ...args], { cwd: workspace, encoding: 'utf8', timeout: 20000 });
    if (result.error) throw result.error;
    if (result.status !== 0) throw new Error(result.stdout + result.stderr);
}

function bundles() {
    return ['dist', 'Runtime/dist'].flatMap(directory => {
        const root = join(workspace, directory);
        return readdirSync(root, { recursive: true, withFileTypes: true })
            .filter(entry => entry.isFile())
            .map(entry => join(entry.parentPath, entry.name))
            .sort()
            .map(path => [path, readFileSync(path)]);
    });
}

beforeEach(() => {
    mkdirSync(scratch, { recursive: true });
    workspace = mkdtempSync(join(scratch, 'frontend-build-'));
    mkdirSync(join(workspace, 'node_modules'));
    for (const tool of ['typescript', 'vite']) {
        symlinkSync(join(frontend, 'node_modules', tool), join(workspace, 'node_modules', tool), 'junction');
    }
    mkdirSync(join(workspace, 'scripts'));
    copyFileSync(join(frontend, 'scripts/build.mjs'), join(workspace, 'scripts/build.mjs'));
    write('package.json', { type: 'module' });
    write('tsconfig.shared.json', { compilerOptions: sharedOptions });
    write('tsconfig.json', {
        extends: './tsconfig.shared.json',
        compilerOptions: { noEmit: true, strict: true },
        include: ['src'],
        references: [{ path: './tsconfig.node.json' }],
    });
    write('tsconfig.node.json', {
        extends: './tsconfig.shared.json',
        compilerOptions: { composite: true, outDir: 'node_modules/.tmp/tsconfig.node' },
        include: ['vite.config.ts'],
    });
    write('vite.config.ts', 'export default {};');
    write('index.html', '<script type="module" src="/src/index.ts"></script>');
    write('src/index.ts', `${hostSource} import { version } from '../Runtime/dist/src/index.js'; const value: string = version; console.log(value);`);
    write('Runtime/tsconfig.json', {
        extends: '../tsconfig.shared.json',
        compilerOptions: {
            composite: true, emitDeclarationOnly: true, rootDir: '.',
            outDir: '../node_modules/.tmp/runtime-declarations', tsBuildInfoFile: '../node_modules/.tmp/runtime.tsbuildinfo',
        },
        include: ['src'],
    });
    write('Runtime/tsconfig.specs.json', {
        extends: '../tsconfig.shared.json',
        compilerOptions: { noEmit: true, tsBuildInfoFile: '../node_modules/.tmp/runtime-specs.tsbuildinfo' },
        include: ['src', 'runtime.spec.ts'],
    });
    write('Runtime/runtime.spec.ts', "import { forRuntimeSpec } from '../src/index'; export const verified: string = forRuntimeSpec;");
    write('Runtime/vite.library.config.ts', "export default { build: { lib: { entry: 'src/index.ts', formats: ['es'], fileName: () => 'src/index.js' } } };");
    write('Runtime/src/index.ts', '/** Runtime version */\nexport const version = "original";');
    write('Runtime/src/old.ts', 'export const unused = true;');
    build();
});

afterEach(() => rmSync(workspace, { recursive: true, force: true }));

describe('incremental frontend builds', () => {
    it('leaves the Runtime bundle untouched for no-op and host-only builds', () => {
        const protectedFiles = [runtimeBundle, runtimeBuildInfo].map(path => join(workspace, path));
        const unchanged = new Date('2000-01-01T00:00:00Z');
        for (const path of protectedFiles) utimesSync(path, unchanged, unchanged);
        const previous = bundles();
        build();
        expect(bundles()).toEqual(previous);
        write('src/index.ts', `${hostSource} console.log("host edit");`);
        build();
        expect(protectedFiles.map(path => statSync(path).mtime)).toEqual([unchanged, unchanged]);
        expect(bundles()).not.toEqual(previous);
    });

    it.each([
        ['Runtime/src/index.ts', 'export const version = 2;'],
        ['src/index.ts', 'export const forRuntimeSpec = 2;'],
    ])('checks dependent code when %s changes its interface', (path, contents) => {
        write(path, contents);
        expect(() => build()).toThrow(/TS2322/);
    });

    it('rebuilds declarations when inherited compiler configuration changes', () => {
        expect(read(runtimeDeclaration)).toContain('Runtime version');
        write('tsconfig.shared.json', { compilerOptions: { ...sharedOptions, removeComments: true } });
        build();
        expect(read(runtimeDeclaration)).not.toContain('Runtime version');
    });

    it('drops renamed and deleted declarations and matches a clean build', () => {
        renameSync(join(workspace, 'Runtime/src/old.ts'), join(workspace, 'Runtime/src/new.ts'));
        build();
        expect(existsSync(join(workspace, 'Runtime/dist/src/old.d.ts'))).toBe(false);
        expect(read('Runtime/dist/src/new.d.ts')).toContain('unused');
        rmSync(join(workspace, 'Runtime/src/new.ts'));
        build();
        const incremental = bundles();
        build('--clean');
        expect(bundles()).toEqual(incremental);
        expect(existsSync(join(workspace, 'Runtime/dist/src/new.d.ts'))).toBe(false);
    });

    it.each([runtimeDeclaration, 'dist/index.html', runtimeBuildInfo, 'tsconfig.tsbuildinfo'])(
        'recovers a missing %s',
        path => {
            const previous = bundles();
            rmSync(join(workspace, path));
            build();
            expect(existsSync(join(workspace, path))).toBe(true);
            expect(bundles()).toEqual(previous);
        },
    );
});
