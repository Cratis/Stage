// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { useMemo, type ReactNode } from 'react';
import { useLocale } from '@cratis/arc.react';
import { ArcComponentsProvider } from '@cratis/components/Localization';

/**
 * Shows the text Cratis Components draws itself - dialog buttons, date pickers, table chrome - in the language of the
 * Arc locale root it is mounted in. The messages come from the same catalogs as the application's own: a language
 * pack the application installs is registered beside them (see `createStageLocale`), and a language without one is
 * shown in English. An application with more than one language mounts this in place of the Components provider.
 */
export function StageLocalizedComponents({ children }: { children: ReactNode }) {
    const translate = useLocale()?.t;
    const value = useMemo(() => translate && { catalog: { t: translate } }, [translate]);
    return <ArcComponentsProvider value={value}>{children}</ArcComponentsProvider>;
}
