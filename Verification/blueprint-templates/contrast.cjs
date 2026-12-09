// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

const { readFileSync } = require('node:fs');
const path = require('node:path');

// STAGE_VECTOR_EXTRA_CSS names a stylesheet to add to every page: a way to try a stylesheet fix against the vector before the package that ships it is released.
const extraCss = process.env.STAGE_VECTOR_EXTRA_CSS ? readFileSync(process.env.STAGE_VECTOR_EXTRA_CSS, 'utf8') : undefined;
const axeSource = readFileSync(require.resolve('axe-core/axe.min.js', { paths: [path.join(__dirname, '..', 'generated-react-browser')] }), 'utf8');
const schemes = ['light', 'dark'];

async function show(page, baseUrl, screen, scheme) {
    await page.goto(`${baseUrl}/#/${screen.screen}`, { waitUntil: 'domcontentloaded', timeout: 30_000 });
    await page.locator(`[data-scene-id="template-${screen.screen}-${screen.template}"]`).waitFor({ timeout: 30_000 });
    await applyScheme(page, scheme);
}

// Switches the screen already shown to a color scheme without loading the page again: a second load of the same screen only adds a
// chance for the boot to stall. The scheme is one of the application's themes, so it is switched the way a user does it, through the
// theme toggle: that changes the design's colors as well as the scheme attribute. Setting the attribute alone would paint the page
// canvas dark under the light theme's ink, which no user can reach.
async function applyScheme(page, scheme) {
    const current = () => page.evaluate(() => document.querySelector('[data-scene-color-scheme]')?.getAttribute('data-scene-color-scheme') ?? 'light');
    if (await current() !== scheme) {
        const toggle = page.getByRole('button', { name: `Switch to a ${scheme} theme` }).first();
        await toggle.waitFor({ timeout: 10_000 });
        await toggle.click();
        await page.waitForFunction(value => [...document.querySelectorAll('[data-scene-color-scheme]')].every(element => element.getAttribute('data-scene-color-scheme') === value), scheme, { timeout: 10_000 });
    }
    if (extraCss) await page.addStyleTag({ content: extraCss });
    await page.waitForTimeout(400);
    await page.addScriptTag({ content: axeSource });
}

function formatViolations(violations) {
    const describe = node => {
        const data = node.any?.find(check => check.data?.contrastRatio)?.data;
        const detail = data ? ` [${data.fgColor} on ${data.bgColor}, ${data.contrastRatio}:1, needs ${data.expectedContrastRatio}]` : '';
        return `${node.target.join(' ')}${detail} ${node.html.slice(0, 120)}`;
    };
    return violations.map(violation => `${violation.id}: ${violation.nodes.map(describe).slice(0, 4).join(', ')}`);
}

// Returns the formatted violations and how many elements axe judged, so a pass that judged nothing is visible.
async function contrast(page) {
    const { violations, checked } = await page.evaluate(async () => {
        const result = await window.axe.run(document.body, { runOnly: { type: 'rule', values: ['color-contrast'] } });
        const nodes = rule => rule.nodes.length;
        return { violations: result.violations, checked: [...result.passes, ...result.incomplete, ...result.violations].map(nodes).reduce((sum, count) => sum + count, 0) };
    });
    return { violations: formatViolations(violations), checked };
}

module.exports = { show, applyScheme, schemes, formatViolations, contrast };
