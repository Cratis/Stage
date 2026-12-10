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

// Mark the authored heading before Scene wraps it in templates. The mounted component consumes the title without recomposing slots.
export function markScreenHeading(screen: Screen): Screen {
    const heading = screenHeading(screen);
    if (!heading) return screen;

    const { slot, index, element } = heading;
    const elements = [...screen.slotContent[slot]];
    elements[index] = { ...element, properties: { ...element.properties, [stageTitleScreen]: screen.name } };
    return { ...screen, slotContent: { ...screen.slotContent, [slot]: elements } };
}

/**
 * What a screen is called where the application lists it - in the navigation and the breadcrumb - when the model gave it no label.
 *
 * Only a title at the top of the screen's body names it; a title inside a section or another element names that part, not the screen.
 *
 * @param screen The screen.
 * @returns The text of the first `core:title` among the elements at the top of the screen's body (the `content` or `main` slot first),
 * otherwise the screen's name humanized, without a trailing Screen, Page or Dialog.
 */
export function screenTitle(screen: Pick<Screen, 'name' | 'slotContent'>): string {
    return screenHeading(screen)?.text ?? humanizeScreenName(screen.name);
}
