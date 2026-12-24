// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import type { ExternalComponent, Screen, SceneElement } from '@cratis/scene.model';
import { humanizeScreenName } from './humanize';

export const stageTitleScreen = 'stageTitleScreen';

export function withActiveBreadcrumbTitle<T extends { label: string }>(items: T[], title?: string): T[] {
    const last = items.at(-1);
    return last && title !== undefined ? [...items.slice(0, -1), { ...last, label: title }] : items;
}

const titleComponent = 'core:title';
const bodySlots = ['content', 'main'];

function titleText(element: SceneElement): string | undefined {
    const candidate = element as { componentName?: string; properties?: Record<string, unknown> };
    if (candidate.componentName !== titleComponent) return undefined;
    const text = candidate.properties?.text;
    return typeof text === 'string' && text.trim().length > 0 ? text : undefined;
}

function screenHeading(screen: Pick<Screen, 'slotContent'>) {
    const slots = screen.slotContent ?? {};
    const ordered = [...bodySlots, ...Object.keys(slots).filter(name => !bodySlots.includes(name))];
    for (const slot of ordered) {
        const elements = slots[slot] ?? [];
        for (const [index, element] of elements.entries()) {
            const text = titleText(element);
            if (text !== undefined) return { slot, index, element: element as ExternalComponent, text };
        }
    }

    return undefined;
}

const sectionComponent = 'core:section';

function slotsOf(element: SceneElement): Record<string, SceneElement[]> {
    return (element as { slots?: Record<string, SceneElement[]> }).slots ?? {};
}

function hasBoundTitle(elements: readonly SceneElement[]): boolean {
    return elements.some(element => {
        const candidate = element as { componentName?: string; properties?: Record<string, unknown> };
        if (candidate.componentName === 'core:data' && typeof candidate.properties?.titleFrom === 'string') return true;
        return hasBoundTitle(Object.values(slotsOf(element)).flat());
    });
}

// The title that Screenplay takes as the screen's title when none sits at the top of the body: the first one inside a section, depth first.
function markNestedTitle(elements: readonly SceneElement[], name: string, inSection: boolean): SceneElement[] | undefined {
    for (const [index, element] of elements.entries()) {
        const updated = (marked: SceneElement) => elements.map((current, position) => position === index ? marked : current);
        if (inSection && titleText(element) !== undefined) return updated(withTitleScreen(element, name));
        if ((element as { componentName?: string }).componentName !== sectionComponent) continue;

        const slots = slotsOf(element);
        for (const [slot, children] of Object.entries(slots)) {
            const marked = markNestedTitle(children, name, true);
            if (marked) return updated({ ...element, slots: { ...slots, [slot]: marked } } as SceneElement);
        }
    }

    return undefined;
}

function withTitleScreen(element: SceneElement, name: string): SceneElement {
    const component = element as ExternalComponent;
    return { ...component, properties: { ...component.properties, [stageTitleScreen]: name } };
}

// Mark the authored heading before Scene wraps it in templates. The mounted component consumes the title without recomposing slots.
// A title at the top of the body comes first; a screen whose title is bound to loaded data may carry it inside a section instead.
export function markScreenHeading(screen: Screen): Screen {
    // A declared title has its own heading, so no authored heading gives way to the loaded one.
    if (screen.title?.trim()) return screen;

    const heading = screenHeading(screen);
    if (heading) {
        const { slot, index, element } = heading;
        const elements = [...screen.slotContent[slot]];
        elements[index] = withTitleScreen(element, screen.name);
        return { ...screen, slotContent: { ...screen.slotContent, [slot]: elements } };
    }

    const slots = screen.slotContent ?? {};
    if (!hasBoundTitle(Object.values(slots).flat())) return screen;
    const ordered = [...bodySlots, ...Object.keys(slots).filter(name => !bodySlots.includes(name))];
    for (const slot of ordered) {
        const marked = markNestedTitle(slots[slot] ?? [], screen.name, false);
        if (marked) return { ...screen, slotContent: { ...slots, [slot]: marked } };
    }

    return screen;
}

/**
 * What a screen is called where the application lists it - in the navigation and the breadcrumb - when the model gave it no label.
 *
 * The title the model declares for the screen wins. Otherwise only a title at the top of the screen's body names it; a title inside a section or another element names that part, not the screen.
 *
 * @param screen The screen.
 * @returns The declared title, otherwise the text of the first `core:title` among the elements at the top of the screen's body (the `content` or `main` slot first),
 * otherwise the screen's name humanized, without a trailing Screen, Page or Dialog.
 */
export function screenTitle(screen: Pick<Screen, 'name' | 'slotContent' | 'title'>): string {
    if (screen.title?.trim()) return screen.title;
    return screenHeading(screen)?.text ?? humanizeScreenName(screen.name);
}
