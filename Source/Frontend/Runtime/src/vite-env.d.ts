// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

/// <reference types="vite/client" />

interface ImportMetaEnv {
    /**
     * The PrimeUI license key, remapped from the `PRIMEUI_LICENSE` GitHub secret by `vite.config.ts`'s
     * `envPrefix` - see `main.tsx` for where it is read.
     */
    readonly STAGE_PRIMEUI_LICENSE?: string;
}

interface ImportMeta {
    readonly env: ImportMetaEnv;
}

// The stylesheet of design tokens Cratis Components publishes without types of its own.
declare module '@cratis/components/tokens';
declare module '@cratis/components/theme';
declare module '@cratis/components/Dialogs/styles';
declare module '@cratis/components/CommandForm/styles';
declare module '@cratis/components/Dropdown/styles';
declare module '@cratis/components/Common/styles';
declare module '@cratis/components/Display/styles';
declare module '@cratis/showrunner.notes.react/styles';
