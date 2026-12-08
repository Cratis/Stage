// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { createContext, useContext, useMemo } from 'react';
import type { ReactNode } from 'react';
import type { ExternalComponent, SceneElement } from '@cratis/scene.model';
import { selectableRowsOf, selectedRowsOf, shownRecordRowsOf } from './StageCommandForm';
import { useStageData } from './stageData';
import { dataComponent } from './stageDataSources';
import { isBoardComponent } from './stageBoardSelection';
import { isRowMenuAction } from './stageRowMenuActions';
import { ScreenRowMenuActionsContext, useRowMenuSubject } from './stageRowMenuContext';
export { useScreenRowMenuActions } from './stageRowMenuContext';

/**
 * The row-source scopes of one screen, including tables and board card queries nested in its slots. An outlet belongs to another screen, so its children are not visited.
 *
 * @param element The composed screen.
 * @returns The distinct source scopes, in first-use order, matching the queries and components that publish selectable rows.
 */
export function screenTablesOf(element: SceneElement): string[] {
    const tables = new Set<string>();
    const visit = (node: SceneElement): void => {
        const component = node as ExternalComponent;
        if (component.componentName === 'core:slot') return;
        rowScopesOf(component).forEach(scope => tables.add(scope));
        for (const children of Object.values(component.slots ?? {})) children.forEach(visit);
    };
    visit(element);
    return [...tables];
}

function rowScopesOf(component: ExternalComponent): string[] {
    if (component.componentName === 'core:table') return [component.id];
    if (!isBoardComponent(component.componentName)) return [];
    const cards = component.properties.cards as { kind?: string; query?: unknown } | undefined;
    const query = cards?.kind === 'queryResult' && typeof cards.query === 'string' ? [`binding:${cards.query}`] : [];
    return [component.id, ...query];
}

/**
 * The scope of the one record a screen shows - a `data` declaration that reads a single record, as a record page does - so an action on the screen
 * acts on that record. Two such declarations name no single record, and a screen that reads a collection shows none.
 *
 * @param element The composed screen.
 * @returns The scope the record's query publishes its rows under, or nothing when the screen does not show exactly one record.
 */
export function screenRecordOf(element: SceneElement): string | undefined {
    const scopes = new Set<string>();
    const visit = (node: SceneElement): void => {
        const component = node as ExternalComponent;
        if (component.componentName === 'core:slot') return;
        const typeName = component.properties?.typeName;
        if (component.componentName === dataComponent && component.properties?.isCollection === false && typeof typeName === 'string' && typeName.length > 0) scopes.add(`data:${typeName}`);
        for (const children of Object.values(component.slots ?? {})) children.forEach(visit);
    };
    visit(element);
    return scopes.size === 1 ? [...scopes][0] : undefined;
}

const ScreenTablesContext = createContext<ReadonlySet<string> | undefined>(undefined);
const ScreenRecordContext = createContext<string | undefined>(undefined);
/** Groups actions only when their row source is unambiguous; otherwise preserves the inline fallback. */
export function screenRowMenuActionsOf(element: SceneElement): ExternalComponent[] {
    const components = screenComponentsOf(element);
    if (components.filter(component => component.componentName === 'core:table').length !== 1) return [];
    return components.filter(isRowMenuAction);
}

function screenComponentsOf(element: SceneElement): ExternalComponent[] {
    const component = element as ExternalComponent;
    if (component.componentName === 'core:slot') return [];
    return [component, ...Object.values(component.slots ?? {}).flatMap(children => children.flatMap(screenComponentsOf))];
}

/** Limits action selection and hidden form identifiers to the tables and boards of this screen, independently of other screens on the page. */
export function StageScreenTables({ element, outputScope, children }: { element: SceneElement; outputScope?: string; children: ReactNode }) {
    const tables = useMemo(() => new Set(screenTablesOf(element).flatMap(source => outputScope ? [source, `${outputScope}:${source}`] : [source])), [element, outputScope]);
    const actions = useMemo(() => screenRowMenuActionsOf(element), [element]);
    const record = useMemo(() => screenRecordOf(element), [element]);
    return <ScreenTablesContext.Provider value={tables}><ScreenRecordContext.Provider value={record}><ScreenRowMenuActionsContext.Provider value={actions}>{children}</ScreenRowMenuActionsContext.Provider></ScreenRecordContext.Provider></ScreenTablesContext.Provider>;
}

/** Preserves the page-wide selection of a confirmation decision and its form after leaving the list screen. */
export function StagePageRows({ children }: { children: ReactNode }) {
    return <ScreenTablesContext.Provider value={undefined}><ScreenRecordContext.Provider value={undefined}><ScreenRowMenuActionsContext.Provider value={[]}>{children}</ScreenRowMenuActionsContext.Provider></ScreenRecordContext.Provider></ScreenTablesContext.Provider>;
}

/**
 * The rows a person could select and has selected in this screen's tables and boards, each carrying the entity keys the command form recognizes.
 * Only a board's card query admits a `binding:` source; unrelated bindings, `data:` declarations and other screens cannot gate an action or fill its identifier.
 * Without a screen provider, direct consumers retain the page-wide behavior. On a screen that shows one record, the record is the selection until a row is selected.
 */
export function useScreenRows(): { selectableRows: Record<string, unknown>[]; selectedRows: Record<string, unknown>[] } {
    const tables = useContext(ScreenTablesContext);
    const record = useContext(ScreenRecordContext);
    const { queries, selections } = useStageData();
    const row = useRowMenuSubject();
    return useMemo(() => {
        if (row) return { selectableRows: [row], selectedRows: [row] };
        const scopedQueries = tables ? Object.fromEntries(Object.entries(queries).filter(([scope]) => tables.has(scope) || scope === record)) : queries;
        const scopedSelections = tables ? Object.fromEntries(Object.entries(selections).filter(([scope]) => tables.has(scope))) : selections;
        const selected = selectedRowsOf(scopedSelections, scopedQueries);
        // Nothing selected on a screen that shows one record: the action is about that record, as if it were the one row selected.
        return { selectableRows: selectableRowsOf(scopedQueries), selectedRows: selected.length === 0 && record ? shownRecordRowsOf(queries[record]) : selected };
    }, [queries, selections, tables, record, row]);
}
