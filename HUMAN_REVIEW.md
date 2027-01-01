# Human review summary: Broiler.Browser preview

> **Status: PENDING — and SUMMARY ONLY, not a repository-level human approval.**

No human reviewer has yet attested to the browser application code in this repository
(`src/`). Until a reviewer is named below with a reviewed commit, evidence and a decision,
this repository must not be described as human-approved.

This file additionally aggregates the review records carried by the dependency components.
It is a summary: it does not replace the individual component files, their reviewer
attestations, their conditions, or their pending-review warnings. Read the linked file
before relying on any component.

One submodule listed below, `Broiler.VM`, is a **conditional** dependency of the browser,
and this paragraph used to say it was no dependency at all. That is no longer true and the
correction matters to review scope rather than to bookkeeping:
the packages `Broiler.HtmlBridge.Scripting.Vm` and `Broiler.JSeal.Vm` both reference it, and
`src/Broiler.Browser.Core` references the first of those under the `Debug-VM` and `Release-VM`
configurations - which CI builds and tests, so the code runs. Since January 2027 it runs every
script of a page there, as machine code that it writes itself, and `Broiler.JS` is absent from
those builds. Under every other configuration it is `Broiler.VM` that is absent from the graph,
which is the sense in which the old sentence was reaching.

So the row below is PENDING for two reasons rather than one. It has changed materially since
the last bump - it now carries an implementation of its core contract rather than project
shells, and a host surface an embedder in this repository binds to - and none of that has had
human review. A reviewer scoping a `-VM` build is reviewing that code too.

That component has also adopted the platform's
[code assurance policy](CODE-ASSURANCE.md) and is the first to do so: every relevant unit
in its product graph now carries an AI assessment and a human review line, and every one
of those human lines reads `PENDING`. The aggregate is in
[CODE-ASSURANCE.md](CODE-ASSURANCE.md), and it measures the absence of review rather than
supplying any.

That component landed its implementation unreviewed under a rule its owner recorded on
2026-08-28: human review gates a *release*, not a development step. The rule is that
component's, not this repository's, and it does not weaken anything here - a PENDING row is
still PENDING, and this file still governs what may be claimed for the browser. It is stated
so a reader of this summary knows that unreviewed code in `Broiler.VM/` is a recorded
position rather than an oversight.

## This repository

**How to read the tables.** The leading column in both is a review verdict recorded
here, and every one is unset: no reviewer has recorded a verdict in this file. The
status column is what that scope or component records about itself, which is a
different thing. Marks are defined in
[Broiler.VM/HUMAN_REVIEW.md section 1](Broiler.VM/HUMAN_REVIEW.md#1-how-to-use-this-file).

| Review | Scope | Status |
|---|---|---|
| [ ] | `src/` — browser heads, shared chrome, HTML form hosting | **PENDING** |
| [ ] | `Broiler.Layout/` — vendored, see component record | see below |

*(This row said "browser heads, shared chrome, HtmlBridge" until 2026-09-16. The HtmlBridge
became its own component on that date and carries its own record, linked below. **No review
moved with it, because there was none to move** — this scope was `PENDING` with no reviewer
assigned, and splitting an unreviewed scope in two produces two unreviewed scopes.)*

Reviewer: _not yet assigned_
Reviewed commit: _none_
Evidence: _none_
Decision: **PENDING**

## Dependency components

Statuses as recorded by each component at the commit pinned here. Re-read these after any
submodule bump — an approval is revision-scoped and does not carry forward.

| Review | Component | Recorded status |
|---|---|---|
| [ ] | [Broiler.CSS](Broiler.CSS/HUMAN_REVIEW.md) | Approved for first preview |
| [ ] | [Broiler.DOM](Broiler.DOM/HUMAN_REVIEW.md) | Approved with conditions |
| [ ] | [Broiler.Graphics](Broiler.Graphics/HUMAN_REVIEW.md) | Approved with conditions |
| [ ] | [Broiler.HTML](Broiler.HTML/HUMAN_REVIEW.md) | Approved with conditions — first preview only |
| [ ] | [Broiler.HtmlBridge](Broiler.HtmlBridge/HUMAN_REVIEW.md) | **PENDING** — extracted from this repository's `src/` on 2026-09-16 carrying no review; it is the code that runs untrusted page script against a live document |
| [ ] | [Broiler.JS](Broiler.JS/HUMAN_REVIEW.md) | **PENDING** — usable in preview only with its safety warning |
| [ ] | [Broiler.JS/Broiler.DateTime](Broiler.JS/Broiler.DateTime/HUMAN_REVIEW.md) | Approved for preview |
| [ ] | [Broiler.JS/Broiler.Regex](Broiler.JS/Broiler.Regex/HUMAN_REVIEW.md) | Approved for preview |
| [ ] | [Broiler.JS/Broiler.Unicode](Broiler.JS/Broiler.Unicode/HUMAN_REVIEW.md) | Approved with conditions |
| [ ] | [Broiler.Layout](Broiler.Layout/HUMAN_REVIEW.md) | Approved for first preview |
| [ ] | [Broiler.UI](Broiler.UI/HUMAN_REVIEW.md) | **PENDING** |
| [ ] | [Broiler.VM](Broiler.VM/HUMAN_REVIEW.md) | **PENDING** - core contract version 1 is implemented, its verification boundary is bounded by a retained corpus and a fuzz target, and none of it is reviewed; in the browser's build closure under `Debug-VM`/`Release-VM`, which CI builds and tests |
| [ ] | Broiler.Input | **No review record in the component** |
| [ ] | Broiler.Media | **No review record in the component** |

## Overall position

This repository is suitable only for first-preview, controlled development, testing and
evaluation. It must not be presented as production-ready, security-audited, or free of
defects or vulnerabilities.

Three components in the browser's dependency closure — `Broiler.JS`, `Broiler.UI` and
`Broiler.HtmlBridge` — are still `PENDING`, and two more — `Broiler.Input` and
`Broiler.Media` — carry no review record at all. `Broiler.JS` (`Broiler.VM` under `Debug-VM`/`Release-VM`, `PENDING`
as well) executes untrusted page script and is **not a security sandbox**; the embedding application must restrict CLR and host capabilities before
running untrusted content.

HTML, CSS, JavaScript, font, image and Unicode-data inputs all cross complex parser or
native-interop boundaries that require focused security review. None has had one.
