---
name: upstream-maintenance
description: Keep inherited changes narrow, correctly marked, traceable, and easy to rebase across repository layers.
---

# upstream-maintenance

## Когда применять

Use when an inherited path needs an upstream bug fix, extension point, compatibility adaptation, divergence, revert/restore analysis, or conflict resolution.

## До изменения

Classify the change as upstream bug fix, reusable extension point, compatibility adaptation, or repository-owned divergence. For add/remove/revert/restore, trace relevant history and actual diffs through `.agents/rules/change-history-analysis.md`; do not decide from a title or marker alone. Verify current owner tag and marker syntax.

## Правила и границы

- Prefer an owner-local module/underscore path for repository-owned behavior; those paths receive no redundant markers.
- For an inherited edit, use the smallest current-repository marker block, preserve nearby layout, avoid format cleanup, and document intentional divergence/source revision when relevant.
- Do not copy a whole inherited file for a small change when a supported extension point exists. If an upstream-marked line is changed, it becomes Open-Space-marked; untouched upstream markers remain untouched.
- Separate mechanical conflict resolution from an Open-Space behavior change. An upstream change landing in the tree is not ours until Open-Space authors/adapts it with the correct marker.
- For a real conflict read base, current, and incoming. Follow `.agents/rules/merge-conflict-resolution.md`: compare confirmed intent and behavior; a complete incoming implementation may supersede older Open-Space code, while partial equivalence or unclear intent requires escalation. Never blanket-select `ours` or `theirs`.

### Source ledger

Claim: Open-Space marker provenance, owner-local marker exemptions, and intent-based conflict resolution are repository policy, not generic Git behavior.
Source: Root `AGENTS.md`, `.agents/rules/open-space-edit-markers.md`, `.agents/rules/fork-trajectory-priority.md`, and `.agents/rules/merge-conflict-resolution.md`.
Source type: Open-Space
Policy migrated against: `32d403e564`
Volatility: branch-bound
Recheck trigger: Changing marker policy, fork trajectory, or conflict-resolution rules.

### Minimal examples

Correct: inspect add/remove/revert history before inherited edit. Prohibited: blanket-resolve a conflict. Stop: report unresolved base/current/incoming intent.

## Выбор подхода

Use an upstream fix when it is the intended sync behavior, an extension point when it can isolate Open-Space behavior, and an owner-local divergence when the repository intentionally differs. Keep source-history research proportional to the actual inherited path rather than scanning unrelated history.

## Антипаттерны

- Do not judge provenance from a marker/title, copy an entire inherited file, or mix formatting cleanup with a behavior change.
- Do not put redundant markers in owner-local paths, leave an upstream marker on an Open-Space-authored line, or resolve a conflict mechanically.
- Do not call an unreviewed incoming change an Open-Space change merely because it is present locally.

## Проверка

Inspect history/diffs required by the change, final marker placement, inherited diff scope, and delivery note for intentional divergence/source revision when relevant. Verify only the directly affected owner path; do not rebase, merge, or initialize engine dependencies for documentation-only work.

## References

No reference is required for ordinary inherited maintenance; read `.agents/rules/change-history-analysis.md` for add/remove/revert/restore history and `.agents/rules/merge-conflict-resolution.md` for an actual conflict.
