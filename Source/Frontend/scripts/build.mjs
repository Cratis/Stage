// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { cpSync, existsSync, lstatSync, mkdirSync, readFileSync, readdirSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';

const { values: { clean, runtime } } = parseArgs({ options: { clean: { type: 'boolean' }, runtime: { type: 'boolean' } } });
process.chdir(fileURLToPath(new URL('../', import.meta.url)));

const temporary = 'node_modules/.tmp';
const checkpoints = join(temporary, 'stage-build');
const declarations = join(temporary, 'runtime-declarations');
const compiler = fileURLToPath(import.meta.resolve('typescript/bin/tsc'));
const bundler = join(dirname(fileURLToPath(import.meta.resolve('vite/package.json'))), 'bin/vite.js');
const hostSources = ['src', 'public', 'index.html'];
const runtimeInfo = join(temporary, 'runtime.tsbuildinfo');
const runtimeSpecsInfo = join(temporary, 'runtime-specs.tsbuildinfo');
const hostInfo = ['tsconfig.tsbuildinfo', join(temporary, 'tsconfig.node', 'tsconfig.node.tsbuildinfo')];

// Root inputs other than the host's source tree belong to both builds. Include the checked-in
// conformance vectors that Runtime's spec project imports from outside the workspace.
const sharedFiles = [
    ...children('.', ['Runtime', 'dist', 'node_modules', hostInfo[0], ...hostSources]),
    '../Conformance.Specs/for_SceneEnumerationNaming/scene-model-enumerations.json',
    '../Conformance.Specs/for_UiProfileRootVector/uiprofile-root.scene.json',
    '../Conformance.Specs/for_UiProfileRootVector/uiprofile-root.shells.json',
    'node_modules/.package-lock.json',
];
const environment = Object.keys(process.env).sort()
    .filter(key => ['NODE_ENV', 'NODE_OPTIONS', 'PRIMEUI_LICENSE'].includes(key) || /^(STAGE|VITE)_/.test(key))
    .map(key => [key, process.env[key]]);
const shared = digest([process.version, process.platform, process.arch, environment, snapshot(sharedFiles)]);

const runtimeSources = ['Runtime/src'];
const runtimeSettings = digest([shared, snapshot(children('Runtime', ['src', 'dist', 'node_modules']))]);
const runtimeKey = build({
    name: 'runtime',
    sources: runtimeSources,
    settings: runtimeSettings,
    buildInfo: [runtimeInfo],
    outputs: ['Runtime/dist', declarations, runtimeInfo],
    run() {
        execute(compiler, ['-b', 'tsconfig.json'], 'Runtime');
        execute(bundler, ['build', '--config', 'vite.library.config.ts'], 'Runtime');
        // Vite empties the package directory to remove obsolete chunks. Keep the compiler's
        // incremental declarations outside that directory, then assemble the publishable tree.
        cpSync(declarations, 'Runtime/dist', { recursive: true });
    },
});

// Runtime specs exercise host code too. Recheck them on host edits without republishing the library.
build({
    name: 'runtime-specs',
    sources: [...runtimeSources, 'src'],
    settings: runtimeSettings,
    dependency: runtimeKey,
    buildInfo: [runtimeSpecsInfo],
    outputs: [runtimeSpecsInfo],
    run: () => execute(compiler, ['-b', 'tsconfig.specs.json'], 'Runtime'),
});

if (!runtime) {
    build({
        name: 'host',
        sources: hostSources,
        settings: shared,
        dependency: runtimeKey,
        buildInfo: hostInfo,
        outputs: ['dist', hostInfo[0], join(temporary, 'tsconfig.node')],
        run() {
            execute(compiler, ['-b']);
            execute(bundler, ['build']);
        },
    });
}

function build(project) {
    const checkpoint = join(checkpoints, `${project.name}.json`);
    const previous = readCheckpoint(checkpoint);
    const sources = snapshot(project.sources);
    const key = digest([project.settings, project.dependency, sources]);
    const reset = clean || !canReuse(project, previous, sources);
    if (!reset && key === previous.key) {
        return key;
    }

    rmSync(checkpoint, { force: true });
    if (reset || changedBeforeBuildInfo(project.buildInfo, previous.sources, sources)) {
        // Never trust an up-to-date timestamp when an input was removed, an output is missing,
        // or a checkout restored different contents with an older timestamp.
        for (const path of project.outputs) {
            rmSync(path, { recursive: true, force: true });
        }
    }
    project.run();
    mkdirSync(checkpoints, { recursive: true });
    writeFileSync(checkpoint, JSON.stringify({ key, settings: project.settings, sources, outputs: outputKey(project) }));
    return key;
}

function canReuse(project, previous, sources) {
    return previous?.settings === project.settings
        && Object.keys(previous.sources).every(path => path in sources)
        && project.buildInfo.every(existsSync)
        && outputKey(project) === previous.outputs;
}

function outputKey(project) {
    return digest(snapshot(project.outputs));
}

function changedBeforeBuildInfo(buildInfo, previous, current) {
    const latest = Math.max(...buildInfo.map(path => statSync(path).mtimeMs));
    return Object.keys(current).some(path => current[path] !== previous[path] && statSync(path).mtimeMs <= latest);
}

function readCheckpoint(path) {
    if (!existsSync(path)) return undefined;
    try {
        const checkpoint = JSON.parse(readFileSync(path, 'utf8'));
        return checkpoint?.sources ? checkpoint : undefined;
    } catch (error) {
        if (error instanceof SyntaxError) return undefined;
        throw error;
    }
}

function children(directory, excluded = []) {
    return readdirSync(directory).sort().filter(name => !excluded.includes(name)).map(name => join(directory, name));
}

function filesUnder(path) {
    if (!existsSync(path)) return [];
    return lstatSync(path).isDirectory() ? children(path).flatMap(filesUnder) : [path];
}

function snapshot(paths) {
    return Object.fromEntries(paths.flatMap(filesUnder).map(path => [path, digest(readFileSync(path))]));
}

function digest(value) {
    return createHash('sha256').update(Buffer.isBuffer(value) ? value : JSON.stringify(value)).digest('hex');
}

function execute(tool, args, cwd = '.') {
    const result = spawnSync(process.execPath, [tool, ...args], { cwd, stdio: 'inherit' });
    if (result.error) throw result.error;
    if (result.signal) process.kill(process.pid, result.signal);
    if (result.status !== 0) process.exit(result.status ?? 1);
}
