// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import type { ComponentType, ReactNode } from 'react';

/** A row a Stage table is about to show, and where it is shown. */
export interface StageTableRow {
    /** The screen the table is placed on, or the dialog when it is shown in one. */
    screen: string;

    /** The name of the read model the table lists, when the table declares one. */
    readModel?: string;

    /** The values of the row. */
    row: Readonly<Record<string, unknown>>;
}

/** Gives a table row one or more CSS classes, or none. */
export type StageRowClass = (row: StageTableRow) => string | undefined;

/** What a field wrapper is told about the command form field it wraps. */
export interface StageFieldWrapperProps {
    /** The name of the command the form executes. */
    command: string;

    /** The name of the command property the field edits. */
    field: string;

    /** The field itself, with its label and validation message. The wrapper has to render it. */
    children: ReactNode;
}

/** How an application customizes what the Stage's own tables and forms look like. */
export interface StagePresentation {
    rowClass?: StageRowClass;
    fieldWrapper?: ComponentType<StageFieldWrapperProps>;
}

let current: StagePresentation = {};

/** Replaces the presentation. The application's customizations are loaded once, before React renders. */
export function registerStagePresentation(presentation: StagePresentation): void {
    current = presentation;
}

/** The presentation the application's customizations registered. */
export function stagePresentation(): StagePresentation {
    return current;
}

/** The CSS classes the application gives a row. A provider that fails leaves the row without any. */
export function stageRowClass(row: StageTableRow): string | undefined {
    try {
        return current.rowClass?.(row);
    } catch (error) {
        console.error('The row class provider of the customizations failed.', error);
        return undefined;
    }
}
