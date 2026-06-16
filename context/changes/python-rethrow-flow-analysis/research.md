---
date: 2026-06-16T15:19:27Z
researcher: Tomasz Heimowski
git_commit: 31627bd5fd93d51b8d87a31a5bb50bb421c90f4d
branch: 10x-devs-report
repository: Fable
topic: "Flow analysis of F# `reraise()` / rethrow on the Python target"
tags: [research, codebase, python, exception-handling, reraise, rethrow, fable2python, replacements]
status: complete
last_updated: 2026-06-16
last_updated_by: Tomasz Heimowski
---

# Research: Flow analysis of F# `reraise()` / rethrow on the Python target

**Date**: 2026-06-16T15:19:27Z
**Researcher**: Tomasz Heimowski
**Git Commit**: 31627bd5fd93d51b8d87a31a5bb50bb421c90f4d
**Branch**: 10x-devs-report
**Repository**: Fable

## Research Question

Analyze the `reraise()` / rethrow function flow in the Python target, paying special attention to its related areas defined in `context/map/repo-map.md`. Trace the end-to-end path with `file:line` references and a Mermaid diagram, identify test coverage gaps, and estimate the blast radius of changes to this flow (combining the static graph and git co-change). Focus exclusively on describing the current state of the repository.

## Summary

F# `reraise()` is the F# Core operator `Microsoft.FSharp.Core.Operators.Reraise`. FCS emits it as an ordinary call — there is no dedicated AST pattern — and the lowering happens in two places: `FSharp2Fable.Util.fs:2666` (inline-precompile shortcut, all targets except Dart) and the target-specific Replacements (`Python/Replacements.fs:1200` for Python). Both rely on `ctx.CaughtException` set on `try/with` entry at `FSharp2Fable.Util.fs:1985`.

For Python, the lowering **always** produces `Fable.Extended(Fable.Throw(Some (IdentExpr ex), t), r)`. The codegen at `Python/Fable2Python.Transforms.fs:2722-2725` then emits `Statement.raise e`, which the printer at `PythonPrinter.fs:401-403` writes as `raise <expr>`. There is a parallel handler-level optimisation at `Fable2Python.Transforms.fs:1275-1284` (gated by `ExceptionHandling.isReraise` at `Fable2Python.Util.fs:1290`) that strips a redundant `except Exception: raise` wrapper inside `try/with` codegen.

The headline finding: **the `failwith "TODO: rethrow"` at `Fable2Python.Transforms.fs:2724` is dead code on today's pipeline**. Python's Replacements layer short-circuits before `Throw(None, _)` is ever constructed. The repo-map's risk #4 framing — "any library using `reraise()` silently crashes at runtime" — is inaccurate as stated: the crash would be at compile-time, the codepath is unreachable from F# source today, and the Python regression-test suite at `tests/Python/TestType.fs:1322` and `tests/Python/TestMisc.fs:1056` confirms the working `Some` arm. But the gap is still a one-edit-away landmine: the IR explicitly allows `Throw(None, _)` (`Fable.AST/Fable.fs:744`), four sibling targets construct it (Dart by design; JS/Rust/BEAM tolerate it; PHP shares the same `failwith` crash at `Php/Fable2Php.fs:1762`), and zero tests guard the Python arm. A secondary semantic concern is that `raise <var>` (what Python currently emits) does not preserve the original traceback chain inside `except` blocks the way Python's bare `raise` would — but the `Python.AST.fs:488` `Raise` node has no `Exception option`, so bare `raise` is not representable today.

## Feature overview

### What `reraise()` means

F# `reraise()` re-throws the exception currently being handled, preserving the original stack trace. It is only valid inside a `with` clause. On the Python target it should map to the language's bare `raise` statement inside an `except` block, which has the same semantics.

### Current behaviour on Python

| Stage | Outcome |
|---|---|
| Source: `try ... with _ -> reraise()` | Recognised by `FSharp2Fable.Util.fs:1985` (sets `CaughtException`) |
| IR lowering | `Python/Replacements.fs:1200` rewrites to `Throw(Some (IdentExpr ex), t)` — always; the `None` branch is a defensive error path that still emits `Throw(Some _)` |
| Codegen | `Fable2Python.Transforms.fs:2723` emits `Statement.raise e` |
| Print | `PythonPrinter.fs:401` writes `raise <var>` |
| Runtime semantics | Re-raises the captured exception object, but does **not** preserve the original traceback the way Python's bare `raise` would |

### End-to-end trace (Python target)

1. **F# source** — `reraise()` is `Microsoft.FSharp.Core.Operators.Reraise`. No dedicated FCS pattern; emitted as a normal call.
2. **`try/with` lowering sets the caught-exception context** — `src/Fable.Transforms/FSharp2Fable.fs:1128` matches `FSharpExprPatterns.TryWith(...)` and calls `makeTryCatch`. Inside, `src/Fable.Transforms/FSharp2Fable.Util.fs:1985` rebinds `catchContext.CaughtException = Some catchVar`. Context field defined at `:533`, initialised `None` at `:551`.
3. **Inline-precompile shortcut for `Reraise`** — `src/Fable.Transforms/FSharp2Fable.Util.fs:2666`:
   ```fsharp
   | Some ex, "Microsoft.FSharp.Core.Operators", "Reraise" when com.Options.Language <> Dart ->
       makeThrow r typ (Fable.IdentExpr ex) |> ValueSome
   ```
   Used only when inlining; normal compilation falls through to the language-specific Replacements.
4. **Python `Reraise` replacement** — `src/Fable.Transforms/Python/Replacements.fs:1200-1207`:
   ```fsharp
   | "Reraise", _ ->
       match ctx.CaughtException with
       | Some ex -> makeThrow r t (IdentExpr ex) |> Some
       | None ->
           "`reraise` used in context where caught exception is not available, please report"
           |> addError com ctx.InlinePath r
           makeThrow r t (error com (str "")) |> Some
   ```
   Both branches produce `Throw(Some _)` — Python **never** emits `Throw(None, _)` from F# source.
5. **`makeThrow` constructor** — `src/Fable.Transforms/Transforms.Util.fs:1317`:
   ```fsharp
   let makeThrow r t (err: Expr) = Extended(Throw(Some err, t), r)
   ```
   There is no public constructor for `Throw(None, _)` outside Dart's Replacements (`Dart/Replacements.fs:1026`).
6. **Fable IR node** — `src/Fable.AST/Fable.fs:744`:
   ```fsharp
   | Throw of expr: Expr option * typ: Type
   ```
   Member of the `ExtendedSet` union. There is **no separate `Reraise` IR node**.
7. **FableTransforms pass-through** — `src/Fable.Transforms/FableTransforms.fs:187`: `Extended((Throw _ | Debugger), _) -> true` in `findIdentOrSideEffect`. Marked side-effecting; no rewrites.
8. **Python codegen — `Throw` site** — `src/Fable.Transforms/Python/Fable2Python.Transforms.fs:2720-2725`:
   ```fsharp
   | Fable.Throw(expr, _) ->
       match expr with
       | None -> failwith "TODO: rethrow"
       | Some(TransformExpr com ctx (e, stmts)) -> stmts @ [ Statement.raise e ]
   ```
   The `None` arm is the crash; the `Some` arm is the live path.
9. **Parallel handler-level optimisation** — `src/Fable.Transforms/Python/Fable2Python.Transforms.fs:1275-1284`. If a `try/with` fallback is itself an immediate reraise of the caught ident, the redundant `except Exception: raise` wrapper is omitted; the exception propagates naturally. Predicate at `src/Fable.Transforms/Python/Fable2Python.Util.fs:1290-1293`:
   ```fsharp
   let isReraise =
       function
       | Fable.Extended(Fable.Throw(Some(Fable.IdentExpr _), _), _) -> true
       | _ -> false
   ```
   This is a try/with handler-list trimming heuristic — it intentionally does **not** match `Throw(None, _)`.
10. **Python AST `raise` constructor** — `src/Fable.Transforms/Python/Python.AST.fs:971`: `Statement.raise(value)` builds `Raise { Exception = value; Cause = None }`. Wrapper type at `:488`.
11. **Printer** — `src/Fable.Transforms/Python/PythonPrinter.fs:401-403`:
    ```fsharp
    member printer.Print(ri: Raise) =
        printer.Print("raise ")
        printer.Print(ri.Exception)
    ```
    Always prints `raise <expr>`. No path emits bare `raise`.
12. **Runtime library** — No Python helper for re-raising; no `reraise()` function, no traceback-preservation utility under `src/fable-library-py/`. Grep for `reraise`/`rethrow`/`RethrowingException`/`__cause__` matches only inside transpiled F# (`fable_library/Seq.fs:253,424,977`).

### Mermaid — data flow on Python's path

```mermaid
graph TD
    A["F# reraise() source"] --> B["FCS: Call Operators.Reraise<br/>FSharp2Fable.fs:1128 - TryWith sets ctx"]
    B --> C["FSharp2Fable.Util.fs:1985<br/>ctx.CaughtException = Some catchVar"]
    C --> D{"Inline precompile?<br/>FSharp2Fable.Util.fs:2666"}
    D -- yes --> E["makeThrow Some IdentExpr ex<br/>Transforms.Util.fs:1317"]
    D -- no --> F["Python/Replacements.fs:1200<br/>Reraise pattern"]
    F -- "CaughtException = Some" --> E
    F -- "None - error path" --> G["addError + makeThrow Some empty-str<br/>Replacements.fs:1206"]
    E --> H["Fable.Extended Throw Some _ t<br/>Fable.fs:744"]
    G --> H
    H --> I["FableTransforms.fs:187<br/>side-effect flag, pass-through"]
    I --> J["Fable2Python.Transforms.fs:2720<br/>Throw expr _ pattern"]
    J -- "Some e" --> K["Statement.raise e<br/>Python.AST.fs:971"]
    J -- "None" --> X["failwith TODO rethrow<br/>Fable2Python.Transforms.fs:2724<br/>unreachable today"]
    K --> L["PythonPrinter.fs:401<br/>emits raise expr"]

    %% Parallel handler-level optimisation
    M["TryCatch fallback expr"] --> N["ExceptionHandling.isReraise<br/>Fable2Python.Util.fs:1290"]
    N --> O["Fable2Python.Transforms.fs:1279<br/>skip redundant except wrapper"]
```

### Comparison with sibling targets

| Target | Site of `Throw(None, _)` handling | Behaviour |
|---|---|---|
| JS/TS | `src/Fable.Transforms/Fable2Babel.fs:3192` | Emits `throw null;` — silent degrade |
| Dart | `src/Fable.Transforms/Dart/Fable2Dart.fs:2014`, printer `Dart/DartPrinter.fs:664`, Replacement `Dart/Replacements.fs:1026` | **Reference implementation** — native `rethrow` keyword; Dart deliberately keeps `Throw(None)` as the IR shape |
| Rust | `src/Fable.Transforms/Rust/Fable2Rust.fs:3027` | `panic!("rethrow")` — placeholder with comment "should not happen, reraise is handled in Replacements" |
| BEAM | `src/Fable.Transforms/Beam/Fable2Beam.fs:1232` (and proper path at `:1226` driven by `CatchReasonVar`/`Beam/Fable2Beam.fs:93,815`) | Erlang error atom; reference implementation with a fallback |
| PHP | `src/Fable.Transforms/Php/Fable2Php.fs:1762` | `failwith "TODO: rethrow"` — **identical gap** to Python |
| Python | `src/Fable.Transforms/Python/Fable2Python.Transforms.fs:2724` | `failwith "TODO: rethrow"` — the gap |

Dart and BEAM are the only targets that genuinely model rethrow semantics. Python and PHP are the only targets where the IR shape would crash the compiler.

## Detailed Findings

### 1. End-to-end trace

See **Feature overview → End-to-end trace** above and the Mermaid diagram. All twelve steps are individually cited.

### 2. Test gaps on the path

#### Functions / branches on the path

| # | Function / branch | Location | Coverage |
|---|---|---|---|
| 1 | F# `reraise()` → IR replacement (JS/default) | `src/Fable.Transforms/Replacements.fs:1399-1406` | Indirect via `tests/Js/Main/TypeTests.fs:1405` ("reraise works"). `None` branch **uncovered**. |
| 2 | F# `reraise()` → IR replacement (Python) | `src/Fable.Transforms/Python/Replacements.fs:1200-1207` | `Some` arm covered by `tests/Python/TestType.fs:1322`. `None` arm **uncovered**. |
| 3 | Inline-precompile site | `src/Fable.Transforms/FSharp2Fable.Util.fs:2666` | No direct test; indirectly via any inlined helper that reraises. |
| 4 | `makeThrow` constructor | `src/Fable.Transforms/Transforms.Util.fs:1317` | Indirect — any `raise`/`failwith` test. |
| 5 | Dart-only `Throw(None, t)` construction | `src/Fable.Transforms/Dart/Replacements.fs:1026` | `tests/Dart/src/TypeTests.fs:1123-1133` reraise test is **commented out** → no Dart coverage. |
| 6 | `FableTransforms` `Throw` visitors | `src/Fable.Transforms/Transforms.Util.fs:1615,1720,2016` | Transitive on every `Throw` test. |
| 7 | `FableTransforms` side-effect detector | `src/Fable.Transforms/FableTransforms.fs:187` | Transitive. |
| 8 | `ExceptionHandling.isReraise` predicate | `src/Fable.Transforms/Python/Fable2Python.Util.fs:1290-1293` | Covered by `tests/Python/TestMisc.fs:1056` + implicit-reraise paths in `tests/Python/TestType.fs`. |
| 9 | **`Fable2Python.Transforms.fs:2724` `Throw(None)` arm — the crash** | `src/Fable.Transforms/Python/Fable2Python.Transforms.fs:2724` | **NO COVERAGE.** No Python codepath constructs `Throw(None, _)`, and no test asserts the failure. |
| 10 | Python try/with fallback gate | `src/Fable.Transforms/Python/Fable2Python.Transforms.fs:1275-1284` | Covered by `tests/Python/TestMisc.fs:1056` + `tests/Python/TestType.fs` exception suites. |
| 11 | `PythonPrinter.Print(ri: Raise)` | `src/Fable.Transforms/Python/PythonPrinter.fs:401-403` | Covered by every `raise` emission; **cannot emit bare `raise` (no `Exception option`)**. |

#### Tests that exercise reraise/rethrow per target

| Target | File:line | Purpose | Gating |
|---|---|---|---|
| Python | `tests/Python/TestType.fs:1322` | `test reraise works` — nested `try/with -> reraise()` then outer `try/with -> ex.Message` | None |
| Python | `tests/Python/TestMisc.fs:1056` | `test try-with with unmatched exception type reraises` | None |
| JS/.NET | `tests/Js/Main/TypeTests.fs:1405` | `testCase "reraise works"` | None |
| Dart | `tests/Dart/src/TypeTests.fs:1123-1133` | "reraise works" | **Entirely commented out** |
| Rust | `tests/Rust/tests/src/TypeTests.fs:1196-1206` | "reraise works" | **Entirely commented out** |
| BEAM | `tests/Beam/TypeTests.fs:681` | `test reraise works` | None |
| BEAM | `tests/Beam/TryCatchTests.fs:69-110` | `test reraise preserves exception`, `test reraise in try-catch with side effect` — regression for `Seq.fs`-style pattern | None |
| BEAM | `tests/Beam/MiscTests.fs:724` | `test try-with with unmatched exception type reraises` | None |

#### The "silent failure" question — validated against the repo-map

The repo-map's risk #4 claim — "any library using `reraise()` silently crashes at runtime" — is **inaccurate as stated** for the Python target, but it does flag a real latent landmine:

1. **`Throw(None)` is currently unreachable for Python in normal compilation.** `src/Fable.Transforms/Python/Replacements.fs:1200-1207` always produces `Throw(Some(IdentExpr ex))` when `CaughtException = Some ex` (set unconditionally for every catch at `src/Fable.Transforms/FSharp2Fable.Util.fs:1985`), and emits a compiler-level error + `Throw(Some(error com (str "")))` when `None`. The pre-compile inlining branch at `FSharp2Fable.Util.fs:2666` is also `Throw(Some(IdentExpr ex))`. So `Fable2Python.Transforms.fs:2724`'s `failwith "TODO: rethrow"` is dead code on today's pipeline.

2. **The library does use `reraise()`** — `src/fable-library-py/fable_library/Seq.fs:253, 424, 977` — and the Python test suite exercises those code paths via `tests/Python/TestSeq.fs:81,826,999,1016` (`Seq.unfold`, `Seq.cache`, `Seq.skipWhile`, `Seq.takeWhile`) and `tests/Python/TestEnumerable.fs:41` (`Seq.unfold`). None of those tests assert exception propagation through the reraise, but the **compilation** of `Seq.fs` to Python passes through `reraise()` → `Python/Replacements.fs:1200` (`Some catchVar`) → `makeThrow r t (IdentExpr catchVar)` → `Fable.Extended(Fable.Throw(Some _, t), r)` → `Fable2Python.Transforms.fs:2723` `Throw(Some e)` arm — never hitting line 2724. `tests/Python/TestType.fs:1322` confirms semantic correctness of the `Some` arm in user code.

3. **The landmine**: nothing structural prevents a future change from generating `Throw(None)` for Python. The IR allows it (`src/Fable.AST/Fable.fs:744`), other targets construct it (Dart at `Dart/Replacements.fs:1026`, handled at `Dart/Fable2Dart.fs:2014`; BEAM matches at `Beam/Fable2Beam.fs:1232`; Babel at `Fable2Babel.fs:3192`), and the `FableTransforms` visitors (`Transforms.Util.fs:1615,1720,2016`) propagate it unchanged. Any refactor that aligns Python with Dart's `Throw(None, t)` shape — or any inlining edge case where `CaughtException` is `None` and the "please report" addError is muted/transformed — would crash the compiler with `failwith "TODO: rethrow"`. The crash would be at **compile time, not runtime**, contradicting the repo-map's framing.

4. **Secondary semantic risk**: `PythonPrinter.fs:401-403` `Print(ri: Raise)` unconditionally prints `"raise "` followed by an expression — the `Raise` AST node (`Python.AST.fs:488`) has no `Exception option`. So even if line 2724 were fixed naively, there is no AST representation for Python's bare `raise` (the construct that preserves the original traceback inside `except`). A faithful fix needs both an AST extension (or sentinel) and a printer update.

**Bottom line**: the codepath is not "silently surviving 57 commits" — it is genuinely unreachable today because Python's `Replacements.fs` short-circuits before `Throw(None)` is constructed. But the `TODO: rethrow` `failwith` at `Fable2Python.Transforms.fs:2724` plus the lack of a `Throw(None)` test for Python make it a one-edit-away regression with **zero test guard**.

### 3. Blast radius

#### Static blast radius (open / namespace edges)

| Anchor | Imports (`open`) | Imported by (within `src/`) | Role |
|---|---|---|---|
| `Python/Fable2Python.Transforms.fs` (crash site) | `Fable.Py`, `Python.AST/Types/Util/Annotation/Reflection`, `Lib`, `Util` | `Python/PythonCompiler.fs` only | in-path |
| `Python/Fable2Python.Util.fs` | `Fable.Py`, `Python.AST/Types` | Annotation, Bases, Reflection, Transforms, PythonPrinter | in-path (hosts `isReraise` at `:1290`) |
| `Python/Replacements.fs` (`module Fable.Transforms.Py.Replacements`) | `Fable.Py`, `Replacements.Util` | `Replacements.Api` (binds `Reraise` to `ctx.CaughtException`) | in-path |
| `Python/Fable2Python.Annotation.fs` | Python.AST + Util + Types | Transforms | adjacent |
| `Python/Python.AST.fs` | `Fable.AST` | every Python codegen file | adjacent — touched only if a dedicated bare-`raise` AST node is added |
| `Python/PythonPrinter.fs` | `Python.AST` | `PythonCompiler.fs` | cool — already prints `Statement.raise` |
| `FSharp2Fable.fs` / `FSharp2Fable.Util.fs` | `Fable.AST`, `Transforms.Util` | All targets | upstream — only touched if `CaughtException` plumbing changes |
| `FableTransforms.fs` | `Transforms.Util`, `Fable.AST` | All targets | upstream (already treats `Extended(Throw _, _)` as side-effecting at `:187`) |
| `Transforms.Util.fs` | `Fable.AST` | Everything (108 partners — repo-map §3 Cluster 4) | upstream — `makeThrow` (`:1317`); changes here regress every target |
| `Fable.AST/Fable.fs` | — | Everything | **frozen** — major-version change per `AGENTS.md` |

`.fsproj` include order in `src/Fable.Transforms/Fable.Transforms.fsproj` places `Python/Replacements.fs` **before** `Replacements.fs`, `FSharp2Fable.fs`, and the `Python/Fable2Python.*` files — consistent with the runtime flow above.

#### Git co-change blast radius (last 12 months)

| Anchor | Top co-change partners (count) |
|---|---|
| `Python/Fable2Python.Transforms.fs` (57 commits) | `Python/Fable2Python.Util.fs` (28), `Annotation.fs` (22), `Python/Replacements.fs` (19), `fable-library-py/util.py` (12), `core/array.pyi` (11), `Transforms.Util.fs` (9), `FSharp2Fable.Util.fs` (9), `PythonPrinter.fs` (8), `Reflection.fs` (8), `Fable2Babel.fs` (8) |
| `Python/Fable2Python.Util.fs` (33 commits) | `Transforms.fs` (28), `Annotation.fs` (15), `Python/Replacements.fs` (11), `fable_library/util.py` (9), `PythonPrinter.fs` (8), `Python.AST.fs`/`Reflection.fs` (8/8) |
| `Python/Replacements.fs` (52 commits) | `Transforms.fs` (19), `Annotation.fs` (17), `Replacements.fs` (JS, 14), `Dart/Replacements.fs` (14), `fable-library-py/util.py` (12), `core/array.pyi` (12), `Util.fs` (11), `Rust/Replacements.fs` (9) |
| `FSharp2Fable.fs` (11 commits) | `FSharp2Fable.Util.fs` (6), `Rust/Fable2Rust.fs` (5), `Python/Fable2Python.Transforms.fs` (5), `Fable2Babel.fs` (5), `Transforms.Util.fs` (4), `Python/Replacements.fs` (4), `Php/Fable2Php.fs` (4), `Dart/Fable2Dart.fs` (4), `FableTransforms.fs` (3), `Fable.AST/Fable.fs` (3) |
| `FableTransforms.fs` (10 commits) | `Rust/Fable2Rust.fs` (6), `Python/Replacements.fs` (5), `Fable2Babel.fs` (5), `Transforms.Util.fs` (4), `Python/Fable2Python.Transforms.fs` (4) |
| `fable-library-py/fable_library/util.py` (23 commits) | `Python/Replacements.fs` (12), `Transforms.fs` (12), `Annotation.fs` (12), `core/array.pyi` (11), `Util.fs` (9), `types.py` (8), `src/array.rs` (7) |

#### Most on-topic prior-art commits

- **`a7b951087`** — `[Beam] Fix try/catch warnings and reraise unbound variable bug (#4392)` (Dag). The template solution: introduced `CatchReasonVar` on the BEAM Context (`Beam/Fable2Beam.fs:93`), threaded from the catch site (`:815`), and consumed at the reraise site (`:1226`). Touched: `Beam/ErlangPrinter.fs`, `Beam/Fable2Beam.Util.fs`, `Beam/Fable2Beam.fs`, `Beam/Replacements.fs`, `tests/Beam/TryCatchTests.fs`.
- **`20333159f`** — `[Python] Fix exception variable captured in deferred closures (NameError) (#4382)`. Touched `Python/Fable2Python.Transforms.fs` + `tests/Python/TestMisc.fs`. Same neighbourhood as the crash; no runtime change.
- **`1b7ce96f2`** — `[Python] Generate idiomatic except clauses for typed exception patterns (#4302)`. Touched `Python/Fable2Python.Transforms.fs`, `Util.fs` (where `ExceptionHandling.isReraise` was introduced), `PythonPrinter.fs`, `tests/Python/TestMisc.fs`. Best single precedent for "what files move when Python exception handling changes."
- **`01ad284e9`** — `[All] Added some default System exception implementations (#4230)` (ncave). Cross-target shape: Dart, FSharp2Fable.Util.fs, Python/Replacements.fs, Replacements.{Api,Util,.fs}, Rust + Dart codegen and runtime.

#### Cross-target parity zone — `Throw(None)` handling sites

| Target | Site | State |
|---|---|---|
| JS/TS | `Fable2Babel.fs:3192` | `Statement.throwStatement(nullLiteral())` — degrades silently |
| Dart | `Fable2Dart.fs:2014-2016` + `DartPrinter.fs:664` + `Dart/Replacements.fs:1026` | Reference impl — `Throw(None)` is the IR contract; native `rethrow` |
| BEAM | `Beam/Fable2Beam.fs:1232-1238`, proper path at `:1226-1228` (`CatchReasonVar` at `:93`, `:815`); `Beam/Replacements.fs:386-390` for the no-catch case | Reference impl with fallback atom — closest to what Python needs |
| Rust | `Rust/Fable2Rust.fs:3025-3029` (`panic!("rethrow")`) + `Rust/Replacements.fs:1015-1019` | "should not happen" stub; functional fallback |
| PHP | `Php/Fable2Php.fs:1760-1762` | **Identical crash**: `failwith "TODO: rethrow"` |
| Python | `Python/Fable2Python.Transforms.fs:2722-2725` | The crash |

#### Synthesized blast-radius zones

**Hot** — files that almost certainly change:
- `src/Fable.Transforms/Python/Fable2Python.Transforms.fs` (crash + fallback at `:1275-1283`)
- `src/Fable.Transforms/Python/Fable2Python.Util.fs` (`ExceptionHandling.isReraise` at `:1290`; module-level helpers live here)
- `tests/Python/TestType.fs:1322` and `tests/Python/TestMisc.fs:1056`

**Warm** — co-change ≥ 8 with the hot zone in 12 months:
- `src/Fable.Transforms/Python/Fable2Python.Annotation.fs` (22 co-changes)
- `src/Fable.Transforms/Python/Replacements.fs` (19) — also the upstream rewrite that determines whether `Throw(None)` ever appears
- `src/fable-library-py/fable_library/util.py` (12) — only if a runtime helper lands; `exceptions.py` is the more natural site
- `src/Fable.Transforms/Python/PythonPrinter.fs` (8) — only if a new statement form is added

**Cool** — adjacent, possibly touched for parity:
- `src/Fable.Transforms/Php/Fable2Php.fs` — mirror gap at `:1762`; same-PR opportunity
- `src/Fable.Transforms/FSharp2Fable.Util.fs` — only if `CaughtException` semantics broaden
- `src/Fable.Transforms/Transforms.Util.fs` — only if `makeThrow` / traversal helpers need a new shape; high cost (108 co-change partners — repo-map §3 Cluster 4)
- `src/fable-library-py/fable_library/exceptions.py` — natural runtime home if a helper is needed
- `tests/Js/Main/TypeTests.fs:1405`, `tests/Beam/TryCatchTests.fs`, `tests/Dart/src/TypeTests.fs`, `tests/Rust/tests/src/TypeTests.fs` — reuse as oracle (per `AGENTS.md` "check if other targets already have a test")

**Cold but watch**:
- `src/Fable.AST/Fable.fs:744` — `Throw of Expr option * Type` shape **must not change** (major version per `AGENTS.md`)
- `lib/fcs/*` — black box (repo-map §7)
- `src/Fable.Compiler/*`, `src/Fable.Cli/Pipeline.fs` — no expected change; CHANGELOG.md files are auto-generated (`AGENTS.md` "DO NOT update the changelog files")
- `src/Fable.Core/Fable.Core.Py.fs` — distributed on PyPI, semantics-stable (`AGENTS.md`)
- Rust extension (`src/fable-library-py/src/*.rs`, `core/*.pyi`) — high co-change with `util.py` (Cluster 3) but no semantic role here

## Technical debt

The flow exhibits five distinct debts. Listed in descending order of impact.

### TD-1 — Dead-code `failwith` at `Fable2Python.Transforms.fs:2724`

`| None -> failwith "TODO: rethrow"`. Unreachable on today's pipeline but a one-edit-away compiler crash with **zero test guard**. The repo-map (§4 Risk Zone 4) misframes this as a runtime crash; in reality it would be a compile-time `failwith`. The IR allows `Throw(None, _)` (`Fable.AST/Fable.fs:744`), Dart actively constructs it (`Dart/Replacements.fs:1026`), and the `FableTransforms` visitors propagate it unchanged. Any future refactor that aligns Python's lowering with Dart's IR shape, or any inlining edge case where `CaughtException` becomes `None`, hits the crash. **Mirror gap exists in PHP at `Fable2Php.fs:1762`.**

### TD-2 — No bare-`raise` representation in the Python AST

`src/Fable.Transforms/Python/Python.AST.fs:488` defines `Raise` with a non-optional `Exception` field; the constructor at `:971` hard-codes `Cause = None`. Consequently `PythonPrinter.fs:401-403` cannot emit Python's bare `raise` — the only construct that preserves the original `__traceback__` chain inside an `except` block. Today's codegen emits `raise <var>` instead, which works but loses traceback chaining semantics relative to F# `reraise()`. There is also no `raise X from Y` path despite `Raise.Cause` existing in the AST.

### TD-3 — No outer-try / inside-except tracker on Python `Context`

There is no Python-side mirror of BEAM's `CatchReasonVar` (`Beam/Fable2Beam.fs:93`, threaded at `:815`, consumed at `:1226`). Without such a flag the printer cannot safely decide between `raise` and `raise <expr>` even if the AST supported both — there is no way to know "we are inside an `except` block" at print time. BEAM's `a7b951087` (`#4392`) is the template solution.

### TD-4 — Misleading `isReraise` predicate name

`src/Fable.Transforms/Python/Fable2Python.Util.fs:1290-1293` matches `Throw(Some(IdentExpr _), _)`, the *value* shape of the working path. It is a try/with handler-list trimming heuristic, not a reraise mechanism — and explicitly does **not** match `Throw(None, _)`. The naming suggests broader semantics than it carries and invites the wrong fix when the gap is finally closed.

### TD-5 — Untested defensive branch in Replacements (`None` arm)

`src/Fable.Transforms/Python/Replacements.fs:1200-1207` `None` arm emits `addError "...please report"` and synthesises `Throw(Some(error com (str "")))`. Nothing exercises it (`tests/Python/TestType.fs:1322` only covers the `Some` arm). The mirror `Replacements.fs:1399-1406` (JS) has the same uncovered `None` arm. Both are defensive branches by design, but the absence of even a negative test means a regression that disables `CaughtException` would surface silently.

### Cross-target latent gaps (not Python-specific but on the parity zone)

- **Dart `reraise` test is commented out** at `tests/Dart/src/TypeTests.fs:1123-1133` despite Dart being the reference implementation.
- **Rust `reraise` test is commented out** at `tests/Rust/tests/src/TypeTests.fs:1196-1206`.
- **PHP** has the identical `failwith "TODO: rethrow"` at `Fable2Php.fs:1762` (repo-map §4 Risk Zone 2 flags the target as architecturally divergent and de facto abandoned).
- **Repo-map risk framing**: §4 Risk Zone 4 says Python's `reraise` "silently crashes at runtime" — should be amended to "compile-time `failwith` on an unreachable IR shape; latent regression risk with zero test guard." The factual claim is wrong; the risk is real but different.

## Code References

- `src/Fable.AST/Fable.fs:744` — `Throw of expr: Expr option * typ: Type` (IR node — frozen)
- `src/Fable.Transforms/Transforms.Util.fs:1317` — `makeThrow r t err = Extended(Throw(Some err, t), r)`
- `src/Fable.Transforms/Transforms.Util.fs:1615`, `:1720`, `:2016` — `Throw` traversal points in visitors
- `src/Fable.Transforms/FableTransforms.fs:187` — `Extended((Throw _ | Debugger), _) -> true` (side-effect detector)
- `src/Fable.Transforms/FSharp2Fable.fs:1128` — `FSharpExprPatterns.TryWith(...)` lowering
- `src/Fable.Transforms/FSharp2Fable.Util.fs:533`, `:551`, `:1985` — `Context.CaughtException` definition, init, and `try/with` rebind
- `src/Fable.Transforms/FSharp2Fable.Util.fs:2666` — inline-precompile `Reraise` shortcut
- `src/Fable.Transforms/Replacements.fs:1399-1406` — JS/default `Reraise` rewrite
- `src/Fable.Transforms/Python/Replacements.fs:1200-1207` — Python `Reraise` rewrite (the only path that produces `Throw(Some _)` for Python)
- `src/Fable.Transforms/Python/Fable2Python.Util.fs:1290-1293` — `ExceptionHandling.isReraise`
- `src/Fable.Transforms/Python/Fable2Python.Transforms.fs:1275-1284` — try/with fallback gate
- `src/Fable.Transforms/Python/Fable2Python.Transforms.fs:2720-2725` — `Throw(expr, _)` codegen; the `failwith` at `:2724`
- `src/Fable.Transforms/Python/Python.AST.fs:488`, `:971` — `Raise` AST node + `Statement.raise` constructor
- `src/Fable.Transforms/Python/PythonPrinter.fs:401-403` — `Print(ri: Raise)`
- `src/Fable.Transforms/Dart/Fable2Dart.fs:2014`, `DartPrinter.fs:664`, `Dart/Replacements.fs:1026` — Dart reference implementation
- `src/Fable.Transforms/Beam/Fable2Beam.fs:93`, `:815`, `:1226-1228`, `:1232-1238`; `Beam/Replacements.fs:386-390` — BEAM reference implementation + fallback
- `src/Fable.Transforms/Rust/Fable2Rust.fs:3025-3029`, `Rust/Replacements.fs:1015-1019` — Rust fallback
- `src/Fable.Transforms/Fable2Babel.fs:3192` — JS `throw null;` fallback
- `src/Fable.Transforms/Php/Fable2Php.fs:1760-1762` — PHP mirror gap
- `src/fable-library-py/fable_library/Seq.fs:253`, `:424`, `:977` — F# library code that uses `reraise()`; compiled via Python's `Replacements.fs:1200` `Some` arm
- `tests/Python/TestType.fs:1322` — `test reraise works`
- `tests/Python/TestMisc.fs:1056` — `test try-with with unmatched exception type reraises`
- `tests/Js/Main/TypeTests.fs:1405` — JS `reraise works`
- `tests/Beam/TypeTests.fs:681`, `tests/Beam/TryCatchTests.fs:69-110`, `tests/Beam/MiscTests.fs:724` — BEAM reraise suite
- `tests/Dart/src/TypeTests.fs:1123-1133` — Dart reraise test (commented out)
- `tests/Rust/tests/src/TypeTests.fs:1196-1206` — Rust reraise test (commented out)
- `context/map/repo-map.md` §4 Risk Zone 4 — repo-map's `TODO: rethrow` framing (factually inaccurate; see TD-1 above)

## Architecture Insights

- **The IR contract for rethrow is `Throw(Some|None, _)` — there is no dedicated `Reraise` IR node.** This was a deliberate AST design choice (`Fable.AST/Fable.fs:744`) that pushes target-specific decisions into each `Fable2Target` codegen. Dart honours this contract; Python's Replacements bypass it. Both styles work but they pull in opposite directions: Dart's approach makes target divergence visible at the IR; Python's makes it invisible (until the codegen crash).
- **`ctx.CaughtException` is the only signal a target codegen has about "are we inside an `except` block".** It's set unconditionally on `try/with` entry but is **not threaded through to `Fable2Python.Transforms.fs`** the way BEAM threads `CatchReasonVar` through to `Fable2Beam.fs`. This asymmetry explains why Python's bare-`raise` path doesn't exist and how a fix would have to mirror BEAM's `a7b951087` (`#4392`).
- **Replacements is upstream of codegen in the build order** (`Fable.Transforms.fsproj` lists `Python/Replacements.fs` before `Python/Fable2Python.*`). This is what allows the current Python design to "fix" the rethrow gap purely by rewrite, sidestepping codegen entirely.
- **Cross-target parity is enforced socially, not structurally.** Five targets handle `Throw(None, _)`; two crash. The repo-map's Cluster 2 (cross-target Replacements wave) shows reviewers do look for parity, but nothing in the build fails if it's missed.
- **The single hub-file regression risk is real but does not apply here.** Repo-map §3 Cluster 4 (`Transforms.Util.fs`, `FSharp2Fable.Util.fs`) co-changes with everything, but a Python-only fix to the rethrow flow stays inside `Python/*` + tests in the common case.

## Historical Context (from prior changes)

- `context/changes/` and `context/archive/` were initialised today (`/10x-init`) and contain no prior research artifacts. The richest historical context for this flow lives in the git log (see prior-art commits above: `a7b951087`, `20333159f`, `1b7ce96f2`, `01ad284e9`) and in `context/map/repo-map.md`, which is the only foundation doc present.

## Related Research

- `context/map/repo-map.md` — onboarding map, §3 Clusters 1-4 (Python compiler clique, cross-target Replacements wave, compiler↔runtime, shared infra), §4 Risk Zone 4 (the `TODO: rethrow` callout). This research validates Cluster 1 (Python clique) co-change numbers against the rethrow flow specifically and corrects §4 Risk Zone 4's "silently crashes at runtime" framing.

## Open Questions

1. **Is the unreachable `failwith` worth replacing with a defensive `addError` + degraded emission today**, even before a real rethrow fix? It would convert a hypothetical future compile-time crash into a clearly attributed compiler error — at the cost of one more place to keep in sync with Dart/BEAM. (Resolvable as a small standalone change.)
2. **Should `Python.AST.fs:488` `Raise` carry `Exception : Expression option`** so the printer can emit Python's bare `raise`? This is a Python-AST-only change (no Fable IR impact) but it's a public-shape change inside the Python codegen module — likely needs a co-edit of `Python.AST.fs`, `PythonPrinter.fs:401`, and the constructor at `:971`. (Architectural; not local.)
3. **Should Python adopt the BEAM `CatchReasonVar`-style context thread** so the codegen can distinguish "inside an `except`" from "outside" and emit bare `raise` correctly? Likely yes if (2) is taken — but it pulls in a Context change and ties this work to the wider exception-handling refactor that `a7b951087` started for BEAM.
4. **Should `Python/Replacements.fs:1200` change to produce `Throw(None, _)` à la Dart**, eliminating its custom `IdentExpr` plumbing and putting the codegen at line 2724 on the critical path again? This would unify the IR contract across targets but transfers complexity into the codegen.
5. **PHP shares the same crash at `Fable2Php.fs:1762`.** Per repo-map §4 Risk Zone 2, PHP is structurally divergent and de facto abandoned. Is a "fix both at once" PR worth proposing, or should PHP be intentionally left untouched until the deprecate-or-rewrite decision is made?
6. **Should `tests/Python/TestType.fs:1322` be extended with traceback-preservation assertions** (e.g. inspecting `sys.exc_info()`)? Today it asserts on `ex.Message` only, which the `raise <var>` form preserves correctly — so the test would not catch the secondary semantic concern in TD-2.
