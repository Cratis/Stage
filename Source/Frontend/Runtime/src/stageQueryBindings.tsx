// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { useMemo } from 'react';
import type { ExternalComponent, SceneElement } from '@cratis/scene.model';
import { readableValue } from './readableValue';
import { dataComponent, fixedDataFilters, titleFromProperty } from './stageDataSources';
import { useStageData, useStageQuery } from './stageData';
import { useStageFilterArguments } from './stageSceneRouting';
import { usePublishScreenTitle, useStageScreenTitleKey } from './StageScreenTitle';

/**
 * The names of the queries an element tree binds property values to - `{ kind: 'queryResult', query, path }` - wherever it is
 * placed: a count in the shell's topbar, a figure in a template, a value in a screen.
 *
 * @param element The composed screen, shell included.
 * @returns The distinct query names, in first-use order.
 */
export function queryBindingNames(element: SceneElement): string[] {
    const names = new Set<string>();
    const visitValue = (value: unknown): void => {
        if (Array.isArray(value)) {
            value.forEach(visitValue);
            return;
        }

        if (value === null || typeof value !== 'object') return;
        const record = value as Record<string, unknown>;
        if (record.kind === 'queryResult' && typeof record.query === 'string' && record.query.length > 0) {
            names.add(record.query);
            return;
        }

        Object.values(record).forEach(visitValue);
    };
    const visit = (node: SceneElement): void => {
        const component = node as ExternalComponent;
        if (component.properties) Object.values(component.properties).forEach(visitValue);
        for (const children of Object.values(component.slots ?? {})) children.forEach(visit);
    };

    visit(element);
    return [...names];
}

/** A modeled `data` declaration: the read model a screen shows, the query that reads it and the parameter that query is read by. */
export interface StageDataSource {
    typeName: string;
    query: string;
    by?: string;
    route?: string;
    filters?: Record<string, unknown>;
    titleFrom?: string;
}

/**
 * The `data` declarations of an element tree - `data BasketSize via query GetBasketSize by id` - that a table or summary shows a read model through.
 *
 * @param element The composed screen.
 * @returns One source for each read model, in first-use order.
 */
export function dataSourcesOf(element: SceneElement): StageDataSource[] {
    const sources = new Map<string, StageDataSource>();
    const text = (component: ExternalComponent, name: string) => {
        const value = component.properties?.[name];
        return typeof value === 'string' && value.length > 0 ? value : undefined;
    };
    const visit = (node: SceneElement): void => {
        const component = node as ExternalComponent;
        if (component.componentName === dataComponent) {
            const typeName = text(component, 'typeName');
            const query = text(component, 'query');
            if (typeName && query && !sources.has(typeName)) {
                const filters = fixedDataFilters(component);
                const titleFrom = titleFromProperty(component);
                sources.set(typeName, { typeName, query, by: text(component, 'by'), route: text(component, 'route'), ...(filters && { filters }), ...(titleFrom && { titleFrom }) });
            }
        }

        for (const children of Object.values(component.slots ?? {})) children.forEach(visit);
    };

    visit(element);
    return [...sources.values()];
}

/**
 * Reads the query a `data` declaration names and publishes its rows under the read model's name, which is where a summary looks them up.
 * With `publish` off it only supplies the title, so the rows another screen reads of the same read model stay as they are.
 */
function BoundData({ source, titleKey, publish = true }: { source: StageDataSource; titleKey?: string; publish?: boolean }) {
    const { routes, routesReady, parameters, session } = useStageData();

    // The key a declaration is read by is the address's parameter, or - for a screen about the session's own basket - the session's identity of that name.
    const argument = source.by ? (source.filters?.[source.by] ?? (parameters[source.by] || session[source.by])) : undefined;
    // A declaration with no `by` reads the query as the session sees it: narrowed by the identities the session and the address carry, when the query filters by them.
    // The filters on the page narrow the query by the parameters they set.
    const filters = useStageFilterArguments(source.query);
    const queryArguments = useMemo(() => ({ ...filters, ...(source.by ? (argument !== undefined ? { [source.by]: argument } : {}) : { ...session, ...parameters }), ...source.filters }), [argument, filters, parameters, session, source.by, source.filters]);
    const ready = routesReady && (!source.by || !!argument || source.filters?.[source.by] !== undefined);
    const { rows, loading, error } = useStageQuery({
        scope: `data:${source.typeName}`,
        name: source.query,
        alias: source.typeName,
        route: routes?.queries?.[source.query] ?? source.route,
        arguments: queryArguments,
        ready,
        list: true,
        publish,
    });
    const title = ready && !loading && !error && source.titleFrom && rows.length === 1 ? readTitle(rows[0], source.titleFrom) : undefined;
    usePublishScreenTitle(titleKey, title);
    return null;
}

function readTitle(item: Record<string, unknown>, path: string): string | undefined {
    let value: unknown = item;
    for (const part of path.split('.')) {
        if (value === null || typeof value !== 'object' || !Object.hasOwn(value, part)) return undefined;
        value = (value as Record<string, unknown>)[part];
    }
    if (typeof value === 'boolean') return readableValue(value);
    return typeof value === 'string' || typeof value === 'number' ? String(value).trim() || undefined : undefined;
}

/** Reads one query and publishes its rows, so every binding to it - wherever on the page - resolves against them. */
function BoundQuery({ name }: { name: string }) {
    const { routes, routesReady, parameters, session } = useStageData();

    // What the session and the address carry narrows the query - the shopper's own basket - when the query filters by it; a query that does not ignores it.
    const filters = useStageFilterArguments(name);
    const queryArguments = useMemo(() => ({ ...filters, ...session, ...parameters }), [filters, parameters, session]);
    useStageQuery({ scope: `binding:${name}`, name, route: routes?.queries?.[name], arguments: queryArguments, ready: routesReady, list: true });
    return null;
}

/**
 * Runs the queries that element properties are bound to.
 *
 * A table reads its own read model; a property bound to a query result - the basket count of a storefront's topbar - and a summary
 * of a `data` declaration have no table to read it, so without this they would stay empty. Each distinct query is read once, follows
 * the refresh a command triggers (so the count changes after an add to basket), and publishes its rows next to every other query's;
 * a `data` declaration's rows are published under the read model's name, as a list.
 *
 * @param props.element The composed screen.
 * @returns Nothing visible.
 */
export function StageQueryBindings({ element, publishTitle = false }: { element: SceneElement; publishTitle?: boolean }) {
    const screenKey = useStageScreenTitleKey();
    const names = useMemo(() => queryBindingNames(element), [element]);
    const sources = useMemo(() => dataSourcesOf(element), [element]);
    return (
        <>
            {names.map(name => <BoundQuery key={name} name={name} />)}
            {sources.map(source => {
                const titleKey = publishTitle && source.titleFrom ? screenKey : undefined;
                return <BoundData key={titleKey ? titleSourceKey(source, titleKey) : source.typeName} source={source} titleKey={titleKey} />;
            })}
        </>
    );
}

/**
 * Reads only the loaded title of a screen that shares the data scope of the page it is placed on, and publishes no rows to that scope.
 *
 * @param props.element The placed screen.
 * @returns Nothing visible.
 */
export function StageTitleBinding({ element }: { element: SceneElement }) {
    const titleKey = useStageScreenTitleKey();
    const sources = useMemo(() => dataSourcesOf(element).filter(source => source.titleFrom), [element]);
    return <>{sources.map(source => <BoundData key={titleSourceKey(source, titleKey)} source={source} titleKey={titleKey} publish={false} />)}</>;
}

function titleSourceKey(source: StageDataSource, titleKey: string): string {
    return JSON.stringify([source.typeName, titleKey, source.query, source.titleFrom]);
}
