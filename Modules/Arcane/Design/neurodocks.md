# Neural docks: architecture and acceptance criteria

Status: runtime implementation in PR #246. Acceptance checks are required below.
This layer depends on [the skills rework, PR #245](https://github.com/ArcaneSS14/arcane-new/pull/245).

## Ownership and scope

Neural docks move physical skill-chip storage out of the brain. Learned skills,
experience, role bonuses, antagonist bonuses and resistance remain in the existing
knowledge container. The Russian organ name is **Нейродок**, the English name is
**Neural Dock**.

New runtime systems belong in `Content.Arcane.*`; prototypes, locales and sprites
belong in `_Arcane` resource directories. Required inherited integration hooks
must be small and must respect assembly dependencies. This work does not change
the skill roster, XP thresholds, language model or bonus arithmetic from PR #245.

## Organ family

| Prototype | Slots | Availability | EMP behavior |
| --- | --- | --- | --- |
| `OrganNeurodockStandard` | 2 | Playable humanoids; Medical Techfab without research | No experimental disable behavior |
| `OrganNeurodockExperimental` | 3 | Late R&D research | Temporarily disables installed chip effects |
| `OrganNeurodockShielded` | 3 | Specified combat roles; Syndicate kit with autosurgeon | Immune; Major Contraband |
| `OrganNeurodockAbductor` | 3 | Abductor scientist, agent and lone abductor | Immune; reusable access and implantation policies |

All variants have no health or `Damageable` component and must be absent from
medical-scanner organ output. Choose a minimal organ base; physiological damage
or integrity behavior must not be inherited just to obtain an organ relation.

Only playable humanoid bodies receive a default dock. Configure species anatomy
explicitly enough to exclude monkeys, mice, other simple mobs, dragons and borgs.
Include newly available playable species when validating this set.

`NeurodockBodyComponent` opts in each eligible body. Before `InitialBodySystem`
creates the anatomy, the dock is added to that body's existing initial-organ
template. This retains the inherited appearance's organs and lets body restoration
recreate the default dock. On body initialization, the configured Head or Torso
receives the slot and the dock is related to that part before generic linking.

The dock attaches to Head for ordinary humanoids and Torso for slimepeople or
other playable bodies whose knowledge container is in the chest. Cloning creates
a fresh Standard dock with no copied physical chips, even when the source has a
three-slot variant. A borg body never receives a dock.

Shielded starting docks are assigned to all ERT tiers, CBURN, Deathsquad, NukeOps,
HonkOps, Ninja, Wizard, Contractor and Pirates. Abductor roles use their own
variant. Install the selected dock before applying starting chips.

## Storage and lifecycle

All skill-chip `OrganChipComponent.Parents` entries become `[Neurodock]`.
The chip container lives on the dock; the brain retains the knowledge container.
Remove the temporary three-chip brain-capacity overrides introduced by PR #245.
Remove brain chip containers without affecting unrelated organ implants.

Removing or transplanting a dock preserves its contained chip entities. Chip
effects belong to the body currently containing that dock. Removing a brain,
inserting a different brain, removing the dock, changing its chips, and changing
EMP state must all recompute the current body's effective skills.

Reuse the body-centered `SkillModifierSystem.RecomputeChipModifiers(body)` from
PR #245. It already resolves the knowledge container separately, scans organ chip
containers, skips EMP-disabled organs and keeps the existing max/penalty rules.
Do not introduce a second modifier accumulator or move chip bonuses with a mind.
Ensure startup, removal, termination and predicted state application stay safe.

## Surgery and EMP

Head insertion/removal follows the existing brain incision and bone-opening
prerequisites. Torso insertion/removal follows the existing slime-core/chest
access path. Use the existing surgery conditions and steps; closed anatomy must
not allow a shortcut to extracting the dock.

Only the Experimental variant opts into EMP disabling. Handle the standard
`EmpPulseEvent` by setting `Affected` and `Disabled`, then use the standard
`EmpDisabledComponent` lifecycle to recompute chip effects and restore them when
the disabled state ends. Verify restoration against the actual removal lifecycle.
The server owns these startup/shutdown handlers and replicates the updated skill
state; the client's existing EMP startup subscription continues to own visual effects.

Use a real area EMP pulse in tests. `SharedEmpSystem` already uses entity lookup
with contained entities, including nested containers. No custom EMP timer or
manual body-to-organ EMP relay is required.

## Reusable Abductor policies

Configure these mechanisms in YAML, without Abductor prototype IDs or species
checks embedded in C#:

| Component | Contract |
| --- | --- |
| `OrganImplantExplodeComponent` | Any organ can specify `ExplosionPrototype`, `TotalIntensity`, `Slope`, `MaxTileIntensity`, an entity `Whitelist` and `Blacklist`. Implantation into a body failing the whitelist or matching the blacklist triggers the configured high-explosive detonation on the server. |
| `ChipContainerAccessLockComponent` | Any organ chip container can configure `AllowExternalRemoval`, `AllowExternalInsertion` and optional `BypassWhitelist`. Check both verb availability and the authoritative start/completion paths. Preserve the admin `BypassInteractionChecksComponent` bypass. |
| `ImplantedContainerOnlyComponent` | Any organ can list `ContainerIds`, such as `organ_chips`, whose items cannot be inserted or removed while that organ is outside a body. Enforce direct container attempts as well as interactions. |

The Abductor dock must prevent external chip extraction and chip manipulation
while detached. Transplanting the dock into a non-Abductor detonates it;
implantation into an allowed Abductor succeeds. These chip-access restrictions
must not accidentally prevent surgery from removing the whole dock with its
contents intact. Recheck access after a DoAfter, since the implant's body or
acting user may have changed.

## Resources and delivery

Provide Standard Medfab production, a late-tier Experimental research recipe and
a Shielded dock/autosurgeon uplink kit. Author a coherent four-variant pixel-art
family with valid RSI metadata and source attribution. Add nonempty Russian
prototype names and descriptions for every concrete dock, kit and surgery entity;
keep YAML-sourced English entity text in YAML.

The uplink kit is a single-use autosurgeon preloaded with one Shielded dock. It
uses the existing slot in the head or torso and ejects the replaced dock intact.

The inactive Krav Maga implant is replaced by `SkillChipKravMaga`, using the
existing Syndicate chip sprite. One dock slot grants the existing three Krav Maga
actions and a temporary Unarmed bonus of +2, subject to normal chip stacking and
the level-5 cap. The uplink listing stays in Implants and costs 25 TC (previously
35 TC). Both legacy implant/implanter entity IDs migrate to the chip; the
Syndicate implants bundle and MercenaryCaptain starting grant also use the chip.

![Standard, Experimental, Shielded and Abductor neural docks](neurodocks.png)

The preview enlarges the four original 32×32 frames with nearest-neighbor sampling.
Game assets are in `Resources/Textures/_Arcane/Objects/Specific/neurodocks.rsi`.

## Required acceptance tests

- Enumerate playable species: correct two-slot dock and parent, including
  slimepeople and Milira; assert no dock on monkeys, nonhumanoids or borgs.
- Assert every dock lacks health and appears in neither scanner UI nor report.
- Exercise actual head and chest surgery, retaining the same dock and chip entity
  identities; bonuses deactivate and reactivate on the appropriate body.
- Clone humans and slimepeople from a three-slot source: the clone has a fresh,
  empty Standard dock and copied mental knowledge, never duplicate chips.
- Pulse EMP around a body containing an Experimental dock: installed bonuses
  disappear and return automatically; Shielded and Abductor docks stay active.
- Check Abductor whitelist/blacklist implantation, detonation, external access,
  admin bypass, detached direct container attempts and changes during DoAfters.
- Check ordinary and Gamma ERT, combat/antagonist loadouts and Abductor roles:
  correct dock exists before chips are installed, with no remaining brain bridge.
- Retain knowledge progression, resistance, mind-swap, language/translator and
  MMI regressions. Update transfer assertions to keep chips with the dock rather
  than with the brain; preserve the existing borg skill profiles.
- Run build, YAML/prototype/localization/RSI validation, marker and whitespace
  checks, and the complete GitHub CI before completing the runtime PR handoff.
