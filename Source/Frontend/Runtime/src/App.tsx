// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { useContributeApplicationContext } from '@cratis/arc.react';
import { NotesProvider } from '@cratis/showrunner.notes.react';
import '@cratis/showrunner.notes.react/styles';
import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react';
import {
    DestinationKind, LogoKind, type ApplicationStructure, type DestinationReference, type DialogTemplate, type Form, type InstanceContribution, type Layout,
    type EffectiveConfiguration, type NavigationModel, type SceneElement, type Screen, type ScreenTemplate, type Theme, type UiProfile, type ExposureDeclaration,
} from '@cratis/scene.model';
import type { CommandOutcome, EffectiveNavItem, InteractionFinding, OutletLevel, PackageCatalog } from '@cratis/scene.engine';
import { resolveStringsInElement } from '@cratis/scene.engine';
import {
    IconAdapterProvider,
    InteractionScope,
    SceneElementView,
    SliceCommandFieldsProvider,
    SliceInvokerProvider,
    createBrowserDispatcher,
    SceneRouterProvider,
    useOptionalSceneNavigation,
    useSceneNavigation,
    type ComponentRegistry,
    type SceneNavigationContextValue,
} from '@cratis/scene.react';
import {
    ApplicationHost,
    ComponentName,
    SlotName,
    composeApplicationScreen,
    defaultBlueprintName,
    effectiveShellOf,
    galleryScreenTemplates,
    externalComponent,
    type ApplicationDocument,
    type CompositionOptions,
} from '@cratis/scene.blueprint.default';
// The tokens (z-index scale, shadows, spacing) every Cratis Components overlay reads: a dialog or drawer is portaled to `body`, outside the
// shell, so without them its stacking falls back to `auto` and the page content paints over it.
import '@cratis/components/tokens';
import '@cratis/components/theme';
// The stylesheets of the Cratis Components the Stage draws a screen with: the command form's fields, the dropdown and its popup, buttons and messages,
// and the dialogs a command opens in. Without the dialog stylesheet the dialog is unpositioned content below the page while the page behind it is inert.
import '@cratis/components/Dialogs/styles';
import '@cratis/components/CommandForm/styles';
import '@cratis/components/Dropdown/styles';
import '@cratis/components/Common/styles';
import '@cratis/components/Display/styles';
import '@cratis/scene.blueprint.default/styles.css';
import { withAuthoredLayouts } from './authoredLayouts';
import { useStageRouteState } from './stageRoutes';
import { StageDataProvider, useStageData } from './stageData';
import { useComponentOutputsPublisher } from './stageComponentOutputs';
import { withBoardSelection } from './stageBoardSelection';
import { StageSliceDialog, stageCommandFormComponent, stageComponents } from './stageComponents';
import { useStageStrings, type StageStrings } from './stageLocale';
import { StageQueryBindings } from './stageQueryBindings';
import { StageScreenTables } from './stageScreenTables';
import { ColorSchemeMirror, StageChromeProvider, stageActivityComponent, stageChromeComponents } from './StageChrome';
import { applicationChrome, type ApplicationIdentity, type ChromeOptions, stageCatalogWith, stageProfile, stageRegistry } from './blueprint';
import { stageResponseContracts, type StageResponseContracts } from './stageResponseContracts';
import { shellChromeOf, shellStartupProblems, stageShellSettings, type StageShellSettings } from './stageShell';
import { StageDesignProvider } from './stageDesign';
import { StageShellSettingsApplier, systemPrefersDark } from './StageShellSettings';
import { declaresRegions, stageNavigationModel, withStringsResolved } from './stageNavigationModel';
import { bindDataSources } from './stageDataSources';
import { StageBoundBreadcrumb, StageBoundHeading, StageDeclaredTitleScope, StageDeclaredTitlesContext, StageScreenTitleContext, type ScreenTitleValue } from './StageScreenTitle';
import { withRootSlot, withoutRootSlot } from './stageSlot';
import { markScreenHeading } from './screenTitle';
import { navigateToScreen, screenArguments, useStageRouting, type StageRouting } from './stageNavigation';
import { registeredCommand, useStageCommandExecutor } from './commandExecutor';
import { createStageSliceInvoker, sliceFieldsFrom } from './stageSlices';
import { useStageSource } from './stageSource';
import { knownSlicesOf, screenContribution, useStageNotes, type StageNotesState } from './stageNotes';
import { ScreenPlacement, ScreenSlice, StageStructureProvider } from './stageStructure';
import { withoutSeededSlots } from './withoutSeededSlots';
import { asDialogScreens } from './stageDialogScreens';
import { StageRouteShapeContext, createStageSceneRouting, stageRouteShapeOf, useStageSceneRouter } from './stageSceneRouting';
import { StageOutletsScope } from './stageOutlets';
import { stageIconAdapters } from './stageIcons';
import type { StageRoutes } from './stageRoutes';
import { ScreenAvailabilityGuard, ScreenRoutesReady, StageAvailabilityProvider, useScreenAvailability } from './screenAvailability';
import { availableNavigationScene } from './availableNavigationScene';
import './app.css';

export interface StageSceneApplication {
    uiProfiles?: UiProfile[];
    themes?: Theme[];
    layouts: Layout[];
    screenTemplates: ScreenTemplate[];
    dialogTemplates?: DialogTemplate[];
    screens: Screen[];
    exposures?: ExposureDeclaration[];
    instanceContributions?: InstanceContribution[];

    /** The navigation regions of the application and its modules; absent when the model declares none. */
    navigation?: NavigationModel;

    /** The modules, features and slices navigation targets and toolbar slice buttons resolve against. */
    structure?: ApplicationStructure;

    /** The JSON schema of every modeled command, by name, which a toolbar slice's task dialog reads its fields from. */
    commandSchemas?: Record<string, string>;

    /** The outlets the modules, features and slices refine or contribute to, from the top down. */
    outletLevels?: OutletLevel[];

    /** The values of each enumeration query parameter an outlet filter sets, by `Query.parameter`. */
    filterValues?: Record<string, string[]>;

    responseContracts?: StageResponseContracts;
}

interface SceneCommandDetail {
    command: string;
}

interface SceneNavigateDetail {
    targetScreen: string;
    dialog?: string;
    destination?: DestinationReference;
}

/**
 * The registry a Stage renders with: Scene's core vocabulary, the libraries the profile lists (PrimeReact only then) and the default blueprint, then any
 * components the host adds, then the Stage's own table, action, form and chrome - which always win, because they
 * are what reach the running application.
 * @param components Components the host adds, such as a package an application composes with.
 * @returns The registry.
 */
export function stageApplicationRegistry(components: ComponentRegistry = {}): ComponentRegistry {
    return stageRegistry({
        [`${defaultBlueprintName}:${ComponentName.Breadcrumb}`]: StageBoundBreadcrumb,
        ...components,
        ...stageComponents,
        'core:title': StageBoundHeading,
        ...stageChromeComponents,
    });
}

function commandFormElement(screenName: string, form: Form): SceneElement {
    return externalComponent(`form-${screenName}-${form.name}`, stageCommandFormComponent, {
        command: form.forCommand,
        label: form.name,
        generationMode: form.generationMode,
        layout: form.layout,
        fields: form.fields,
        onSubmit: form.onSubmit,
    });
}

/**
 * The shell the application starts in - the one the profile's root template names, resolved by the Scene engine against the
 * default blueprint and the application's own templates, exactly as the Studio preview resolves it.
 *
 * @param scene The scene the Stage renders.
 * @param screenTemplates The templates the approved domain blueprints bring.
 * @returns The effective shell, with the engine's diagnostics.
 */
export function stageShellOf(scene: StageSceneApplication, screenTemplates?: ScreenTemplate[]) {
    const first = scene.screens[0];
    return effectiveShellOf(scene as ApplicationDocument, first, {
        profile: stageProfile(scene.uiProfiles),
        blueprintTemplates: screenTemplates?.length ? [...galleryScreenTemplates, ...screenTemplates] : galleryScreenTemplates,
    });
}

/** The screens as the chrome lists them: with the `$strings.` references in their content resolved, so a screen is named in the navigation by the text its title shows. */
function resolvedScreens(screens: Screen[], dictionary?: Record<string, string>): Screen[] {
    if (!dictionary) return screens;
    return screens.map(screen => ({
        ...screen,
        ...(screen.title !== undefined && { title: withStringsResolved(screen.title, dictionary) }),
        slotContent: Object.fromEntries(Object.entries(screen.slotContent ?? {}).map(([slot, content]) => [slot, content.map(child => resolveStringsInElement(child, dictionary))])),
    }));
}

/**
 * What the Stage decides about composing a screen, on top of the composition it shares with the preview: its own chrome around the
 * shell (the effective navigation regions are Scene's), its command form, its status line and its data sources.
 */
export function stageComposition(scene: StageSceneApplication, locales: string[], locale: string, packageCatalog?: PackageCatalog, dictionary?: Record<string, string>, blueprintTemplates?: ScreenTemplate[], showFooter = true, showThemeSwitcher = true, showActingUser = false): CompositionOptions {
    const options: ChromeOptions = { regions: declaresRegions(scene.navigation), showFooter, showThemeSwitcher, showActingUser };
    const chromeScreens = resolvedScreens(scene.screens, dictionary);
    const application = applicationIdentity(scene);
    return {
        profile: stageProfile(scene.uiProfiles),
        catalog: stageCatalogWith(packageCatalog),
        // A screen that fills a blueprint's template finds it among the default blueprint's and the approved domain blueprints'.
        // A modeled screen fills only the slots of the template it names, so Stage composes just that template (Scene namedTemplateOnly).
        blueprintTemplates: blueprintTemplates?.length ? [...galleryScreenTemplates, ...blueprintTemplates] : galleryScreenTemplates,
        namedTemplateOnly: true,
        chrome: (screen, shell) => shell === ComponentName.FullPageShell
            ? { [SlotName.ConfigPanel]: applicationChrome(chromeScreens, screen.name, locales, locale, application, options)[SlotName.ConfigPanel] }
            : applicationChrome(chromeScreens, screen.name, locales, locale, application, options),
        form: commandFormElement,
        trailing: [externalComponent('activity', stageActivityComponent)],
        decorate: element => {
            const rooted = withRootSlot(element);
            const bound = bindDataSources(withBoardSelection(rooted));
            const resolved = dictionary ? resolveStringsInElement(bound, dictionary) : bound;
            return rooted === element ? resolved : withoutRootSlot(resolved);
        },
    };
}

/**
 * What the application calls itself and how it draws its mark: the logo its navigation declares, otherwise the `identity` of the ui profile
 * (its name, an icon logo and whether the name is shown), so the model's own title replaces the Stage's. Undefined when the model says neither.
 */
export function applicationIdentity(scene: StageSceneApplication): ApplicationIdentity | undefined {
    const logo = scene.navigation?.application.logo;
    if (logo) return { title: logo.title, image: logo.image || undefined };

    const identity = stageProfile(scene.uiProfiles).identity;
    if (!identity?.name) return undefined;

    const mark = identity.logo;
    return {
        title: identity.name,
        image: mark?.kind === LogoKind.Image ? mark.image || undefined : undefined,
        icon: mark?.kind === LogoKind.Icon ? mark.icon : undefined,
        showName: identity.showName,
    };
}

/**
 * Composes one screen the way the application shows it: the shared composition - the shell for the screen's layout, the chrome in
 * its slots, the screen inside the template it names - with the Stage's own decisions.
 */
export function composeStageScreen(scene: StageSceneApplication, screen: Screen, locales: string[], locale: string, packageCatalog?: PackageCatalog, blueprintTemplates?: ScreenTemplate[]): SceneElement {
    const [dialog] = asDialogScreens([screen], ownTemplatesOf(scene));
    return composeApplicationScreen(scene as ApplicationDocument, dialog, stageComposition(scene, locales, locale, packageCatalog, undefined, blueprintTemplates)).element;
}

function ownTemplatesOf(scene: StageSceneApplication): { name: string }[] {
    return [...(scene.screenTemplates ?? []), ...(scene.dialogTemplates ?? [])];
}

/** The browser's local storage, where the shell keeps what a user chose; none where the browser refuses it. */
function browserStorage(): Storage | null {
    try {
        return globalThis.localStorage ?? null;
    } catch {
        return null;
    }
}

export interface AppProps {
    /**
     * How the address says which screen is open. `hash` (the default) keeps it in the fragment, which works wherever the page is served
     * from; `path` makes it a regular route (`/TalkList`), which needs the host to answer every path with the page.
     */
    routing?: StageRouting;

    /** Components the host adds to the registry, beneath the Stage's own. */
    components?: ComponentRegistry;

    /**
     * What each package the host adds components for declares, by package name. A name an authored screen gives as
     * `Package.component`, or a bare name only such a package declares, resolves to the host's component through it.
     */
    packageCatalog?: PackageCatalog;

    /** The screen templates the approved domain blueprints bring; a screen's `template blueprint ...` reference resolves to one of them. */
    screenTemplates?: ScreenTemplate[];

    /** The dialog templates the approved domain blueprints bring, which an authored dialog destination can open. */
    dialogTemplates?: DialogTemplate[];

    /** Hides a navigation item the user may not see - hidden, never disabled, so nothing about it leaks. */
    isVisible?: (item: EffectiveNavItem) => boolean;
}

export function App({ components, packageCatalog, screenTemplates, dialogTemplates, isVisible, routing = 'hash' }: AppProps = {}) {
    const source = useStageSource();
    const [scene, setScene] = useState<StageSceneApplication>();
    const [error, setError] = useState('');
    const registry = useMemo(
        () => withAuthoredLayouts(stageApplicationRegistry(components), scene, stageProfile(scene?.uiProfiles), stageCatalogWith(packageCatalog)),
        [components, scene, packageCatalog]);
    // Routes and strings are read alongside the scene, not after it, so a command is registered by the time it is first used.
    const routeState = useStageRouteState();
    const strings = useStageStrings();

    useEffect(() => {
        const abort = new AbortController();
        source.scene(abort.signal)
            // The application's own dialog templates win a name a blueprint also declares.
            .then(loaded => setScene(dialogTemplates?.length
                ? { ...loaded, dialogTemplates: [...(loaded.dialogTemplates ?? []), ...dialogTemplates.filter(template => !loaded.dialogTemplates?.some(own => own.name === template.name))] }
                : loaded))
            .catch(reason => {
                if (!abort.signal.aborted) setError(reason instanceof Error ? reason.message : String(reason));
            });
        return () => abort.abort();
    }, [source, dialogTemplates]);

    if (error) return <main className='stage-message'><h1>Unable to render this Stage</h1><p>{error}</p></main>;
    if (!scene) return <main className='stage-message'><h1>Preparing the Stage</h1></main>;
    return <ScreenRoutesReady ready={routeState.ready}>
        <GatedAvailability routes={routeState.routes}>
            <StageApplication scene={scene} registry={registry} routing={routing} routeState={routeState} strings={strings} packageCatalog={packageCatalog} screenTemplates={screenTemplates} isVisible={isVisible} />
        </GatedAvailability>
    </ScreenRoutesReady>;
}

/** Observes Arc's availability only for an application with a gated screen or element; an application without gates needs no request and everything is available. */
function GatedAvailability({ routes, children }: { routes: StageRoutes | undefined; children: ReactNode }) {
    const gated = Object.keys(routes?.screens ?? {}).length > 0 || Object.keys(routes?.elements ?? {}).length > 0;
    return gated ? <StageAvailabilityProvider>{children}</StageAvailabilityProvider> : children;
}

interface StageApplicationProps {
    scene: StageSceneApplication;
    routing: StageRouting;
    registry: ComponentRegistry;
    routeState: ReturnType<typeof useStageRouteState>;
    strings: StageStrings;
    packageCatalog?: PackageCatalog;
    screenTemplates?: ScreenTemplate[];
    isVisible?: (item: EffectiveNavItem) => boolean;
}

/**
 * The application once its scene is known. Where the user is - the screen in the primary region, the screens in nested outlets,
 * the dialog on top, and the address that reaches it - and the composition of every screen are the shared application host's, the
 * one the Studio preview runs: destinations are resolved, placed in outlets and recorded in the URL fragment by Scene, and the
 * topbar and sidebar are the effective navigation regions. The Stage supplies what is its own: the shell chrome, the data and
 * the commands the screens run against.
 */
function refusedScreenRoutes(scene: StageSceneApplication, navigable: StageSceneApplication): Screen[] {
    const available = new Set(navigable.screens.map(screen => screen.name));
    return scene.screens.filter(screen => !available.has(screen.name))
        .map(screen => ({ ...screen, screenTemplate: undefined, contributions: [], slotContent: {}, outletContributions: [], forms: [], behaviors: [], title: undefined, titleFrom: undefined }));
}

function EmptyScene({ scene, isAvailable }: { scene: StageSceneApplication; isAvailable: (screen: string | undefined) => boolean }) {
    if (scene.screens.length > 0) {
        return <ScreenAvailabilityGuard screens={scene.screens.map(screen => screen.name)} isAvailable={isAvailable}>{null}</ScreenAvailabilityGuard>;
    }
    return (
        <main className='stage-message'>
            <h1>Nothing to show yet</h1>
            <p>This model has no slice carrying a command or a read model, so there is no screen to render.</p>
        </main>
    );
}

function StageApplication({ scene, registry, routing, routeState, strings, packageCatalog, screenTemplates, isVisible }: StageApplicationProps) {
    const isScreenAvailable = useScreenAvailability(routeState.routes, routeState.failed);
    const navigableScene = useMemo(() => availableNavigationScene({ ...scene, navigationTemplates: [...galleryScreenTemplates, ...(screenTemplates ?? [])] }, isScreenAvailable), [scene, screenTemplates, isScreenAvailable]);
    const refusedRoutes = useMemo(() => refusedScreenRoutes(scene, navigableScene), [scene, navigableScene]);
    const safeScene = useMemo(() => ({ ...navigableScene, screens: [...navigableScene.screens, ...refusedRoutes] }), [navigableScene, refusedRoutes]);
    const routeShape = useMemo(() => stageRouteShapeOf(scene), [scene]);
    const sceneRouting = useMemo(() => {
        useStageRouting(routing);
        if (routing === 'path') {
            // An address written the earlier way (`/#/TalkList`) keeps working: it becomes the regular route it stands for.
            const legacy = /^#\/(.+)$/.exec(globalThis.location.hash);
            if (legacy) globalThis.history.replaceState(null, '', `/${legacy[1]}`);
        }

        // One address for the navigation host's screens and for the routed slots, tabs and filters on them.
        return createStageSceneRouting(window, routing, routeShape);
    }, [routing, routeShape]);
    useEffect(() => () => sceneRouting.dispose(), [sceneRouting]);
    const router = useStageSceneRouter(sceneRouting);
    const history = sceneRouting.history;
    const [prefersDark, setPrefersDark] = useState(systemPrefersDark);
    const notes = useStageNotes();
    const initial = navigableScene.screens[0]?.name ?? '';
    const profile = useMemo(() => stageProfile(navigableScene.uiProfiles), [navigableScene]);
    const shell = useMemo(() => initial ? stageShellOf(navigableScene, navigableScene.navigationTemplates) : undefined, [navigableScene, initial]);
    const shellProblems = useMemo(() => shell ? shellStartupProblems(profile, shell) : [], [profile, shell]);
    const shellSettings = useMemo(() => shell ? stageShellSettings(profile, shell, prefersDark) : undefined, [profile, shell, prefersDark]);
    const { showFooter, showThemeSwitcher } = shellChromeOf(shellSettings);
    const source = useStageSource();
    const showActingUser = !!source.actingUser && !!source.selectActingUser;
    // The mounted heading and breadcrumb consume title updates without rebuilding the composed screen.
    const [title, setTitle] = useState<ScreenTitleValue>();
    const composition = useMemo(
        () => ({ ...stageComposition(navigableScene, strings.locales, strings.locale, packageCatalog, strings.dictionary, navigableScene.navigationTemplates, showFooter, showThemeSwitcher, showActingUser), blueprintTemplates: navigableScene.navigationTemplates }),
        [navigableScene, strings.locales, strings.locale, strings.dictionary, packageCatalog, showFooter, showThemeSwitcher, showActingUser]);
    const onSystemSchemeChange = useCallback((dark: boolean) => setPrefersDark(dark), []);
    const navigationModel = useMemo(() => stageNavigationModel(navigableScene, isVisible, strings.dictionary), [navigableScene, isVisible, strings.dictionary]);
    // Own templates come first: a template of the application wins over a blueprint's of the same name, as in composition.
    const document = useMemo(() => ({
        ...safeScene,
        screens: [...asDialogScreens(withoutSeededSlots(navigableScene.screens, [...navigableScene.screenTemplates, ...(navigableScene.dialogTemplates ?? []), ...navigableScene.navigationTemplates]), ownTemplatesOf(navigableScene)).map(markScreenHeading), ...refusedRoutes],
    }) as ApplicationDocument, [navigableScene, safeScene, refusedRoutes]);

    const declaredTitles = useMemo(() => new Set(document.screens.filter(screen => screen.title?.trim()).map(screen => screen.name)), [document]);

    if (!initial) return <EmptyScene scene={scene} isAvailable={isScreenAvailable} />;

    // A root template that cannot be the shell stops the application with the reason, rather than drawing it in some other shell.
    if (shellProblems.length > 0) {
        return (
            <main className='stage-message' role='alert' data-stage-startup-problem='root-template'>
                <h1>Unable to start this Stage</h1>
                <p>The ui profile&apos;s root template cannot be the application&apos;s shell.</p>
                <ul>{shellProblems.map(problem => <li key={problem}>{problem}</li>)}</ul>
            </main>
        );
    }

    const host = (
        <ApplicationHost
            application={document}
            composition={composition}
            navigationModel={navigationModel}
            registry={registry}
            initialScreen={initial}
            history={history}
            layoutConfigStorage={browserStorage()}
            scope={(navigation, children) => <ScreenAvailabilityGuard
                screens={[navigation.primaryScreen, navigation.currentScreen, navigation.currentDialog, ...Object.values(navigation.slots), ...Object.values(router.state.slots).map(slot => slot.screen)]}
                isAvailable={isScreenAvailable}>
                <StageScope scene={safeScene} notes={notes} routeState={routeState} strings={strings} navigation={navigation} profile={profile} prefersDark={prefersDark} shellSettings={shellSettings} onSystemSchemeChange={onSystemSchemeChange}>{children}</StageScope>
            </ScreenAvailabilityGuard>}
            renderScreen={(element, configuration) => <StageScreen element={element} configuration={configuration} registry={registry} />}
            renderDialog={() => <StageSliceDialog />}
            renderDialogTemplate={(template, content, navigation) => <StageDialog template={template} content={content} registry={registry} strings={strings} close={() => navigation.closeDialog()} />}
        />
    );

    const routed = (
        <StageRouteShapeContext.Provider value={routeShape}>
            <StageScreenTitleContext.Provider value={{ title, setTitle }}>
                <StageDeclaredTitlesContext.Provider value={declaredTitles}>
                    <SceneRouterProvider router={router}>{host}</SceneRouterProvider>
                </StageDeclaredTitlesContext.Provider>
            </StageScreenTitleContext.Provider>
        </StageRouteShapeContext.Provider>
    );
    return notes.enabled ? <NotesProvider enabled knownSlices={knownSlicesOf(scene.structure)}>{routed}</NotesProvider> : routed;
}

interface StageScopeProps {
    scene: StageSceneApplication;
    notes: StageNotesState;
    routeState: ReturnType<typeof useStageRouteState>;
    strings: StageStrings;
    navigation: SceneNavigationContextValue;
    profile: UiProfile | undefined;
    prefersDark: boolean;
    shellSettings?: StageShellSettings;
    onSystemSchemeChange: (prefersDark: boolean) => void;
    children: ReactNode;
}

/**
 * What the Stage provides around the screen on the page and every dialog over it: the theme, the data and command scope, the
 * status line, and the dispatcher and invoker that point what the document does at the running application.
 */
function StageScope({ scene, notes, routeState, strings, navigation, profile, prefersDark, shellSettings, onSystemSchemeChange, children }: StageScopeProps) {
    const [activity, setActivity] = useState('');
    const { navigate } = navigation;

    useEffect(() => setActivity(''), [navigation.currentScreen, navigation.currentDialog]);

    useEffect(() => {
        const command = (event: Event) => {
            const detail = (event as CustomEvent<SceneCommandDetail>).detail;
            setActivity(`The modeled command “${detail.command}” is ready for input.`);
        };
        globalThis.addEventListener('cratis.scene.command', command);
        return () => globalThis.removeEventListener('cratis.scene.command', command);
    }, []);

    useEffect(() => {
        // What a component announces when it is outside a navigation host, or names only a screen: the same
        // destinations, executed by the host, once the model has them.
        const announced = (event: Event) => {
            const detail = (event as CustomEvent<SceneNavigateDetail>).detail;
            const destination: DestinationReference | undefined = detail.destination
                ?? (detail.dialog ? { kind: DestinationKind.Dialog, dialog: detail.dialog } : detail.targetScreen ? { screen: detail.targetScreen } : undefined);
            if (!destination) return;
            if (destination.dialog !== undefined) {
                if (scene.dialogTemplates?.some(candidate => candidate.name === destination.dialog)) navigate(destination);
                else setActivity(`The modeled dialog “${destination.dialog}” is not available in this Stage runtime.`);
            } else if (destination.screen !== undefined && !scene.screens.some(candidate => candidate.name === destination.screen)) {
                setActivity(`The modeled screen “${destination.screen}” is not available.`);
            } else {
                navigate(destination);
            }
        };

        globalThis.addEventListener('cratis.scene.navigate', announced);
        return () => globalThis.removeEventListener('cratis.scene.navigate', announced);
    }, [navigate, scene]);

    return (
        <IconAdapterProvider registry={stageIconAdapters}>
            <StageDesignProvider profile={profile} accent={shellSettings?.accent} prefersDark={prefersDark}>
                {shellSettings && <StageShellSettingsApplier settings={shellSettings} onSystemSchemeChange={onSystemSchemeChange} />}
                <ColorSchemeMirror />
                <StageApplicationContext scene={scene} screen={navigation.primaryScreen} notes={notes} />
                <StageDataProvider routes={routeState.routes} routesReady={routeState.ready} sceneCommandSchemas={scene.commandSchemas} parameters={navigation.primaryParameters ?? navigation.currentParameters} locale={strings.locale} locales={strings.locales} screen={navigation.primaryScreen ?? scene.screens[0]?.name ?? ''}>
                    <StageInteractions activity={activity} notesEnabled={notes.enabled} routesReady={routeState.ready} scene={scene} setActivity={setActivity} strings={strings}>
                        <StageStructureProvider structure={scene.structure} screens={scene.screens}>
                            <StageOutletsScope source={scene} screen={navigation.primaryScreen}>{children}</StageOutletsScope>
                        </StageStructureProvider>
                    </StageInteractions>
                </StageDataProvider>
            </StageDesignProvider>
        </IconAdapterProvider>
    );
}

interface StageInteractionsProps {
    activity: string;
    notesEnabled: boolean;
    routesReady: boolean;
    scene: StageSceneApplication;
    setActivity: (activity: string) => void;
    strings: StageStrings;
    children: ReactNode;
}

function StageInteractions({ activity, notesEnabled, routesReady, scene, setActivity, strings, children }: StageInteractionsProps) {
    const data = useStageData();
    const navigation = useSceneNavigation();
    const executeCommand = useStageCommandExecutor();
    const invoker = useMemo(() => createStageSliceInvoker(executeCommand, routesReady, data.refreshAfterCommand), [executeCommand, routesReady, data.refreshAfterCommand]);
    const fieldsFor = useMemo(() => sliceFieldsFrom(scene.commandSchemas), [scene.commandSchemas]);

    // Everything a document's interactions can do, pointed at the running application. The engine decides
    // what runs; this only says where a command goes and what a notification looks like.
    const dispatcher = createBrowserDispatcher({
        executeCommand: async (command, args): Promise<CommandOutcome> => {
            const commandType = registeredCommand(command);
            if (!commandType && !routesReady) {
                setActivity(`The modeled command “${command}” is waiting for Stage routes.`);
                return { isSuccess: false, validationErrors: [] };
            }

            if (!commandType) {
                setActivity(`The modeled command “${command}” is not registered by this Stage.`);
                return { isSuccess: false, validationErrors: [] };
            }

            const outcome = await executeCommand(command, args);
            if (outcome.messages.length > 0) setActivity(outcome.messages.join(' '));
            if (outcome.isSuccess) data.refreshAfterCommand();
            return { isSuccess: outcome.isSuccess, validationErrors: outcome.validationErrors, response: outcome.response };
        },
        // A navigation is a step the user can go back from, and its arguments are the screen's parameters - the
        // same address a row click or a deep link gives the screen.
        navigate: (screenName, args) => {
            if (scene.screens.some(candidate => candidate.name === screenName)) {
                navigateToScreen(screenName, screenArguments(args));
            } else {
                setActivity(`The modeled screen “${screenName}” is not available.`);
            }
        },
        navigateBack: () => globalThis.history?.back(),
        openDialog: async dialogTemplate => {
            const template = scene.dialogTemplates?.find(candidate => candidate.name === dialogTemplate);
            if (!template) {
                setActivity(`The modeled dialog “${dialogTemplate}” is not available in this Stage runtime.`);
                return { isConfirmed: false };
            }

            navigation.navigate({ kind: DestinationKind.Dialog, dialog: template.name });
            return { isConfirmed: true };
        },
        closeDialog: () => navigation.closeDialog(),
        confirm: async message => globalThis.confirm(message),
        setState: (target, value) => data.setState(target, value),
        notify: (level, message) => setActivity(`${level}: ${message}`),
        refreshQuery: async query => data.refreshQuery(query),
        raise: async trigger => setActivity(`The modeled trigger “${trigger}” is not available in this Stage runtime.`),
    });

    // A finding is what the engine could not do. Showing it is the whole difference between an interaction
    // that is broken and one that silently does nothing.
    const reportFindings = (findings: InteractionFinding[]) =>
        setActivity(findings.map(finding => finding.detail).join(' '));

    const interactionContext = {
        resolve: data.resolveBinding,
        localize: (key: string) => strings.dictionary[key] ?? key,
        responseContracts: stageResponseContracts(scene.responseContracts),
        ...(strings.resolveString && { resolveString: strings.resolveString }),
    };

    return (
        <StageChromeProvider state={{ locales: strings.locales, locale: strings.locale, setLocale: strings.setLocale, activity, notesEnabled }}>
            <SliceInvokerProvider invoker={invoker}>
                <SliceCommandFieldsProvider fieldsFor={fieldsFor}>
                    <InteractionScope dispatcher={dispatcher} context={interactionContext} attachments={[]} onFindings={reportFindings}>
                        {children}
                    </InteractionScope>
                </SliceCommandFieldsProvider>
            </SliceInvokerProvider>
        </StageChromeProvider>
    );
}

/**
 * Tells Arc's application context what is on screen: the screen being shown, and the identifiers the source model gave to its elements.
 * Feedback given anywhere on the screen carries both.
 */
export function StageApplicationContext({ scene, screen, notes }: { scene: StageSceneApplication; screen: string | undefined; notes: StageNotesState }) {
    useContributeApplicationContext({
        screen: screenContribution(scene.screens.find(candidate => candidate.name === screen)),
        values: { modelReferences: notes.modelReferences },
    });

    return null;
}

/** The composed screen, drawn against the Stage's own data: the rows, selections and routes its bindings resolve through. */
function StageScreen({ element, configuration, registry }: { element: SceneElement; configuration: EffectiveConfiguration | undefined; registry: ComponentRegistry }) {
    const data = useStageData();
    const publishOutputs = useComponentOutputsPublisher();
    const navigation = useOptionalSceneNavigation();
    return (
        <ScreenSlice screen={navigation?.primaryScreen}>
            <StageScreenTables element={element} outputScope={publishOutputs.scope}>
                <StageQueryBindings element={element} publishTitle />
                <StageDeclaredTitleScope screen={navigation?.primaryScreen}>
                    <SceneElementView element={element} registry={registry} resolveBinding={data.resolveBinding} queryResults={data.queryResults} onComponentOutputsChanged={publishOutputs} configuration={configuration} />
                </StageDeclaredTitleScope>
            </StageScreenTables>
        </ScreenSlice>
    );
}

interface StageDialogProps {
    template: DialogTemplate;
    content: SceneElement;
    registry: ComponentRegistry;
    strings: StageStrings;
    close: () => void;
}

function StageDialog({ template, content, registry, strings, close }: StageDialogProps) {
    const data = useStageData();
    const publishOutputs = useComponentOutputsPublisher();
    const resolved = resolveStringsInElement(content, strings.dictionary);

    // A dialog is modal: it sits above the shell, it is reachable with the pointer wherever the page is scrolled to, and
    // Escape closes it - which, through the navigation host, goes back to where it was opened from.
    useEffect(() => {
        const escape = (event: KeyboardEvent) => {
            if (event.key === 'Escape') close();
        };
        globalThis.addEventListener('keydown', escape);
        return () => globalThis.removeEventListener('keydown', escape);
    }, [close]);

    return (
        <div className='stage-dialog-backdrop'>
            <section role='dialog' aria-modal='true' aria-label={template.displayName ?? template.name} className='stage-dialog'>
                <button type='button' onClick={close}>Close</button>
                {/* Template dialogs own their table scope; only ConfirmDialog decisions preserve the originating list selection. */}
                <ScreenPlacement name={template.name}>
                    <StageScreenTables element={resolved}>
                        <SceneElementView element={resolved} registry={registry} resolveBinding={data.resolveBinding} queryResults={data.queryResults} onComponentOutputsChanged={publishOutputs} />
                    </StageScreenTables>
                </ScreenPlacement>
            </section>
        </div>
    );
}
