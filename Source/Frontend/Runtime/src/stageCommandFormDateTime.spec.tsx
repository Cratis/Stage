// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import { afterAll, afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { render } from './testing/render';
import { RegisteredForm, commandResult } from './testing/commands';
import { StageDataProvider } from './stageData';
import { element } from './testElements';

const schema = JSON.stringify({
    type: 'object',
    properties: {
        at: { type: 'string', format: 'date-time' },
        visit: { type: 'object', required: ['at'], properties: { at: { type: 'string', format: 'date-time' } } },
    },
});

function view(fields: string[]) {
    return render(
        <StageDataProvider routes={{ commands: { Schedule: '/api/schedule' }, queries: {} }} locale='en' locales={['en']} screen='Schedule'>
            <RegisteredForm element={element('schedule', 'Stage:commandForm', { command: 'Schedule', label: 'Schedule', schema, generationMode: 'manual', fields: fields.map(name => ({ name, label: name })) })} />
        </StageDataProvider>);
}

function press(button: HTMLElement) {
    fireEvent.pointerDown(button, { pointerType: 'mouse', button: 0 });
    fireEvent.mouseDown(button, { button: 0 });
    fireEvent.pointerUp(button, { pointerType: 'mouse', button: 0 });
    fireEvent.mouseUp(button, { button: 0 });
    fireEvent.click(button);
}

describe('a command form with a date-time', () => {
    const zone = process.env.TZ;
    beforeAll(() => { process.env.TZ = 'America/Los_Angeles'; expect(new Date(2026, 11, 31, 10, 30).getTimezoneOffset()).toBe(480); });
    afterAll(() => { if (zone === undefined) delete process.env.TZ; else process.env.TZ = zone; });
    afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); });

    async function posted(fetched: ReturnType<typeof vi.fn>) {
        await waitFor(() => expect(fetched).toHaveBeenCalledOnce());
        return JSON.parse(String((fetched.mock.calls[0][1] as RequestInit).body));
    }

    function typeInto(segment: HTMLElement, text: string) {
        segment.focus();
        for (const character of text) fireEvent(segment, new InputEvent('beforeinput', { data: character, inputType: 'insertText', bubbles: true, cancelable: true }));
    }

    it('should send the nested local time 2026-12-31 8:30 PM as the UTC instant 2027-01-01T04:30:00.0000000Z and show the local time back', async () => {
        const fetched = vi.fn().mockResolvedValue({ ok: true, json: async () => commandResult() });
        vi.stubGlobal('fetch', fetched);
        view(['visit']);

        const group = within(screen.getByRole('group', { name: 'visit' }));
        for (const [name, text] of [['month', '12'], ['day', '31'], ['year', '2026'], ['hour', '08'], ['minute', '30'], ['AM/PM', 'P']])
            typeInto(group.getByRole('spinbutton', { name: new RegExp(`^${name}`) }), text);
        await waitFor(() => expect(group.getByRole('spinbutton', { name: /^hour/ }).textContent).toBe('8'));
        expect(group.getByRole('spinbutton', { name: /^minute/ }).textContent).toBe('30');
        expect(group.getByRole('spinbutton', { name: /^AM\/PM/ }).textContent).toBe('PM');
        fireEvent.click(screen.getByRole('button', { name: 'Schedule' }));

        expect((await posted(fetched)).visit.at).toBe('2027-01-01T04:30:00.0000000Z');
    });

    it('should send a calendar-picked date-time as a canonical UTC instant on the picked local day', async () => {
        const fetched = vi.fn().mockResolvedValue({ ok: true, json: async () => commandResult() });
        vi.stubGlobal('fetch', fetched);
        view(['at']);

        const field = document.querySelector('[data-field="at"]') as HTMLElement;
        press(within(field).getByRole('button', { name: /Open calendar/ }));
        const calendar = await screen.findByRole('grid');
        press(within(calendar).getAllByRole('button').find(button => button.textContent === '15' && button.getAttribute('aria-disabled') !== 'true')!);
        fireEvent.blur(field);
        press(screen.getByRole('button', { name: 'Schedule' }));

        const body = await posted(fetched);
        expect(body.at).toMatch(/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{7}Z$/);
        expect(new Date(body.at).getDate()).toBe(15);
    });
});
