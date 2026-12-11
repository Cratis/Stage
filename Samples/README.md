# Samples

Screenplay applications and product-owned customization examples.

For the Screenplay samples, each folder is one application — every `.play` file inside it describes part of the
same document, and names resolve across all of them. That is not a convention this folder invented; it is what
`PlayFileCompiler.CompileFolder` means.

| Sample | What it is |
| --- | --- |
| [`Billing`](Billing) | An invoicing application, and the broadest exercise of the language in this repository. |
| [`Extensions/Notifier`](Extensions/Notifier) | A minimal Stage extension: a contract, a React component, a placeholder and a C# backend. Not a Screenplay application. |
| [`Customization`](Customization) | C# and CSS fragments to copy into a rendered application, not a standalone Screenplay application. |
| [`Rehearsals`](Rehearsals) | A rehearsal with an availability preset and rehearsal-scoped system settings. Needs Screenplay with ESM v74. |

## Customization

Copy `Customization/Customizations/` into a rendered application's root. The sample registers an HTTP catalog
adapter, adds `/api/catalog/products/{id}`, and overrides product tokens without editing managed files. Set
`ProductCatalog__BaseAddress` to your catalog's base URL; the adapter expects `products/{id}` to return JSON with a
`name` property or HTTP 404. The fragments must be compiled in the rendered host, not run on their own.

See [Customize a rendered application](../Documentation/guides/customize-rendered-application.md) for the hook
signatures, configuration, dependency imports, and ownership limits.

## Billing

Two modules, four features, eight slices, fourteen source files.

```text
Billing/
  application.play                 domain, concepts, types, policies, personas, authentication, trigger
  ui.play                          themes, the application shell, and one ui profile per deployment target
  behaviors.play                   named behaviors, attached elsewhere with `uses`
  seed.play                        events a fresh environment starts from
  Invoicing/
    Invoicing.play                 the module: templates, forms, navigation contributions
    Invoices/
      Invoices.play                the feature
      RegisterInvoice/             StateChange - command, event, constraint, specifications, screen
      IssueInvoice/                StateChange - reads state, requirements, state projection
      CancelInvoice/               StateChange - authorization, occurrence-time mapping
      InvoiceList/                 StateView - readmodel, projection, queries, two screens
    Reminders/
      Reminders.play               Automation - an event-driven reaction
  Ledger/
    Ledger.play                    a second module, so cross-module navigation is real
    Payments/                      payment recording, invoice balance projection, inline C# reducer
    Integration/                   reserved feature; inbound translation showcase deferred
```

The split is deliberate. A slice is a folder, so the events, the command, the read model and the screen that
belong to one decision sit together — which is the unit people actually change. `Invoicing` is the domain the
application is about; `Ledger` records payments and reserves an integration feature for a legacy system.

### What it covers

The sample covers state changes, protected decision reads, projections, an inline C# reducer, queries,
event-driven automation, authorization, validation and localized screens.
`InvoiceState` is keyed by event source; cancellation removes it, so issuing an unknown or cancelled invoice
is refused. The payment specification exercises the declarative command and its reducer-built read model.
Payments record an amount without accepting an outstanding balance or declaring invoice settlement.
`InvoiceBalanceById` exposes the invoice's outstanding amount, projected from issuance and payments;
read-side specifications cover partial and full payments. This view is not a protected command read.

Some language showcases remain follow-up work rather than executable Billing behavior:

- Scheduled reminders: [Stage #343](https://github.com/Cratis/Stage/issues/343). The sample sends a reminder
  when an invoice is issued; clock triggers cannot supply a per-invoice identity.
- Inbound integration: the legacy Contracts loader refuses inbound translations with `STAGE-ESM-024`,
  although the ESM renderer admits the [foreign-event inbox shape](../Documentation/reference/translation-rendering.md).
  The capture, its source event and its local event are removed; the empty Integration feature remains.
  API polling, CDL split/translate maps and child captures are also deferred.
- Audit-identity fixtures, imperative command bodies and live performer bodies: deferred beyond the
  [specification fixture contract](../Documentation/docker/spec-runner.md). Audit identity fields are not
  fabricated; Chronicle still records event context. Payments use declarative productions and queries.
- Identical localization keys are centralized at the root because the strings catalog rejects duplicates.
  The reducer uses named constructor arguments because generated parameter order is not declaration order.

The unbound `concurrency` block, scalar next-number query/form population, context-sourced minimum filter
and redundant tenant scope were removed. Tenant isolation and the positive-amount validation rules remain.
No `file` directive points at absent implementation files, and no extra inline languages repeat the C# example.

### Running it

```bash
# Compile and report - anything wrong with the document, with a location
screenplay Samples/Billing

# Render the application in default mode
cratis render Samples/Billing --target cratis --name Billing --destination ./Billing -y
```

Use the generated application for execution. Stage's legacy eventmodel engine and structural SpecRunner
refuse Billing's `command reads protected` contract with `STAGE-ESM-044`; they do not preserve its
protected decision reads.

### It is kept honest by the build

`Source/Contracts/Scene/for_Samples/when_translating_the_billing_sample.cs` compiles this folder on every test
run and asserts **zero errors, zero warnings, and zero translation findings**.

That spec exists because this sample has already found two real defects that every unit spec missed:

- `target size expanded` — valid Screenplay, used in Screenplay's own documentation — **crashed** the
  translation, because Stage parsed a target's assumed size against the two-axis arrangement matrix, which has
  no such value.
- Behaviors written inside a filled template slot were **dropped without a word**, because the conversion only
  looked at a screen's top-level directives. Nobody writes an interaction at the top of a templated screen;
  they write it next to the thing it acts on, which is exactly what no unit spec did.

Both are fixed and pinned by their own specs. A broad, realistic document finds this class of defect and a
focused one does not, which is the argument for keeping this sample real rather than minimal.
