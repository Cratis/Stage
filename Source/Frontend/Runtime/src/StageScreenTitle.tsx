// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { createContext, useContext, useEffect, type Dispatch, type ReactNode, type SetStateAction } from 'react';
import { Breadcrumb } from '@cratis/scene.blueprint.default';
import { ScreenTitleContext, ScreenTitleHeadingContext, coreComponents, type RegisteredComponentProps } from '@cratis/scene.react';
import { useStageData } from './stageData';
import { stageTitleScreen, withActiveBreadcrumbTitle } from './screenTitle';

export interface ScreenTitleValue {
    key: string;
    value: string;
}

export const StageScreenTitleContext = createContext<{
    title: ScreenTitleValue | undefined;
    setTitle: Dispatch<SetStateAction<ScreenTitleValue | undefined>>;
} | undefined>(undefined);

/** The screens whose model declares a title of its own, which Scene composes onto one heading. */
export const StageDeclaredTitlesContext = createContext<ReadonlySet<string>>(new Set());

export function useStageScreenTitleKey(): string {
    const { screen, parameters } = useStageData();
    return JSON.stringify([screen, Object.entries(parameters).sort(([left], [right]) => left.localeCompare(right))]);
}

export function usePublishScreenTitle(key: string | undefined, title: string | undefined) {
    const setTitle = useContext(StageScreenTitleContext)?.setTitle;
    useEffect(() => {
        if (!key || !setTitle || title === undefined) return;
        setTitle({ key, value: title });
        return () => setTitle(current => current?.key === key ? undefined : current);
    }, [key, setTitle, title]);
}

function useScreenTitle(props: RegisteredComponentProps): string | undefined {
    const title = useContext(StageScreenTitleContext)?.title;
    const { screen } = useStageData();
    const key = useStageScreenTitleKey();
    return props.element.properties[stageTitleScreen] === screen && title?.key === key ? title.value : undefined;
}

/** Supplies the loaded title of a screen with a declared title to the one heading Scene composed that title onto. */
export function StageDeclaredTitleScope({ screen, children }: { screen: string | undefined; children: ReactNode }) {
    const declared = useContext(StageDeclaredTitlesContext).has(screen ?? '');
    const title = useContext(StageScreenTitleContext)?.title;
    const heading = useContext(ScreenTitleHeadingContext);
    const key = useStageScreenTitleKey();
    // Without a heading to belong to, Scene would give the title to every heading.
    const loaded = declared && heading !== undefined && title?.key === key ? title.value : undefined;
    return <ScreenTitleContext.Provider value={loaded}>{children}</ScreenTitleContext.Provider>;
}

const CoreTitle = coreComponents['core:title'];

export function StageBoundHeading(props: RegisteredComponentProps) {
    const title = useScreenTitle(props);
    const element = title === undefined ? props.element : { ...props.element, properties: { ...props.element.properties, text: title } };
    return <CoreTitle {...props} element={element} />;
}

export function StageBoundBreadcrumb(props: RegisteredComponentProps) {
    const title = useScreenTitle(props);
    const { items } = props.element.properties;
    const updated = Array.isArray(items) ? withActiveBreadcrumbTitle(items, title) : items;
    if (updated === items) return <Breadcrumb {...props} />;

    const element = { ...props.element, properties: { ...props.element.properties, items: updated } };
    return <Breadcrumb {...props} element={element} />;
}
