---
title: Build a Cratis Stage renderer target
description: Build a Cratis Stage renderer that turns Screenplay semantics into deterministic artifacts, with explicit profiles, admission checks, and verification.
---

A Cratis Stage renderer target turns a compiled Screenplay model into an in-memory plan of generated files. Build one when you need code for another framework or platform while keeping target-specific choices out of Screenplay and Stage's shared contracts. The plan holds the file bytes and metadata; publishing those files is a separate step.

```mermaid
flowchart LR
    Play[Screenplay files] --> Compile[SemanticModelCompiler]
    Compile --> ESM[Executable semantic model]
    ESM --> Execute[SemanticExecutionPlan]
    Execute --> Admit[Target admission]
    Admit --> Plan[IArtifactRenderPlanner]
    Plan --> Artifacts[ArtifactRenderPlan]
    Artifacts --> Publish[Managed publisher]
```

Rendering is the opposite direction from source recovery. A source adapter such as `IDotNetScreenplayAdapter` recovers source into Screenplay; an `IArtifactRenderPlanner` realizes Screenplay as target code. Do not interpret source-adapter facts as renderer inputs.

Start with one trusted Screenplay fixture and one generated artifact. Compile the whole logical application, define the target's exact profile, then check that the selected semantics can be implemented before emitting bytes. Once that plan is repeatable, verify the generated code with the target toolchain and expand the supported forms. CLI bundling comes after the planner works independently.

For repository placement and package boundaries, follow [Organize render target and source adapter repositories](target-repository-model.md). If you choose templates for emission, [Author a renderer kit](template-kits.md) explains where the interpreter stops and your language pack takes over. A kit does not replace the target's semantic admission checks.

The planner examples below use C# because Stage's public planning contracts are
.NET APIs. That is the implementation language of these examples, not a rule
that generated applications must use C#. A target owns its emitted language and
framework, as [Stage.Axon](https://github.com/Cratis/Stage.Axon) does for Java.
Verify artifacts with that target's toolchain and refuse unsupported semantics;
a recognized Screenplay code tag alone does not establish renderer support.

## Use the public contracts

Reference:

- `Cratis.Screenplay` for `ExecutableSemanticModel`, semantic identities, and `SemanticExecutionPlan`;
- `Cratis.Stage.Contracts` for `ArtifactRenderRequest`, profiles, scopes, planned artifacts, and diagnostics;
- target framework packages only from the target integration and generated-code verification projects.

For value-rule evaluation, use Screenplay's public `SemanticValidationRules.Check` API rather than copying the reference evaluator. Its single-rule and concept overloads return `Satisfied`, `Failed` or `NotEvaluable`; the last is an unsupported check, never a pass. Keep target-runtime validation dependencies in generated code, not in target-neutral fixture checks.

The renderer extension surface is the contracts under `Cratis.Stage.Contracts.Rendering`. The Cratis renderer is a useful behavioral example, but its admission classes, semantic indexes, naming code, emitters, scaffold conventions, and other internal helpers are Cratis implementation details. They are not reusable renderer APIs. Build target-owned equivalents around the public contracts rather than taking a dependency on `Cratis.Stage.Rendering.Cratis`.

### Cratis C# type-name convention

The Cratis target writes every generated C# file with short type names and ordinary `using` directives above the file-scoped namespace, sorted ordinally, the way a person writes C#. A namespace the generated project's global usings already import gets no directive, and `System` types use their C# keywords (`string`, `int`, `bool`). When a short name would be ambiguous above the namespace, such as a model concept named `TaskStatus` beside `System.Threading.Tasks.TaskStatus` from the global usings, the concept's namespace is imported with a directive inside the file-scoped namespace instead, which C# searches first. That directive is written with `global::` only when an enclosing namespace could rebind its first segment. A known collision instead receives a deterministic namespace alias, for example `using StageImport0 = global::Cratis.Arc.Identity;` and `StageImport0::IIdentityProvider`. Aliases also support generic and nested type references without adding ordinary import candidates. Generated expressions and signatures never fall back to fully qualified names. An uncataloged identity or unknown scope (including unknown bases, own usings, conditional directives, malformed layouts, or relocated authored spans) refuses finalization with `STAGE-CSHARP-IMPORT` and no publishable artifacts. This is a Cratis C# target convention, not a Screenplay or shared renderer-contract requirement.

The renderers still construct each reference fully qualified, so naming stays exact; the resolver rewrites the finished file. It models C# name lookup: type parameters and nested types, then the file's namespace, then each enclosing namespace out to the global namespace, then the file's `using` directives together with the project's global usings. It uses the complete application's generated declarations, even for a scoped plan, and an embedded catalog generated from the scaffold's compile assets. It does not inspect the output folder or user dependencies, so custom types belong outside generated namespaces, as described in [Customize a rendered application](customize-rendered-application.md#keep-custom-types-out-of-generated-namespaces). Authored C# bodies are never rewritten; their names only constrain which namespaces a file may import. Generated `nameof` references whose binding is shadowed are refused rather than silently rebound.

Authenticated command and reaction bodies are admitted against the scaffold's implicit BCL usings and nullable/warning-as-error settings, without executing them. Reaction bodies must satisfy the generated synchronous `IEnumerable<object>?` return contract; effect-only fallthrough, incompatible returns, and unsuppressed compiler warnings refuse generation. Reaction admission represents `EventContext` only as an opaque value: runtime member accesses without a parity-tested declaration are conservatively refused. Missing pinned reference material also refuses admission. An omitted specification remains a refused inventory owner with its exact original omission warning and recorded omission; mixed realized/omitted inventories are degraded, not complete. Genuine safety errors remain refused and nonpublishable.

Existing applications see a one-time text change in generated files on their next regeneration. The scaffold's `.editorconfig` sets `csharp_using_directive_placement = outside_namespace` to match.

## Compile Screenplay before calling the planner

Compilation belongs to the caller or orchestration layer, not the target planner. Compile every file in one logical application through `SemanticModelCompiler`. Stable document keys establish identity; display paths provide diagnostic context and must not establish identity.

```csharp
using System.Collections.Immutable;
using Cratis.Screenplay.Semantics;
using Cratis.Screenplay.Semantics.Execution;

var applicationName = "Projects";
var catalog = SemanticIdentityCatalog.Empty(
    ApplicationIdentity.Create(applicationName));
var documents = new[]
{
    (StableKey: "concepts", Path: "Concepts.play", Text: File.ReadAllText("Concepts.play")),
    (StableKey: "registration", Path: "Projects/Registration.play", Text: File.ReadAllText("Projects/Registration.play"))
}.Select(source => SemanticSourceDocument.Create(
    catalog.ResolveDocument(source.StableKey),
    source.StableKey,
    source.Path,
    source.Text)).ToImmutableArray();

var documentSet = SemanticDocumentSet.Create(documents, catalog);
var compilation = new SemanticModelCompiler().Compile(
    applicationName,
    documentSet);
if (!compilation.Success)
{
    foreach (var diagnostic in compilation.Diagnostics)
    {
        Console.Error.WriteLine($"{diagnostic.Code}: {diagnostic.Message}");
    }

    return;
}

var model = compilation.Value!.Model;
var execution = SemanticExecutionPlan.Compile(model);
if (!execution.Success)
{
    foreach (var issue in execution.Issues)
    {
        Console.Error.WriteLine($"{issue.Kind}: {issue.Details}");
    }

    return;
}

var executionPlan = execution.Plan!;
```

Do not create an `ArtifactRenderRequest` until both phases succeed. The execution plan is a capability-admitted view of the same model, and `ArtifactRenderPlan.Create(...)` rejects a request when `request.ExecutionPlan.Revision` differs from `request.Model.Revision`.

The portable execution plan deliberately supports a narrower executable subset than the complete semantic model. A target must honor execution-plan issues and must not reparse Screenplay syntax or names to bypass them. If a target needs semantics that are not present, keep that behavior unsupported until Screenplay exposes an additive executable contract.

## Keep diagnostic ownership clear

Each phase owns its failures:

1. `SemanticModelCompiler` owns source, parse, binding, and semantic diagnostics in `compilation.Diagnostics`.
2. `SemanticExecutionPlan.Compile(...)` owns portable execution-capability issues in `execution.Issues`.
3. The target planner owns profile-admission, target-capability, and target-emission diagnostics in `ArtifactRenderPlan.Diagnostics`.
4. The publisher owns destination safety, ownership, recovery, and write failures.

Publishers must honor `ArtifactRenderPlan.RequiredRemovals`: delete each listed file atomically with the plan's writes, refuse if its hash differs from `ExpectedSha256`, and treat an absent file as already removed. A publisher that ignores removals is refused by `CheckPublication` with `CratisPublicationCheck.UnsafeRemovals` (`STAGE-REDUCER-005`) rather than leaving a migrated read model with two reducers. See [Required removals](../reference/render-plans.md#required-removals).

Do not copy compiler diagnostics or execution issues into target diagnostic codes. Orchestration can map all three diagnostic types into one presentation model, but each phase's native code or issue kind, details, severity when present, and location or semantic identity remain authoritative.

Use `ArtifactRenderDiagnostic` for an unsupported but valid request. Use stable, target-owned codes and attach the affected `SemanticId`; use the default identity only for a genuinely application-wide diagnostic.

```csharp
static ArtifactRenderDiagnostic Unsupported(
    string message,
    SemanticId artifact) => new(
        "ACME-RENDER-002",
        ArtifactRenderDiagnosticSeverity.Error,
        message,
        artifact);
```

An `Error` makes `ArtifactRenderPlan.Success` false. `Information` and `Warning` do not.
`Outcome` distinguishes `Complete`, `Partial`, and `Refused`. A Cratis partial plan retains
its errors and lists every omitted specification in `Refusals`; only an explicitly
partial-aware publisher may accept it. `Success` alone never authorizes partial output.
See [Render around refused specifications](../reference/stage-rendering.md#render-around-refused-specifications)
for `CratisPlanOptions.Refusals`, the hashed profile input, and the supported codes.

| Diagnostic | Severity | Meaning |
| --- | --- | --- |
| `STAGE-PLAN-007` | Information | Rendered around N refused specifications; `Outcome` is Partial and `Success` remains false. |

Invalid contract construction, such as a malformed scope, a traversing artifact path, or colliding output paths, throws `InvalidArtifactRenderContract`; those are programmer or integration errors rather than unsupported target semantics.

## Define and admit an exact target profile

`ArtifactRenderProfile` records all realization choices that can change output. At minimum, version:

- the stable target identity and exact target profile version;
- the stable renderer identity and exact renderer version;
- the target framework or package generation;
- projection, persistence, concept, and optional transport conventions;
- every scaffold, template, configuration, or schema input that affects artifacts.

Resolve input bytes before planning. Do not derive versions or templates from ambient packages, the destination, or the machine running the renderer.

For rendered inline or file-backed implementation bodies, the Cratis planner retains an order-independent
`ArtifactRenderPlan.InlineCodeFingerprint`. It authenticates each body's original content hash, language,
requirement, placement and byte source, including bodies that safely degrade (`STAGE-DEGRADE-003`).
The fingerprint participates in the plan digest independently of emitted artifact bytes and appears as
`inlineCodeFingerprint` in `.stage/completeness.json` (under `Source/<application>/` with service layout).
Plan copies, acceptance changes and regenerated reports retain it. Plans without rendered inline bodies
keep a null fingerprint, omit the report field and retain their existing digest behavior.

```csharp
using System.Collections.Immutable;
using System.Text;
using Cratis.Stage.Contracts.Rendering;

var projectInput = ArtifactRenderInput.Create(
    "project-file",
    "1",
    ImmutableArray.CreateRange(Encoding.UTF8.GetBytes(
        "{\n  \"name\": \"generated-application\"\n}\n")));

var profile = ArtifactRenderProfile.Create(
    target: "acme",
    targetVersion: "3.2.0",
    renderer: "acme-code",
    rendererVersion: "1.0.0",
    inputs: [projectInput]);
```

`ArtifactRenderInput.Create(...)` validates the name and version, stores immutable bytes, and computes a lowercase SHA-256 hash. `ArtifactRenderProfile.Create(...)` rejects duplicate name-and-version pairs and orders inputs by ordinal name and version.

The planner must still admit the profile. Match all four identity/version fields and an exact input roster. Reject missing, extra, renamed, or unexpectedly versioned inputs with a target diagnostic. Do not use `Single()` or `SingleOrDefault()` on unadmitted input so a wrong profile cannot turn into an incidental exception.

```csharp
static bool Supports(ArtifactRenderProfile profile)
{
    if (!string.Equals(profile.Target, Target, StringComparison.Ordinal) ||
        !string.Equals(profile.TargetVersion, TargetVersion, StringComparison.Ordinal) ||
        !string.Equals(profile.Renderer, Renderer, StringComparison.Ordinal) ||
        !string.Equals(profile.RendererVersion, RendererVersion, StringComparison.Ordinal) ||
        profile.Inputs.Length != 1)
    {
        return false;
    }

    var input = profile.Inputs[0];
    return string.Equals(input.Name, "project-file", StringComparison.Ordinal) &&
        string.Equals(input.Version, "1", StringComparison.Ordinal);
}
```

Accepted input bytes must be parsed or copied deterministically wherever they affect output. `ArtifactRenderPlan` carries target and renderer versions and, in `InputProvenance`, the profile input digests, every implementation input and the planner component versions. Provenance stays outside the output-only `Digest` and has its own digest. The target's profile contract and support matrix must still document the accepted roster.

### Localized Cratis validation messages

Screenplay retains `$strings.<key>` in the ESM as a **key**, not display text. For command or concept validation rules and command `require` guards that use these keys, pass the companion `.strings` file contents as `stringsFiles`: a map from relative `<base>.<locale>.strings` paths (using `/`, not `\`) to original file contents.

When the model declares `default locale nb`, pass the merged `ApplicationSyntax` from the same compilation as the first argument to `CratisRendering.CreateProfile`. Omit `defaultLocale` unless the host needs to assert the same default. A missing catalog for the declared locale (`PLAY1174`) or a conflicting host default (`PLAY1175`) throws `ModelDefaultLocaleRefused` with the diagnostic at the declaration. When the model is silent, catalog contents and an explicit default must still be supplied together. The original overload without syntax still requires that pair and cannot infer a declaration from the ESM.

Source-backed `CratisRendering.PlanFrom` returns the same located diagnostics and no artifacts on refusal. If the caller supplies a profile catalog, Stage checks it against the declaration. Otherwise, Stage uses the companion `.strings` files captured under the selected model root at load time (the parent directory for a single-file model load). Live preview puts the admitted default first in `/stage/locales`, which is the language the preview starts in; a missing declared locale prevents the model from becoming ready. Models that do not declare a locale retain their existing behavior.

Locale tags are checked syntactically without consulting the planner host's installed culture data. The generated application needs culture data (such as ICU) that supports the selected locales. The artifact planner only consumes validated, hashed profile bytes. Without a catalog, `STAGE-ESM-002`/`STAGE-ESM-005` still reject these validation messages.

```csharp
// The compiled source declares `default locale nb`.
var profile = CratisRendering.CreateProfile(
    applicationSyntax,
    model.Application.Name,
    new CratisRenderingOptions("Invoices", "Invoices"),
    scene: null,
    stringsFiles: new Dictionary<string, string>
    {
        ["invoicing.en.strings"] = "invoices.reasonRequired = \"Reason is required\"\n",
        ["invoicing.nb.strings"] = "invoices.reasonRequired = \"Begrunnelse kreves\"\n"
    });
var request = new ArtifactRenderRequest(
    model,
    executionPlan,
    profile,
    new ArtifactRenderScope(ArtifactRenderScopeKind.Application, model.Application.Id));
var plan = new CratisArtifactRenderPlanner().Plan(request);
```

The profile validates file names and assignments with Screenplay's `StringsFile.Parse`, merges keys by locale, and accepts a key repeated across files only when every file gives it the same value. A key with conflicting values throws `InvalidCratisBackendApplicationScaffold` naming the key, the locale and both files; one value never silently overwrites another. Locale tags that differ only by case are rejected rather than depending on discovery order. It emits `GeneratedStrings.cs` from the catalog contents. For multiple languages, Stage writes `Cratis:Arc:Localization` in the generated `appsettings.json` using the supported language tags and default from `localization.json`. Each tag must be a canonical .NET culture name recognized by Arc at startup. Arc selects the request's UI culture from `Accept-Language`, sends the selected tag in `Content-Language`, and keeps number and date formatting invariant. Stage does not add a second request localization middleware. Single-language scaffolds keep their existing behavior. Generated validators resolve text at **validation time** using `CultureInfo.CurrentUICulture`: first the requested locale, then its parent locales, then the declared default. A missing translation in a non-default locale falls back; a referenced key absent from the default locale blocks planning with `STAGE-ESM-018` and **zero artifacts**. Backend validation and requirement messages use plain text: doubled apostrophes become single apostrophes, and ICU-quoted braces are printed literally. Because these messages do not take arguments, an unquoted ICU placeholder in any locale for a referenced validation or requirement key blocks planning with `STAGE-ESM-090` and **zero artifacts**. Control characters and surrogate code units in **any** catalog value cause `CreateProfile` to throw `InvalidCratisBackendApplicationScaffold`, even if no rule references the key; this also excludes emoji represented by surrogate pairs. Line separators (U+2028 and U+2029) and other non-printable characters that the catalog accepts are escaped in generated C# string literals. Arc's validation-result `Message` contains localized text; `State` retains the original `$strings.<key>`. Generated `then error "$strings.<key>"` specifications assert `State`, matching the reference evaluator's key comparison rather than pinning a process locale. Literal and generated-default messages remain unchanged. This is a backend validation-message realization, not a general-purpose strings resolver for screen labels or constraint errors.

#### Localization catalogs

With a catalog that has English strings, an application-scope plan also contains the catalogs Arc's localization reads. Values are copied unchanged; a value that parses with Screenplay's `StringsValue.Parse` is already an ICU MessageFormat 1 message.

| Artifact | Contents |
| --- | --- |
| `<slice folder>/messages.en.json` | The English messages of the keys only that slice uses. |
| `Shell/messages.en.json` | The English messages of every other key: used by several slices, by the application outside a slice, or by nothing. |
| `locales/<tag>/<namespace>.json` | The translations of one locale, one file per namespace. `<tag>` is the locale in BCP 47 casing, such as `nb-NO`. |
| `localization.json` | The model's languages and the default language. |

A message ID is `app.<key>`, and the namespace is the first segment of the key: `hours.title` becomes `app.hours.title` in the namespace `hours`. A single-segment key becomes `app.common.<key>`. IDs come from the keys alone, so moving a `.play` or `.strings` file changes none of them. A translation of a key that English does not define is not emitted. Only a whole string value like `$strings.hours.title` is a reference. A mention of the token inside literal text is not.

When `localization.json` lists more than one language, the frontend also shows the text Cratis Components draws itself, such as dialog buttons, date pickers and table chrome, in the active language. The language selector in the topbar switches that text together with the application's own and sets the document `lang`. `package.json` then depends on `@cratis/arc.locale.<tag>` and `@cratis/components.locale.<tag>` for each language a pack is published for, currently Norwegian Bokmål (`nb`, which also covers `nb-NO`). A language without a pack shows that platform text in English. An application with one language gets none of this.

An inline notification such as `notify info $strings.workItem.closed` can bind a named placeholder such as `{title}` with an indented `with title from item.title`. Scene resolves the named bindings, and Arc formats the message in the active language of that application root, falling back through its catalogs if a translation is missing or cannot be formatted. If no catalog can format it, Stage shows a finding with the key and no bound values. This does not change static `$strings` references, such as labels. Re-render an existing application to adopt the updated runtime and Scene packages.

Render the whole application when adding or changing a catalog, or when a slice stops owning a catalog. Publishing only a scoped plan can otherwise leave the same English message ID in both the slice and Shell catalogs.

The plan fails, with no artifacts, for the errors below. Warnings do not stop rendering.

| Code | Cause |
| --- | --- |
| `STAGE-ESM-082` | The model or one of its screens uses `$strings` and the catalog has no `en` strings, or uses a key that another locale defines and `en` does not. English is the source every other locale translates. |
| `STAGE-ESM-083` | Two keys map to one message ID, such as `title` and `common.title`. |
| `STAGE-ESM-084` | A key's first segment cannot name a catalog. `overrides` is reserved for overrides of platform messages. |
| `STAGE-ESM-085` | A value is not a valid message. The diagnostic names the key, the locale and the position. |
| `STAGE-ESM-086` | A translation lacks a placeholder of the English message, or has one English lacks. The diagnostic names the key, the locale and the placeholder. |
| `STAGE-ESM-087` | Two catalogs would have the same path on a case-insensitive filesystem, such as `Project.json` and `project.json` in one locale. The diagnostic names both paths. |
| `STAGE-ESM-088` | A `.strings` filename uses a deprecated locale tag. The diagnostic names the file and its canonical replacement. |
| `STAGE-ESM-089` | A `.strings` filename uses a locale that is not a language tag Arc's localization accepts, such as `en-US-GB`. A tag is a language, then an optional script, region and variants in alphabetical order. Also reported when two filenames spell one language, such as `en` and `eng`; the diagnostic names both. |
| `STAGE-ESM-090` | A localized validation, requirement, or clock-validation message uses an ICU placeholder, but the message takes no arguments. The diagnostic names the key, the locale and the zero-based position in the value. Quote braces with apostrophes if they are meant to be literal. |
| `STAGE-ESM-091` | **Warning:** A `.strings` filename uses `no` or `no-NO`. The diagnostic names the file and recommends `nb` or `nb-NO`, respectively. |

Locale casing is normalized automatically. Rename files that use `iw`, `in`, `ji`, `jw`, `mo`, `sh`, `tl`, or `cmn` to use `he`, `id`, `yi`, `jv`, `ro`, `sr-Latn`, `fil`, or `zh`, respectively. The renderer also rejects `art-lojban`, `en-GB-oed`, `no-bok`, `no-nyn`, `zh-guoyu`, `zh-hakka`, `zh-min-nan`, and `zh-xiang` and suggests their modern tags.

The diagnostic also covers the region aliases `UK` → `GB`, `YU` → `RS`, `DD` → `DE`, `ZR` → `CD`, `BU` → `MM`, and `TP` → `TL`, plus `SU` → `RU` in Russian tags. The replacement for `SU` can depend on the language and script, so Stage does not recommend `RU` for other languages.

Use `nb` (or `nb-NO` for Norway) in catalog filenames to load the Norwegian Bokmål platform packs for Arc and Cratis Components. Stage warns about `no` and `no-NO` but does not rename catalogs or change the rendered locale.

The scaffolded application project keeps these files out of the web content. `GeneratedStrings.cs` and the `strings` literal in `src/stage.ts` are still emitted.

:::caution[Renaming events]
An event's Chronicle id is its stored name: the `id` pin, otherwise the name. Its generated class follows the current name. ESM v16 carries a differing pin as `storedName`, rendered as `[EventType("Original")]`; unpinned events retain argument-free `[EventType]`.

Before writing, publishers must call `CratisRendering.CheckPublication` at every scope and refuse every non-`Compatible` result. Only these publishers enforce `STAGE-EVENT-002` for changed ids. Existing `cratis render` versions check only scoped plans and refuse only `RequiresApplicationScope`; they do not enforce this diagnostic. The CLI integration is tracked in [Cratis/cli#354](https://github.com/Cratis/cli/issues/354). Pin the existing id in the model, add a new event instead of renaming, or write an event type migration. If the release baseline records the wrong name, correct it per Screenplay decision 0070.

A rename without a pin still orphans stored events: a renderer cannot distinguish it from deleting one type and adding another. Use the Screenplay workspace/MCP rename, which pins by default.
:::

## Carry a release-baseline assessment

To warn about frozen event revisions without adding file I/O to the planner, set
`ArtifactRenderRequest.ReleaseBaseline` before planning. The default is
`ReleaseBaselineAssessment.NotSupplied`: bare-ESM callers remain unchecked and keep
their existing artifacts and diagnostics.

For a caller that holds an authoritative `SemanticCompilation` and its model root,
this excerpt computes the assessment without admitting or writing anything:

```csharp
using Cratis.Screenplay.Workspaces;
using Cratis.Stage.Contracts.Semantics;

var baselineRead = ReleaseBaselineStore.Read(
    screenplayRoot, compilation.Documents.IdentityCatalog.Application);
var assessment = StageReleaseBaseline.Check(compilation, baselineRead);
var assessedRequest = request with { ReleaseBaseline = assessment };
var plan = new CratisArtifactRenderPlanner().Plan(assessedRequest);
```

The excerpt assumes a successful `SemanticCompilation` named `compilation`, a
`screenplayRoot`, and a render `request` for that compilation. The workspace overload
accepts unsaved authoring state directly. Neither overload guesses identities: missing
authoritative document or event assignments make a present baseline check unavailable.
Reconstructed compilations must retain the same semantic revision. Source loading
reads `.screenplay/release-baseline.json` under the model root and exposes the
assessment through `LoadedSemanticModel.ReleaseBaseline`; `PlanFrom` forwards it.

Assess the entire application before selecting a render scope. The Cratis planner
adds `STAGE-BASELINE-001` through `004` warnings for changed, missing, unreadable,
and unavailable or stale assessments. Add warnings after blocking admission, or
check error severity rather than diagnostic count, so a warning-only plan still
succeeds with identical artifact bytes. See [Baseline warning codes](../reference/plan-from-sources.md#admitted-release-revisions).

The baseline comes from an explicit `screenplay baseline admit` release step.
Use `screenplay baseline check <root>` as the CI gate; warnings are not an equality
or Chronicle compatibility gate. Baseline assessment and destination publication
checks are independent: `CheckPublication` still refuses changed event type ids
with `STAGE-EVENT-002`, even on a plan carrying baseline warnings.

## Implement a pure planner

`IArtifactRenderPlanner.Plan(...)` is a pure planning boundary. Given the same immutable request, it must return the same plan or the same contract failure. It must not:

- read or write files;
- start a compiler, formatter, package manager, or other process;
- use the network;
- read the clock, random values, environment variables, current directory, or machine identity;
- inspect installed or workspace dependencies;
- mutate the semantic model, execution plan, profile, or profile input bytes.

```csharp
using Cratis.Screenplay.Semantics;
using Cratis.Stage.Contracts.Rendering;

namespace Acme.Screenplay.Rendering;

public sealed class AcmeArtifactRenderPlanner : IArtifactRenderPlanner
{
    public const string Target = "acme";
    public const string TargetVersion = "3.2.0";
    public const string Renderer = "acme-code";
    public const string RendererVersion = "1.0.0";

    public ArtifactRenderPlan Plan(ArtifactRenderRequest request)
    {
        var diagnostics = new List<ArtifactRenderDiagnostic>();
        var artifacts = new List<PlannedArtifact>();

        if (!Supports(request.Profile))
        {
            diagnostics.Add(new(
                "ACME-RENDER-001",
                ArtifactRenderDiagnosticSeverity.Error,
                "The request does not match the supported target, renderer, versions, and input roster.",
                request.Model.Application.Id));

            return ArtifactRenderPlan.Create(request, [], [.. diagnostics]);
        }

        var selected = SelectScope(request);
        diagnostics.AddRange(Admit(request, selected));
        if (diagnostics.Any(_ => _.Severity == ArtifactRenderDiagnosticSeverity.Error))
        {
            return ArtifactRenderPlan.Create(request, [], [.. diagnostics]);
        }

        artifacts.AddRange(Emit(request, selected));
        if (request.Scope.Kind == ArtifactRenderScopeKind.Application)
        {
            artifacts.Add(PlannedArtifact.CreateBinary(
                "project.json",
                request.Profile.Inputs[0].Bytes));
        }

        return ArtifactRenderPlan.Create(
            request,
            [.. artifacts],
            [.. diagnostics]);
    }

    // Supports, SelectScope, Admit, and Emit are deterministic target-owned code.
}
```

The sample shows the sequencing, not reusable helper APIs. `SelectScope`, `Admit`, and `Emit` are target-owned functions that you implement against the public semantic and rendering contracts.

## Admit target semantics before emission

Create one target-owned admission phase. Evaluate the selected artifacts and all semantics reachable from them before emitting dependent files. Admission must decide whether the target can exactly realize:

- each reachable slice kind;
- command validation and authorization;
- produced-event destinations, conditions, and property mappings;
- projection transitions and affected-instance cardinality;
- query cardinality, delivery, keys, and authorization;
- concepts, composite types, optionality, and validation;
- executable specification values and expectations;
- target lifecycle, persistence, transport, and package choices.

Collect independent target diagnostics so an author can fix several issues in one pass. When a required semantic fails admission, do not emit its dependent artifacts. Never substitute thinner code, an unfinished implementation, an empty handler, a placeholder value, or a guessed default.

Build target-local indexes keyed by `SemanticId`. Use `ExecutableSemanticModel` and `SemanticExecutionPlan` mappings for command production, destinations, properties, projection transitions, affected-instance keys, queries, and typed specification values. Never join artifacts by a short or display name.

For examples of how one target makes these decisions, consult the [Cratis target-specific appendix](#appendix-cratis-target-specific-admission). Its validation, authorization, reducer and version limits describe the Cratis target, not requirements for another target. Continue with scope selection below to define which admitted artifacts your planner emits.

## Apply scope semantics consistently

`ArtifactRenderScopeKind` has four admitted values:

- `Application` selects the entire application;
- `Module` selects one module and everything below it;
- `Feature` selects one feature and everything below it, including nested features;
- `Slice` selects one slice.

The accompanying `ArtifactRenderScope.Artifact` must be the matching semantic identity in `request.Model`. `ArtifactRenderPlan.Create(...)` rejects unknown kinds, unset identities, an application scope with the wrong application identity, and module, feature, or slice identities outside the model.

Selection and dependency closure remain target responsibilities. Define whether a narrow scope emits:

- a compilable closure containing every referenced common and target artifact; or
- an intentionally incomplete review fragment.

Do not call a fragment compilable. Admission must include every semantic dependency required by the documented policy. Application scope normally includes application-wide configuration, scaffolding, and common types; narrower scopes should not silently acquire destination-dependent files.

For the Cratis target's dependency policy and required policy-layout migration before scoped publication, use [Cratis scope dependencies and publication checks](#cratis-scope-dependencies-and-publication-checks). These destination checks belong to publication, not to the pure planner.

Any artifact present in two scopes must have the same normalized path, kind, and exact bytes. Scope changes selection only; they must not change how the same artifact is rendered.

## Produce deterministic artifacts

### Never write a file header

Targets and templates must not write the caller's file header. `ArtifactRenderPlan.Create`
applies it once to final content, after symbol resolution, and shifts implementation stub
locators to address the published bytes. Exact profile admission must ignore inputs matched
by `ArtifactFileHeader.IsInput`; the core validates those inputs. Declare language syntax through
`ArtifactRenderRequest.CommentSyntaxes`, never in templates. The default table and refusal rules
are in [File header option](../reference/plan-from-sources.md#file-header-option).

Header ownership is explicit: authored text that happens to match the header is still authored
text and receives another header. Recreating a plan from its own artifacts preserves the
`PlannedArtifact.AppliedFileHeaderSha256` marker and does not prepend again. Pipelines rebuilding
artifacts after planning must preserve both the headed bytes and this marker. A pipeline that
publishes without an `ArtifactRenderPlan` can use `ArtifactFileHeader.Apply` instead; planners
must not call it themselves. These contracts do not change Axon's profile admission; adoption
there is a separate target update.

### Normalize output

Create every output in memory with the public factories:

```csharp
var source =
    "export interface RegisterProject {\n" +
    "    name: string;\n" +
    "}\n";

var artifact = PlannedArtifact.CreateText(
    "src/register-project.ts",
    source);
```

`PlannedArtifact.CreateText(...)` normalizes CRLF and CR to LF, encodes UTF-8 without a byte-order mark, and computes a lowercase SHA-256 hash. `PlannedArtifact.CreateBinary(...)` preserves exact bytes and hashes them.

`ArtifactRenderPlan.Create(...)` then:

- verifies the model/execution-plan revision and scope;
- revalidates and normalizes artifact paths;
- orders artifacts by ordinal relative path;
- rejects duplicate paths and case-insensitive collisions;
- deterministically orders diagnostics by severity, code, semantic identity, and message;
- copies target, renderer, application, and semantic revision metadata into the plan.

Artifact paths must be slash-separated and relative. Rooted paths, drive-qualified paths, empty segments, `.`, and `..` are invalid.

The target must also make its own emission deterministic:

- order declarations by stable semantic identity or another documented stable key;
- sort every dictionary, set, and filesystem-derived input before it reaches the request;
- never let enumeration order choose semantics or resolve a conflict;
- keep physical workspace roots and publication destinations out of content;
- resolve all templates and package versions into the profile before planning;
- avoid timestamps, generated random identifiers, machine-specific headers, and formatter-version drift.

The Cratis renderer orders read-model parameter declarations, generated constructor arguments, and assertions by ordinal semantic ID so serializing and deserializing the model does not change artifact bytes. This can change positional record parameter order in directly source-generated output from source declaration order; the captured route already uses canonical order.

A plan describes destination-independent bytes. Publication, staging, stale-file removal, recovery, and overwrite policy belong after successful planning.

## Verify the generated code

Deterministic bytes do not prove that a target toolchain accepts the generated application. Add target-owned verification that:

1. creates a request from trusted Screenplay fixtures and an exact profile;
2. requires successful compilation, execution-plan admission, and target planning;
3. materializes the plan's exact bytes into a fresh temporary directory without rewriting or formatting them;
4. verifies each materialized file against the planned SHA-256;
5. restores only exact pinned target dependencies from trusted sources;
6. runs the target compiler or build with warnings treated as errors;
7. runs focused target-framework tests where compilation cannot prove behavior;
8. repeats in a clean environment to expose ambient dependency assumptions.

Keep formatting and code generation inside the pure planner. A verifier that reformats or patches generated files is testing different artifacts from those in the plan.

Treat generated build definitions as code execution. Verify trusted fixtures in an isolated environment, and do not execute package scripts or build targets from untrusted profile inputs.

## Specify the renderer

At minimum, add specifications for:

1. exact target, renderer, version, and profile-input admission;
2. missing, extra, malformed, or wrong-version profile inputs failing closed;
3. every supported semantic form producing expected paths, kinds, bytes, and hashes;
4. unsupported reachable semantics producing target errors and no dependent artifacts;
5. compiler diagnostics and execution issues remaining owned by their upstream phases;
6. reversed semantic and profile-input enumeration producing byte-identical plans;
7. repeated planning producing byte-identical plans without filesystem, process, network, clock, or environment effects;
8. application, module, feature, and slice scope selection and dependency policy;
9. shared artifacts having identical paths and bytes across scopes;
10. rooted, drive-qualified, empty-segment, and traversing paths being rejected;
11. duplicate and case-insensitive-colliding paths being rejected;
12. changed accepted input bytes deterministically changing every affected artifact;
13. specifications rendering from typed semantic values without string guessing;
14. the exact generated package closure compiling against pinned versions.

Golden files are useful for review, but assert the plan metadata and diagnostics as well as source text. Add invariance tests that perturb input order; one successful snapshot does not prove determinism.

## Integrate through the CLI's static roster

The Cratis CLI uses a static, reviewed roster of bundled targets. It does not discover arbitrary renderer packages from the analyzed workspace. The current CLI wrapper contract and roster are internal CLI implementation seams, not a public plugin API.

To bundle a target, coordinate a CLI change that:

1. adds a target package reference and an internal target wrapper under `cli/Source/Cli/Commands/Render`;
2. gives the wrapper a stable command-line target name;
3. constructs the exact immutable profile and resolved inputs;
4. calls the target planner with the admitted model and execution plan;
5. explicitly adds the wrapper to `RenderTargetRoster`;
6. adds target selection, profile, package-closure, plan, and publication specifications;
7. passes successful plans to the existing managed artifact publisher.

The current CLI command requests application scope. Module, feature, and slice scopes are public planner-contract capabilities, but users cannot select them until the CLI adds explicit command support.

Preserve the static roster. Workspace plugin loading would execute code across a larger trust boundary and allow unreviewed dependency and target-version conflicts.

## Document the support contract

Publish a target support matrix that distinguishes:

- supported Screenplay semantic forms;
- blocked forms and their target diagnostic codes;
- exact target, renderer, compiler, runtime, and package versions;
- exact profile inputs and defaults;
- scope and dependency-closure behavior;
- generated artifact layout and text conventions;
- generated-code verification fixtures;
- known non-bijective source-recovery concerns.

A source adapter recovering generated code can be an additional regression oracle, but it cannot prove behavioral equivalence. Target realization choices that Screenplay does not express will not round-trip.

## Implementation checklist

Before declaring a target ready:

- [ ] Compile the complete logical application with stable document keys.
- [ ] Stop on compiler diagnostics or execution-plan issues before target planning.
- [ ] Define stable target and renderer identities with exact versions.
- [ ] Resolve and hash every external input before creating the profile.
- [ ] Admit the exact profile roster and fail closed on every mismatch.
- [ ] Implement scope selection and document narrow-scope dependency behavior.
- [ ] Index and join semantics by `SemanticId`, never display names.
- [ ] Admit all selected and reachable semantics before dependent emission.
- [ ] Keep `Plan(...)` free of filesystem, process, network, clock, random, and ambient-state access.
- [ ] Emit all artifacts in memory through `PlannedArtifact` factories.
- [ ] Leave headers to Stage, ignore header inputs in target admission, and declare comment syntax on the request.
- [ ] Make ordering, names, paths, text encoding, line endings, and hashes deterministic.
- [ ] Preserve diagnostic ownership and use stable target-owned codes.
- [ ] Verify profile, admission, scope, collision, and determinism behavior with specifications.
- [ ] Materialize and compile the exact generated bytes against pinned target dependencies.
- [ ] Document the support matrix, profile, artifact layout, diagnostics, and verification environment.
- [ ] Add the target to the CLI only through its reviewed static roster.

## Public API reference

The renderer-facing public contracts are defined in:

- `Source/Contracts/Rendering/IArtifactRenderPlanner.cs`
- `Source/Contracts/Rendering/ArtifactRenderProfile.cs`
- `Source/Contracts/Rendering/ArtifactRenderPlan.cs`
- `Source/Contracts/Rendering/ArtifactFileHeader.cs`
- `Source/Contracts/Rendering/ArtifactCommentSyntax.cs`
- `Source/Contracts/Rendering/ArtifactFileHeaderResult.cs`

Use the Screenplay `SemanticModelCompiler` and `SemanticExecutionPlan` APIs shown above to build the request. Renderer-specific files under `Source/Rendering.Cratis` can illustrate one target's decisions, but they are not a shared helper library or an extension contract for other targets.

## Appendix: Cratis target-specific admission

Use this appendix when comparing your target's admission policy with the Cratis renderer or diagnosing a Cratis plan. It collects that target's command validation, constraints, authorization, executable-body and ESM-version limits. Another renderer defines its own support boundary and must refuse semantics it cannot faithfully implement. Return to [scope selection](#apply-scope-semantics-consistently), [artifact emission](#produce-deterministic-artifacts) or [generated-code verification](#verify-the-generated-code) for the implementation path.

### Cratis scope dependencies and publication checks

The Cratis target includes the concepts, composite types and authorization policies referenced by selected slices, including transitive composite-type dependencies. Unreferenced shared declarations are excluded from module, feature and slice plans; application plans still include all concepts and composite types. Shared artifacts keep the same paths and bytes across scopes.

Cratis scoped plans target an already-scaffolded repository. They do not include the application scaffold or other slices' event and read-model declarations. Those declarations must already exist when a selected slice references them. Each modeled policy has its own `GeneratedPolicies/{Name}Policy.cs` file, named from the whole application model, never from the selection; after the policy-layout migration below, the shared policy runtime does not depend on which operations are selected, so regenerating one slice preserves other operations' policies.

**Before your first scoped render after upgrading from the aggregate policy layout, render the entire application.** The old `GeneratedPolicies/Policies.cs` contains every generated policy class and registration. A scoped render replaces that file but creates new policy files only for its selected operations, silently removing unselected operations' policy classes and registrations. An application-scope render migrates every operation and opaque use site to the split layout before subsequent scoped renders.

The pure planner does not inspect destination files. Before writing a scoped Cratis plan, publishers must call `CratisRendering.CheckPublication(plan, readExistingFile)`. The reader receives an application-root-relative path and returns its text, or null only when the file is confirmed absent; a read failure must throw so the check fails closed. The typed `CratisPublicationCheck.Compatible` result means the destination passed these checks; `CratisPublicationCheck.RequiresApplicationScope` carries the offending `Paths` and a `Reason`. On the latter, refuse publication or render the entire application first.

The policy-layout check reads only `GeneratedPolicies/Policies.cs`, `GeneratedPolicies/PolicyBodies.cs` and `TypedContexts/PolicyContext.cs` paths that the plan itself would overwrite, using their planned placement. It checks content, not mere file presence: the split layout keeps these legacy paths. Identical planned text (after newline normalization) is compatible; otherwise C# declarations must identify the selection-independent registry and shared declarations, without aggregate `StagePolicy_*` classes, per-site bodies or `TypedContext_*` wrappers. Unrecognized content requires application scope. Application-scope plans always pass the policy-layout check. A scaffold-only plan never contains policy files, so there is no policy layout to check. Event-identity and removal checks still apply at every scope.

The localization check compares planned catalogs and `localization.json` against the destination. It also checks for an English catalog in each selected slice folder that no longer has one in the plan. A new, changed, or obsolete catalog requires an application-scope render.

These checks do not replace the publisher's destination ownership, concurrency, recovery or write-failure checks. See [publication checks](../reference/plan-from-sources.md#publication-check) for the signature and caller flow.

### Resolve command capability refusals

| Code | Meaning | Action |
| --- | --- | --- |
| `STAGE-ESM-005` | A command shape or validation implementation cannot be rendered faithfully. Each unsupported command capability reports its own reason, with the command identity retained for source navigation. An unknown rule kind or undefined severity on a command instead degrades with `STAGE-DEGRADE-002`, denying the operation and skipping its specifications with `STAGE-ESM-011`; concept rules still refuse. | Read every reported reason, not just the first. Use the corresponding model fix below. |
| `STAGE-ESM-053` | Neither a production nor its command names an event source. Stage does not yet render event-source identity allocation for such a production ([Stage#629](https://github.com/Cratis/Stage/issues/629)). | Supply the intended destination in the model. A production that requires Stage to invent an identity remains refused. |

The `STAGE-ESM-005` reasons do not widen or narrow admission. Requirements have no authored name in the ESM, so diagnostics identify their one-based position and referenced command properties. Several reasons can share the same code and command identity.

| Reason | Why it is refused | Model fix |
| --- | --- | --- |
| Unresolved event or command property type | Stage cannot emit a C# type for the named property. | Declare a supported primitive, concept, or composite type. |
| Optional event property | Cratis events have no optional properties. | Make it required (in Studio's model board, tick **Required** on the property) or remove it. |
| Unrenderable validation | The named rule has an unsupported kind, severity, null-equality operand, unsafe text, or message. | Use a supported declarative rule and severity; avoid control/surrogate characters and message-formatting braces. Supply companion `.strings` files and a default locale for `$strings` messages. |
| Command rule on an optional numeric or Boolean concept collection, or `not empty` | Only absence-passing scalar comparisons are supported: numeric bounds, equality and ordering, and Boolean equality/inequality unwrap present values and accept absence. Collection rules and `not empty` remain unsupported; named-value command rules support scalar equality and inequality as described below. | Keep these unsupported shapes out of the rendered scope. Make the property non-optional only if absence is not part of its contract. |
| Unrenderable requirement | Its message, severity, condition, or operands have no faithful generated guard. | Supply the strings catalog or a safe literal message, use a supported severity, and use supported comparisons over non-optional scalar properties. Named-value equality and inequality support declared members and properties of the same concept, including `and`/`or` combinations; optional operands, collections, different concepts, and ordering remain unsupported. |
| Requirement combined with validated concepts | Without protected reads, scalar non-date concepts without named values are supported when every concept rule is renderable, none is a checksum rule, and there are no code validations; optional concepts must pass absence. Command rules run first, then concept rules in property declaration order, then requirements. | Validated composites, concept collections, named-value and date/date-time concepts, checksum, unrenderable or code rules, and absence-rejecting optional concepts remain unsupported in this combination. Model equivalent rules at one validation level for those shapes. Protected-read commands retain their existing graph-validation and guard order. |
| Unsupported command rule on a concept with named values | Scalar equality and inequality against a declared member render as enum-member comparisons, for required and optional properties; absence passes. Other predicates, including `not empty`, ordering, and collection rules, remain refused. | Use scalar `==` or `!=` against a declared member when it expresses the rule; otherwise keep the unsupported shape out of the rendered scope. |
| Optional validated concept | Optional scalar concepts without named values render when every declarative rule accepts absence. Absence-rejecting rules (such as `not empty`) remain refused because Arc graph validation skips null concepts. Collections and named-value concepts remain unsupported. | Keep absence-rejecting rules when they express the contract. Make the property non-optional only if absence is not part of its contract; otherwise the refused shape remains unsupported. |
| Composite containing an optional validated concept | Admitted, including optional parents, collections of composites and recursive types, when the nested optional concept is scalar, has no named values and every rule accepts absence. An absent parent skips its nested rules. | Nested optional concepts with `not empty`, collections or named values remain unsupported. Composite specification literals with populated collection-valued members or explicit null members are refused recursively, including typed fixtures; omitted optional members remain admitted. Rejection specifications must list supplied composite input members in declaration order, recursively; reordered members are refused because they change validation failure order. Stage specification execution still reports `Unsupported(Command)` for composites ([#441](https://github.com/Cratis/Stage/issues/441)). |
| Handler body without a command outcome | An authored handler still needs a produced event or response. Without a handler body, a command can run validation and authorization with no `produces` or `returns` clause and append nothing. | Add a `produces` or `returns` clause, or omit the handler body if the command only validates or authorizes. |
| Validation implementation context | Boolean named rules and command/concept code-validation iterators can read `Tenant`, `CausedBy` and receipt-time `Occurred` in Arc. | Use `given clock` for `Occurred` and an authenticated `given caller` with a nonempty `sub` claim for `CausedBy`. The renderer omits specifications that reach `Tenant` reads with `STAGE-ESM-011`. |

Renderer-gap follow-up work is tracked in [Stage #409](https://github.com/Cratis/Stage/issues/409). Optional event properties are a Cratis contract violation, not an admission candidate.

The Cratis renderer applies the same rule when emission reaches a semantic kind or value combination it has no rendering for, such as an unhandled slice kind, type-reference kind, or primitive, or a semantic value whose kind does not match its primitive type. Planning stops with a `STAGE-ESM-012` error attached to the application identity. The plan is unsuccessful and contains no artifacts, including scaffold files. The renderer does not fall back to `object` or `default!`, and it does not drop the slice. Admission also raises `STAGE-ESM-012` for concept, event, command, composite-type, and read-model members whose generated PascalCase names collide with another property, the enclosing record name, record-synthesized or inherited members, or generated command/query methods. Record members named `Clone` are forbidden by C#; `Finalize` is allowed as a positional property. Enum values may share their enclosing enum's name, but two values that normalize to the same name are rejected. Query method overloads such as `ToString(IReadModels, …)` are allowed unless they collide with a property, the record name, or a non-overloadable member. That diagnostic is attached to the offending record; a projection referencing an event in any child or nested scope receives it on the projection, even when the event belongs to another slice. These admissions also stop the plan without artifacts. The admission checks prevent uncompilable output; an emission-time `STAGE-ESM-012` reports a renderer gap. Neither adds executable semantic model capability, and Cratis admission remains narrower than the executable semantic model. Render-around opt-in does not bypass these fatal errors; it can omit only specifications refused solely with `STAGE-ESM-011` or `STAGE-ESM-024`.

A model that uses an ESM v2 construct arrives as language and semantic version `2.0`. Admit it construct by construct rather than treating it as v1. The Cratis renderer handles the v2 constructs this way:

- **Event-source routes (ESM v8).** Named sources and streams render as Chronicle definitions; commands select them through an Arc attribute and set keyed stream identities inside the handler, after authorization and validation. See [Event-source routing](../reference/event-source-routing.md) for generated shapes, the identity codec and reserved names. Command specifications seed routed givens and assert explicit routes or `unrouted`; read-model and query companion specifications replay routed givens on their routes.
- **Collection queries.** Observable lists return Arc-compatible `ISubject<IEnumerable<T>>` from Chronicle's `IReadModels.Observe`, including keyed and equality-filtered lists. Snapshot lists retain `Task<IEnumerable<T>>`. Generated frontend routes wait for the first result; the Host still returns one-shot arrays. See [Observable list queries](../reference/stage-rendering.md#generated-c-observable-list-queries) for transport and consistency limits.
- **Validated query arguments.** Query keys and filters retain their concept types, including composite members and collection elements. Arc validates supplied values after authorization and returns HTTP 400 for a failed concept rule, matching the reference's Validation rejection. An in-rule unmatched key still returns no result. Nullable keys and optional concept filters with `not empty` rules return HTTP 501 with a `STAGE-DEGRADE-002` warning that cites `STAGE-ESM-010`, because Arc skips null concept validation. TypeScript proxy argument types do not change. See [Query arguments](../reference/stage-rendering.md#generated-c-query-arguments).
- **Typed destination.** A command appends to the event source named by `produces … for <property>`, and the identity is not copied into the event record. The rendered command provides that property as its event source id. When a produced event has no destination of its own, the command's typed destination applies, as it does in the Screenplay evaluator. If neither supplies a destination, `STAGE-ESM-053` names the command and event: Stage does not yet render event-source identity allocation for such a production ([Stage#629](https://github.com/Cratis/Stage/issues/629)).
- **Specification event sources.** When a `given`, `when`, or `then` event states `for <value>`, the rendered specification seeds the given fact or asserts the appended event on that stream rather than on the command's destination value. In a specification that expects success, the stated sources must agree with each other, have the command destination's type, convert to a Chronicle event source id without losing identity (text or UUID), and have an expected event to assert them on. Otherwise the specification fails admission with `STAGE-ESM-011`. A rejection appends nothing, so a `when … for` on a rejection specification is admitted as is. A `given` event without an event source shares the stream of the specification's action: the appended event's source, or the command's destination (a command input, or the `when` source) resolved from the productions that actually append. With no action source it uses one fixed identity different from every stated source. A projection that needs the identity of a sourceless given (source-based or implicit keys, source-valued mappings including `eventSourceId`, `every`/`all`, publications, child parent keys) is refused with `STAGE-ESM-051`; a payload property is never guessed to be the source. Reducers, constraints, reactors and routes no longer observe the identity through this refusal; a routed fixture still requires an explicit source at the semantic boundary. Specifications whose action source depends on a view condition that could choose different sources are refused. The executor and the renderer share this placement. `$eventSourceId` keeps its documented divergence.
- **Command occurrence values.** A `$context.occurred` mapping renders when the target property has the occurrence type. The generated handler obtains Arc's dispatch receipt time through an `IOperationContextAccessor` parameter, truncates it to UTC milliseconds (Chronicle's storage precision), and uses it both for the payload property and for `EventForEventSourceId.Occurred` on every event the command produces. This is the same receipt that opaque policies see, not a later reading of the clock. A missing or unset receipt throws `CommandReceiptTimeUnavailable` before any event is returned; there is no wall-clock fallback. To assert a fixed occurrence value, supply `given clock "2027-03-04T10:00:00.123Z"` on the command specification (ESM v6 or later). Stage emits `_scenario.Clock(...)` first in setup, using the authored instant normalized to UTC, and the specification executor uses the same instant instead of its options clock. Without an authored clock, fixed occurrence assertions retain `STAGE-ESM-011`. The clock must be millisecond-aligned and at or after the Unix epoch. Sub-millisecond clocks, `when clock`, append clocks and query clocks outside the supported
view and live-calendar scenarios remain refused; the renderer splits a command specification that triggers one invoke-only reaction into a command half and a reaction half, refusing it with `STAGE-ESM-011` when the triggering command could itself reject; the independent specification executor runs authored clocks, including `when clock` advances, as described in [the spec runner](../docker/spec-runner.md). `$context.identity.*` and other caller mappings still fail admission with `STAGE-ESM-013`.
- **Scoped projections.** Supported `from`, `join`, `every`, `all`, `nested from`, `children`, and keyed root/child removal blocks render as fluent Chronicle projections. A projection Stage cannot render is omitted with a `STAGE-DEGRADE-002` warning when only queries and specifications of its read model depend on it, and refused otherwise. `STAGE-ESM-017` rejects conflicting event roles or keys, and nested `from` without a same-contract root `from` and identical key: Chronicle can otherwise create a partial root document when the reference evaluator would not. Child removal through a join renders at the child level, including removal from several parents. Nested `clear` and subsequent re-creation render when the clear event also has a same-contract root `from` and identical key. Chronicle 19.32.0 differential and MongoDB checks cover both shapes. Root join removal remains blocked by [Chronicle #4263](https://github.com/Cratis/Chronicle/issues/4263) and [Screenplay #563](https://github.com/Cratis/Screenplay/issues/563); joins inside root-level nested blocks render as nested joins, but joins inside nested blocks under children and nested joins on the nested key (`id`) remain refused; children and join removals inside nested remain unsupported. Identity and safe scalar literal `all` mappings render natively as `FromAll`, including events of unrelated types and sources. Composite keys fail admission until Chronicle #4265 provides a lookup by composite key. A collection or composite read-model property is set whole from an event property of exactly the same type (`lines = lines`, `shipTo = shipTo`); elements and members of a collection are never addressed, optional collections stay refused. Literal mappings render only when Chronicle's fluent value expression carries them exactly (`^[\w ._/:*+-]*$` for text). Safe scalar literals in `all` use native `FromAll.ToValue`; root `every` literals at join levels use native `FromEvery.ToValue`. Native mode preserves original `from` mappings even when an `every` literal sets exactly the same target: Chronicle selects join backfills from declared `from` properties, so removing a nonidentifier join-key mapping would change behavior. At join-free root, child, or nested levels, `every` literals still lower to Set mappings on each `from` builder, replacing exact same-target Sets so the literals win. Ancestor/descendant overlaps and collisions with non-Set from mappings remain refused. Child/nested `every` literals with joins, empty `all`, and `every` including children remain refused; IncludeChildren is unverified by Stage, not an asserted upstream engine defect. Clear remains refused in `every` and `all`: `score = null` is a clear, and the pinned Screenplay validator rejects synthetic null Sets. `STAGE-ESM-017` also rejects event-property names Chronicle reads as expressions (`$`, `.`, `[`, `]`, a leading quote, booleans, numbers, or derived functions such as `Week` or `Week()`), and read-model property names interpreted as paths or colliding after camel-casing. `$eventSourceId` mappings in joins, in `from` blocks keyed by an event property, into a target not exactly matching the identifier's type, or into an enumerated concept also fail `STAGE-ESM-017`. Do not claim a shape is portable without an engine-backed fix and a passing differential check. A specification that compares a scoped read model `exactly`, or expects one of its members to be `null`, fails `STAGE-ESM-011`, because the reference tells a never-written member from an explicit null and the materialized record cannot. The exception is a scenario built only from given and appended facts, where each member expected to be `null` is set or cleared by a root `from` on a fact that reaches the asserted instance. `clear` writes an explicit null, so both comparisons agree.

Golden-model refusals name the construct and cause without changing admission: `STAGE-ESM-002` distinguishes an unknown primitive, nontext enumeration, enumeration combined with named validation (a C# enum cannot carry a concept validator), and an unrenderable rule. `STAGE-ESM-014` names the constrained properties and the optional, composite or nontext/collection limitation, or the claim/release events in a multi-claim command batch. `STAGE-ESM-015` names commands with no identifier or multiple identifiers before inspecting their policies, because the reference subject cannot be preserved. A refused application still emits no partial artifacts.

A described handler that renders as a throwing body still needs valid event destinations and supported mappings. The renderer still checks event types, tags, and conditions. The throwing body never reaches event production. If the handler remains refused with `STAGE-IMPL-002`, the renderer does not add `STAGE-ESM-006` for its payload or destination. For a declarative production with a destination, `STAGE-ESM-006` still rejects unsupported destinations, mappings, tags, types, or conditions. A generated identifier combined with a destination-less plain production retains the earlier `STAGE-ESM-038` refusal.

### Tags, conditions and uniqueness constraints

The Cratis renderer renders contract and production tags in that order, and rejects duplicate tags, because Chronicle de-duplicates them, and expression conditions (`STAGE-ESM-006`). Portable `produces when` conditions render over command inputs and generated values; StateChange slices may contain several commands.

Portable single-text-property and unique event-occurrence constraints render as named Chronicle constraints, including multiple event targets, releases, casing, and messages. An ordinary constrained command input receives a not-null validator; a generated value remains a Handle parameter, not a request member. String-backed generated payloads, including the shop's NanoID `InviteCode`, may be constrained: uniqueness is checked at append, and a collision rejects the command with the named constraint and message without appending an event.

The caller retries a known rejection and gets a fresh value; Stage does not retry or regenerate automatically. This is current-claim uniqueness, not all-time uniqueness: the same source may reclaim its value, and releases or replacement allow reuse. Specifications pin constrained generated values whenever an unpinned draw could change the collision outcome.

UUID-backed, optional, composite, and nontext property keys and commands producing multiple target or release events in one batch fail admission (`STAGE-ESM-014`): Chronicle #4122 indexes null incorrectly, its string hashing cannot preserve every typed/composite value, and its batch claims do not follow the reference's intra-command release/replacement behavior. Specifications with givens that violate a constraint fail with `STAGE-ESM-011`; accepted and rejected generated specs seed relevant givens through the event log and assert committed events separately from failed append attempts. Chronicle #4123 means index-update failures after commit currently cannot provide an atomicity guarantee.

### Portable authorization policies

Portable policy expressions on commands and queries render as registered Arc authorization policies, including role-only and claim-only expressions. Arc's default authenticated boundary denies guest callers. For each protected operation, Stage opts its generated policy into anonymous evaluation only when the effective authorization can be definitely true for a guest with no roles or claims. This includes `not role "Banned"` and `not authenticated`; the policy still evaluates the request and denies an unknown claim target. A statically nontext comparison remains unknown even for a guest, and cannot by itself justify anonymous evaluation under `not`. Stage refuses unauthenticated caller fixtures that carry roles or claims (`STAGE-ESM-011`), because Arc supplies an empty guest principal.

Claim types compare case-insensitively, while claim values compare ordinally with the target's text; any matching claim suffices. Text and Uuid targets render, including Guid-backed concepts. A Uuid target uses canonical lowercase, hyphenated `D` text, so uppercase, braced, and unhyphenated claim values deny even when they identify the same Guid. Missing targets deny; an empty text target matches an empty claim.

A policy can exclude callers with `not` (ESM v7, Screenplay 4.81). It is evaluated with Screenplay's three-valued logic in both the generated policy and Stage's in-memory evaluator: a claim comparison whose target is missing, null, or not text is *unknown*, `not` keeps it unknown, `and`/`or` decide on a definite operand in either order, and a policy whose result is unknown denies. So `not claim "owner" matches owner` denies when `owner` is omitted, rather than allowing it. A policy that does not use `not` retains its two-valued operation expression.

Protected operations render their policy as `{Domain}/GeneratedPolicies/{Name}Policy.cs`, named after the modeled policy, in `{Root}.{Domain}.GeneratedPolicies`; operations with the same effective authorization share one class, and a policy name bound differently by several operations is qualified with the operation name and, only when still ambiguous, its features, module, slice and kind; its registered Arc policy name includes the normalized domain and matches the operation's authorization attribute. An empty domain preserves the root placement and policy name. Selection-independent `GeneratedPolicies/Policies.cs` holds the registration registry and value helpers, including the three-valued helpers.

A number or Boolean target is never a claim value: a positive comparison with it denies, and under `not` it is unknown, so the policy still denies. A Date or DateTime target matches a claim only by Screenplay's canonical text (`yyyy-MM-dd`, or the round-trip DateTime format with `Z` for UTC), written with the invariant culture; any other spelling never matches.

### Opaque authorization policies

Screenplay `csharp`/`file` policy attachments enter ESM v3 as opaque requirements. A whole opaque policy referenced by a rendered command or query renders as its verified body, admitted through the same closed-compilation `pure` gate as reducer transitions (envelope or compile failures `STAGE-ESM-019`, a missing or foreign `PolicyContext` descriptor `STAGE-ESM-021`, symbols outside the allowlist `STAGE-ESM-022`). Each opaque use site's body is compiled in `{Domain}/GeneratedPolicies/PolicyBodies_*.cs` against its own `{Domain}/TypedContexts/TypedContext_*.cs` wrapper with `Subject`, `Identity` and `Occurred`. The legacy `GeneratedPolicies/PolicyBodies.cs` and `TypedContexts/PolicyContext.cs` paths hold selection-independent shared declarations. `Occurred` is Arc's `AuthorizationPolicyContext.ReceivedAt`, the time the command or query was received; Stage never substitutes the current time.

`Identity` is mapped from Arc's claims principal: `IsAuthenticated`, `Roles` (the identity's role claims, compared ordinally like `require role`), `Claims`, and `HasRole`, `HasClaim`, `ClaimValue`, `ClaimValues` (claim names ignore case). As in Screenplay, roles and claims stay separate: a claim of the identity's role claim type appears only in `Roles` and `HasRole`, never in `Claims` or the claim lookups.

`Subject` is the canonical text of the command identifier or query key (text, Uuid, Date or DateTime), or empty when Screenplay marks it unavailable. A body that reads `context.Tenant`, the dynamic `context.Artifact` (or `ArtifactAs`), or `context.Identity.Id`, `Name` or `UserName`, which have no defined mapping from the principal, fails `STAGE-ESM-015`, as does a policy that nests an opaque predicate inside a condition (Screenplay's model already refuses one under `not`). Opaque and portable policies compose in authored order with C# short-circuiting, matching the reference evaluator's ordered gates. If a reached opaque term has no receipt time or an unresolvable subject, the whole authorization denies; the term is never treated as false, so a later `or` cannot rescue it. An opaque policy never opts an operation into guest evaluation; only a portable alternative can. A specification of an operation whose authorization depends on an opaque policy fails `STAGE-ESM-011`, because the reference evaluator returns Unsupported for it. For keyed queries, `PolicyContext.Subject` is already defined by Screenplay as the single query key; Stage's portable `claim … matches subject` uses that same keyed argument. Portable caller fixtures and `then denied` run against the generated policy and check its registration; claims using the role claim URI fail admission (`STAGE-ESM-011` for fixtures, `STAGE-ESM-015` for policies) because Arc merges them with roles while Screenplay keeps them distinct. Without these admission checks, the application could append events the reference evaluator rejects, tag them differently, or let unauthorized callers through.

The generated policy `Identity` is a read-only authorization view, not a replacement for `Cratis.Screenplay.Contexts.Identity`. It is sealed, omits `Id`, `Name`, `UserName` and `NotSet`, and exposes `Roles`, `Claims` and `ClaimValues` as immutable arrays rather than `IEnumerable` sequences. The role and claim helper comparisons match Screenplay's identity. Bodies may read the supplied values but cannot name, construct, copy with `with`, or default Stage's policy runtime types; admission refuses those operations with `STAGE-ESM-015`, including target-typed `new` and default literals.

Rendered role-only policies read roles through each identity's `RoleClaimType`. A token carrying roles under another claim type, such as JWT `roles`, is denied unless you map that claim type to the identity's role claim type.

### Implementation attachments

ESM v3 (`3.0` language and semantic versions) adds implementation attachments. `SemanticModelLoader.LoadFromPathAsync` loads referenced files from the model root using Screenplay's `AttachmentFiles.Load`; it carries inline and file bodies by requirement id in `LoadedSemanticModel.ImplementationContents` and compiler metadata in `ImplementationRequirements`. A pure `ArtifactRenderRequest` can carry both via its additive init properties, or callers can use the additive `CratisRendering.Plan(model, executionPlan, scope, options, requirements, contents)` overload. The planner verifies the whole supplied envelope, including requirements outside the selected render scope: each requirement must have a resolved body matching its SHA-256 `ContentHash`, and orphan bodies fail with `STAGE-ESM-020`. It also rejects missing requirements for model-referenced code validations, rule predicates, reducer transitions and opaque policies. Requests without attachments carry no bodies; the old four-argument overload cannot render body-bearing constructs, including inline `generate rule` factories. These factories require resolved implementation contents even when the ESM generation strategy is already present. The planner cannot establish whether an internally consistent envelope came from the same compilation as the model. Pass `LoadedSemanticModel.AttachmentDiagnostics` to the seven-argument overload (or set `ArtifactRenderRequest.AttachmentDiagnostics`) to include PLAY043x file-refusal reasons in `STAGE-ESM-020`. For a single `.play` input, the attachment root is its entire parent directory; use a dedicated folder to narrow the files eligible for loading. Do not supply file paths as content identities or reuse bodies from a previous compilation.

### Executable validation bodies

Verified C# Boolean named rule predicates and command/concept code-validation iterators render into dependency-free Arc validators. They require a `pure` envelope and one matching wrapper-ready descriptor from the same compilation. App-local typed contexts supply `Artifact`, `Value`, `Property` and derived `IsWholeArtifact`; command artifacts omit generated properties. Missing bodies remain `STAGE-ESM-020`, unsupported envelopes and compile errors give `STAGE-ESM-019`, descriptor mismatches give `STAGE-ESM-021`, and symbols outside the closed pure allowlist give `STAGE-ESM-022`. Messages and severities are retained; a missing message uses the reference fallback `A value does not satisfy the 'RulePredicate' rule.` Every failure rejects regardless of severity.

When a body reads `Tenant` or `CausedBy`, Arc's validation operation snapshot supplies the resolved tenant and causing identity. Tenant membership is checked when configured. The validator has no payload, header or fallback source for either value. An anonymous caller maps to `CausedBy.NotSet`; the trusted system actor keeps its identity. Outside Arc, reading either value throws `OperationSnapshotUnavailable`. A missing snapshot fails the operation. A denied tenant membership fails it closed when membership is strict or the snapshot's own read was denied; otherwise the command is rejected because the validator failed. Delegated calls map to the acting identity. Standalone `cratis run` still refuses these reads with `STAGE-ESM-015`. `Occurred` reads the operation's receipt time, with no wall-clock fallback.

A generated command specification that reaches `Occurred` needs `given clock`; one that reaches `CausedBy` needs an authenticated `given caller` with a `claim "sub" = "…"` entry. A fixture that supplies only `given identity` sets Chronicle audit identity rather than Arc's caller principal. The renderer reports `STAGE-ESM-011` for missing fixtures, including any specification that reaches `Tenant` because Screenplay has no given-tenant fixture.

Optional validated concepts with body rules and the existing unsupported validation combinations remain refused. Code-validation bodies emit `IEnumerable<string>` methods and a `.Custom(...)` validator that adds one error per yielded message in order; no messages means no failure. Only these iterator roles admit `yield return` and interpolated strings. Every interpolation, including nested or locally assigned strings, is emitted through `global::System.FormattableString.Invariant`; holes may format audited fixed-width numbers, decimal, Boolean, char, string, `DateTimeOffset` or `TimeSpan`, never arbitrary generated objects. Hole expressions still pass the closed pure walk. `yield break`, unbounded loops, unaudited ambient APIs and all other forbidden constructs remain refused. Boolean rules, reducers and policies do not gain iterator or interpolation support. The Host and specification executor still do not execute these bodies.

### Reducer bodies and event-source identity

Reducer transitions with verified C# bodies and wrapper-ready descriptors render as Chronicle `IReducerFor<T>` methods. The body uses generated PascalCase C# members (`context.Event.Amount`, not authored lowercase names). A member-casing compile error names the generated member and maps back to the inline `.play` line/column or attachment file line/column; Stage never rewrites the body. The body returns nullable state (`null` deletes), and must satisfy Stage's closed-compilation `pure` symbol allowlist; forbidden symbols report `STAGE-ESM-022`.

Event source identity supplies the key: a reducer requires a matching keyed lookup query and a required Guid/Text identifier (or identifier concept). Each public generated `On` compares every non-null result's identifier, including both concept `TypedValue` and `Value`, with the original event-source string using ordinal equality and Chronicle's canonical Guid conversion; a mismatch throws and discards the batch. A noncanonical UUID source string is not silently normalized. Null still deletes. This guards the emitted write, not just a later query lookup (which cannot detect a record stored under another source). `Occurred` and checked `SequenceNumber` come directly from Chronicle's event context.

#### Reducer tenant context

The wrapper permits `context.Tenant` reads and translates Chronicle's `Default` namespace to the portable zero-GUID `TenantId.Default`, and Chronicle's `NotSet` sentinel to `TenantId.NotSet`. Named namespaces retain their exact spelling and casing. The command runtime and generated command handlers honor Arc's `IsDefault`: both named `Default` and unresolved `NotSet` map to the portable zero GUID. A request without a tenant header is the ordinary single-tenant case and addresses Chronicle's default namespace, so its command and reducer see the same portable tenant. Chronicle's explicit `NotSet` namespace remains the empty portable sentinel. Named tenants still use the shared translation implementation. An empty named namespace or a namespace parsing as the zero GUID collides with a portable sentinel and throws before executing a tenant-reading body; it is never collapsed into the default tenant. Reducers that do not read `Tenant` skip namespace translation. Bodies can compare `context.Tenant` with `TenantId.Default` and `TenantId.NotSet`.

#### Reducer scope and specification limits

Scoped renders emit only wrappers consumed by selected reducers; other descriptors remain validate-only. Reducer read-model specs replay only matching events from the expected key; specs depending on `Occurred`, `SequenceNumber` or `Tenant` and action/query expectations against reducer-built models fail `STAGE-ESM-011`. A query-only specification of one complete seeded read model can still be admitted: Chronicle's `ReadModelScenario` seeds that lookup directly, rather than replaying the reducer. ESM v3 cannot express absence in `then readmodel`, so generated specs assert only representable presence and values; the Stage-side `ReducerDeletion` target conformance test asserts delete-by-null against Chronicle's `ReadModelScenario`. A Screenplay absence expectation is needed before this can be a generated specification. Unsupported shapes and body compile failures still fail closed with `STAGE-ESM-019`; a missing, foreign or non-ready descriptor gives `STAGE-ESM-021`.

#### Pure-body allowlist and resource limits

The `pure` gate admits **finite evaluation assuming sufficient resources and deterministic results across machines on the same .NET runtime major version**, rather than arbitrary C#.

Exceptions are deterministic outcomes that discard the Chronicle batch; there is no bounded-time, bounded-memory, or recovery-from-resource-exhaustion promise.

The audited subset consists of fixed-width integer and decimal arithmetic (checked or unchecked), bool, char, strings, literals, locals, null-coalescing/conditional access, constant patterns, generated record constructors/`with`/property reads and generated-type tests; `if`/`else`, constant `switch`, `return` and finite `foreach`; and throws constructed only as `InvalidOperationException(string)` or `ArgumentException(string)`. The audited Math signatures are `Abs(int/decimal)`, `Min`/`Max`/`Clamp`/`Sign(decimal)`, and `Round(decimal, MidpointRounding.ToEven)`, `Truncate`/`Floor`/`Ceiling(decimal)`; other overloads are refused.

Text admits string/char-only concatenation (including `+=`), `Length`, indexing, `==`, `!=`, `Substring(int, int)`, `IsNullOrEmpty`, and `Equals`, `StartsWith`, `EndsWith`, `Contains`, `IndexOf` with the *constant field* `StringComparison.Ordinal`; Unicode-dependent casing and whitespace classification (including `OrdinalIgnoreCase`, `Trim`, and `IsNullOrWhiteSpace`) are excluded; only decimal `ToString(CultureInfo.InvariantCulture)` is admitted for numeric formatting.

The audited time signatures are `DateTimeOffset.AddTicks(long)`, `DateTimeOffset + TimeSpan`, `DateTimeOffset - DateTimeOffset`, `DateTimeOffset >= DateTimeOffset`, and direct `DateTimeOffset.Year`/`Month`/`Day`/`Hour`/`Minute`/`Second`/`Ticks`; `TimeSpan.Add(TimeSpan)`, `TimeSpan == TimeSpan`, and `TimeSpan.Ticks`. Other time operations (including `UtcDateTime`, `LocalDateTime`, `Offset` and double-taking additions) are refused.

Reducer-visible collection inputs are rendered as `ImmutableArray<T>` rather than interfaces that could reveal mutable lists or arrays; nested composites containing collection interfaces are refused until their whole closure can be snapshotted. Local finite arrays and immutable arrays can be read or enumerated, but not mutated.

The exact fixture-covered signatures include `Select`, `Where`, predicate `Count`/`Any`, `All`, decimal-only sequential `Sum` (verified against .NET 10 source), `First`/`FirstOrDefault`, `Last`/`LastOrDefault`, `Take`, `Skip`, `Concat`, `ToImmutableArray`, `ToArray`, and seeded `Aggregate`; integer `Sum` is refused because vector width changes overflow outcomes (use seeded `Aggregate` with explicit unchecked integer addition instead). The roster is an exact BCL-member-signature allowlist: adding an audited overload requires a fixture. LINQ calls cannot consume a source produced by another LINQ call, even through a local; parameterless `Any` and `Count` are refused. This deliberately avoids selector elision differences from `IsSizeOptimized` and other `AppContext` switches.

Lambda bodies must be a single pure expression over their own parameters and the typed context: no assignments/increments, captured locals or non-context parameters (including enumerables), nested LINQ, divide/modulo, checked operations, potentially overflowing decimal arithmetic or narrowing decimal conversions, array indexing, throws or other non-ordinal invocations. Enumerable locals are single-assignment.

Hash collections, sorting, `Distinct`, `GroupBy`, `OrderBy`, floating and native-sized numbers, `BigInteger`, `DateTime`, parsing, ambient culture/time/randomness, implicit user conversions, arbitrary casts, `typeof`, `nameof`, `sizeof`, non-generated `default`, local functions, unbounded loops, `goto`, `try`, `using`, and `lock` are refused with `STAGE-ESM-022`, naming the construct or symbol. UUID identity properties can be read from generated event records, but `Guid.Empty`, parsing, constructors and other Guid members are refused.

The gate is not an OS sandbox. It rejects any physical CR in a body before reducer analysis or emitted-artifact hashing because `PlannedArtifact.CreateText` normalizes CR to LF even inside verbatim strings; the attachment envelope hashes the original candidate **before** reducer analysis and CR refusal. Accepted reducer and policy body bytes therefore equal emitted body bytes. Iterator validation bodies are the explicit exception: their interpolations gain invariant formatting wrappers after the original expressions pass admission.

#### Closed compilation and typed-context descriptors

Production admission uses the rendered reducer's containing class name, namespace, transition member name and usings plus SDK implicit BCL globals and synthetic generated declarations against the exact `Microsoft.NETCore.App.Ref` **10.0.12** pack for `net10.0`; a missing pack fails closed, with no new Release dependencies. Generated types and namespace segments that could rebind unqualified type references in a reducer body are refused, as are generated declarations shadowing reducer runtime types. Synthetic concepts mirror exactly Stage's primitive-to-concept implicit operator: a non-null primitive of the modeled type may initialize its generated Common concept, including an identifier concept. Both conversion safety and symbol admission check the same operator shape against an explicit set of modeled concept symbols in that compilation. Concept-to-primitive conversion (use `.Value`), projection-source concept-to-concept conversion, record equality, base-class operators and arbitrary user operators remain refused, as do null-literal or null-default operands converted to concepts. Other synthetic operators remain omitted; these omissions may only refuse more, never admit more. Render profiles are pinned per Stage version, so the Debug CI parity compilation with the pinned real Cratis references compares **full bound member identities** (owner, kind, name, generic arity, parameter and result types, including implicit `foreach` GetEnumerator/MoveNext/Current) of every audited fixture against the production compilation for the same rendered file shape. Every admitted BCL member signature must appear in a parity fixture; new members without fixtures are refused. Chronicle batches events per key, threads null state into the next event (`IsFirst` becomes true), and persists only final batch state: a delete followed by recreation is not an intermediate materialization. A thrown transition discards the entire batch. A resumed batch straddling the watermark can be folded twice, so non-idempotent pure bodies can double-count; this is a Chronicle issue, not a Stage retry policy. Chronicle's exact runtime read-model-type check is satisfied by the generated `T?` return type; statement bodies cannot declare a subtype. Whole opaque policies are admitted through the same gate against their own namespace and signature (see above). A plan that rejects a body emits no artifacts. A v3 model with only an unreferenced opaque policy and no reducers renders the same selected slice bytes as v2. The in-memory runtime and specification executor leave a reached opaque policy unsupported (Authorization capability), preserving left-to-right short-circuit outcomes rather than guessing allow or deny. Unknown version pairs still fail `STAGE-ESM-016`.

Screenplay 4.41 adds a *sidecar*, not new ESM bytes. `LoadedSemanticModel.TypedContextDescriptors` carries descriptors alongside requirements and bodies; use the eight-argument `CratisRendering.Plan(model, executionPlan, scope, options, requirements, contents, attachmentDiagnostics, descriptors)` overload, or set `ArtifactRenderRequest.TypedContextDescriptors` and `TypedContextContractRevision`. Always pass the three collections from **one** compilation. Stage checks its supported contract revision 1, requirement identity/role/context version, wrapper readiness, and the model revision; a mismatch or unknown token/type/source kind fails closed with `STAGE-ESM-021`. Version admission runs first: an unsupported version pair receives `STAGE-ESM-016`, and a v5–v7 construct Stage does not render (below) refuses the plan, even with a bad descriptor; otherwise envelope diagnostics precede rendering validation. The Cratis CLI's `cratis render` forwards requirements, bodies and descriptors from one compilation; the Host does not forward descriptors yet. Wrapper rendering validates fail-closed and emits `{Domain}/TypedContexts/` artifacts in `{Root}.{Domain}.TypedContexts` for reducer and named-rule bodies consumed by selected slices, plus concept rule bodies in the shared common artifacts. Stage emits its own parity-pinned `TenantId` runtime token for reducers under `{Root}.TypedContexts`, without adding the Screenplay compiler to the generated app. `Property` remains a constructor argument even when its source carries `ConstantValue`; generated validators supply the authored property name, or an empty string for a whole-concept rule. Do not reconstruct a descriptor from an ESM-only export or reuse one across compilations. The C# generator maps `Text` to `string`, `WholeNumber` to `long`, `Boolean` to `bool`, `DateTime` to `DateTimeOffset`, and `TenantId`, `Identity`, `CausedBy`, `Causation` to their `Cratis.Screenplay.Contexts` types. Shaped members name generated command, read-model or current-event types (query arguments get a local shape); model types name generated concepts/composites, including collections and optionality. Nullable state and optional rule values stay nullable, and `IsFirst` / `IsWholeArtifact` are computed rather than constructor parameters. Never substitute `dynamic`. ESM v4 descriptors may bind only the current event shape; historical event sources and properties fail with `STAGE-ESM-025`. Stage has no virtual C# editor-document surface today: it cannot yet hand these wrappers to an editor or source-map embedded code positions to one.

ESM v4 (`4.0` language and semantic versions) is admitted by the version gates, but evolved event contracts are not renderable yet. `SemanticEventContract.Revision` is carried for admission rather than emitted as a Chronicle generation. An initial-revision event renders exactly as before, with the bare `EventTypeAttribute` and the unchanged type-id mapping. Any selected event or event dependency whose revision exceeds the initial one fails with `STAGE-ESM-026`, naming the event and revision: "Event 'ProjectRegistered' has evolved to revision 2; Stage does not render event migrations yet." No artifacts are emitted. This includes RegisterProject/v2, commands producing evolved events, and projections or reducers observing an evolved event declared outside the selected slice. A scoped initial-event slice in a v4 model can render when it does not depend on an evolved event.

### Event revision history

`Predecessor` and `PriorRevisions` remain carried lineage metadata. Historical `Revision`, `Predecessor`, `Properties`, and `Tags` never render as the current shape. Historical typed-context revision/property references still fail with `STAGE-ESM-025` before event-migration admission; ordinary historical consumption remains refused by Screenplay's binder. ESM v1–v3 artifact bytes are unchanged.

Evolution waits for migration modeling and rendering (Screenplay #71 and a Stage migration-rendering follow-up). In both Chronicle 19.8.1 and 19.32.0, registration validation requires migrators for every generation above 1 even on an empty store. Production kernels always validate; the development image can skip validation, permitting unsafe historical replay. Neither path is an admitted realization without migrations, so Stage refuses before emission rather than relying on the kernel configuration. Stage's Host also retains its `EventContract` refusal, "Only the initial event revision can be registered in Chronicle." Its registrar and fact appender remain generation-1-only; an evolved model is not registered or appended.

### ESM version support and construct limits

Stage's Screenplay dependency is pinned in its `Directory.Packages.props`. The Cratis target's `CratisEsmSupport` descriptor audits exact matching language/semantic pairs; [ESM versions and features](../reference/esm-feature-matrix.md#audited-esm-pairs) lists them. Package versions and ESM versions are different contracts, so a dependency upgrade alone does not admit a new ESM pair.

The descriptor also declares a compatibility range, listed on the same page. Matching, unaudited pairs inside that range are considered separately: the renderer inspects the selected semantic surface and records degradation evidence for an unaudited pair or unknown non-security member. An unknown security-relevant member is an error. Mixed pairs and pairs outside both the audited set and the declared range fail with `STAGE-ESM-016` before rendering. Use `CratisEsmSupport` and the admission code as the source of truth when changing version support; do not infer support from the highest version number.

Version admission does not admit every construct. A construct the Cratis target cannot render still refuses the plan with its own diagnostic, rather than disappearing from the generated application. A v22+ model with `reaction batches atomic` renders one direct-production trigger per event handler as one returned event collection, with a separate collection for each selected refusal branch. Multiple same-event production triggers in one reaction retain `STAGE-ESM-043`. Screenplay rejects routed reaction productions before Stage admission; Stage retains a defensive `STAGE-ESM-043` guard for routed direct productions. Stream closing has no atomic Screenplay ESM representation yet (Screenplay#770).

| Construct | Version | Diagnostic |
|---|---|---|
| Uuid `==`/`!=` in `require`/`produces when`, including concepts | v28 | Rendered as Guid comparisons: a literal becomes a parsed Guid, concept properties compare by `.Value`. Protected read-path operands in `require` render the same way; a read path in `produces when` keeps `STAGE-ESM-044`. The legacy engines refuse with `STAGE-ESM-049`, naming the command and property. Host and executor compare canonical text ordinally and reject non-canonical input before requirements run; a rendered application binds input through Arc, which parses Guids, so each target decides how it treats non-canonical spellings. |
| Read models with two or more `key` parts and their `parts` projection keys | v27 | The Cratis renderer emits a synthetic `Id` key record and a `UsingCompositeKey` projection; it refuses unsupported shapes (reducers and flat projections, joins, children, `every`, optional, date-time, decimal (Chronicle#5427) or non-primitive parts, incomplete `parts` keys) with `STAGE-ESM-048` and single-instance queries by parts with `STAGE-ESM-047`. The legacy engines refuse the read model with `STAGE-ESM-048`. The semantic Host runs them; the specification executor reports `Unsupported(Projection)`. |
| Single-instance queries by key parts (`by` block naming every part) | v27 | `STAGE-ESM-047`: refused until Chronicle can look up a read-model instance by a composite key (Chronicle#4265). The semantic Host answers them. List queries with equality filters are not refused separately. |
| Date/DateTime command comparisons in `require`, `produces when` and validation rules, including concepts | v26 | Rendered as `CompareTo` over `DateOnly` or UTC-tick `DateTimeOffset` values, with Arc's `[property: ExplicitOffset]` on each compared DateTime property so offset-less input is refused after authorization; no client validator is emitted. A concept-typed DateTime, required or optional and with or without compliance, binds as its concept type with the same marker (Arc#3556); non-camel-case names are refused with `STAGE-ESM-046`, as are reactions. Unauthorized callers sending an unbindable body get `Validation` for native policies (Arc#3341). Legacy engines refuse with `STAGE-ESM-046`. |
| Protected command reads (`command reads protected`, command `reads`, read-backed conditions and mappings) | v25 | Rendered by the Cratis target as Arc read protection ([Protected reads rendering](../reference/protected-reads-rendering.md)) and executed by the semantic Host and specification executor. The Cratis target refuses only what it cannot preserve, with `STAGE-ESM-044` naming the reason: a read path in a `produces when` condition or destination, a read-path mapping to an optional or differently typed event property, a read of a read model whose key property is not named `id`, and reads combined with generated-value freshness scopes. A target decides its own reasons; the shared contracts do not change. Legacy engines refuse the preamble with `STAGE-ESM-044`; without it, binding retains `PLAY0271` and `PLAY0786`. |
| Non-Error requirements on protected commands, including reaction-invoked commands | v25 | `STAGE-ESM-045`: refused before execution until Screenplay defines their severity semantics. |
| `reaction batches atomic` carried in a v22+ model | v22+ | Rendered through Chronicle's event collection append when each event handler serves at most one direct-production trigger; invocation refusal branches return separate event collections. `STAGE-ESM-043` refuses multiple same-event production triggers in one reaction and defensively guards routed direct productions; Screenplay rejects routes on direct and refusal-branch productions before Stage admission. Atomic stream closing is not representable yet (Screenplay#770). Legacy syntax engines still refuse the declaration. |
| Ordinal text rules (`contains`, `not contains`, `starts with`, `ends with`) | v24 | Rendered and executed with ordinal UTF-16 comparisons; absence passes, and empty operands follow .NET ordinal string semantics. The default EventModel engine drops these rules. |
| Described command handlers (`handler implementation` without a body) | v23 | Renderer: A valid pending requirement without a body renders as a handler that only throws. The plan is `Degraded` with warning `STAGE-DEGRADE-002` in Refuse and Stub modes. Strict mode rejects the plan. Reaction-invoked handlers and missing, duplicate, or inconsistent requirements still give `STAGE-IMPL-002`. The semantic Host and specification executor run authorization and validation first; only a reached handler body reports `Unsupported(ImplementationBody)`, including reaction-invoked commands. No handler facts are appended. The Host lists the command as unsupported without blocking the model. |
| Typed C# command-handler bodies with the compiler descriptor (`Command` plus fixed `Tenant`, `Identity`, `CausedBy`, `Causation`, `Occurred`) | v23 | Rendered with the compiler's descriptor; body access remains Command-only (`STAGE-ESM-015` for ambient access). The semantic Host and specification executor also run inline and file bodies with result contract v1 and unconditional `produces`, after authorization and validation succeed, when the body worker admits them. A body can run more than once per request, so it must be pure. A body that fails or returns a malformed payload appends nothing. Non-C# handlers retain `STAGE-IMPL-002`, as do `may produce` handlers in the Host and executor. Conditional productions beside a handler are refused. |
| Reached reducer transitions, command validation bodies and concept validation bodies | v3+ | `STAGE-IMPL-003`, naming the owner and RequirementId. The specification executor and semantic Host refuse only specifications, commands or queries that reach the body; unrelated behavior remains admitted. Reducers use the Projection capability; command and concept validations use Command. Bodies require an execution target. |
| A specification asserting a read model is absent (`thenAbsentReadModels`) | v5 | Rendered projection specifications check that the key is missing from `ReadModelScenario.Instances`, including mixed presence/absence and direct fact histories. Scalar text and UUID identifiers are supported; non-scalar keys retain `STAGE-ESM-027`. Complete scalar read-model seeds with identifiers matching their keys render for independent projections, with positive or absence assertions over history, command events or a direct append. Seeds replace prior history at the projected key. Partial or null seeds, seeded command reads, reducers, dependent projection scopes, seeded query combinations (except a query-only lookup of one complete record) and reaction-settling expectations retain specification-level `STAGE-ESM-011`. The [semantic specification engine](../docker/spec-runner.md) executes keyed absence for admitted per-run projections |
| Application `Triggers` declarations | v6 | `STAGE-ESM-024`, naming the application trigger |
| Reaction triggers of kind Interval, Schedule, ApplicationTrigger, Startup or Shutdown | v6 | `STAGE-ESM-024`, naming the trigger kind |
| Opaque reaction bodies | v6 | `STAGE-ESM-024`, naming the body and its trigger kind |
| Event-triggered reactions and Automation slice artifacts | v6 | Rendered as Chronicle reactors plus the slice's commands and read surface; the Host and the specification executor settle event reactions after each command or append |
| Reaction conditions, destinations or mappings outside the faithful target subset | v6 | `STAGE-ESM-039` |
| Single-hop `when append` reaction specifications | v6 | Rendered through `ReactorScenario`, optionally chained to `CommandScenario`; fan-out, deeper cascades, multiple invocations, `$context`, read-model/query/absence expectations, constraint-target productions and sourceless inherited destinations retain `STAGE-ESM-011`; a constraint-target trigger with invocation expectations is rendered through the event log, which enforces the constraint |
| Command specifications whose produced events trigger one invoke-only reaction | v6 | Split into a reactor scenario that appends the triggering event and executes the invoked command, plus (when the specification expects success) a `Trigger` specification for the triggering command. A rejection specification is split only when the triggering command cannot reject on its own: no validation, requirement, decision read, route, authorization, constraint-bound event or concept validation. Every other cascade, and non-reaction appends, keep `STAGE-ESM-011` |
| Reaction mappings of `$context.causedBy.subject`, `.name` or `.userName` | v6 | `STAGE-ESM-013`, naming the context member |
| Captures outside the supported events-source Translate subset, and specifications with an unsupported clock, trigger or capture | v6 | `STAGE-ESM-024`; millisecond-aligned `given clock` on otherwise admitted command and view specifications is supported; see [Translation rendering](../reference/translation-rendering.md) for the v9 subset |
| A reaction trigger that both produces events and invokes commands | v6 | Rendered, including acknowledge-only refusal branches, with stable framework append idempotency on redelivery; default and atomic production modes retain accepted direct events before a later command refusal. Direct productions with event-producing refusal branches retain `STAGE-ESM-037` because commands can run again on redelivery ([Arc#4338](https://github.com/Cratis/Arc/issues/4338)); mixed effects across separate same-event triggers retain 037 for scheduling-order differences. See [Reaction rendering](../reference/reaction-rendering.md#limits-and-diagnostics) and [Stage#342](https://github.com/Cratis/Stage/issues/342) |
| Generated command properties and specification generation fixtures | v7 | Required scalar UUID-backed concepts render; other generated shapes fail `STAGE-ESM-028` |
| Command responses and `then returns` expectations | v7 | Scalar and named responses render; no blanket `STAGE-ESM-029` refusal |
| Unsupported generated-value/response combinations | v7+ | `STAGE-ESM-038`: legacy destination allocation, command rules or requirements reading generated properties, unsupported response sources or response/factory name collisions; unpinned unordered/projected expectations or missing deterministic pins for generated constraint outcomes. Generated values and scalar or named responses with command routing are admitted, including generated destinations and responses returning them; stream ids cannot read generated properties. Handle local-name clashes are not an admission restriction: the Cratis target renames its locals. |
| Policy negation (`not`) | v7 | Rendered |
| Named event sources, streams and command routes | v8 | Rendered; reserved stored names fail `STAGE-ESM-030` |
| Routed command specifications | v8 | Rendered: route-aware givens and assertions, assignment matching for any-order expectations; routed read-model/query replay is rendered; unformattable fixtures fail `STAGE-ESM-030` |
| Authored whole-number literals outside the C# `int` range | v1–v7 | `STAGE-ESM-031`; v8+ renders whole numbers as `long` |
| Local public events and event-target projections | v9 | Rendered for supported outbound Translate projections, with durable outbox comparison; other shapes and event-target reducers retain `STAGE-ESM-032`. See [Translation rendering](../reference/translation-rendering.md) |
| Events with an origin store and `source events` captures | v9 | Rendered as origin-marked contracts and inbox reactors for supported inbound Translate captures; unconditional, `when added`, `changed`, transition and `when removed` appends are decided from per-key capture state read from the inbox. Expression guards and guards Stage cannot reproduce exactly retain named `STAGE-ESM-024`; foreign contracts outside this subset retain `STAGE-ESM-033` |
| Directed Translate slices (inbound or outbound) | v9 | Supported inbox captures and per-source outbox publications render; other shapes retain `STAGE-ESM-024`. Translate specifications retain `STAGE-ESM-011`, naming the missing inbox/outbox scenario harness |
| Reaction execution identity (`runsAs`) | v10 | Rendered as `[ExecuteCommandsAsSystem]` with the declared roles; invoking claim-reading or opaque authorization gates retains `STAGE-ESM-034`; the Host and specification executor use the declared system identity |
| Reducer observer filters (`from`) | v10 | Rendered as Chronicle source/source-and-stream attributes; Host and executor retain `STAGE-ESM-035` because reducers are not executed |
| Reaction observer filters (`from`) | v10 | Rendered as Chronicle source/source-and-stream attributes; the semantic Host and specification executor apply the filter; legacy syntax retains `STAGE-ESM-035` |
| Per-production route overrides | v10 | Rendered as wrapper `EventSource`, `EventStream` and `EventStreamId` on that production; an override on an unkeyed stream under a keyed command route, or with the literal stream id `Default`, is not admitted yet and fails `STAGE-ESM-036` |
| Exact Double-mode number literal lowering | v11 | Rendered as `long` whole numbers and `decimal` fractions, preserving the retained ESM values |
| Explicit enum member numbers | v12 | Rendered as `Member = N`, preserving sparse and negative int32 identities; stored numbers rebuild to the matching member |
| Concept compliance | v13 | `[PII]` or `[Encrypted]` + `[NotAudited]` on `ConceptAs` records; compliance on identity uses or enums fails `STAGE-ESM-040`; text and non-text secrets retain their primitive types; `pii secret` uses PII only |
| Equality query filters | v14 | Rendered on `Many` + `Live` collections; Host uses the reference evaluator; executor refuses filtered assertions with `STAGE-ESM-010`. Snapshot collections retain `010` ([Stage #58](https://github.com/Cratis/Stage/issues/58)) |
| Generated-value strategies and freshness | v15 | Required scalar Uuid/String concepts render strategy factories; applications using an explicit concept strategy get `BeforeFirst` freshness scopes, while implicit-UUID-only applications stay unguarded at later versions; invalid fixture shapes fail `STAGE-ESM-011`, unknown strategies fail `STAGE-ESM-028`; see [Generated values](../reference/generated-values-rendering.md) |
| Rules on generated concepts | v20 | Factories and concept validators render together at every rule severity. Unpinned generated values with any unproven rule in specifications fail `STAGE-ESM-038`; fully proven rules permit unpinned generation; pins failing shape or rules fail `STAGE-ESM-011`. Runtime failures are server generation defects, not input validation; the reference and executor report `Rejected(Contract)` |
| Pattern and random generation | v21 | Fundamentals pattern factories (runtime UTC date context for dated patterns) and inclusive Int64 integer factories; Host samples and checks reference-compatible shapes; executor requires matching pins. Invalid pins fail `STAGE-ESM-011` before rendering |
| Rule generation | v21 | Renderer emits verified C# bodies through `IGeneratableInContext<T>.New(GenerationContext context)` after a compile gate using embedded BCL and pinned Fundamentals metadata references, without a purity walk or a renderer runtime dependency on Fundamentals. Missing attachments fail `STAGE-ESM-020`; body SHA-256 mismatches against `ContentHash` fail `STAGE-ESM-056`; compile errors fail `STAGE-ESM-019` at the body; shadowing fails `STAGE-ESM-022`. Any concept rule requires pins in rendered specifications (`STAGE-ESM-038`); no rules permit unpinned generation. Executor accepts pinned String values that satisfy concept rules without invoking bodies; missing pins remain `Unsupported(IdentityAllocation)`. Host refuses commands generating rule values with `STAGE-ESM-028`, not unused rule concepts; the legacy syntax engine still refuses rule generation |
| Checksum validation | v21 | Luhn, Mod11 and Mod97 render through Fundamentals `GenerateValue.HasValidChecksum`; Host and executor enforce the same rules. Legacy syntax rendering still refuses checksum and unknown validation rule kinds with `STAGE-ESM-042` |
| Stored event names | v16 | A differing `storedName` renders as `[EventType("storedName")]`; the class follows the current name. Publishers that refuse every non-`Compatible` publication check result reject changed or unreadable destination ids with `STAGE-EVENT-002` |
| Explicit `then no events` | v17 | Rendered for otherwise admitted commands and one production-only append or named-redelivery observer, including a false `where` or excluded observer filter; fan-out, deeper cascades, invoked-command empty-effect cases and no-observer appends retain `STAGE-ESM-011` |
| Query-only `then error` | v18 | Empty-fixture specifications execute through Arc `QueryScenario`, asserting Validation rejection and the supplied message; valid unmatched keys and omitted optional filters preserve empty results. Read models still require a projection or reducer (`STAGE-ESM-007`), so the projection-less QueryValidation corpus is executor-only. Query rejections with given events or read-model state, and sparse composite query arguments, retain `STAGE-ESM-011` |
| Invocation `on refused` branches and `$refusal` mappings | v19 | Rendered as ordered Arc `Invoke.Command(...).OnRefused(...)` or `.Acknowledge(...)`; unsupported branch conditions/routes/mappings and same-source multi-trigger refusal groups fail `STAGE-ESM-039` |
| Single-hop append specifications for refusal-bearing invocations | v19 | Execute real returned wrappers through Arc's context-aware side-effect path and compare persisted log deltas; scalar commands, explicit source, ordered unconstrained terminal outputs or acknowledgement only; fan-out, redelivery, cascades, routing/context/read assertions and generated fixtures retain `STAGE-ESM-011` |
| Located `when redelivered` | v17 | Rendered for one event trigger on the named reaction, with direct productions or one supported command invocation; Chronicle 19.64.1 `History` and `Redeliver` preserve the selected given's original context and route without re-appending it. Explicit given sources and portable stream identities are required. Fan-out, deeper cascades, constraints, read/query expectations and refusal-bearing invocations retain `STAGE-ESM-011`; the independent specification executor settles new effects |

Refusal branches retain authored order. The selectors map to Arc 22.88.0's `Refused.Any`,
`ByValidation`, `ByAnyConstraint`, `ByConstraint(name)` and `ByAuthorization`. Bare refusal does not
catch authorization. `$refusal.reason` uses an explicit lowercase mapping; `constraint` is the first
violated name, even when a later name selected the branch; `message` preserves ordered newline-joined
messages. A handled branch skips only the current trigger's remaining invocations. Its productions
retain event destinations and tags, use ordinary append constraints, and can fail without matching a
fallback branch. Exceptions, contract/unsupported outcomes, concurrency and warning-only rejections
are not acknowledged. Mapping `$refusal.message` from a command that can reject with a localized
`$strings.*` validation or constraint message fails `STAGE-ESM-039`: Arc exposes translated prose,
not the reference's unresolved key. Mapping `$refusal.constraint` when several constraints could be
violated also fails `STAGE-ESM-039`, because Arc's returned violation order is not Screenplay's
candidate/sorted-name order. Single-constraint names and non-localized messages remain supported.
Generated refusal scenarios refuse coded or multiple rejection expectations with `STAGE-ESM-011`
rather than discarding an expected code. They also refuse with `STAGE-ESM-011` when an invoked command reaches a
rule that reads `context.Tenant` or `context.CausedBy`, because the reactor, not the authored `given caller`, invokes it. Commands without branches keep their original bare-command output. The independent
executor also settles branch cascades and redelivery; the unmodified `InvocationRefusalsCorpus.V19`
therefore runs reference-versus-executor but retains the precise `STAGE-ESM-011` rendered redelivery refusal.

`then no events` is a positive success assertion, not an omitted expectation. Generated command
specifications assert zero successful appends after subtracting seeded history, alongside any response or
admitted read assertions. Generated production-only reaction specifications actually deliver the input
through `ReactorScenario` and assert zero produced events; they do not manufacture a pass by evaluating
an excluded predicate in the planner. A deliberately nonempty case is admitted and fails the count assertion.
A generated command scenario does not settle observers, so a command whose single produced event triggers one invoke-only reaction is split into a reactor scenario and a `Trigger` command scenario. A rejection specification is split only when the triggering command cannot reject on its own; the reactor half drops the trigger, so it could otherwise blame the invoked command for a rejection the trigger caused. Fan-out, deeper cascades, mixed productions and every other reaction-triggering command remain refused with `STAGE-ESM-011`.
Redelivery remains executor-only: repeated calls to `Given.Events` allocate fresh delivery identities, not
recovery of the same occurrence. A redelivery render refusal emits no partial artifacts. See the
[specification runner's recovery semantics](../docker/spec-runner.md#recovery-and-empty-effect-specifications).

### Text validation and numeric lowering

In every ESM version, `not empty` on text rejects null, empty and whitespace-only values using Unicode White_Space (`char.IsWhiteSpace`). This applies to both concept and command rules. Collections require at least one element; identity text retains exact-empty semantics.

ESM v11 preserves retained non-route numbers such as `9007199254740991`, `-9007199254740991`,
`1234567890123456` and `0.10000000000000002` through command, event and read-model rendering.
The compiler selects v11 only when a retained non-route number needs the corrected lowering; route-only
literals and route-feeding inputs retain their earlier version. Existing v1–v10 ESM values are not
normalized or rounded again. This does not enable `numbers exact` or arbitrary precision; source whole
numbers remain bounded by ±(2^53−1). See [Generated C# numbers](../reference/stage-rendering.md#generated-c-whole-numbers).

[Generated values and command responses](../reference/generated-values-rendering.md) describes the UUID mapping, pins, relational assertions, runtime responses and the precise `038` limits.

### Reaction and scope limits

Renderer reaction admission retains mixed effects (`037`), unsupported context (`013`) and trigger-kind refusals (`024`). Execution identity (`034`) is narrowed to `runs as` invocations whose authorization reads claims or uses an opaque gate: Screenplay treats system claims as unknown, whereas Arc supplies `[System]` subject claims. Role-only and authenticated-only gates render without changing generated policies. The renderer admits event reactions and Automation artifacts, and the Host settles admitted event reactions and cascading commands in one guarded append. The specification executor settles them with its own loop, independent of Screenplay's reference, so three-way conformance compares two implementations. The legacy syntax engine retains its reaction execution refusals. Every Automation read-surface member triggers StateView admission, including query-only or projection-only surfaces that fail `STAGE-ESM-007` without a local read model. Flat projections require every command and reaction producer to append under the projected payload key (`STAGE-ESM-009`); reaction productions must explicitly target that mapped key value. Protected reaction destinations fail `STAGE-ESM-040`, including destinations outside the selected scope. See [Event reaction rendering](../reference/reaction-rendering.md) for destinations, invocation arguments, ordering, retry and catch-up behavior.

Concept compliance is checked across the whole application, including identity uses outside the selected scope. Other diagnostics apply to the selected scope: a slice-scoped render of a slice that uses none of these constructs can still render, and application triggers refuse only an application render. The in-memory specification executor reports unsupported constructs rather than skipping them. Reducer `from` is rendering-only: neither the executor nor Stage's Host executes reducer bodies. Generated read-model companion specifications for filtered reducers retain `STAGE-ESM-011`, because Chronicle's scenario replay cannot apply the filter; see [Event-source routing](../reference/event-source-routing.md#observer-filters). Keep these constructs in the model and use a renderer that explicitly supports them rather than deleting them to pass admission. A specification that supplies a generated property as input never compiles (`PLAY0485`), so Stage plans nothing for it.
