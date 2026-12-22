// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { Component, type ReactNode } from 'react';
import { stagePresentation, type StageFieldWrapperProps } from './stagePresentation';

interface FieldWrapperBoundaryProps {
    /** The field without its wrapper, shown when the wrapper fails. */
    field: ReactNode;
    children: ReactNode;
}

class FieldWrapperBoundary extends Component<FieldWrapperBoundaryProps, { failed: boolean }> {
    state = { failed: false };

    static getDerivedStateFromError() {
        return { failed: true };
    }

    render() {
        return this.state.failed ? this.props.field : this.props.children;
    }
}

/** Shows a command form field in the wrapper the application registered. A wrapper that fails leaves the field usable without it. */
export function StageFieldFrame({ command, field, children }: StageFieldWrapperProps) {
    const Wrapper = stagePresentation().fieldWrapper;
    if (!Wrapper) return children;
    return <FieldWrapperBoundary field={children}><Wrapper command={command} field={field}>{children}</Wrapper></FieldWrapperBoundary>;
}
