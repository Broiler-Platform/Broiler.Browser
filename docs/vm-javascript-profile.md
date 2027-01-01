# The `Debug-VM` and `Release-VM` configurations

These two configurations build the browser on **Broiler.VM** instead of Broiler.JS. Every script of a
page runs there, and there is no Broiler.JS in the build. Everything else - the DOM, layout, graphics,
the shell - is the same code. A publish of `Release-VM` is one executable, compiled by .NET **Native
AOT**.

```bash
dotnet run --project src/Broiler.Browser.Windows/Broiler.Browser.Windows.csproj -c Release-VM
```

```bash
dotnet publish src/Broiler.Browser.Windows/Broiler.Browser.Windows.csproj -c Release-VM -r win-x64
```

A configuration is not the only door. `-p:BroilerJavaScriptEngine=Vm` makes any configuration
build the VM engine, which is what a bisect or a one-off comparison wants:

```bash
dotnet build Broiler.Linux.Browser.slnx -c Release -p:BroilerJavaScriptEngine=Vm
```

Both engines are in preview, and the released builds are on Broiler.JS.

## How a page runs

**One construction site.** `BrowserApp.NewScriptEngine()` returns `new VmScriptEngine(bridges)` under these
configurations and `new ScriptEngine(bridges)` under every other, and `Broiler.Browser.Core.csproj`
references the package of the same engine. Each package brings its own engine and nothing of the other;
`ScriptEngineClosureTests` holds both halves. The command line ([command-line.md](command-line.md)) builds
its engine in the same place, so a capture runs on the engine the window has.

| Package | What it does with a script |
|---|---|
| `Broiler.HtmlBridge.Scripting.Vm` | `VmScriptEngine` runs a page: its scripts and modules in order, its events, timers and frames. That part is shared with Broiler.JS. |
| `Broiler.JSeal.Vm` | Gives the page its realm, and the DOM its objects in there. |
| `Broiler.VM.Profile.JavaScript.Compiler` | Compiles the source to bytecode. |
| `Broiler.VM.Profile.JavaScript` | Verifies the bytecode, and has the objects and functions of the language. |
| `Broiler.VM.Emitter.X86`, `Broiler.VM.Profile.MachineCode` | Write machine code for the processor from the verified bytecode, and run it. |

The machine code is written in the process, for x86-64 or ARM64, to memory that becomes executable only once
it can no longer be written. A process that the system does not let do that interprets the bytecode instead: the
page does the same, and takes longer. Nothing of it is read from a file or kept in one.

Scripts can use `eval`, `new Function` and `import()`. Under a content security policy without `'unsafe-eval'`
a page gets a realm that cannot compile text, as on Broiler.JS.

### What is different on Broiler.VM

For pages:

- **Local time is UTC and the default language is US English**, whatever the computer is set to. A page that shows the time
  of day shows it in UTC. The engine takes neither from its host yet. Broiler.JS uses those of the computer.
- **`Intl` knows English and German.** Every other language is formatted as US English. Regions are not told apart:
  `en-GB` is formatted as `en-US`, and `de-CH` as `de-DE`.
- **`Date.parse` and `new Date(text)` take fewer forms.** They read `2020-01-02`, `2020-01-02T10:20:30`, `Jan 2, 2020`
  and what a `Date` writes itself. `2020/01/02`, `01/02/2020` and `2020-01-02 10:20:30` give an invalid date, where
  Broiler.JS and other browsers read them.
- **`RegExp.$1` and the others of its kind are missing.**
- **A script that does not end is ended.** One task may run ten billion instructions. A tight loop spends them in six
  seconds or more, and one that mostly calls functions of the engine's own can take many minutes. Then the page's scripts
  stop for good, the page stays as it is, and the status line and a report say so. On Broiler.JS such a script goes on.

For whoever reads a report of the command line:

- **Unhandled promise rejections are not known.** The engine does not tell its host of any. A report says that, and not that
  there are none.
- **Most exceptions that a page throws and catches itself are missing** from `exceptions.log`, as they are no .NET
  exceptions here. Those of the engine and of the DOM are there, caught or not.
- **Errors are worded differently.** A message begins with the error's name, `ReferenceError: x is not defined`, which
  Broiler.JS leaves out. Of a classic script with a syntax error it says where that is and not what, `is not a program this
  profile admits (line 2, column 9)`; of a module it says both. An error that the DOM raised and nothing caught is only `an
  exception the host raised`, and `exceptions.log` has its text.

## Native AOT

[`eng/Broiler.NativeAot.props`](../eng/Broiler.NativeAot.props) makes a publish of `Release-VM` Native AOT, for
the three desktop programs: `Broiler.Browser.Windows`, `Broiler.Browser.Linux` and `Broiler.Browser.Cli`. The
result is one executable that starts without .NET and compiles nothing of its own when it runs. It still runs a
page's scripts as machine code, because Broiler.VM writes that itself.

With Broiler.JS this is not possible. That engine builds its objects by reflecting over members which the compiler
takes away; an application that has it in its closure compiles, with warnings, and ends before `Main`.

The Linux head, measured on 2027-01-01 on four x86-64 cores (`--offscreen`, from start to end, best of three):

| | Released form (Broiler.JS, ReadyToRun) | `Release-VM`, Native AOT |
|---|---|---|
| A page with a module, a timer, `Intl` and ten million rounds of a loop | 3.5 s, 420 MB | 0.64 s, 190 MB |
| A page whose script sorts and adds 1,500 list items | 5.0 s, 438 MB | 1.8 s, 339 MB |
| Executable | 154 MB | 35 MB |

What to know about it:

- **It needs a C++ linker**, which .NET does not bring: the *Desktop development with C++* workload of Visual
  Studio on Windows, `clang` on Linux. It cannot compile for Windows on Linux or the other way round.
  `-p:PublishAot=false` publishes without it.
- **Without `-r` it is for the processor of the machine**, as any publish of this kind. `-r win-x64` and
  `-r linux-x64` name the two that CI checks.
- **Visual Studio has a publish profile for it**, *NativeAot*, on the Windows head. Select `Release-VM` in the toolbar
  before publishing with it, so that the packages of that configuration are there.
- **A warning of the compiler is an error.** One says that something may be missing when the program runs. There is
  none today. A warning that a package has suppressed does not show, which is one reason why CI runs the programs.
- **The first build of `Release-VM` downloads about 80 MB more** than one of `Release`, published or not: the compiler and
  the runtime that Native AOT links.
- **A `Release-VM` build that is not published runs on the JIT, with the settings of the compiled program**: no code
  made by reflection, no reflection for JSON, no event source. So what fails in the program also fails when the build runs.
  Broiler.HTML.Image shows why that matters: it finds what it draws with by loading an assembly, unless it is told, so
  each `Main` tells it. To trace or profile a build, add `-p:PublishAot=false`.
- **JSON is written from types known to the compiler** (`AnalysisJsonTypes`, `BundleJsonTypes`), or from `JsonObject`.
  A new type needs its line there. Without one, writing it fails in every configuration, and not only in this one.
- **Diagnostic tools of .NET cannot look into it**, and so `--sample-stacks` does not either.
- **Android is not part of it.** That head is compiled by Mono, in any configuration.

CI publishes both heads and the command line this way, on Windows and on Linux. It shows a page in each browser and
waits for what its scripts report (`scripts/check-published-browser.ps1`), and has the published command line capture,
evaluate and analyze pages (`CommandLineProcessTests`).

## The code cache, and the Cache button

**No page goes through a code cache, and nothing of a page's scripts is written to disk.** The bridge's own script
files are compiled once per process, in memory.

The engine's package does have a cache, `VmCompilationCache`, with a second tier on disk, `VmArtifactStore`. They serve
scripts that run without a document (`Execute(scripts)` and `ExecuteDetailed(scripts)`), which here is the one of
`--test-engines`. The tier on disk is off unless a host turns it on, and this repository does not.

**Why it is off: the contents, not the filename.** An artifact holds the program's string literals and
interned names as length-prefixed text, so `strings` over the directory recovers a page's URLs, endpoints,
identifiers and messages **directly**. Measured, not assumed: a script naming
`https://intranet.example.test/api/patient-records` and `user-4417` yields both, verbatim, from the stored
file. This browser keeps history, cookies and storage in memory and has no private-browsing mode, so the directory
would be **the first record of browsing that outlives the process**.

**The gate for turning it on is "can the user clear it".** Under `Debug-VM`/`Release-VM` the toolbar therefore has a
**Cache** button, which asks, and then deletes the directory (`LocalApplicationData/Broiler/vm-code-cache`) whether or
not the store was ever switched on: the files most worth deleting are the ones a run left behind while it *was*. The
other configurations have no such cache and no button.

## The build wiring

| File | What it does |
|---|---|
| `eng/Broiler.Configurations.props` | Maps every configuration name to a base configuration; sets `$(BroilerJavaScriptEngine)` and defines `BROILER_VM_JS` |
| `Directory.Build.props` | Imports it, for projects that chain to the root |
| `Directory.Build.targets` | Imports it again for the ones that do not — see below |
| `eng/Broiler.ConfigurationNames.targets` | Adds `Debug-VM`/`Release-VM` to every project's `$(Configurations)`, so an IDE can map them — see below |
| `scripts/check-configuration-names.sh` | Asserts that outcome, because no build can |
| `eng/Broiler.NativeAot.props` | Makes a publish of `Release-VM` Native AOT, for the three desktop programs that import it |
| `src/Broiler.Browser.Core/*.csproj` | The choice between two packages: `Broiler.HtmlBridge.Scripting.Vm` under `-VM`, `Broiler.HtmlBridge.Scripting` otherwise |
| `src/Broiler.Browser.Core/BrowserApp.cs` | `NewScriptEngine()` and the Cache button, under `#if BROILER_VM_JS` |
| `src/Broiler.Browser.Cli/JavaScriptEngine.cs`, `UnhandledRejections.cs`, `Analysis/ExceptionText.cs` | What the command line knows of the engine it was built with |
| `eng/solutions.json` | `configurations` per solution, becoming the `.slnx` `<BuildType>` list |
| `Broiler.HtmlBridge.Scripting.Vm`, `Broiler.HtmlBridge.Scripting` (packages) | The engines — in the Broiler.HtmlBridge component since 2026-09-16, consumed here from nuget.org |

### Why the mapping is imported twice

Without the mapping, `-c Release-VM` compiles **unoptimised** and `-c Debug-VM` compiles
**without symbols**: the SDK keys `DebugSymbols` off `Configuration == 'Debug'` and `Optimize` off
`Configuration == 'Release'`, and a name it does not recognise matches neither. That is a build
that succeeds and is quietly wrong, which is why the mapping exists at all — `Debug-Linux` and
`Release-Windows` have needed it since they were introduced.

`Broiler.VM` and `Broiler.Input` each carry a `Directory.Build.props` that deliberately does not
chain to a parent, so the root's never runs for them. Neither has a `Directory.Build.targets`,
and MSBuild looks that up separately — so the root's *does* run for them. The second import
exploits that asymmetry; what stops it applying the mapping a second time is described under
*The mapping has to apply exactly once* below.

This only started to matter with these configurations: `Release-Linux` never built a Broiler.VM
project, so the gap cost nothing and nobody could observe it.

Where each component gets the mapping from, measured rather than assumed:

| Component | Route |
|---|---|
| `src/**`, CSS, DOM, Graphics, HTML, Layout | root `Directory.Build.props` |
| Input, Media, UI, VM | root `Directory.Build.targets` (the second import) |
| **Broiler.JS** | root `Directory.Build.targets`, via a chain in its own — see below |

Every component answers `Optimize=true` under `Release-VM`. `ci.yml`'s graph job asserted exactly
that, one project per family, so a component dropping out of the mapping failed there rather than
shipping quietly.

*(Since September 2026 every component is a NuGet package and arrives compiled, so the table above
and the two sections below record how the mapping reached the checkouts while there were any. The
projects that remain are this repository's own, all under `src/`, all reaching the mapping through
the root `Directory.Build.props`; `ci.yml` now asserts `Optimize=true` under `Release-VM` for each
of the non-Android ones, that `Broiler.Browser.Core` answers `BroilerJavaScriptEngine=Vm` there and
`BroilerJavaScriptEngine=BroilerJs` under plain `Release`, and that `RELEASE` is defined once under
the runtime-identifier-pinned configurations.)*

### Broiler.JS needed a third route, and got one

**Broiler.JS is the only submodule carrying a `Directory.Build.targets` of its own.** MSBuild's
targets lookup stops at the first one it finds, so the root's second import reached every other
component and none of Broiler.JS's — and Broiler.JS's own vendored copy of the mapping knows the
four `-Linux`/`-Windows` names it was written for and not the `-VM` pair. `Release-VM` therefore
compiled its twenty-two projects **unoptimised**, and succeeded.

That mattered more here than it would anywhere else, because under `-VM` Broiler.JS was then still
the engine doing all the document work: comparing the two engines on such a build would have compared
an optimised VM against an unoptimised Broiler.JS.

It could not be fixed from this repository — every route into a Broiler.JS project is a file
inside that submodule. `Broiler.JS/Directory.Build.targets` now chains to its parent when there is
one, the same idiom `Broiler.JS/Broiler.JS/Directory.Build.props` already used to reach its own:

```xml
<PropertyGroup>
  <BroilerParentBuildTargets>$([MSBuild]::GetPathOfFileAbove(`Directory.Build.targets`, `$(MSBuildThisFileDirectory)../`))</BroilerParentBuildTargets>
</PropertyGroup>
<Import Project="$(BroilerParentBuildTargets)" Condition="'$(BroilerParentBuildTargets)' != ''" />
```

Measured after the change, and unchanged for every name that already worked:

| Configuration | `Optimize` | `DefineConstants` |
|---|---|---|
| `Release` | `true` | `TRACE;RELEASE` |
| `Release-Windows` | `true` | `;RELEASE;WINDOWS;TRACE;RELEASE_WINDOWS` |
| `Release-VM` | `true` | `;BROILER_VM_JS;RELEASE;TRACE;RELEASE_VM` |
| `Debug-VM` | `false` (symbols on) | `;BROILER_VM_JS;DEBUG;TRACE;DEBUG_VM` |

All four measured against `src/Broiler.Browser.Core`, which matters: the leading `;` is the
signature of the mapping in `eng/Broiler.Configurations.props` appending to an empty
`$(DefineConstants)`, and plain `Release` has no leading `;` because the SDK's own path produced it.
`RELEASE_VM` and `DEBUG_VM` are **not ours** — the SDK derives an implicit define from the
configuration name, upper-cased with `-` replaced by `_`. Nothing in the tree reads them, and the
constant to condition on is `BROILER_VM_JS`, which is defined from `$(BroilerJavaScriptEngine)` and
so also answers to `-p:BroilerJavaScriptEngine=Vm`.

A standalone Broiler.JS checkout has no `Directory.Build.targets` above it, so the search returns
empty, the condition is false and nothing is imported — verified against a worktree with no parent
above it. The search starts one directory up, so it cannot find that file itself and recurse.

### The mapping has to apply exactly once

Four submodules — Input, JS, Media and UI — vendor their own copy of the mapping so they still
build standalone. For the `-Linux`/`-Windows` names those copies decompose the configuration at
props time, and the targets-side import then did it *again*:

```
Broiler.Input at Release-Windows   ;RELEASE;WINDOWS;TRACE;RELEASE;WINDOWS;RELEASE_WINDOWS
```

`eng/Broiler.Configurations.props` is therefore guarded on `'$(BroilerBaseConfiguration)' == ''`
as well as on its sentinel: a configuration something already decomposed is left alone, and one no
vendored copy recognises — every one of them at `-VM` — still gets mapped here. A duplicate
conditional symbol is harmless to the compiler, but a constants list that reads differently
depending on which component you ask defeats the purpose of having one mapping. `ci.yml` asserts
`RELEASE` appears exactly once.

**Broiler.UI needed the same guard on its own side**, and for a while was the one component
excluded from that check. It both chains to the root props *and* carries a copy, so both ran at
props time, where a targets-side guard never gets a say. It now applies the same
`'$(BroilerBaseConfiguration)' == ''` test to its own copy, and is asserted here like everything
else.

### Why the Broiler.VM projects are no longer in any solution

While Broiler.VM was a submodule, `scripts/update-solutions.ps1` read every `ProjectReference`
regardless of its `Condition`, so its seven projects appeared in all four `.slnx` files and were
built by a solution build in **all four** configurations — including plain `Debug` and `Release`,
where nothing referenced them.

The conditional reference is a `PackageReference` now, and a package is not a project a solution
lists: the solutions hold only this repository's projects, identical under all four build types,
and the `-VM` pair changes what NuGet restores rather than what a solution builds. A solution build
under `Debug` or `Release` is therefore as free of Broiler.VM as a project-level one, and one under
`-VM` as free of Broiler.JS. The
solutions still declare `Debug-VM`/`Release-VM`, because a solution can only offer a configuration
in the Visual Studio dropdown if it declares it, and MSBuild answers `MSB4126` for one it does not.

### Why every project has to declare the names too

A solution declaring `Debug-VM` is necessary and was not sufficient. Visual Studio resolves a
solution build type onto a project configuration **of the same name** and checks that the project
has one; there is no fallback. Selecting `Debug-VM` after the work above therefore gave

> Invalid project mappings. See log file

against **87 of the 88** projects in `Broiler.Windows.Browser.slnx` — every one whose
`$(Configurations)` was still the SDK default `Debug;Release`. Only `src/Broiler.Browser.Windows`
was fine, because it spells its own list out.

**No command-line build can reproduce this.** `dotnet build <solution> -c Debug-VM` hands a project
a configuration it never mentioned and builds it, which is why the configurations shipped, passed
CI, and were still unusable from an IDE. The gap is not a weaker check on this side; it is a
question the command line does not ask at all.

`eng/Broiler.ConfigurationNames.targets` appends the two names to `$(Configurations)` wherever they
are absent, which is how eighty-seven projects across nine repositories get them without eighty-seven
edits. It is a **`.targets`**, imported **unconditionally**, and both of those matter:

- A project's own `<Configurations>` is an unconditional assignment in the csproj body, evaluated
  *after* `Directory.Build.props`. Appending from the props side reached 83 of the 88 and was
  silently overwritten in the Windows variants of Broiler.Graphics, Broiler.Input and
  Broiler.Media, which declare `Debug;Release;Debug-Windows;Release-Windows` themselves.
  `Directory.Build.targets` is the first point that sees what a project actually ended up with.
- The mapping above is imported under a sentinel so it applies once. That is right for a
  decomposition and wrong for this, which must apply *last*. The append tests before it adds, so
  it is idempotent and needs no sentinel — and having none is what lets it reach the chaining
  projects, whose sentinel is already set by the time the targets side runs.

Only two `Directory.Build.targets` exist in the whole tree — this repository's and Broiler.JS's,
which chains here — so one unconditional import reaches all 88.

**Visual Studio reads the evaluated property, not the csproj XML**, which is what makes a fix in an
imported file work at all. Measured by driving `devenv.com` 18.9.2 against a scratch two-project
solution outside this repository, changing nothing but the presence of a `Directory.Build.targets`
that appends the name:

| | Result |
|---|---|
| without it | `Skipped Build: Project: Lib`, and the head fails `CS0006` |
| with it | `Build started: Project: Lib, Configuration: Debug-VM Any CPU`, both build, exit 0 |

The library's csproj is byte-identical across the two runs and declares no `<Configurations>` at all.

### The alternative that would have been worse than the error

The other way to silence the error is a per-project `.slnx` mapping, the form
`Broiler.Layout/Broiler.Layout.slnx` uses:

```xml
<BuildType Project="Debug" Solution="Debug-VM|*" />
```

That resolves `Debug-VM` onto plain `Debug` for a project rather than requiring the project to
declare it — and **the solution's mapping beats the configuration a parent project would otherwise
pass down.** `AssignProjectConfiguration` turns it into `SetConfiguration` metadata and
`ResolveProjectReferences` hands that to the `MSBuild` task as `Properties`, which override
inherited global properties.

Driven through `devenv.com`, that builds the dependency as `Configuration=Debug` — `DEBUG` defined,
`Optimize` false — while the head builds as `Debug-VM`. Exit 0, no error, no warning.

`src/Broiler.Browser.Core` declares no `<Configurations>` of its own, so it is one of the projects
that mapping would catch. `BROILER_VM_JS` comes only from `$(BroilerJavaScriptEngine)`, which is
`Vm` only when `$(Configuration)` is literally `Debug-VM` or `Release-VM` and `BroilerJs` otherwise —
so the constant would go undefined, the `PackageReference` would be the one to
`Broiler.HtmlBridge.Scripting`, and selecting `Debug-VM` in Visual Studio would
stop erroring and quietly build a browser with no VM in it. **Declaring the names is the fix;
mapping them away removes the message and the feature.**

## Verifying a change to any of this

The mapping is observable without building anything:

```bash
dotnet msbuild src/Broiler.Browser.Core/Broiler.Browser.Core.csproj -p:Configuration=Release-VM -getProperty:DefineConstants -getProperty:Optimize -getProperty:BroilerJavaScriptEngine
```

`;BROILER_VM_JS;RELEASE;TRACE;RELEASE_VM`, `true`, `Vm`. The Broiler.VM and Broiler.JS projects
this section also used to ask are packages now, compiled by their own repositories, and have no
project file here to ask.

And the duplicate-assembly check takes the configuration from the environment — it restores, so
under `-VM` it reads the package closure that configuration actually gets:

```bash
CONFIGURATION=Release-VM ./scripts/check-component-graph.sh Broiler.Linux.Browser.slnx
```

The declaration is a different question, and the one a build cannot answer. This asks every
project in a solution whether it declares every build type that solution offers:

```bash
./scripts/check-configuration-names.sh Broiler.Windows.Browser.slnx
```

A single project answers it too, and this is the form that was wrong for 87 of them while the
solutions still listed the components' projects:

```bash
dotnet msbuild src/Broiler.Browser.Core/Broiler.Browser.Core.csproj -getProperty:Configurations
```
