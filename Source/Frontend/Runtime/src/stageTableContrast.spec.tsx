// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { cleanup, render } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { SceneThemeProvider } from '@cratis/scene.react';
import { defaultBlueprintThemes } from '@cratis/scene.blueprint.default';
import { ColorSchemeMirror } from './StageChrome';

const require = createRequire(import.meta.url);

/** The value of a property on an element, following its references: jsdom applies the cascade but leaves var() in place. */
function resolved(element: Element, property: string): string {
    const value = getComputedStyle(element).getPropertyValue(property).trim();
    const reference = /^var\((--[\w-]+)(?:,\s*(.+))?\)$/.exec(value);
    return reference ? resolved(element, reference[1]) || (reference[2] ?? '') : value;
}

function luminance(color: string) {
    const [red, green, blue] = [1, 3, 5]
        .map(start => parseInt(color.slice(start, start + 2), 16) / 255)
        .map(value => value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4);
    return 0.2126 * red + 0.7152 * green + 0.0722 * blue;
}

function contrast(first: string, second: string) {
    const [light, dark] = [luminance(first), luminance(second)].sort((left, right) => right - left);
    return (light + 0.05) / (dark + 0.05);
}

const surroundings = { 'an own root template': 'scene-root-canvas', 'the blueprint shell': 'layout-wrapper', 'no shell around it': '' };
const tones = ['success', 'warning', 'danger'];
const themes = [...defaultBlueprintThemes, { name: 'Bare Light', compatibleWith: [], isDark: false }, { name: 'Bare Dark', compatibleWith: [], isDark: true }];
const cases = themes.flatMap(theme => Object.entries(surroundings).map(([surrounding, className]) => ({ name: theme.name, theme, surrounding, className })));

describe('when a screen table is painted from the active theme', () => {
    let sheet: HTMLStyleElement;

    beforeEach(() => {
        sheet = document.createElement('style');
        sheet.textContent = [require.resolve('@cratis/scene.blueprint.default/styles.css'), 'src/app.css'].map(path => readFileSync(path, 'utf8')).join('\n');
        document.head.append(sheet);
    });

    afterEach(() => {
        cleanup();
        sheet.remove();
        document.documentElement.removeAttribute('data-scene-color-scheme');
    });

    it.each(cases)('should have readable body, header, hovered, selected and status text in $name with $surrounding', ({ theme, className }) => {
        const { container } = render(
            <SceneThemeProvider theme={theme}>
                <ColorSchemeMirror />
                <div className={className}><section className='stage-table'>{tones.map(tone => <span key={tone} className='stage-status' data-tone={tone} />)}</section></div>
            </SceneThemeProvider>,
        );
        const table = container.querySelector('.stage-table')!;
        const color = (name: string) => resolved(table, `--layout-${name}`);

        expect(luminance(color('card')) < 0.2).toBe(theme.isDark ?? false);
        expect(contrast(color('text'), color('card'))).toBeGreaterThanOrEqual(4.5);
        expect(contrast(color('text-muted'), color('card'))).toBeGreaterThanOrEqual(4.5);
        expect(contrast(color('text'), color('background'))).toBeGreaterThanOrEqual(4.5);
        expect(contrast(color('highlight-text'), color('highlight'))).toBeGreaterThanOrEqual(4.5);
        for (const status of container.querySelectorAll('.stage-status')) {
            for (const surface of ['card', 'background', 'highlight']) {
                expect(contrast(resolved(status, 'color'), color(surface))).toBeGreaterThanOrEqual(4.5);
            }
        }
    });
});

describe('when a command opens in a pop-up dialog outside the shell', () => {
    let sheet: HTMLStyleElement;

    beforeEach(() => {
        sheet = document.createElement('style');
        sheet.textContent = [require.resolve('@cratis/components/tokens'), require.resolve('@cratis/components/theme'), 'src/app.css'].map(path => readFileSync(path, 'utf8')).join('\n');
        document.head.append(sheet);
    });

    afterEach(() => {
        cleanup();
        sheet.remove();
        document.documentElement.removeAttribute('data-scene-color-scheme');
        document.documentElement.classList.remove('cratis-dark', 'cratis-light');
    });

    it.each(themes)('should paint the dialog and the inputs of its records and lists in the scheme of $name', theme => {
        render(<SceneThemeProvider theme={theme}><ColorSchemeMirror /></SceneThemeProvider>);
        const { container: dialog } = render(<div />, { container: document.body.appendChild(Object.assign(document.createElement('div'), { className: 'cratis-dialog' })) });

        for (const surface of ['--cratis-surface-overlay', '--cratis-control-background', '--layout-background']) {
            expect(luminance(resolved(dialog, surface)) < 0.2).toBe(theme.isDark ?? false);
        }
        expect(contrast(resolved(dialog, '--layout-text-muted'), resolved(dialog, '--cratis-surface-overlay'))).toBeGreaterThanOrEqual(4.5);
    });
});
