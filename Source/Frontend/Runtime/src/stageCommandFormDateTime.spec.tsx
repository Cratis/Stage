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

    it.each([
        ['2026-12-31T20:30', '2027-01-01T04:30:00.0000000Z', '2026-12-31T20:30'],
        ['2026-12-31T20:30:45', '2027-01-01T04:30:45.0000000Z', '2026-12-31T20:30:45'],
    ])('should send the nested local time %s as the UTC instant %s and show the local time back', async (typed, wire, shown) => {
        const fetched = vi.fn().mockResolvedValue({ ok: true, json: async () => commandResult() });
        vi.stubGlobal('fetch', fetched);
        view(['visit']);

        const input = within(screen.getByRole('group', { name: 'visit' })).getByLabelText('At') as HTMLInputElement;
        fireEvent.change(input, { target: { value: typed } });
        await waitFor(() => expect(input.value).toBe(shown));
        fireEvent.click(screen.getByRole('button', { name: 'Schedule' }));

        expect((await posted(fetched)).visit.at).toBe(wire);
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
