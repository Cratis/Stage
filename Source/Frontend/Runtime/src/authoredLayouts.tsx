// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { NavigationRegionKind, OutletKind, type Layout, type NavigationModel, type Outlet, type UiProfile } from '@cratis/scene.model';
import { primarySlotOf, resolveComponentName, type PackageCatalog } from '@cratis/scene.engine';
import { componentRegistryKey, type ComponentRegistry, type RegisteredComponentProps } from '@cratis/scene.react';
import { PreviewTemplate, SlotName, shellComponentForLayout } from '@cratis/scene.blueprint.default';

/** The slot a screen lands in when the layout marks none as primary - the one a root template must provide. */
const contentSlot = 'content';

function placesSlot(node: unknown, slot: string): boolean {
    const candidate = node as { slotName?: string; children?: unknown[] };
    return candidate.slotName === slot || (candidate.children ?? []).some(child => placesSlot(child, slot));
}

/**
 * Whether the Stage can draw a layout the application declares from its slots alone. A layout that leaves the arrangement to the
 * renderer is stacked in the order it declares its slots; a flow arrangement is drawn as written, when its default tree places
 * the primary slot. Any other arrangement is not drawn here.
 *
 * A size override is drawn as written too, so one that leaves the primary slot out shows the layout without its screen at that
 * size. That is the author's arrangement, not something to redraw differently; Stage reports those sizes when it renders and
 * admits the model (STAGE-SCENE-LAYOUT-001).
 */
export function canDrawAuthoredLayout(layout: Layout): boolean {
    const arrangement = layout.arrangement as { root?: unknown } | undefined;
    if (!arrangement) return true;
    return arrangement.root !== undefined && placesSlot(arrangement.root, primarySlotOf(layout.slots) ?? contentSlot);
}

/**
 * The chrome an authored layout draws in each of its slots: the application's navigation, in the slot an outlet of navigation
 * names (`outlet sidebar of navigation in nav`). The chrome is composed into the blueprint shell's slots, which a layout of the
 * application does not have, so without this its screens could not be reached from one another.
 *
 * An outlet named `topbar` holds the topbar; the first other one holds the sidebar - the application's mark and the navigation
 * of its region. The menu of screens, which is the navigation of a model that lists no items, goes with the sidebar, or with
 * the topbar when that is the only outlet placed. An outlet that names no slot of the layout is drawn nowhere.
 */
function navigationChromeOf(layout: Layout, outlets: Outlet[]): Record<string, string[]> {
    const declared = new Set(layout.slots.map(slot => slot.name));
    const placed = [...(layout.outlets ?? []), ...outlets]
        .filter(outlet => outlet.kind === OutletKind.Navigation && outlet.slot !== undefined && declared.has(outlet.slot));
    const isTopbar = (outlet: Outlet) => outlet.name === NavigationRegionKind.Topbar;
    const primary = placed.find(outlet => !isTopbar(outlet)) ?? placed[0];
    const topbar = placed.find(isTopbar);
    const chrome: Record<string, string[]> = {};
    const place = (outlet: Outlet | undefined, ...names: string[]) => {
        if (outlet?.slot !== undefined) chrome[outlet.slot] = [...(chrome[outlet.slot] ?? []), ...names];
    };
    place(topbar, SlotName.Topbar);
    place(primary, ...(primary === topbar ? [] : [SlotName.Sidebar]), SlotName.Menu);
    return chrome;
}

function authoredLayout(layout: Layout, outlets: Outlet[]) {
    const declared = layout.slots.map(slot => slot.name);
    const chrome = navigationChromeOf(layout, outlets);
    const placedChrome = new Set(Object.values(chrome).flat());
    return function AuthoredLayout(props: RegisteredComponentProps) {
        const element = { ...props.element, properties: { ...props.element.properties, arrangement: layout.arrangement } };
        // A slot of the layout named like a chrome slot already holds that chrome; it is drawn once, where the outlet says.
        const contentOf = (name: string) => [
            ...(chrome[name] ?? []).flatMap(placed => props.slots[placed] ?? []),
            ...(placedChrome.has(name) ? [] : props.slots[name] ?? []),
        ];
        const slots = Object.fromEntries(declared.filter(name => name in props.slots || name in chrome).map(name => [name, contentOf(name)]));
        return <PreviewTemplate {...props} element={element} slots={slots} />;
    };
}

function hasRegisteredLayout(registry: ComponentRegistry, name: string, profile: UiProfile, catalog: PackageCatalog): boolean {
    if (registry[name] != null) return true;
    // Scene's resolveComponentName picks the active package; mergePackageRegistries keeps its package-qualified key.
    const resolved = resolveComponentName(name, profile, catalog);
    return resolved !== undefined && registry[componentRegistryKey(resolved.package, resolved.name)] != null;
}

/**
 * Adds a component for each layout the application declares itself that nothing else draws, so a screen in it is shown instead of
 * an unresolved component (Cratis/Stage#1264). The blueprint's shells and components the host registers keep precedence; a layout
 * the Stage cannot draw stays unresolved under its own name, which Stage reports when it renders and admits the model.
 *
 * @param registry The registry the Stage renders with.
 * @param scene The layouts the scene declares, and its navigation, whose outlets say where a layout draws its navigation.
 * @param profile The profile Stage renders with.
 * @param catalog What the host's packages declare, as used in screen composition.
 * @returns The registry with the application's own layouts.
 */
export function withAuthoredLayouts(registry: ComponentRegistry, scene: { layouts?: Layout[]; navigation?: NavigationModel } | undefined, profile: UiProfile, catalog: PackageCatalog): ComponentRegistry {
    const outlets = scene?.navigation?.application.outlets ?? [];
    const authored = (scene?.layouts ?? [])
        .filter(layout => shellComponentForLayout(layout.name) === undefined && !hasRegisteredLayout(registry, layout.name, profile, catalog) && canDrawAuthoredLayout(layout))
        .map(layout => [layout.name, authoredLayout(layout, outlets)] as const);
    return authored.length === 0 ? registry : { ...registry, ...Object.fromEntries(authored) };
}
