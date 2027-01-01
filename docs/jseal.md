# JSEAL — the JavaScript Engine Abstraction Layer

**This document moved.** JSEAL is the set of engine-neutral contracts the DOM is bound
against, so that *which JavaScript engine runs a page* is a provider choice rather than a
compile-time fact about the bindings. All of it — the contracts, the two providers, the
conformance suite, the coupling budget and the script that enforces it — left this
repository with the bridge in September 2026.

The contracts, the providers and their conformance suite are a component of their own now, which this
repository consumes as packages:
<https://github.com/Broiler-Platform/Broiler.JSeal/blob/main/docs/jseal.md>

What the DOM makes of them is described in the Broiler.HtmlBridge component:
<https://github.com/Broiler-Platform/Broiler.HtmlBridge/blob/main/docs/jseal.md>

The ratchet moved there. `eng/jseal-budget.json` and
`scripts/check-engine-neutrality.sh` are that component's, measuring that component's
`src/`, and `.github/workflows/ci.yml` here says why there is no replacement job in this
repository.

**What stayed here is the choice of an engine, and it is this repository's own.**
`BrowserApp.NewScriptEngine()` picks one with an `#if` on `BROILER_VM_JS` rather than asking
`JsEngineRegistry`, and `src/Broiler.Browser.Core` references the package of that engine alone.
JSEAL would allow both in one build and a decision at run time. A build with one of them is what
Native AOT can compile, as an application with Broiler.JS in it does not start then. See
[docs/vm-javascript-profile.md](vm-javascript-profile.md), which describes the configurations
that select the engine.
