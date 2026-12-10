// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

export const pointMessage = 'studio.feedback.point';
export const stopMessage = 'studio.feedback.stop';
export const pointedMessage = 'studio.feedback.pointed';

export const maximumSelectorLength = 300;
export const maximumTextLength = 200;
export const maximumTagLength = 40;

export interface PointedElement {
    selector: string;
    text: string;
    tag: string;
}

export interface FeedbackWindow {
    parent: unknown;
    document: Document & { referrer: string };
    location: { ancestorOrigins?: ArrayLike<string> };
    addEventListener(type: string, listener: (event: any) => void, capture?: boolean): void;
    removeEventListener(type: string, listener: (event: any) => void, capture?: boolean): void;
}

function originOf(value: string | undefined): string | undefined {
    if (!value) return undefined;
    try {
        const origin = new URL(value).origin;
        return origin === 'null' ? undefined : origin;
    } catch {
        return undefined;
    }
}

export function framingOrigin(win: FeedbackWindow): string | undefined {
    if (win.parent === win) return undefined;
    return originOf(win.location.ancestorOrigins?.[0]) ?? originOf(win.document.referrer);
}

function selectorOf(element: Element): string {
    const parts: string[] = [];
    let current: Element | null = element;
    while (current && current.nodeType === 1) {
        const tag = current.tagName.toLowerCase();
        if (current.id) {
            parts.unshift(`${tag}#${current.id}`);
            break;
        }
        const siblings = current.parentElement ? Array.from(current.parentElement.children).filter(child => child.tagName === current!.tagName) : [];
        parts.unshift(siblings.length > 1 ? `${tag}:nth-of-type(${siblings.indexOf(current) + 1})` : tag);
        current = current.parentElement;
    }
    return parts.join(' > ');
}

export function describeElement(element: Element): PointedElement {
    return {
        selector: selectorOf(element).slice(0, maximumSelectorLength),
        text: (element.textContent ?? '').replace(/\s+/g, ' ').trim().slice(0, maximumTextLength),
        tag: element.tagName.toLowerCase().slice(0, maximumTagLength),
    };
}

export function installFeedbackPointing(win: FeedbackWindow): (() => void) | undefined {
    const origin = framingOrigin(win);
    if (!origin) return undefined;
    const parent = win.parent as { postMessage(message: unknown, targetOrigin: string): void };
    let pointing = false;

    const stop = () => {
        if (!pointing) return;
        pointing = false;
        win.document.removeEventListener('click', onClick, true);
    };

    const onClick = (event: { target: unknown; preventDefault(): void; stopPropagation(): void }) => {
        const target = event.target as Element | null;
        if (!target || typeof target.tagName !== 'string') return;
        event.preventDefault();
        event.stopPropagation();
        stop();
        parent.postMessage({ type: pointedMessage, element: describeElement(target) }, origin);
    };

    const onMessage = (event: { origin: string; source: unknown; data: unknown }) => {
        if (event.origin !== origin || event.source !== win.parent) return;
        const type = (event.data as { type?: unknown } | null)?.type;
        if (type === pointMessage && !pointing) {
            pointing = true;
            win.document.addEventListener('click', onClick, true);
        } else if (type === stopMessage) {
            stop();
        }
    };

    const onKeyDown = (event: { key: string }) => {
        if (event.key === 'Escape') stop();
    };

    win.addEventListener('message', onMessage);
    win.addEventListener('keydown', onKeyDown, true);
    return () => {
        stop();
        win.removeEventListener('message', onMessage);
        win.removeEventListener('keydown', onKeyDown, true);
    };
}
