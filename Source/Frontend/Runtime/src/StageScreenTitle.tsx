// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { createContext, useContext, useEffect, type Dispatch, type SetStateAction } from 'react';
import { Breadcrumb } from '@cratis/scene.blueprint.default';
import { coreComponents, type RegisteredComponentProps } from '@cratis/scene.react';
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
