---
title: Onboarding rendering
description: Cratis Stage renders onboarding with Ante, tenant provisioning, member persona grants, and optional Box Office offerings behind AuthProxy.
---

A model's `onboarding` block says how people get into the application. An application rendered with it runs beside its own Ante, which presents sign-up and invitations, issues invitation tokens and publishes what happened. Ante sends no mail and creates nothing in the application, so the rendered application acts on its outcomes. This is provisioning for the application's own model only.

## What the renderer emits

The files below are added to the application, in the namespace `<Root>.GeneratedOnboarding`.

| File | What it does |
| --- | --- |
| `AnteOutcomes.cs` | A reactor on `InvitationTokenIssued`, `InvitationRejected`, `InvitationToJoinTenantAccepted`, `InvitationToCreateTenantAccepted`, `OrganizationRegistrationCompleted`, `OrganizationRegistrationDeclined` and `LegalTermsAccepted` from the Ante store `Ante`. |
| `Provisioning.cs` | Creates the tenant and records members, once per outcome. |
| `OnboardingEmails.cs` | Sends the invitation, welcome and sign-up declined emails. |
| `OnboardingInvitations.cs` | The command that invites a member, and the policy that lets the personas `invite member … by` send it. Only rendered when the model names inviters. |
| `InvitationPublisher.cs` | A reactor that appends the invitation, addressed to the lobby audience, to the application's outbox once per invitation. |
| `MemberPersonaClaims.cs` | The only source of persona roles and claims: replaces those arriving with the sign-in with the personas granted in the tenant of the request. |
| `OnboardingRules.cs` | The personas an invitation may grant and who may send it. |
| `OnboardingEvents.cs` | The application's own events: tenant provisioned, member provisioned, legal terms accepted, email queued. |
| `OnboardingRegistration.cs` | Registers Herald, Box Office when there is an offering, the reactor, the services and the policy. |
| `OnboardingEnvironment.cs` | Reads the environment values. |
| `OnboardingOffering.cs` | A reactor that starts a new tenant on the default offering through Box Office. Only rendered when the model names an `offering`. |
| `Emails/` | The templates and images of the model, laid out the way Herald reads them. |
| `.runtime/ante.onboarding.json` | The settings of Ante, in the shape of its `Ante:Onboarding` contract. |

The project references `Cratis.Ante.Contracts` and Showrunner 5.31.0 (`Cratis.Showrunner.Herald`, plus `Cratis.Showrunner.BoxOffice` when the model names an `offering`). Herald reads the event store name from the client options, which an ASP.NET Core host leaves empty, so `OnboardingRegistration` sets it to the application's store. The `Cratis.Ante.Contracts` 3.3.0 package for Ante v3 requires Chronicle 19.261.0 or later. Stage pins 19.280.0 for the client and the matching kernel image in `docker-compose.yml`.

## Provisioning

Ante's `Accepted` means published to its outbox, not provisioned in the application. Every outcome is therefore recorded with `AppendOnce`, under an idempotency key made of the outcome and the invitation or registration id, so a delivery that arrives again provisions nothing twice.

- `InvitationToCreateTenantAccepted` and `OrganizationRegistrationCompleted` create the tenant, which is the Chronicle namespace named by the tenant, and record its first member. The member holds the persona of `invite tenant as <Persona>`; a sign-up uses the same persona.
- `InvitationToJoinTenantAccepted` records a member with the personas the invitation granted.
- `LegalTermsAccepted` records the version of the terms that was accepted.

People see the tenant as their workspace. [Organization, workspace and namespace](/concepts/organization-workspace-namespace/) explains how a tenant relates to an organization and to the Chronicle namespace that stores its events.

The personas granted are checked against what the model allows: an invitation to create a tenant can give only its `as` persona and an invitation to join only the `grant` personas. Ante enforces the same list; the application does it again, and the command that invites a member rejects a persona outside `grant` before anything is published. `MemberPersonaClaims` is the only source of persona roles and claims. It removes persona roles and claims that arrive with the sign-in and adds the ones the member was granted in the tenant of the request. Roles the identity provider sends that no persona uses still reach the application unchanged.

## Invitations

`invite member … by A, B` renders `InviteMemberToTenant(Email, Personas)`. A caller who holds persona A or B in the tenant can send it. The command records `OnboardingMemberInvited` (the address is personal data) in the tenant of the caller, under a new invitation id, because a command cannot append to another namespace while read protection is on. `InvitationPublisher` then appends `UserInvitedToJoinTenant` under the same id to the application's outbox in the default namespace, which is where Ante observes it.

Ante v3 reads only outbox events with an `audience` tag matching its `Ante:Audience` setting. Set `Ante:Audience` (`Ante__Audience` as an environment variable) to the same value on the application and on Ante. The application still starts without the setting, but publishing invitations fails with `LobbyAudienceNotConfigured` until it is set. Ante replies under its `Ante:OperatorAudience` when the invitation does not specify a sender audience. The application's subscription to the Ante store does not filter by audience.

An invitation to create a tenant names no inviting persona, so no command is rendered for it (`STAGE-ONBOARDING-002`); the operator invites a tenant by appending `UserInvitedToCreateTenant` to the outbox with the same `audience` tag.

## Emails

The three email kinds map to the Herald kinds `invitation`, `welcome` and `signup-declined`. Each template is read from the model, given a subject when it has no header, and written as `Emails/<kind>.<language>.html` next to a manifest `Emails/<kind>.json` that declares the values the application passes:

| Kind | Values |
| --- | --- |
| `invitation` | `invitation.link` (required), `invitation.expiresAt`, `invitation.tenant`, `application.name` |
| `welcome` | `member.name`, `tenant.name`, `application.name`, `application.link` |
| `signup-declined` | `application.name`, `decline.message` |

The language is the default locale of the model's strings, otherwise `en`. Herald refuses a template that uses a value the manifest does not declare. Images are copied from the model's `images` folder to `Emails/images`; refer to them with `cid:<file>`.

The invitation link is `/invite/{token}` on the public origin of AuthProxy, read from `Cratis:Application:PublicBaseUrl`. The sender and the mail server come from the environment keys `onboarding.email.sender` and `onboarding.email.server.host`, `.port`, `.username` and `.password`; the password is a secret. When `CRATIS_MAIL_PICKUP_FOLDER` is set, Herald writes `.eml` files there instead of sending.

Each kind is sent once per invitation or registration, Herald records what it queued, and a marker records the request. An invitation whose token has an unknown or past expiry is not announced. The sign-up declined email is sent when Ante publishes `OrganizationRegistrationDeclined` (Ante 1.6.0): to the address of the sign-up, with the reviewer's message as `decline.message`, once per registration. A sign-up without an address is not answered.

Ante publishes that outcome only when sign-up review is on (`Ante:Registration:Review`). The Screenplay model has no syntax for review yet, so a rendered application leaves it off and `.runtime/ante.onboarding.json` does not mention it. A host that turns it on gets `OrganizationRegistrationAwaitingReview` in its inbox and has to decide, by appending `OrganizationRegistrationApproved` or `OrganizationRegistrationDeclineRequested(Message)` to its outbox under the registration id. Rendering those commands is not done. An invitation Ante rejects, because it asks for a persona or an invitation type the model does not allow, is a mistake in the invitation rather than a decision about the person. The application records it as `OnboardingInvitationRejected` on the invitation in the default namespace and logs a warning for an administrator; the invitee is not emailed.

## Offering

`offering <Name>` registers Box Office and tells it which offer to start for newly provisioned tenants. Applications without an `offering` do not register Box Office and do not need these settings.

| Configuration key | What to set | If not set |
| --- | --- | --- |
| `Showrunner:ProductAudience` (`Showrunner__ProductAudience`) | The audience the operator addresses this product’s decisions to. In Cratis Direct, open the product from **Products** and read **Audience** in the product header. If it shows **Set audience**, the product does not have one yet. | In Development, uses the application name with only letters and digits, in lower case. In any other environment, the application refuses to start without a nonblank effective value. |
| `Showrunner:OperatorAudience` (`Showrunner__OperatorAudience`) | The audience the operator subscribes to for reports. | Defaults to `direct`. Startup warns if the effective operator stores differ from the default (`Direct`) and no operator audience was supplied. |

An option set in application code takes precedence over the configuration key. Set `BoxOfficeOptions.OperatorStores` in code to use another operator store.

When you render an existing application again, set `Showrunner:ProductAudience` before deploying it with an `offering` outside Development, or supply `BoxOfficeOptions.ProductAudience` in application code. Box Office now filters incoming decisions by audience. A wrong value can let the host start but keep new decisions from reaching existing tenants.

Upgrade the operator before the application if the operator still uses a Showrunner version that does not address its events to an audience. The application does not receive events without an audience through its new subscription.

An application that already ran with Box Office 1.14 keeps the Chronicle subscription that version registered. It is named after the operator’s event store and receives events for every product. Box Office ignores tenant decisions addressed to another product, so the subscription can stay. Remove it only if no other part of the application uses it.

The product audience does not create or publish a starting plan. To grant the default offering’s entitlements, the operator must publish an active offer with the exact `offering` name to that same audience, and the offer must reach the application’s `Default` Chronicle namespace. An active offer already received there also qualifies. Until a matching active offer is available, a new tenant is provisioned and gets its welcome email, but receives no entitlements from the default offering. Chronicle retries the start.

Cratis Direct publishes only its own Solo, Team, Organization, and Enterprise plans to one installation-wide audience. It cannot define offers for another product. Setting your product’s audience does not make a Cratis Direct starting plan available to your application.

The generated offering uses a product GUID derived from the application name. It does not declare Box Office modules or define the `BoxOffice.ManageSeats` and `BoxOffice.ManageCompute` policies. Declare the modules the product sells and define the policies if the application needs those commands.

## What is not rendered

- **Legal documents** stay with Ante. The settings name them by their path in the model; the runtime mounts them. Ante presents two documents, terms first and privacy second; another count is reported as `STAGE-ONBOARDING-004`.

## Diagnostics

Codes are permanent. `STAGE-ONBOARDING-001` (the offering is not rendered) and `STAGE-ONBOARDING-007` (the declined email is rendered but not sent) are retired because both are now realized; their numbers are not reused.

| Code | Meaning |
| --- | --- |
| `STAGE-ONBOARDING-002` | A tenant invitation has no command. |
| `STAGE-ONBOARDING-003` | A sign-up creates a tenant, but no persona is named for its first member. |
| `STAGE-ONBOARDING-004` | The model does not list exactly two legal documents. |
| `STAGE-ONBOARDING-005` | An email template could not be read from the model root. |
| `STAGE-ONBOARDING-006` | An invitation to join a tenant names no inviting persona. |
| `STAGE-ONBOARDING-008` | Information: `Showrunner:ProductAudience` is required outside Development. The operator must publish a matching active offer to that audience in the `Default` namespace. Box Office authorization policies are not rendered. |
| `STAGE-AUTH-001` | A provider kind AuthProxy does not know. The renderer also reports this code for an artifact whose authorization cannot be rendered. |
| `STAGE-AUTH-002` | A persona that cannot be reduced to roles and claims. The renderer also reports this code for operations whose different policy bindings would share one generated policy class name. |
| `STAGE-AUTH-003` | Warning: the application trusts forwarded identity headers without verifying a signature; opt in to [signed forwarded identity](authentication-rendering.md#signed-forwarded-identity-opt-in). |
