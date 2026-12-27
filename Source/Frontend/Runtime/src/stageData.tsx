// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react';
import type React from 'react';
import { BindingSourceKind, type BindingExpression } from '@cratis/scene.model';
import { ArcContext } from '@cratis/arc.react';
import { ObservableQueryFor, type QueryResult } from '@cratis/arc/queries';
import { applyQueryChangeSet } from './applyQueryChangeSet';
import { NotAvailable, Suspended } from '@cratis/arc/availability';
import { registeredQuery, performQuery, subscribeQuery } from './queryExecutor';
import { createBindingResolver, resolveArgumentSource, validateBindingExpression } from '@cratis/scene.engine';
import type { StageRoutes } from './stageRoutes';
import { coreComponents, createBrowserDispatcher, InteractionScope, useInteractionScope, type RegisteredComponentProps } from '@cratis/scene.react';
import type { ExternalComponent } from '@cratis/scene.model';
import { sessionIdentities } from './stageSession';
import { useStageCommandExecutor } from './commandExecutor';
import { navigateToScreen } from './stageNavigation';
import { screenplayGuardBinding } from './screenplayGuard';
import { useQueryRegistry } from './queryRegistry';

const DATA_CHANGED = 'cratis.stage.data-changed';
const AwaitingQueryContext = createContext<() => () => void>(() => () => undefined);
const SceneGuardedAction = coreComponents['core:guarded-action'];

/** Whether the component uses Scene's guarded-action contract. */
export function isGuardedAction(element: ExternalComponent): boolean {
    return element.componentName === 'core:guarded-action' ||
        (element.componentName === 'core:action' && Array.isArray(element.properties.alternatives));
}

/** Supplies Stage's nearest-data subject to Scene; Scene alone selects and executes the branch. */
export function StageSceneGuardedAction(props: Omit<RegisteredComponentProps, 'slots'> & { slots?: RegisteredComponentProps['slots'] }) {
    const { dispatcher, attachments } = useGuardedActionDispatch();
    const { item, refused, error } = useGuardedActionSubject(props.element);
    if (refused) return <span role='alert'>STAGE-SCENE-ACTION-001: The action's data subject or command scope is unavailable.{error}</span>;
    const itemBinding: BindingExpression = { kind: BindingSourceKind.Literal, path: '', value: item };
    return <InteractionScope dispatcher={dispatcher} attachments={attachments}>
        <SceneGuardedAction {...props} slots={props.slots ?? {}} element={{ ...props.element, properties: { ...props.element.properties, item: itemBinding, alternatives: screenplayGuardBinding({ alternatives: props.element.properties.alternatives }, item).alternatives } }} />
    </InteractionScope>;
}

function useGuardedActionDispatch() {
    const data = useStageData();
    const interaction = useInteractionScope();
    const execute = useStageCommandExecutor();
    const dispatcher = interaction?.dispatcher ?? createBrowserDispatcher({
        executeCommand: async (command, args) => {
            const result = await execute(command, args);
            if (result.isSuccess) data.refreshAfterCommand();
            return { isSuccess: result.isSuccess, response: result.response, validationErrors: result.validationErrors, exceptionMessages: result.messages };
        },
        navigate: (screen, args) => navigateToScreen(screen, Object.fromEntries(Object.entries(args).map(([name, value]) => [name, String(value)]))),
    });
    return { dispatcher, attachments: interaction?.attachments ?? [] };
}

function useGuardedActionSubject(element: ExternalComponent) {
    const data = useStageData();
    const request = guardedSubjectRequest(element, data);
    const result = useStageQuery(request);
    const selection = element.properties.itemSelection === true;
    const rows = selection ? Object.values(data.selections).filter(row => row !== undefined) : result.rows;
    const item = rows.length === 1 ? rows[0] : undefined;
    const absent = !hasQuerySource(request) && !selection;
    return { item, refused: absent || !!result.error, error: result.error };
}

function guardedSubjectRequest(element: ExternalComponent, data: StageDataState): StageQueryRequest {
    const properties = element.properties;
    const query = subjectString(properties.itemQuery);
    const route = data.routes?.queries?.[query ?? ''] ?? subjectString(properties.itemRoute);
    const bindings = isRecord(properties.itemArguments) ? properties.itemArguments : {};
    const args = Object.fromEntries(Object.entries(bindings).map(([name, binding]) => [name, guardedArgument(binding, data.resolveBinding)]));
    return { scope: `${element.id}:item`, name: query, route, arguments: args,
        ready: properties.itemSelection !== true && Object.values(args).every(subjectArgumentReady), publish: false };
}

function subjectString(value: unknown): string | undefined {
    return typeof value === 'string' ? value : undefined;
}

function guardedArgument(binding: unknown, resolve: StageDataState['resolveBinding']): unknown {
    if (!isRecord(binding)) return binding;
    if (binding.kind === 'literal') return binding.value;
    return typeof binding.path === 'string' ? resolve({ path: binding.path }) : binding;
}

function subjectArgumentReady(value: unknown): boolean {
    return value !== undefined && value !== null && value !== '';
}

function hasQuerySource(request: StageQueryRequest): boolean {
    return !!(request.name || request.route);
}

interface QueryState {
    name?: string;

    /** The read model's name, under which the rows are published to the binding scope as well - where a summary looks them up. */
    alias?: string;

    /** The rows are always a list in the binding scope, even when there is one: a path reads `0.count`, never `count`. */
    list?: boolean;
    route: string;
    rows: Record<string, unknown>[];
    loading: boolean;
    error: string;
    arguments: Record<string, unknown>;
}

export interface StageQueryRequest {
    scope: string;
    name?: string;
    route?: string;
    arguments?: Record<string, unknown>;
    ready?: boolean;

    /** Publishes the rows under this name too: the read model a `data` declaration shows, so a summary finds them by it. */
    alias?: string;

    /** Whether the rows are published to bindings as a list always, so a path such as `0.lineCount` reads the same for one row as for many. */
    list?: boolean;

    /**
     * Whether the result is published to the screen's bindings. A query read only to decide something - the item a
     * guard is evaluated against - is not, so it does not show up twice where the screen reads the same query.
     */
    publish?: boolean;
}

export interface StageQueryResult {
    rows: Record<string, unknown>[];
    loading: boolean;

    /**
     * The query has held no rows since it was shown, and a command that just succeeded may still be projecting the one it is waiting for -
     * a list opened right after adding to it. Until the command's reads settle, an empty answer is not yet the answer.
     */
    awaitingCommand: boolean;
    error: string;
    refresh: () => void;
}


export interface StageDataState {
    locale: string;
    locales: string[];
    screen: string;
    routes: StageRoutes | undefined;
    routesReady: boolean;
    sceneCommandSchemas?: Record<string, string>;

    /** The parameters the screen's address carries - and nothing else. */
    parameters: Record<string, string>;

    /**
     * The identities the session acts as, by the name a screen parameter gives them (`basketId`). They are not the screen's parameters: only
     * what reads the session on purpose does - a form populating the identity it does not show, the key a `data` declaration is read by
     * when the address does not carry it (`screen.keys.<name>` in a binding), and the query bindings the session narrows.
     */
    session: Record<string, string>;
    queries: Record<string, QueryState>;
    selected: Record<string, unknown> | undefined;
    selections: Record<string, Record<string, unknown> | undefined>;
    selectRow: (scope: string, row: Record<string, unknown> | undefined) => void;
    clearSelection: (scope: string) => void;
    setState: (key: string, value: unknown) => void;
    setComponentOutput: (componentId: string, path: string, value: unknown) => void;

    /**
     * Takes what the components of one rendered tree publish (a list's selected row, a search box's text) so bindings and interactions elsewhere
     * on the page read it. The screen and a dialog above it are each a tree of their own, so each publishes under its own scope and replaces only
     * what it published before; see `useComponentOutputsPublisher`.
     */
    publishComponentOutputs: (scope: string, outputs: Record<string, Record<string, unknown>>) => void;

    /** Forgets what a rendered tree published, once it is gone - a closed dialog - leaving what every other tree published. */
    withdrawComponentOutputs: (scope: string) => void;

    /** The rows of every query the page has read, by scope and by query name - what a `queryResult` binding resolves against. */
    queryResults: Record<string, unknown>;
    refreshQuery: (query?: string) => void;
    refreshAfterCommand: () => void;

    /** A command succeeded and its queries are still being read again while its projections catch up (see `commandSettleDelays`). */
    settling: boolean;
    resolveBinding: (binding: BindingExpression | string | undefined) => unknown;
    /**
     * Resolves a command argument source the way Scene does: `component.<id>.<output>` reads what another
     * element publishes - such as the `value` an input holds or a table's `selectedItem` - and any other
     * source is a data-context path.
     */
    resolveArgument: (source: string | undefined) => unknown;
    registerQueryResult: (scope: string, state: QueryState | undefined, owner?: symbol) => void;
    refreshVersion: number;
    refreshQueryName?: string;
}

const emptyState: StageDataState = {
    locale: '',
    locales: [],
    screen: '',
    routes: undefined,
    routesReady: true,
    parameters: {},
    session: {},
    queries: {},
    selected: undefined,
    selections: {},
    selectRow: () => undefined,
    clearSelection: () => undefined,
    setState: () => undefined,
    setComponentOutput: () => undefined,
    publishComponentOutputs: () => undefined,
    withdrawComponentOutputs: () => undefined,
    queryResults: {},
    refreshQuery: () => undefined,
    refreshAfterCommand: () => undefined,
    settling: false,
    resolveBinding: () => undefined,
    resolveArgument: () => undefined,
    registerQueryResult: () => undefined,
    refreshVersion: 0,
};

const StageDataContext = createContext<StageDataState>(emptyState);

/** What the bindings of one screen on the page resolve against, besides what every screen on the page shares. */
interface ScreenBindings {
    screen: string;
    parameters: Record<string, string>;
    queries: Record<string, QueryState>;
}

type StageResolvers = Pick<StageDataState, 'resolveBinding' | 'resolveArgument'>;

const StageResolversContext = createContext<(bindings: ScreenBindings) => StageResolvers>(() => emptyState);

/**
 * When, after a command's own refresh, its queries are read again so an asynchronous projection has caught up. A projection under load can take
 * several seconds (Stage#720), so the reads go on for a while; the last delay is how long a list opened after the command waits before it
 * says it is empty.
 */
export const commandSettleDelays = [500, 1500, 3000, 6000, 10000, 15000];

export interface StageDataProviderProps {
    routes: StageRoutes | undefined;
    routesReady?: boolean;
    sceneCommandSchemas?: Record<string, string>;
    parameters?: Record<string, string>;
    locale: string;
    locales: string[];
    screen: string;
    children: React.ReactNode;
}

const noParameters: Record<string, string> = {};

export function StageDataProvider({ routes, routesReady = true, sceneCommandSchemas, parameters: addressParameters = noParameters, locale, locales, screen, children }: StageDataProviderProps) {
    const { queries, registerQueryResult } = useQueryRegistry<QueryState>();
    const [sessionVersion, setSessionVersion] = useState(0);
    const [selections, setSelections] = useState<Record<string, Record<string, unknown> | undefined>>({});
    const [activeSelection, setActiveSelection] = useState<string>();
    const [localState, setLocalState] = useState<Record<string, unknown>>({});
    const [componentOutputState, setComponentOutputState] = useState<Record<string, Record<string, unknown>>>({});
    const [outputContributions, setOutputContributions] = useState<Record<string, Record<string, Record<string, unknown>>>>({});
    const [refreshRequests, setRefreshRequests] = useState<{ query?: string; version: number }>({ version: 0 });

    // What every rendered tree published, as one: the screen's selected row and a dialog's search box resolve side by side.
    const publishedOutputs = useMemo(() => mergedOutputs(outputContributions), [outputContributions]);

    // The address's parameters stay the address's: a session identity reaches only what reads the session on purpose (see `session`).
    const parameters = addressParameters;

    // A command can create the identity it acts as - the shopper's basket - so the session is read again after every command.
    const session = useMemo(() => sessionIdentities(), [sessionVersion]);

    const selectRow = useCallback((scope: string, row: Record<string, unknown> | undefined) => {
        setSelections(current => ({ ...current, [scope]: row }));
        if (row) {
            setActiveSelection(scope);
        } else {
            setActiveSelection(current => current === scope ? undefined : current);
        }
    }, []);

    const clearSelection = useCallback((scope: string) => {
        setSelections(current => ({ ...current, [scope]: undefined }));
        setActiveSelection(current => current === scope ? undefined : current);
    }, []);

    const setComponentOutput = useCallback((componentId: string, path: string, value: unknown) => {
        setComponentOutputState(current => {
            const componentState = isRecord(current[componentId]) ? current[componentId] : {};
            return { ...current, [componentId]: writePath(componentState, path.split('.').filter(Boolean), value) };
        });
    }, []);

    const refreshQuery = useCallback((query?: string) =>
        setRefreshRequests(current => ({ query, version: current.version + 1 })), []);

    const { settling, refreshAfterCommand, registerAwaitingQuery } = useCommandSettlement(refreshQuery, setSessionVersion);

    useEffect(() => {
        const dataChanged = () => refreshQuery();
        const refresh = (event: Event) => refreshQuery((event as CustomEvent<{ query?: string }>).detail?.query);
        globalThis.addEventListener(DATA_CHANGED, dataChanged);
        globalThis.addEventListener('cratis.scene.refresh', refresh);
        return () => {
            globalThis.removeEventListener(DATA_CHANGED, dataChanged);
            globalThis.removeEventListener('cratis.scene.refresh', refresh);
        };
    }, [refreshQuery]);

    const selected = activeSelection ? selections[activeSelection] : undefined;

    // What the bindings of a screen resolve against. A screen placed in a slot resolves against the same page, with its own parameters and rows.
    const resolversFor = useCallback((scoped: ScreenBindings): StageResolvers => {
        const scope = () => bindingScope(selected, scoped.queries, localState, { ...publishedOutputs, ...componentOutputState }, selections);
        const path = (value: string | undefined) => resolvePath(value, selected, selections, scoped.queries, localState, scoped.parameters, screenScopeOf(scoped.screen, session, scoped.parameters), locale, locales);
        return {
            resolveBinding: binding => resolveStageBinding(binding, path, scope),
            resolveArgument: source => source ? resolveArgumentSource(source, scope()) : undefined,
        };
    }, [componentOutputState, locale, locales, localState, publishedOutputs, selected, selections, session]);
    const { resolveBinding, resolveArgument } = useMemo(() => resolversFor({ screen, parameters, queries }), [parameters, queries, resolversFor, screen]);

    const publishComponentOutputs = useCallback((scope: string, outputs: Record<string, Record<string, unknown>>) =>
        setOutputContributions(current => ({ ...current, [scope]: outputs })), []);
    const withdrawComponentOutputs = useCallback((scope: string) => setOutputContributions(current => {
        if (!Object.prototype.hasOwnProperty.call(current, scope)) return current;
        const remaining = { ...current };
        delete remaining[scope];
        return remaining;
    }), []);
    const queryResults = useMemo(() => queryResultsOf(queries), [queries]);

    const state = useMemo<StageDataState>(() => ({
        locale,
        locales,
        screen,
        routes,
        routesReady,
        sceneCommandSchemas,
        parameters,
        session,
        queries,
        selected,
        selections,
        selectRow,
        clearSelection,
        setState: (key, value) => setLocalState(current => writePath(current, key.split('.').filter(Boolean), value)),
        setComponentOutput,
        publishComponentOutputs,
        withdrawComponentOutputs,
        queryResults,
        refreshQuery,
        refreshAfterCommand,
        settling,
        resolveBinding,
        resolveArgument,
        registerQueryResult,
        refreshVersion: refreshRequests.version,
        refreshQueryName: refreshRequests.query,
    }), [clearSelection, locale, locales, queries, refreshAfterCommand, settling, refreshQuery, refreshRequests.query, refreshRequests.version, registerQueryResult, publishComponentOutputs, withdrawComponentOutputs, queryResults, resolveArgument, resolveBinding, routes, routesReady, sceneCommandSchemas, parameters, session, screen, selectRow, selected, selections, setComponentOutput]);

    return (
        <StageDataContext.Provider value={state}>
            <StageResolversContext.Provider value={resolversFor}>
                <AwaitingQueryContext.Provider value={registerAwaitingQuery}>{children}</AwaitingQueryContext.Provider>
            </StageResolversContext.Provider>
        </StageDataContext.Provider>
    );
}

export interface StagePlacedDataProviderProps {
    /** The placed screen. */
    screen: string;

    /** The parameters the placed screen was opened with; the page's stand in for those it was not given. */
    parameters?: Record<string, string>;

    /** The names the placed screen reads its own rows by: the page's rows of the same names are not shown in it. */
    reads: readonly string[];

    /** What reads those rows. They stay in the placed screen, while what a table in `children` reads is shared with the page. */
    readers: React.ReactNode;
    children: React.ReactNode;
}

/**
 * The data of a screen placed on a page without a route of its own. It works with the page - the same selections, commands, tables and
 * component outputs - and has its own parameters and its own rows, so neither screen shows the record of the other.
 */
export function StagePlacedDataProvider({ screen, parameters: opened, reads, readers, children }: StagePlacedDataProviderProps) {
    const page = useStageData();
    const resolversFor = useContext(StageResolversContext);
    const { queries: own, registerQueryResult } = useQueryRegistry<QueryState>();
    const parametersKey = JSON.stringify({ ...page.parameters, ...opened });
    const parameters = useMemo(() => JSON.parse(parametersKey) as Record<string, string>, [parametersKey]);
    const queries = useMemo(() => {
        const names = new Set(reads);
        const shared = Object.entries(page.queries).filter(([, state]) => !state.list || !(names.has(state.name ?? '') || names.has(state.alias ?? '')));
        return { ...Object.fromEntries(shared), ...own };
    }, [own, page.queries, reads]);
    const state = useMemo<StageDataState>(
        () => ({ ...page, screen, parameters, queries, queryResults: queryResultsOf(queries), ...resolversFor({ screen, parameters, queries }) }),
        [page, parameters, queries, resolversFor, screen]);
    const reading = useMemo<StageDataState>(() => ({ ...state, registerQueryResult }), [registerQueryResult, state]);

    return (
        <>
            <StageDataContext.Provider value={reading}>{readers}</StageDataContext.Provider>
            <StageDataContext.Provider value={state}>{children}</StageDataContext.Provider>
        </>
    );
}

// A command answers once its events are appended; a projection applies them afterwards. Chronicle - what a
// generated application runs on - does that asynchronously, so a single refresh right after the answer can
// read the read model one event behind. Reading again once the projection has had time to run is what makes
// the screen show what the command did; a stale response is still discarded by the query's own sequencing.
function useCommandSettlement(refreshQuery: () => void, setSessionVersion: React.Dispatch<React.SetStateAction<number>>) {
    const settleTimers = useRef<ReturnType<typeof setTimeout>[]>([]);
    const commandsSettling = useRef(0);
    const awaitingQueries = useRef(0);
    const tailStops = useRef(new Set<() => void>());
    const [settling, setSettling] = useState(false);
    const registerAwaitingQuery = useCallback(() => {
        awaitingQueries.current += 1;
        return () => {
            awaitingQueries.current -= 1;
            if (awaitingQueries.current === 0) tailStops.current.forEach(stop => stop());
        };
    }, []);
    const refreshAfterCommand = useCallback(() => {
        setSessionVersion(current => current + 1);
        refreshQuery();
        commandsSettling.current += 1;
        setSettling(true);
        settleTimers.current.push(...scheduleCommandReads(refreshQuery, tailStops.current, () => {
            commandsSettling.current -= 1;
            if (commandsSettling.current === 0) setSettling(false);
        }, () => awaitingQueries.current > 0));
    }, [refreshQuery, setSessionVersion]);
    useEffect(() => () => settleTimers.current.forEach(clearTimeout), []);
    return { settling, refreshAfterCommand, registerAwaitingQuery };
}

function scheduleCommandReads(refreshQuery: () => void, tailStops: Set<() => void>, finish: () => void, hasAwaitingQuery: () => boolean) {
    const timers: ReturnType<typeof setTimeout>[] = [];
    const stop = () => {
        timers.forEach(clearTimeout);
        tailStops.delete(stop);
        finish();
    };
    const last = commandSettleDelays[commandSettleDelays.length - 1];
    for (const delay of commandSettleDelays) {
        timers.push(setTimeout(() => {
            refreshQuery();
            if (delay === 3000) {
                tailStops.add(stop);
                if (!hasAwaitingQuery()) stop();
            }
            if (delay === last) stop();
        }, delay));
    }
    return timers;
}

export const useStageData = (): StageDataState => useContext(StageDataContext);

export function useStageQuery(request: StageQueryRequest): StageQueryResult {
    const { refreshQueryName, refreshVersion, registerQueryResult, settling } = useStageData();
    const arc = useContext(ArcContext);
    const publish = request.publish !== false;
    // This instance's identity in the registry: its withdrawals only remove what it still owns.
    const owner = useRef(Symbol('stage-query-publisher')).current;
    const publishResult = useCallback((scope: string, state: QueryState | undefined) => {
        if (publish) registerQueryResult(scope, state, owner);
    }, [owner, publish, registerQueryResult]);
    const ready = request.ready ?? true;
    const active = hasQuerySource(request) && ready;
    const [rows, setRows] = useState<Record<string, unknown>[]>([]);
    const [error, setError] = useState('');

    // A query that will be read is loading from its first render: the read starts in an effect, and nothing has answered yet.
    const [loading, setLoading] = useState(active);
    const [localRefresh, setLocalRefresh] = useState(0);
    const latest = useRef(0);
    const liveOpen = useRef(false);
    const argumentsKey = JSON.stringify(request.arguments ?? {});

    useEffect(() => {
        if (!active) {
            latest.current += 1;
            setRows([]);
            setError('');
            setLoading(false);
            publishResult(request.scope, undefined);
            return;
        }

        const sequence = latest.current + 1;
        latest.current = sequence;
        const abort = new AbortController();
        const queryArguments = JSON.parse(argumentsKey) as Record<string, unknown>;
        const queryType = registeredQuery(request.name ?? '', request.route);
        setLoading(true);
        setError('');

        const failed = (reason: unknown) => {
            if (latest.current !== sequence || abort.signal.aborted) return;
            liveOpen.current = false;
            setRows([]);
            setError(reason instanceof Error ? reason.message : String(reason));
            setLoading(false);
        };
        let previousData: unknown = [];
        const receive = (result: QueryResult<unknown>) => {
            if (latest.current !== sequence || abort.signal.aborted) return;
            const failure = queryFailure(result);
            if (failure) { failed(new Error(failure)); return; }
            if (result.isReady === false) return;
            previousData = result.changeSet && Array.isArray(result.data) && result.data.length === 0 && Array.isArray(previousData)
                ? applyQueryChangeSet(previousData, result.changeSet)
                : result.data;
            setRows(normalizeRows(previousData));
            setError('');
            setLoading(false);
        };
        if (!queryType) {
            failed(new Error(`The modeled query “${request.name}” is not registered by this Stage.`));
            return () => abort.abort();
        }
        const observable = queryType.prototype instanceof ObservableQueryFor;
        const read = () => Promise.resolve()
            .then(() => performQuery(queryType, observable ? { ...queryArguments, waitForFirstResult: true } : queryArguments, arc))
            .then(receive).catch(failed);
        if (!observable) {
            void read();
            return () => abort.abort();
        }

        // Arc owns reconnection after delivery. Read once through Arc after its connection deadline if
        // no first ready result arrives, surfacing rejection instead of leaving the screen loading forever.
        liveOpen.current = true;
        let subscription: ReturnType<typeof subscribeQuery>;
        const deadline = globalThis.setTimeout(() => {
            if (latest.current !== sequence || abort.signal.aborted) return;
            liveOpen.current = false;
            subscription?.unsubscribe();
            subscription = undefined;
            void read();
        }, 15000);
        try {
            subscription = subscribeQuery(queryType, queryArguments, arc, result => {
                if (result.isReady !== false) globalThis.clearTimeout(deadline);
                receive(result);
            });
        } catch {
            globalThis.clearTimeout(deadline);
            liveOpen.current = false;
            void read();
        }
        return () => {
            abort.abort();
            globalThis.clearTimeout(deadline);
            liveOpen.current = false;
            subscription?.unsubscribe();
        };
    }, [active, arc, argumentsKey, localRefresh, publishResult, request.name, request.route, request.scope]);

    useEffect(() => {
        if (refreshVersion === 0) return;
        if (refreshQueryName && refreshQueryName !== request.name && refreshQueryName !== request.scope) return;

        // An open stream already carries every change, so a refresh must not tear it down and reopen it.
        if (liveOpen.current) return;
        setLocalRefresh(current => current + 1);
    }, [refreshQueryName, refreshVersion, request.name, request.scope]);

    // Withdraws what this instance published when it unmounts, changes scope or stops publishing.
    useEffect(() => () => publishResult(request.scope, undefined), [publishResult, request.scope]);

    useEffect(() => {
        if (!active) {
            publishResult(request.scope, undefined);
            return;
        }

        publishResult(request.scope, {
            name: request.name,
            list: request.list,
            alias: request.alias,
            route: request.route ?? '',
            rows,
            loading,
            error,
            arguments: JSON.parse(argumentsKey) as Record<string, unknown>,
        });
    }, [active, argumentsKey, error, loading, publishResult, request.alias, request.list, request.name, request.route, request.scope, rows]);

    const awaitingCommand = useAwaitingCommand(active, rows, error, settling);
    return { rows, loading, awaitingCommand, error, refresh: () => { if (!liveOpen.current) setLocalRefresh(current => current + 1); } };
}

function useAwaitingCommand(active: boolean, rows: Record<string, unknown>[], error: string, settling: boolean): boolean {
    const hadRows = useRef(false);
    if (rows.length > 0) hadRows.current = true;
    const registerAwaitingQuery = useContext(AwaitingQueryContext);
    const awaiting = isAwaitingCommand(active, rows, error, settling) && !hadRows.current;
    useEffect(() => {
        if (awaiting) return registerAwaitingQuery();
    }, [awaiting, registerAwaitingQuery]);
    return awaiting;
}

function isAwaitingCommand(active: boolean, rows: Record<string, unknown>[], error: string, settling: boolean): boolean {
    if (!active || !settling) return false;
    if (error || rows.length !== 0) return false;
    return true;
}

export function dataChanged() {
    globalThis.dispatchEvent(new CustomEvent(DATA_CHANGED));
}

function bindingScope(
    selected: Record<string, unknown> | undefined,
    queries: Record<string, QueryState>,
    localState: Record<string, unknown>,
    componentOutputState: Record<string, Record<string, unknown>>,
    selections: Record<string, Record<string, unknown> | undefined>,
) {
    // A query bound as a list is registered last, so a path that indexes into it wins the name over a table that reads the same query.
    const ordered = Object.entries(queries).sort(([, left], [, right]) => Number(left.list === true) - Number(right.list === true));
    const queryResults = Object.fromEntries(ordered.flatMap(([scope, state]) => {
        const value = state.list ? state.rows : queryValue(state.rows);
        return [[scope, value], ...(state.name ? [[state.name, value] as const] : []), ...(state.alias ? [[state.alias, value] as const] : [])];
    }));

    return {
        dataContext: selected,
        queryResults,
        componentOutputs: componentOutputs(componentOutputState, selections),
        state: localState,
    };
}

function queryValue(rows: Record<string, unknown>[]): unknown {
    return rows.length === 1 ? rows[0] : rows;
}

function componentOutputs(
    componentOutputState: Record<string, Record<string, unknown>>,
    selections: Record<string, Record<string, unknown> | undefined>,
): Record<string, Record<string, unknown>> {
    const outputs: Record<string, Record<string, unknown>> = { ...componentOutputState };
    for (const [componentId, selection] of Object.entries(selections)) {
        if (!selection) continue;
        outputs[componentId] = { ...selection, ...(outputs[componentId] ?? {}) };
    }

    return outputs;
}

function writePath(current: Record<string, unknown>, path: string[], value: unknown): Record<string, unknown> {
    const [head, ...tail] = path;
    if (!head) return current;
    if (tail.length === 0) return { ...current, [head]: value };
    return { ...current, [head]: writePath(isRecord(current[head]) ? current[head] : {}, tail, value) };
}

function mergedOutputs(contributions: Record<string, Record<string, Record<string, unknown>>>): Record<string, Record<string, unknown>> {
    const merged: Record<string, Record<string, unknown>> = {};
    for (const outputs of Object.values(contributions)) {
        for (const [componentId, values] of Object.entries(outputs)) merged[componentId] = { ...merged[componentId], ...values };
    }

    return merged;
}

/** What a `screen.` path reads: the screen's name, and the keys its `data` declarations are read by - the address's parameter, or the session's identity of that name. */
interface ScreenScope {
    name: string;
    keys: Record<string, string>;
}

// What the address does not carry, the session does: the shopper's own basket is the one a command created, so a screen about "the basket" - a
// `data` declaration read by `basketId` - needs no id in its address.
function screenScopeOf(name: string, session: Record<string, string>, parameters: Record<string, string>): ScreenScope {
    return { name, keys: { ...session, ...parameters } };
}

function resolveStageBinding(binding: BindingExpression | string | undefined, resolve: (path: string | undefined) => unknown, currentScope: () => ReturnType<typeof bindingScope>): unknown {
    if (binding === undefined) return undefined;
    if (typeof binding === 'string') return resolve(binding);

    const scope = currentScope();

    // `component.<id>.<output>` reads what another element of the page publishes - the row a list has selected, the text a search box holds.
    if (!binding.kind && binding.path.startsWith('component.')) return resolveArgumentSource(binding.path, scope);
    if (!binding.kind) return resolve(binding.path);

    const diagnostics = validateBindingExpression(binding, scope);
    if (diagnostics.length > 0) {
        console.warn(`Scene binding could not be resolved: ${diagnostics.map(_ => `${_.code}:${_.message}`).join('; ')}`);
    }

    return createBindingResolver(scope)(binding);
}

function queryResultsOf(queries: Record<string, QueryState>): Record<string, unknown> {
    return bindingScope(undefined, queries, {}, {}, {}).queryResults;
}

function resolvePath(
    path: string | undefined,
    selected: Record<string, unknown> | undefined,
    selections: Record<string, Record<string, unknown> | undefined>,
    queries: Record<string, QueryState>,
    localState: Record<string, unknown>,
    parameters: Record<string, string>,
    screen: ScreenScope,
    locale: string,
    locales: string[],
): unknown {
    if (!path) return undefined;

    const parts = path.replace(/^\$\.?/, '').split('.').filter(Boolean);
    if (parts.length === 0) return undefined;

    if (parts[0] === 'screen') {
        if (parts.length === 1) return { name: screen.name };

        // A key neither the address nor the session carries is the one the user picked: the master list of a master-detail screen
        // is read by what it selects, so its details wait for a row instead of asking a query that needs one without it.
        const key = valueAt(screen, parts.slice(1));
        return key === undefined && parts[1] === 'keys' && parts.length === 3 ? valueAt(selected, [parts[2]]) : key;
    }
    if (parts[0] === 'locale') return locale;
    if (parts[0] === 'locales') return locales;
    if (parts[0] === 'query') return resolveQueryResult(queries, parts[1], parts.slice(2).join('.'));
    if (parts[0] === 'data' || parts[0] === 'selected' || parts[0] === 'current') return resolveDataPath(parts.slice(1).join('.'), selected, selections);
    if (parts[0] === 'state') return valueAt(localState, parts.slice(1));
    if (parts[0] === 'parameters') return parts.length === 1 ? parameters : parameters[parts[1]];

    return valueAt(selected, parts) ?? resolveQueryResult(queries, undefined, parts.join('.')) ?? valueAt(localState, parts);
}

function resolveDataPath(path: string | undefined, selected: Record<string, unknown> | undefined, selections: Record<string, Record<string, unknown> | undefined>): unknown {
    const parts = path?.split('.').filter(Boolean) ?? [];
    if (parts.length > 0 && Object.hasOwn(selections, parts[0])) return valueAt(selections[parts[0]], parts.slice(1));
    return parts.length === 0 ? selected : valueAt(selected, parts);
}

function resolveQueryResult(queries: Record<string, QueryState>, query: string | undefined, path: string | undefined): unknown {
    const matching = Object.entries(queries)
        // A page-level read (a basket count, a `data` declaration's summary) is published for the bindings that name it; it is not one of the rows an unnamed path searches.
        .filter(([scope, state]) => query ? state.name === query || scope === query : !state.list)
        .map(([, state]) => state.rows);
    if (matching.length === 0) return undefined;
    const rows = matching.flat();
    const parts = path?.split('.').filter(Boolean) ?? [];
    if (parts.length === 0) return rows;
    if (rows.length === 1) return valueAt(rows[0], parts);
    return rows.map(row => valueAt(row, parts));
}

/** What a query result says when its read model is not in the caller's offer; the element that shows the rows is not rendered. */
export const queryNotAvailable = 'The query is not available.';

/** What a query result says when an operator suspended its read model; the element that shows the rows says so briefly. */
export const querySuspended = 'The query is suspended.';

// What a result that carries no rows says about why: a denied or invalid subscription ends rather than retrying.
export function queryFailure(result: unknown): string {
    if (!isRecord(result)) return '';
    if (result.isAuthorized === false) {
        // The availability engine answers before authorization: a part that is not offered and a part an operator suspended are told apart from a caller who may not read.
        if (result.authorizationFailureReason === NotAvailable) return queryNotAvailable;
        if (result.authorizationFailureReason === Suspended) return querySuspended;
        return 'The query answered 403.';
    }
    if (result.isValid === false || result.hasExceptions === true || result.isSuccess === false) {
        const messages = Array.isArray(result.exceptionMessages) ? result.exceptionMessages.filter(message => typeof message === 'string') : [];
        return messages.length > 0 ? messages.join(' ') : 'The query could not be answered.';
    }

    return '';
}

function normalizeRows(data: unknown): Record<string, unknown>[] {
    if (Array.isArray(data)) return data.filter(isRecord);
    return isRecord(data) ? [data] : [];
}

function valueAt(value: unknown, parts: string[]): unknown {
    let current = value;
    for (const part of parts) {
        if (!isRecord(current)) return undefined;
        current = current[part];
    }

    return current;
}

function isRecord(value: unknown): value is Record<string, unknown> {
    return value !== null && typeof value === 'object' && !Array.isArray(value);
}
