// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { SlotRole, type SceneElement } from '@cratis/scene.model';
import {
    SceneElementView,
    SceneNavigationContextInternal,
    SceneSlotRouteContext,
    coreSlotShape,
    routedSlotPath,
    useOptionalSceneRouter,
    useSceneSlots,
    type ComponentRegistry,
    type RegisteredComponentProps,
} from '@cratis/scene.react';
import { StageDataProvider, StagePlacedDataProvider, useStageData } from './stageData';
import { StageQueryBindings, dataSourcesOf, queryBindingNames } from './stageQueryBindings';
import { StageScreenTables } from './stageScreenTables';
import { ScreenSlice } from './stageStructure';
import { StageDeclaredTitleScope, StageScreenTitleContext, type ScreenTitleValue } from './StageScreenTitle';

const noValues: Record<string, string> = {};

function text(value: unknown): string | undefined {
    return typeof value === 'string' && value.length > 0 ? value : undefined;
}

/**
 * A placed screen of several top-level elements composes to a bare `{ id, children }` root. The Stage's walkers read slots, so
 * this presents those elements as one.
 */
export function withRootSlot(element: SceneElement): SceneElement {
    const { slots, children } = element as { slots?: unknown; children?: SceneElement[] };
    return !slots && children ? { ...element, slots: { content: children } } as SceneElement : element;
}

/** Gives a root presented by `withRootSlot` the shape Scene composed it in, with whatever the Stage changed in it. */
export function withoutRootSlot(element: SceneElement): SceneElement {
    const { slots, ...root } = element as SceneElement & { slots: Record<string, SceneElement[]> };
    return { ...root, children: slots.content } as unknown as SceneElement;
}

/**
 * The `core:slot` the Stage renders, drawn inside the Stage's own data scope so the queries, selections and commands of the screen it
 * shows work as they do on a primary screen.
 *
 * - A **routed** slot shows what the router says (the address, in the running application): a hook that opens a screen in it, or a
 *   selection it shows, changes the address, and the address brings it back on a reload or a shared link. The screen it shows reads the
 *   route values it was opened with - its own scope's parameters win over the page's - so `ProductDetails by sku` reads the row's sku.
 * - A slot a `show <Screen> by <param> from <element>.selection` line stands in opens that screen, keyed by the selected row, whenever the
 *   element's selection changes, and closes it when the selection is cleared.
 * - Otherwise it shows the screen the Scene navigation host placed in it (`navigate to … in slot side`). That screen reads
 *   its own rows by the parameters it was opened with, and shares the selections and commands of the page.
 *
 * A panel is drawn as a landmark (`aside`), an optional slot is hidden until something fills it, and an optional pane or panel - like a
 * slot the host put a screen in - can be closed.
 */
export function StageSlot({ element }: RegisteredComponentProps) {
    const shape = coreSlotShape(element.properties);
    const navigation = useContext(SceneNavigationContextInternal);
    const router = useOptionalSceneRouter();
    const slots = useSceneSlots();
    const data = useStageData();
    const shows = text(element.properties.shows);
    const showsBy = text(element.properties.showsBy);
    const showsFrom = text(element.properties.showsFromElement) ?? text(element.properties.showsFrom);
    const route = shape.routed || shows ? router?.state.slots[shape.name] : undefined;
    const selected = showsFrom ? data.selections[showsFrom] : undefined;
    const key = selected && showsBy ? selected[showsBy] : undefined;
    const selection = key === undefined || key === null || key === '' ? undefined : String(key);

    // Only a change of the selection opens or closes the screen: going back to an earlier address keeps what that address shows, and an
    // address that names a record shows it before any row is selected.
    const followed = useRef<{ element: string; selection: string | undefined }>(undefined);
    useEffect(() => {
        const previous = followed.current?.element === element.id ? followed.current.selection : undefined;
        followed.current = { element: element.id, selection };
        if (!router || !shows || !showsBy) return;
        const current = router.state.slots[shape.name];
        if (selection === undefined) {
            // A screen something else opened in the slot is not the selection's to close, and neither is a record the address went back to.
            if (previous !== undefined && current && (current.screen ?? shows) === shows && current.parameters[showsBy] === previous) router.closeSlot(shape.name);
            return;
        }

        if (current?.screen === shows && current.parameters[showsBy] === selection) return;
        router.openInSlot(shape.name, { screen: shows, parameters: { [showsBy]: selection } });
    }, [selection, shows, showsBy, shape.name, element.id]);

    const placed = route ? route.screen ?? shows : navigation?.slots[shape.name];
    const screen = placed && slots ? slots.screens[placed] : undefined;
    if (shape.optional && !placed) return null;

    const closable = shape.closable || (shape.optional && (shape.role === SlotRole.Pane || shape.role === SlotRole.Panel));
    const close = () => route ? router?.closeSlot(shape.name) : navigation?.closeSlot(shape.name);
    const attributes = {
        'data-scene-slot': shape.name,
        'data-scene-slot-screen': placed,
        'data-scene-slot-role': shape.role,
        'data-scene-slot-routed': shape.routed ? 'true' : undefined,
        'data-scene-slot-route': route ? routedSlotPath(route, shape.routedBy) : undefined,
    };
    const view = screen && slots && placed && (route
        ? <StageRoutedScreen name={placed} screen={screen} registry={slots.registry} values={route.parameters} />
        : <StagePlacedScreen key={placed} name={placed} screen={screen} registry={slots.registry} values={navigation?.slotParameters?.[shape.name] ?? noValues} />);
    const content: ReactNode = (
        <>
            {closable && placed && (
                <div className='scene-slot-bar'>
                    <button type='button' className='scene-slot-close' aria-label='Close' onClick={close}>Close</button>
                </div>
            )}
            {view && placed && slots?.scopeScreen ? slots.scopeScreen(placed, view) : view}
        </>
    );

    return shape.role === SlotRole.Panel
        ? <aside aria-label={shape.name} {...attributes}>{content}</aside>
        : <div {...attributes}>{content}</div>;
}

interface StageRoutedScreenProps {
    name: string;
    screen: SceneElement;
    registry: ComponentRegistry;
    values: Record<string, string>;
}

/** The names a screen reads its own rows by: the queries its elements bind to, and the read model and query of each `data` declaration. */
function namesReadBy(element: SceneElement): string[] {
    return [...queryBindingNames(element), ...dataSourcesOf(element).flatMap(source => [source.typeName, source.query])];
}

// A screen placed without a route works with the page's selections and commands, and reads its own rows and title by the parameters it was opened with.
function StagePlacedScreen({ name, screen, registry, values }: StageRoutedScreenProps) {
    const rooted = useMemo(() => withRootSlot(screen), [screen]);
    const reads = useMemo(() => namesReadBy(rooted), [rooted]);
    return (
        <StageOwnTitle>
            <StagePlacedDataProvider screen={name} parameters={values} reads={reads} readers={<StageQueryBindings element={rooted} publishTitle />}>
                <StageSlotView name={name} screen={screen} rooted={rooted} registry={registry} />
            </StagePlacedDataProvider>
        </StageOwnTitle>
    );
}

// Its own title state, so what a screen in a slot loads never reaches the primary screen's heading or breadcrumb.
function StageOwnTitle({ children }: { children: ReactNode }) {
    const [title, setTitle] = useState<ScreenTitleValue>();
    return <StageScreenTitleContext.Provider value={{ title, setTitle }}>{children}</StageScreenTitleContext.Provider>;
}

// A screen shown in a routed slot reads the values it was opened with, over the page's own.
function StageRoutedScreen({ name, screen, registry, values }: StageRoutedScreenProps) {
    const data = useStageData();
    const key = JSON.stringify({ ...data.parameters, ...values });
    const parameters = useMemo(() => JSON.parse(key) as Record<string, string>, [key]);
    return (
        <SceneSlotRouteContext.Provider value={values}>
            <StageDataProvider routes={data.routes} routesReady={data.routesReady} parameters={parameters} locale={data.locale} locales={data.locales} screen={name}>
                <StageSlotScreen name={name} screen={screen} registry={registry} />
            </StageDataProvider>
        </SceneSlotRouteContext.Provider>
    );
}

function StageSlotScreen({ name, screen, registry }: Omit<StageRoutedScreenProps, 'values'>) {
    const rooted = useMemo(() => withRootSlot(screen), [screen]);
    return (
        <StageOwnTitle>
            <StageQueryBindings element={rooted} publishTitle />
            <StageSlotView name={name} screen={screen} rooted={rooted} registry={registry} />
        </StageOwnTitle>
    );
}

function StageSlotView({ name, screen, rooted, registry }: Omit<StageRoutedScreenProps, 'values'> & { rooted: SceneElement }) {
    const data = useStageData();

    // Scene nests these results over the page's, so a name the screen reads itself is empty, not the page's, until its own query answers.
    const queryResults = useMemo(() => ({ ...Object.fromEntries(namesReadBy(rooted).map(read => [read, []])), ...data.queryResults }), [data.queryResults, rooted]);
    return (
        <ScreenSlice screen={name}>
            <StageScreenTables element={rooted}>
                <StageDeclaredTitleScope screen={name}>
                    <SceneElementView element={screen} registry={registry} resolveBinding={data.resolveBinding} queryResults={queryResults} />
                </StageDeclaredTitleScope>
            </StageScreenTables>
        </ScreenSlice>
    );
}
