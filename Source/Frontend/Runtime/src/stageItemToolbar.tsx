// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { useState } from 'react';
import { BindingSourceKind, type ActionInputChoice, type ActionInputParameter, type BindingExpression, type ExternalComponent } from '@cratis/scene.model';
import type { InteractionHandlers } from '@cratis/scene.react';
import { useStageCommandExecutor } from './commandExecutor';
import { subjectInputValues } from './stageActionSubject';
import { useStageData, type StageDataState } from './stageData';
import { asCommandValue, humanize, missingMember, type SchemaProperty } from './stageFormSchema';
import { StageActionTrigger } from './stageRowMenuActions';

export function toolbarChoiceSchema(element: ExternalComponent, command: string, schemas: Record<string, string> | undefined) {
    const choices = element.properties.choices as ActionInputChoice[] | undefined;
    if (!choices?.length) return undefined;
    return schemas?.[[command, ...choices.flatMap(choice => [choice.property, choice.query, choice.show])].join('|')];
}

function supplied(value: unknown): boolean {
    return value !== undefined && value !== null && value !== '';
}

/** Bind only inputs actually supplied; a missing value on the selected row still needs a field. */
export function itemToolbarAction(element: ExternalComponent, schema: SchemaProperty[], row: Record<string, unknown>, data: StageDataState) {
    const parameters = (element.properties.inputParameters ?? []) as ActionInputParameter[];
    const bound = new Map(Object.entries(subjectInputValues(element, row)));
    for (const { name, binding } of parameters) bound.set(name, toolbarBinding(binding, row, data));

    const values: Record<string, unknown> = {};
    const fields = schema.flatMap(property => {
        const { name } = property;
        const value = bound.get(name);
        if (supplied(value) && !missingMember(property, value, humanize(name))) {
            values[name] = asCommandValue(property, value);
            return [];
        }
        return [{ name, label: humanize(name) }];
    });
    return { ...element, properties: { ...element.properties, fields, generationMode: 'manual', subjectValues: values } };
}

function toolbarBinding(binding: BindingExpression, row: Record<string, unknown>, data: StageDataState): unknown {
    if ((binding.kind && binding.kind !== BindingSourceKind.DataContext) || !binding.path.startsWith('item.')) return data.resolveBinding(binding);

    return binding.path.slice(5).split('.').reduce<unknown>((value, segment) =>
        value && typeof value === 'object' && Object.hasOwn(value, segment) ? Reflect.get(value, segment) : undefined, row);
}

export function BoundToolbarCommand({ id, command, label, values, interactions }: {
    id: string;
    command: string;
    label: string;
    values: Record<string, unknown>;
    interactions?: InteractionHandlers;
}) {
    const execute = useStageCommandExecutor();
    const { refreshAfterCommand } = useStageData();
    const [running, setRunning] = useState(false);
    const [messages, setMessages] = useState<string[]>([]);
    const submit = async () => {
        setRunning(true);
        setMessages([]);
        try {
            const outcome = await execute(command, values);
            if (outcome.isSuccess) refreshAfterCommand();
            else setMessages(outcome.messages);
        } catch (error) {
            setMessages([error instanceof Error ? error.message : String(error)]);
        } finally {
            setRunning(false);
        }
    };
    return <>
        <StageActionTrigger id={id} sceneId={id} label={label} loading={running} interactions={interactions} onClick={submit} />
        {messages.map(message => <p key={message} role='alert' className='stage-form-error'>{message}</p>)}
    </>;
}
