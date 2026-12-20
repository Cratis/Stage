---
title: Role declarations rendering
description: "How Stage renders the roles a Screenplay model declares as Arc role declarations, so the generated application's authorization manifest lists them."
---

A Screenplay application can declare the roles it owns, beside its policies and personas. Stage renders every declaration into the generated backend as an Arc role declaration. Arc then lists the role in the application's authorization manifest, which a role manager such as Cratis Identity reads to offer only the roles the application declares.

```text
role Operator
  description "Keeps the service running"
  carries Maintainer
  operator only

role Maintainer
  description "Runs the organization's workspace"
  carries Member
  carries cratis-identity:access-administrator

role Member

policy Maintainers
  require role "Maintainer" or role "Operator"
```

Stage reads role declarations from Screenplay 7.26 or later (ESM v78). The generated application references Arc 25.61 or later, the first Arc release with `DeclareRole`. Stage pins both.

## What Stage generates

A model that declares a role gets `GeneratedRoles/Roles.cs` in the backend project. A model that declares none does not get the file, and every other generated file keeps its bytes.

The file holds one assembly-level `DeclareRole` per role:

```csharp
[assembly: global::Cratis.Arc.Authorization.DeclareRole("Maintainer", Description = "Runs the organization's workspace", Carries = ["Member", "cratis-identity:access-administrator"])]
[assembly: global::Cratis.Arc.Authorization.DeclareRole("Member")]
[assembly: global::Cratis.Arc.Authorization.DeclareRole("Operator", Description = "Keeps the service running", Carries = ["Maintainer"], OperatorOnly = true)]
```

| Screenplay | Arc declaration |
| --- | --- |
| `role <Name>` | The role name, compared case-sensitively. |
| `description "..."` | `Description`. Omitted when the role has no description. |
| `carries <Role>` | `Carries`, in the order the lines are written. A carried role can be a declared role or a role another system owns, such as `cratis-identity:access-administrator`. Omitted when the role carries none. |
| `operator only` | `OperatorOnly = true`. Omitted otherwise. |

The declarations are ordered by role name, so the file does not change when declarations move between files or are reordered.

## What the declarations do not change

Declaring a role does not change who may call a command or query. Authorization still comes from the policies the model's `authorize` lines name, which Stage renders as before. Arc does not expand `carries` when it authorizes a request either. The role manager that assigns roles does that.

Arc adds a role that a rendered `[Roles]` attribute names but the model does not declare to the manifest with an empty description. Screenplay warns about such a role with `PLAY1227` once the model declares any role.
