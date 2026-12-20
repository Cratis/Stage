// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { beforeEach, describe, expect, it, vi } from 'vitest';
import { installFeedbackPointing, type FeedbackWindow } from '../pointFeedback';

const host = 'https://studio.example';

function framed(options: { framed?: boolean; ancestor?: string; referrer?: string } = {}) {
    const listeners: Record<string, ((event: any) => void)[]> = {};
    const documentListeners: Record<string, ((event: any) => void)[]> = {};
    const parent = { postMessage: vi.fn() };
    const win: any = {
        document: {
            referrer: options.referrer ?? `${host}/review/1`,
            addEventListener: (type: string, l: any) => (documentListeners[type] ??= []).push(l),
            removeEventListener: (type: string, l: any) => { documentListeners[type] = (documentListeners[type] ?? []).filter(x => x !== l); },
        },
        location: { ancestorOrigins: options.ancestor ? [options.ancestor] : undefined },
        addEventListener: (type: string, l: any) => (listeners[type] ??= []).push(l),
        removeEventListener: (type: string, l: any) => { listeners[type] = (listeners[type] ?? []).filter(x => x !== l); },
    };
    win.parent = options.framed === false ? win : parent;
    return {
        win: win as FeedbackWindow,
        parent,
        message: (data: unknown, origin = host, source: unknown = parent) => listeners.message?.forEach(l => l({ origin, source, data })),
        key: (key: string) => listeners.keydown?.forEach(l => l({ key })),
        click: (target: unknown) => {
            const event = { target, preventDefault: vi.fn(), stopPropagation: vi.fn() };
            documentListeners.click?.forEach(l => l(event));
            return event;
        },
    };
}

function button(text: string, tag = 'button') {
    const root = document.createElement('div');
    const element = document.createElement(tag);
    element.textContent = text;
    root.appendChild(element);
    document.body.replaceChildren(root);
    return element;
}

describe('a framing host asking the page to point', () => {
    beforeEach(() => { document.body.replaceChildren(); });

    it('is not active when the page is not framed', () => {
        expect(installFeedbackPointing(framed({ framed: false }).win)).toBeUndefined();
    });

    it('answers a point request from the framing origin with the clicked element, to that origin only', () => {
        const f = framed();
        installFeedbackPointing(f.win);
        f.message({ type: 'studio.feedback.point' });
        const event = f.click(button('Save'));
        expect(event.preventDefault).toHaveBeenCalled();
        expect(f.parent.postMessage).toHaveBeenCalledWith({ type: 'studio.feedback.pointed', element: { selector: 'html > body > div > button', text: 'Save', tag: 'button' } }, host);
    });

    it('takes the framing origin from the ancestor origins when the browser provides them', () => {
        const f = framed({ ancestor: 'https://other.example', referrer: `${host}/x` });
        installFeedbackPointing(f.win);
        f.message({ type: 'studio.feedback.point' }, host);
        expect(f.click(button('a')).preventDefault).not.toHaveBeenCalled();
        f.message({ type: 'studio.feedback.point' }, 'https://other.example');
        f.click(button('a'));
        expect(f.parent.postMessage).toHaveBeenCalledWith(expect.anything(), 'https://other.example');
    });

    it.each([
        ['another origin', 'https://evil.example', undefined],
        ['a source that is not the framing window', host, {}],
    ])('refuses a point request from %s', (_, origin, source) => {
        const f = framed();
        installFeedbackPointing(f.win);
        f.message({ type: 'studio.feedback.point' }, origin, source ?? f.parent);
        f.click(button('Save'));
        expect(f.parent.postMessage).not.toHaveBeenCalled();
    });

    it('is inactive when the framing origin cannot be determined', () => {
        expect(installFeedbackPointing(framed({ referrer: '' }).win)).toBeUndefined();
    });

    it('truncates the selector, text and tag', () => {
        const f = framed();
        installFeedbackPointing(f.win);
        f.message({ type: 'studio.feedback.point' });
        let deep: HTMLElement = document.body;
        for (let i = 0; i < 60; i++) {
            const child = document.createElement('section');
            deep.append(document.createElement('section'), child);
            deep = child;
        }
        deep.textContent = 'x'.repeat(500);
        f.click(deep);
        const element = f.parent.postMessage.mock.calls[0][0].element;
        expect(element.selector).toHaveLength(300);
        expect(element.text).toHaveLength(200);
        const long = { tagName: 'T'.repeat(100), textContent: '', nodeType: 1, id: '', parentElement: null };
        f.message({ type: 'studio.feedback.point' });
        f.click(long);
        expect(f.parent.postMessage.mock.calls[1][0].element.tag).toHaveLength(40);
    });

    it.each([
        ['a stop message', (f: ReturnType<typeof framed>) => f.message({ type: 'studio.feedback.stop' })],
        ['Escape', (f: ReturnType<typeof framed>) => f.key('Escape')],
    ])('stops pointing on %s', (_, stop) => {
        const f = framed();
        installFeedbackPointing(f.win);
        f.message({ type: 'studio.feedback.point' });
        stop(f);
        f.click(button('Save'));
        expect(f.parent.postMessage).not.toHaveBeenCalled();
    });

    it('does not stop on a stop message from another origin', () => {
        const f = framed();
        installFeedbackPointing(f.win);
        f.message({ type: 'studio.feedback.point' });
        f.message({ type: 'studio.feedback.stop' }, 'https://evil.example');
        f.click(button('Save'));
        expect(f.parent.postMessage).toHaveBeenCalledTimes(1);
    });
});
