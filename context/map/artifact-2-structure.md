# Artifact 2: Static Analysis Infrastructure & Feature Gap Report

_Session: June 2026. Picks up from artifact-1-territory.md._

---

## Compilation Pipeline

![Fable Compilation Pipeline](pipeline.svg)

F# source enters through **F# Compiler Services** (`lib/fcs/`), which produces a typed F# AST. **FSharp2Fable** (`src/Fable.Transforms/FSharp2Fable.fs`) converts that into the **Fable IR** — the common intermediate representation defined in `src/Fable.AST/Fable.fs` that is target-agnostic. **Fable Transforms** (`FableTransforms.fs`) then runs optimizations (tail-call detection, monadic trampolines, inlining) on the IR. At this point the pipeline fans out: each target has its own code generator (`Fable2Babel.fs`, `Fable2Python.Transforms.fs`, etc.) that lowers Fable IR to the target language, consulting its own `Replacements.fs` for .NET BCL mappings along the way.

_Graph source: `pipeline.dot` · generated with Graphviz `dot -Tsvg`_

---

## FSharp2Fable and the Fable IR

### What FSharp2Fable does

`FSharp2Fable.fs` is the bridge between the F# world and the Fable world. It receives the **typed F# AST** from F# Compiler Services — an AST where every symbol is fully resolved: generic parameters are instantiated, overloads are chosen, inlined functions are expanded at their call sites, and computation expression keywords (`let!`, `match!`) are already desugared into `bind`/`return` chains by the time FSharp2Fable sees them. FSharp2Fable walks this resolved tree and emits a new, simpler AST defined entirely in `src/Fable.AST/Fable.fs`.

### Why an intermediate representation is necessary

The F# AST is deeply tied to .NET semantics: it references BCL types by full .NET name, encodes currying as nested single-argument lambdas, carries measure types, byref parameters, and interface dispatch slots that have no meaningful equivalent in Python or Erlang. Passing this AST directly to each target code generator would force every target to independently understand all of F#'s .NET semantics — and keep that understanding in sync as F# evolves.

The Fable IR solves this by erasing all the .NET-specific structure into a small, stable expression language. Optimizations like tail-call detection, dead-code elimination, and uncurrying are written once in `FableTransforms.fs` and apply to all five targets. Each `Replacements.fs` file only needs to handle BCL method calls as abstract `Call` nodes — it never has to parse F# syntax.

### How Fable IR differs from F# source

| Dimension | F# source / FCS AST | Fable IR (`Fable.fs`) |
|---|---|---|
| **Currying** | All functions are curried (one arg per lambda) | `Lambda` (curried, single arg) vs `Delegate` (uncurried, multi-arg) — arity is explicit |
| **Pattern matching** | Rich `match` syntax with active patterns, guards | Compiled to `DecisionTree` / `DecisionTreeSuccess` — an explicit jump table with bound values |
| **BCL calls** | Resolved .NET method references | Opaque `Call` nodes referencing the original member — mapping to target is deferred to `Replacements.fs` |
| **Type system** | Full F# types: measures, byref, constraints | Simplified: `Any`, `Unit`, `Boolean`, `String`, `Number`, `Option`, `Array`, `List`, `Tuple`, `DeclaredType`, `GenericParam` — measures and byrefs are erased |
| **Unions** | Case names, compiled names, field names | `NewUnion` stores values + integer tag index; field access is `UnionField { CaseIndex; FieldIndex }` — names are gone |
| **Imports / Emit** | `[<Import>]` / `[<Emit>]` attributes | First-class `Import` and `Emit` IR nodes that code generators handle directly |
| **Computation expressions** | `async { }`, `seq { }`, `task { }` | Fully desugared by FCS before FSharp2Fable runs; IR sees only plain `bind`/`return` calls |
| **Module structure** | Nested modules, `[<AutoOpen>]`, partial classes | Flattened into `ModuleDeclaration` / `MemberDeclaration` / `ClassDeclaration` — no nesting after this point |

The net effect: Fable IR is a small, explicitly-typed expression language closer in spirit to a lambda calculus with let-bindings than to F#. All the expressiveness of F# syntax has been compiled away; what remains is the semantics that every target must reproduce.

### FSharp.Analyzers.SDK setup (already existed, we extended it)

| File | Role |
|---|---|
| `src/Fable.Analyzers/Fable.Analyzers.fsproj` | Analyzer project. Uses `FSharp.Analyzers.SDK v0.36.0` with `FSharp.Core` pinned to `10.0.101` (required — see FCS Fork Issue below) |
| `src/Fable.Analyzers/StdOutAnalyzer.fs` | Pre-existing. Flags `Console.Write*` / `printfn` calls (TAST-based, works on `Fable.Compiler` / `Fable.Cli` only) |
| `src/Fable.Analyzers/FeatureGapAnalyzer.fs` | **New.** Detects `failwith`/`failwithf`/`invalidOp` via `SourceText` regex scan. Works on ALL projects including `Fable.Transforms`. Categorizes as `[GAP]`/`[INVARIANT]`/`[CRASH]` |
| `src/Fable.Build/Analyze.fs` | **New.** `./build.sh analyze` command: builds the analyzer project, then runs `fsharp-analyzers` against AST, Compiler, Transforms, Cli |
| `.config/dotnet-tools.json` | `fsharp-analyzers` v0.36.0 already installed |
| `global.json` | Changed `rollForward: latestPatch → latestMinor` to accept SDK 10.0.301 |

### How to run

```bash
./build.sh analyze
# or directly:
dotnet tool restore
dotnet build src/Fable.Analyzers/Fable.Analyzers.fsproj -c Release
dotnet fsharp-analyzers \
  --project src/Fable.Transforms/Fable.Transforms.fsproj \
  --analyzers-path src/Fable.Analyzers/bin/Release/net10.0/
```

Output codes: `FABLE_001` = StdOut violations, `FABLE_002` = Feature gaps.

---

## Critical: The FCS Fork Issue

**Do not waste time on TAST/AST walkers for `Fable.Transforms`, `Fable.Cli`, or anything that transitively references `lib/fcs`.**

### Root cause

`Fable.Transforms.fsproj` references Fable's internal FCS fork directly as DLLs:

```xml
<DisableImplicitFSharpCoreReference>true</DisableImplicitFSharpCoreReference>
<Reference Include="../../lib/fcs/FSharp.Core.dll" />
<Reference Include="../../lib/fcs/FSharp.Compiler.Service.dll" />
```

The `fsharp-analyzers` CLI tool uses the **standard** `FSharp.Compiler.Service v43.10.101`. When it tries to type-check `Fable.Transforms`, it loads different DLL identities, type checking silently fails, and `ctx.TypedTree` is `None` for every file.

### Symptom

- MSBuild reports success (3 builds)
- "Running analyzers for …" logs appear for all 53 files
- Entire project analyzed in <200ms (real type checking takes seconds/file)
- Any analyzer using `Option.iter (walkTast walker) ctx.TypedTree` silently skips everything
- Any analyzer using `walkAst walker ctx.ParseFileResults.ParseTree` also produces 0 calls (parse tree structure appears populated but walker callbacks never fire — possibly related to the same dependency resolution failure)

### Which projects ARE analyzable with TAST

| Project | TypedTree available |
|---|---|
| `Fable.AST` | ✓ |
| `Fable.Compiler` | ✓ |
| `Fable.Cli` | ✓ |
| `Fable.Build` | ✓ |
| `Fable.Transforms` | ✗ (FCS fork) |
| `fcs-fable` | ✗ (is the fork) |

### Workaround used

`FeatureGapAnalyzer` uses `ctx.SourceText` (always available regardless of type-checking status) with a compiled `Regex` to scan line by line. This works universally across all projects and gives correct `Range` for IDE integration.

**Key ISourceText API facts:**
- `source.Length` = **character count**, NOT line count (using this as loop bound throws `IndexOutOfRangeException`)
- `source.GetLineCount()` = correct number of lines
- `source.GetLineString(lineIdx)` = 0-based line access

### FSharpExprPatterns note

For future TAST-based analyzers on projects that ARE analyzable: expression patterns live in `FSharp.Compiler.Symbols.FSharpExprPatterns` (confirmed via reflection). The module is NOT auto-opened. Use `open FSharp.Compiler.Symbols.FSharpExprPatterns` or the full qualified name. `FSharpExpr` is a class, NOT a discriminated union — `FSharpExpr.Const` does NOT exist as a pattern. Use `FSharpExprPatterns.``|Const|_|`` ` or open the module first.

---

## Feature Gap Report: `Fable.Transforms` Results

Run: `dotnet fsharp-analyzers --project src/Fable.Transforms/Fable.Transforms.fsproj --analyzers-path src/Fable.Analyzers/bin/Release/net10.0/`

### Summary counts by target

| Target | [GAP] | [INVARIANT] | [CRASH] | Total |
|---|---|---|---|---|
| PHP (`Fable2Php.fs`) | 12 | 0 | 8 | 20 |
| Python (`Fable2Python.Transforms.fs` + `Python.AST.fs`) | 5 | 1 | 3 | 9 |
| Shared (`FSharp2Fable.*`) | 0 | 0 | 9 | 9 |
| Rust (`Fable2Rust.fs`) | 1 | 3 | 2 | 6 |
| BEAM (`Fable2Beam.fs`) | **0** | 3 | 2 | 5 |
| Dart (`Fable2Dart.fs` + `Dart/Replacements.fs`) | 0 | 1 | 2 | 3 |
| JS/TS (`Fable2Babel.fs`) | 0 | 1 | 2 | 3 |
| State / Prelude / Global | 1 | 0 | 4 | 5 |

### Named [GAP] entries (the actionable list)

**PHP (12 gaps — stale, low git activity):**
- `Not implemented` (×3 generic)
- `LetRec is not implemented`
- `Curry is not implemented`
- `TODO: rethrow` ← **cross-target, also in Python**
- `TODO: Extended instructions`
- `Quotations are not yet supported for PHP target`
- `UnaryAddressOf not supported`
- `Measure not supported` / `MetaType not supported` / `Regex not supported`

**Python (5 gaps — high priority, most active target):**
- `transformValue: value %A{value} not supported!` (`Fable2Python.Transforms.fs:559`)
- `Array slice with %d{args.Length} not supported` (`Fable2Python.Transforms.fs:2674`)
- `TODO: rethrow` (`Fable2Python.Transforms.fs:2724`) ← **same gap as PHP**
- `unaryOp: Operator %A{op} not supported` (`Python.AST.fs:1253`)
- `binOp: Operator %A{op} not supported` (`Python.AST.fs:1304`)

**Rust (1 gap):**
- `BinaryExponent not supported. TODO: implement with pow.` (`Fable2Rust.fs:2389`)

**Shared / Global (1 gap):**
- `Plugins are not supported` (`State.fs:209`) — affects ALL targets

---

## 5 Key Observations

| Area | What analyzer found | Why important | Connection to territory.md | Potential next steps |
|---|---|---|---|---|
| **PHP target** | 12 [GAP] + 8 [CRASH] = highest file count. Named gaps: LetRec, Curry, Measure, MetaType, Regex, Quotations | Every gap is a runtime crash for users. | PHP at ~20% support, zero commits in top-10 list. Gaps are stale and accumulating. | Decide: maintain or deprecate. If maintaining, one issue per gap with exact line number. |
| **`TODO: rethrow`** cross-target | Identical `failwith "TODO: rethrow"` in Python:2724 AND PHP:1762 | Re-raise (preserving stack trace inside `with` block) is unimplemented in 2 targets. Any library using `reraise()` silently crashes. | Python is the #1 most-changed target (57 commits). This gap survived all of them. | Implement in Python first (`Fable2Python.Transforms.fs:2724`); carry to PHP. Audit JS/Dart/Rust/BEAM for same. |
| **BEAM zero [GAP] markers** | 0 explicit gaps despite ~40% completeness | Absence of `failwith "not implemented"` ≠ completeness. Gaps likely fall through silently via wildcard match arms returning empty AST. | BEAM accelerating in Q4 2025; territory map flags it as gaining fast. Silent failures are harder to find than explicit crashes. | Apply "silent wildcard detector" (idea #3, not yet implemented) specifically to `Fable2Beam.fs`. |
| **Python.AST.fs operators** | [GAP] in AST construction layer (not codegen): unsupported unary and binary operators at `Python.AST.fs:1253,1304` | Crashes happen before codegen; can't be worked around via Replacements. Any F# code using an unrecognized operator fails. | `Python.AST.fs` is not in the top-10 commit list — infrastructure blind spot. | Enumerate which operators hit these branches with a quicktest; add cases. |
| **Shared F#→Fable pass** | 9 [CRASH] guards in `FSharp2Fable.fs` + `FSharp2Fable.Util.fs` | Pre-target crashes fail every backend equally. A bug here can't be fixed per-target. | Territory map: `FSharp2Fable.Util.fs` is #8 hub file (89 co-change partners), highest regression risk. 27 commits in 12 months. | Each CRASH needs a regression test. Consider replacing `failwith` with structured compiler diagnostics. |

---

## Analyzer #2: Mutable State Tracker (`MutableStateAnalyzer.fs`, `FABLE_003`)

SourceText-based. Scans for `let mutable` bindings, classifies the initializer (COUNTER / FLAG / ACCUMULATOR / BUFFER / OPTIONAL / GENERAL), and determines scope (module-level vs. inside a function) by walking up indentation.

### Counts across Fable.Transforms (69 findings)

| Kind | Count | Verdict |
|---|---|---|
| FLAG | 25 | Deliberate — algorithm control flow |
| COUNTER | 21 | Deliberate — loop indices, hash computation |
| GENERAL | 15 | Mixed — includes structural red flags |
| BUFFER | 4 | Deliberate — `[]` accumulation in prelude utilities |
| OPTIONAL | 4 | Mildly suspicious — laziness or missing state |
| ACCUMULATOR | **0** | Notable absence — no `ResizeArray` in transform core |

Zero ACCUMULATOR findings = positive signal: transform functions use `List.map`/`List.collect`, not imperative loops.

### Module-level mutables by file (18 total)

| File | Count | What it is |
|---|---|---|
| `Php/Fable2Php.fs` | **12** | `PhpCompiler` class instance fields |
| `Printer.fs` | 3 | Printer cursor state (indent, line, column) |
| `Python/Prelude.fs` | 1 | `uniqueIndex` — global unique-ID counter |
| `State.fs` | 1 | `counter` — global unique-ID counter |
| `Global/Compiler.fs` | 1 | `value = ValueNone` — lazy module cache |

### Key findings

**PHP is architecturally divergent.** `PhpCompiler` is an OOP class with 12 mutable instance fields (`types`, `scope`, `id`, `require`, `phpNamespace`, etc.). Every other target threads state through an immutable `ctx` record. This is a structural explanation for PHP's stagnation: adding features requires reasoning about which class fields are "live" at any call site, and there's no obvious reset boundary between files. Combined with 20 FABLE_002 gap/crash markers, this argues for deprecation or a full architectural rewrite.

**`isTailCallOptimized = false` is duplicated across three targets** (`Fable2Python.Transforms.fs:3055`, `Dart/Fable2Dart.fs:1460`, `Fable2Babel.fs:3358`) — same pattern independently copy-pasted rather than extracted to shared infrastructure.

**Python's `uniqueIndex` global counter** (`Python/Prelude.fs:176`) makes the Python compilation pass non-stateless across files. Intentional (cross-file unique IDs), but hidden coupling.

**Rust has two mutable Map accumulators** in pure functions (`getCapturedIdents`, `transformObjectExp`) that could be written as folds — mild functional-style debt.

---

## Analyzer #3: Silent Wildcard Detector (`SilentWildcardAnalyzer.fs`, `FABLE_004`)

SourceText-based. Finds `| _ ->` arms in match expressions, classifies the body (`SILENT/[]`, `SILENT/None`, `SILENT/()`, `PASSTHROUGH`, `WARN_ONLY`, `COMPLEX`), and fires when the enclosing function name suggests AST-processing context (`transform*`, `print*`, `emit*`) or the match scrutinee looks like a Fable IR variable.

### Warning-level findings by file

| File | Count | Kinds |
|---|---|---|
| `Python/PythonPrinter.fs` | 6 | `SILENT/()` — mostly false positives (Option field printing) |
| `Python/Fable2Python.Transforms.fs` | 5 | `SILENT/None` × 4, `SILENT/[]` × 1 |
| `BabelPrinter.fs` | 3 | `SILENT/None` × 2, `SILENT/()` × 1 |
| `Rust/Fable2Rust.fs` | 3 | `SILENT/[]` × 3 |
| `Fable2Babel.fs` | 2 | `SILENT/None` × 2 |
| `Beam/Fable2Beam.fs` | **0** | — |
| `Php/Fable2Php.fs` | **0** | — |

### Key findings

**BEAM: zero silent wildcards — confirms the zero-[GAP] anomaly.** BEAM's `| _ ->` arms in `transformExpr` are either `WARN_ONLY` (`com.WarnOnlyOnce(...)` + runtime error atom at lines 525, 1606) or legitimate `COMPLEX` fallback arms. BEAM uses graceful degradation rather than `failwith`, which is why FABLE_002 saw zero [GAP] markers. FABLE_004 confirms this is a deliberate architectural choice, not missing coverage.

**Python `transformClassAttribute | _ -> []` (line 3477)** — Most likely an unknown gap. Silently returns empty for unrecognized attribute shapes, meaning some Python class-level annotations are omitted. Pyright/Pylance wouldn't see those fields, causing false type errors in user code.

**Python `transformDecisionTreeAsSwitch` and `transformCase` SILENT/None** — Designed fallback: when a match expression can't be lowered to Python's native `match ... case`, individual cases return `None`, the caller collects failures, and the whole attempt is abandoned in favor of a generic if-chain. Safe by design but invisible to FABLE_002 and constrains Python output quality.

**Rust silent attribute drops** (`transformXmlDoc | _ -> []` at 4255, `transformAttributes | _ -> []` at 4266, `transformInnerAttributes | _ -> []` at 4287) — Unrecognized F# attributes are silently dropped. Intentional (only `[<RustOuterAttr>]`, `[<RustInnerAttr>]`, `[<Fact>]` are whitelisted), but no compiler feedback when an attribute is silently ignored.

### False positive pattern (analyzer limitation)

Without type information (blocked by FCS fork — see above), the heuristic cannot distinguish:
- `| _ -> None` in an **active pattern** `(|Name|_|)` — always correct, always a false positive  
- `| _ -> None` inside an `Option.defaultWith` chain — `None` triggers fallback, not silence  
- `| _ -> ()` for **optional field printing** — "nothing to print" is correct behavior  

The heuristic fires on function name prefix (`transform*`/`print*`) rather than match scrutinee type, which is why printer functions generate false positives.

### FABLE_002 vs FABLE_004 — complementary, non-overlapping

| Dimension | FABLE_002 | FABLE_004 |
|---|---|---|
| What it detects | `failwith`/`invalidOp` — developer knows it's broken | Silent `| _ ->` — developer may not know |
| PHP | 20 findings | 0 — PHP uses explicit crashes |
| Python | 5 explicit GAPs | 5 additional silent ones |
| BEAM | 0 GAPs | 0 silent + `WARN_ONLY` confirmed |
| Rust | 6 findings | 3 attribute drops (intentional) |
| Overlap | Nearly zero | — |

FABLE_002 finds "known unknowns"; FABLE_004 finds "unknown unknowns."  
Python's real completeness gap is higher than FABLE_002 alone suggests.  
PHP's explicit-crash approach makes it look more honest than it is — the gaps are visible, but the architecture (FABLE_003) makes them hard to fix.
