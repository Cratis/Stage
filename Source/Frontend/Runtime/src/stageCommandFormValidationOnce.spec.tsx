// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { PrimeReactProvider } from '@primereact/core';
import { FormGenerationMode } from '@cratis/scene.model';
import { RegisteredForm as StageCommandForm, commandResult } from './testing/commands';
import { StageDataProvider } from './stageData';
import { unboundValidationMessages } from './StageCommandForm';
import { element } from './testElements';

const schema = JSON.stringify({ type: 'object', required: ['ownerId'], properties: { ownerId: { type: 'string' } } });

describe('validation messages of a command form', () => {
    afterEach(() => { vi.unstubAllGlobals(); globalThis.localStorage?.clear(); });

    it('shows a message about a field once, labelled with the field label, and one about no field under the form', async () => {
        const validationResults = [
            { severity: 0, message: 'Owner id is required', members: ['ownerId'] },
            { severity: 0, message: 'The pet needs an owner', members: [] },
        ];
        vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: true, json: async () => commandResult({ isSuccess: false, isValid: false, validationResults }) }));

        render(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { AddPet: '/api/pets/add' }, queries: {} }} locale='en' locales={['en']} screen='Pets'>
                    <StageCommandForm element={element('add-pet', 'Stage:commandForm', { command: 'AddPet', label: 'Add pet', schema, generationMode: FormGenerationMode.Auto })} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );
        fireEvent.change(screen.getByLabelText('Owner id'), { target: { value: 'o-1' } });
        fireEvent.click(screen.getByRole('button', { name: 'Add pet' }));

        await waitFor(() => expect(screen.getAllByText('The pet needs an owner')).toHaveLength(1));
        // Arc also gives the field a screen-reader-only copy of its error; that is not a second visible message.
        const visible = screen.getAllByText('Owner id is required').filter(node => !node.classList.contains('cratis-field-sr-only'));
        expect(visible).toHaveLength(1);
        expect(visible[0].closest('.stage-command-form__field')).not.toBeNull();
        expect(screen.queryByText(/ownerId is required/)).toBeNull();
    });

    it('shows the first message about a field inline and every further one below the form', async () => {
        const validationResults = [
            { severity: 0, message: 'Owner id is required', members: ['ownerId'] },
            { severity: 0, message: 'Owner id is unknown', members: ['ownerId.Value'] },
        ];
        vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: true, json: async () => commandResult({ isSuccess: false, isValid: false, validationResults }) }));

        render(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { AddPet: '/api/pets/add' }, queries: {} }} locale='en' locales={['en']} screen='Pets'>
                    <StageCommandForm element={element('add-pet', 'Stage:commandForm', { command: 'AddPet', label: 'Add pet', schema, generationMode: FormGenerationMode.Auto })} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );
        fireEvent.change(screen.getByLabelText('Owner id'), { target: { value: 'o-1' } });
        fireEvent.click(screen.getByRole('button', { name: 'Add pet' }));

        await waitFor(() => expect(screen.getAllByText('Owner id is unknown').filter(node => node.classList.contains('stage-form-error'))).toHaveLength(1));
        const inline = screen.getAllByText('Owner id is required').filter(node => !node.classList.contains('cratis-field-sr-only'));
        expect(inline).toHaveLength(1);
        expect(inline[0].classList.contains('stage-form-error')).toBe(false);
    });

    it('shows each message about a reference the address supplies once, since its picker is hidden', async () => {
        const referenceSchema = JSON.stringify({ type: 'object', required: ['ownerId', 'name'], properties: {
            ownerId: { type: 'string', 'x-reference': { query: 'Owners', value: 'ownerId', label: 'name' } },
            name: { type: 'string' },
        } });
        const validationResults = [
            { severity: 0, message: 'Owner is archived', members: ['ownerId'] },
            { severity: 0, message: 'Owner is not yours', members: ['ownerId'] },
        ];
        vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: true, json: async () => commandResult({ isSuccess: false, isValid: false, validationResults }) }));

        render(
            <PrimeReactProvider>
                <StageDataProvider routes={{ commands: { AddPet: '/api/pets/add' }, queries: {} }} parameters={{ ownerId: 'o-1' }} locale='en' locales={['en']} screen='Pets'>
                    <StageCommandForm element={element('add-pet', 'Stage:commandForm', { command: 'AddPet', label: 'Add pet', schema: referenceSchema, generationMode: FormGenerationMode.Auto })} />
                </StageDataProvider>
            </PrimeReactProvider>,
        );
        expect(screen.queryByLabelText('Owner id')).toBeNull();
        fireEvent.change(screen.getByLabelText('Name'), { target: { value: 'Rex' } });
        fireEvent.click(screen.getByRole('button', { name: 'Add pet' }));

        await waitFor(() => expect(screen.getAllByText('Owner is not yours')).toHaveLength(1));
        expect(screen.getAllByText('Owner is archived')).toHaveLength(1);
        expect(screen.queryAllByText('Owner is not yours').filter(node => node.classList.contains('stage-form-error'))).toHaveLength(0);
    });

    it('keeps only the further messages about a rendered field, since Arc lists those about no field', () => {
        const fields = [{ name: 'ownerId' }, { name: 'address', sourceProperty: 'shipTo' }];

        expect(unboundValidationMessages(fields, [
            { message: 'a', members: ['ownerId'] },
            { message: 'b', members: ['shipTo.City'] },
            { message: 'c', members: ['other'] },
            { message: 'c', members: undefined },
            { message: 'd', members: ['ownerId'] },
        ])).toEqual(['d']);
    });
});
