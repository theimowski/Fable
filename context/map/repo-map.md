# Repo Map: Fable

_Onboarding document. Synthesizes three artifacts from the June 2026 session. Analysis window: 12 months (2025-06-16 – 2026-06-16)._

---

## 1. TL;DR

Fable is an F# → multi-language compiler: JavaScript/TypeScript (mature), Python (actively developed), Rust and Dart (in progress), BEAM/Erlang (bootstrapping fast), PHP (de facto abandoned). Code enters through **F# Compiler Services**, passes through a shared intermediate layer (Fable IR), then fans out into a separate code generator for each target.

```mermaid
graph TD
    FS[F# Source] --> FCS[lib/fcs — FCS Fork]
    FCS --> F2F[FSharp2Fable\nFSharp2Fable.Util.fs]
    F2F --> IR[Fable IR\nFable.AST/Fable.fs]
    IR --> FT[FableTransforms\nTransforms.Util.fs]
    FT --> PY[Fable2Python\n+ Python/Replacements]
    FT --> JS[Fable2Babel\n+ Replacements JS]
    FT --> RS[Fable2Rust\n+ Rust/Replacements]
    FT --> DA[Fable2Dart\n+ Dart/Replacements]
    FT --> BE[Fable2Beam\n+ Beam/Replacements]
    FT --> PHP[Fable2Php\n— architecturally isolated]
    PY --> LIB[fable-library-py\n.py + .pyi + .rs extension]
```

Work over the past year is concentrated on **Python** (most active target; Q1 2026 — velocity doubled, 2× commits) and **BEAM** (from zero to serious in two quarters). Three things hurt: PHP is architecturally divergent from the rest and practically abandoned; two shared utilities (`Transforms.Util.fs`, `FSharp2Fable.Util.fs`) co-change with almost everything and a bug there hits every target simultaneously; Python and BEAM each have a single author — Dag Brattli.

---

## 2. Territory

### Core vs. periphery

| Layer | Files | Activity (12 mo) | Depth |
|---|---|---|---|
| **Python codegen** | `Python/Fable2Python.Transforms.fs`, `.Util.fs`, `.Annotation.fs`, `Python/Replacements.fs` | 57 + 52 + 33 + 29 commits | deep — four files form one logical cluster |
| **JS/TS codegen** | `Fable2Babel.fs`, `Replacements.fs` | 32 + 29 | deep — mature, changes in lockstep with Babel |
| **BEAM codegen** | `Beam/Fable2Beam.fs`, `Beam/Replacements.fs` | growing; in top-10 since Q4 2025 | shallow — still a young layer |
| **Shared pipeline** | `FSharp2Fable.Util.fs`, `Transforms.Util.fs` | 27 + high co-change count | critical — upstream of all targets |
| **Rust** | `Fable2Rust.fs` | 23 | medium — in progress |
| **Dart** | `Fable2Dart.fs`, `Dart/Replacements.fs` | low-medium | shallow — in progress |
| **PHP** | `Php/Fable2Php.fs` | zero in top-10; 0 target activity | structurally shallow, dead in practice |
| **Fable IR** | `src/Fable.AST/Fable.fs` | intentionally stable — no changes = good sign | foundational; changes here = new major version |
| **Python runtime** | `src/fable-library-py/` (`.py` + `.pyi` + `fable-library-core/*.rs`) | moves with Python compiler | special: some `.fs` files are transpiled (see §3) |

### Activity over time

```
Q2 2025  ████████░░  Python dominant, Rust present
Q3 2025  ████░░░░░░  Python lighter; Rust extension work (array.rs, strings.rs)
Q4 2025  ████████░░  Python type annotations + BEAM enters seriously
Q1 2026  ████████████████████  2× velocity; all targets simultaneously
```

Pattern: Python-first → Rust extension → Python type annotations + BEAM bootstrap → cross-target parity sprint.

---

## 3. Real couplings

> Source note: all couplings below come from **git co-change history** (artifact 1) unless stated otherwise. For Rust, Dart, BEAM — **no import graph exists** (the FCS fork blocks TAST analysis for `Fable.Transforms`; details in §7). Co-change is the only available signal for those targets — "no data" ≠ "no coupling."

### Cluster 1 — Python Compiler Clique

Four files change together as one logical module:

```
Fable2Python.Transforms.fs ←→ Fable2Python.Util.fs        (26 co-changes)
Fable2Python.Annotation.fs ←→ Fable2Python.Transforms.fs  (20)
Fable2Python.Transforms.fs ←→ Python/Replacements.fs      (17)
Fable2Python.Annotation.fs ←→ Python/Replacements.fs      (15)
```

Every new Python feature touches at least 2–3 of these files. A PR that only modifies `Transforms.fs` is a warning sign.

### Cluster 2 — Cross-Target Replacements Wave

Every BCL fix (e.g. `Array.contains`, `String.split`) triggers a "parity wave":

```
Python/Replacements.fs ←→ Replacements.fs (JS)   (13)
Dart/Replacements.fs   ←→ Python/Replacements.fs  (12)
Dart/Replacements.fs   ←→ Replacements.fs (JS)    (9)
Python/Replacements.fs ←→ Rust/Replacements.fs    (8)
```

A fix in one `Replacements.fs` → reviewers should check the others.

### Cluster 3 — Compiler ↔ Runtime Library (Python)

```
Fable2Python.Transforms.fs ←→ fable-library-py/util.py       (10)
Fable2Python.Annotation.fs ←→ fable-library-py/util.py       (10)
Python/Replacements.fs     ←→ fable-library-py/core/array.pyi (9)
fable-library-py/core/array.pyi ←→ fable-library-py/src/array.rs (10)
```

The `.pyi` stub and `.rs` Rust source **always move together** — a signature change in Rust requires updating `.pyi`.

**Note:** some files in `src/fable-library-ts/` are **transpiled** to `temp/fable-library-<target>/` during the build. A change in `Seq.fs` or `List.fs` propagates to multiple targets **via regeneration** — a cheaper kind of coupling than manually editing each target, and it should be weighted differently when estimating change cost.

### Cluster 4 — Shared Infra

```
FSharp2Fable.Util.fs ←→ Transforms.Util.fs               (9)
FSharp2Fable.Util.fs ←→ Fable2Babel.fs                   (9)
FSharp2Fable.Util.fs ←→ Python/Fable2Python.Transforms.fs (9)
```

`Transforms.Util.fs` has **108 unique co-change partners** (it moves with almost everything). `FSharp2Fable.Util.fs` has **89**. These are the only two files where a regression hits all targets at once.

### Layers and cycles

The architecture is largely acyclic: FCS → FSharp2Fable → IR → FableTransforms → Fable2Target. The one reversal is **compiler ↔ fable-library-py** — cluster 3 above. Import graph data is not available for `Fable.Transforms` (see §7); the structures noted here are git observations, not static verification.

---

## 4. Risk zones

| # | Area | Why risky |
|---|---|---|
| **1** | `Transforms.Util.fs` + `FSharp2Fable.Util.fs` | 108/89 co-change partners; upstream of all targets; 9 [CRASH] guards in the shared pass — a bug here means a regression everywhere simultaneously |
| **2** | PHP target (`Fable2Php.fs`) | Architecturally isolated: 12 mutable OOP class fields vs. immutable `ctx` in every other target; 20 explicit gaps/crashes (FABLE_002); zero feature commits in the last 12 months — decision pending: deprecate or rewrite |
| **3** | Python + BEAM — single point of expertise | Dag Brattli is the sole author of both targets (180 commits, 88k+ lines); no other contributor can step in; bus factor = 1 for the two fastest-moving layers |
| **4** | `TODO: rethrow` (Python:2724, PHP:1762) | `reraise()` is unimplemented in two targets; any library using `reraise()` silently crashes at runtime — this survived 57 commits to Python over the past year |
| **5** | Python.AST.fs — unsupported operators | Gap is in the AST construction layer (lines 1253, 1304), not in codegen — cannot be worked around via `Replacements.fs`; crash happens before code generation; file is outside the top-10 activity list = invisible blind spot |
| **6** | BEAM silent degradation + no import graph | BEAM deliberately avoids `failwith` — uses `WarnOnlyOnce` + runtime error atoms instead; FABLE_002 reports 0 gaps, but that does not mean there are none; no dependency graph for BEAM = status is `unknown`, not `clean` |

---

## 5. Who to ask

| Area | Contact | Why |
|---|---|---|
| **Python (anything)** | **Dag Brattli** `dag@brattli.net` | Sole author; every Python feature/fix in the last 12 months |
| **BEAM (anything)** | **Dag Brattli** | Sole author from scratch; the `WarnOnlyOnce` design is entirely his |
| **TODO: rethrow — fix** | **Dag Brattli** (primary) + **ncave** (secondary) | Dag already solved the equivalent problem in BEAM (#4392); ncave understands cross-target exception hierarchy (#4230) |
| **JS/TS codegen** | **ncave** `777696+ncave@users.noreply.github.com` | 60 JS/TS commits; Nullable Reference Types, ObjectExpr, typed arrays |
| **Rust codegen** | **ncave** | HashSet, nullable types, generic args; actively maintains |
| **FSharp2Fable / shared pipeline** | **ncave** (primary) → **Maxime Mangel** (review) | ncave: 88 commits to FSharp2Fable over 5 years; Maxime: precision fixes in the shared layer (AttachMembers, static fields) |
| **JS/TS quality + small FSharp2Fable fixes** | **Maxime Mangel** `me@mangelmaxime.fr` | String.Concat, jsOptions, Exception.ToString, InlineIfLambda, DefaultValue |
| **PHP — deprecate or rewrite** | **Alfonso Garcia-Caro** (consult) + **ncave** (operational) | Alfonso created the PhpCompiler OOP architecture — the only person who can formally mark it deprecated; ncave as active maintainer has the operational say |

---

## 6. Day one — what to read

Order matters: foundations first, then active work.

1. **`src/Fable.AST/Fable.fs`** — the Fable IR definition; discriminated unions `Expr`, `Type`, `MemberDecl`. Do not touch, but must understand. Nothing else makes sense without this.

2. **`src/Fable.Transforms/FSharp2Fable.fs`** + **`FSharp2Fable.Util.fs`** — entry point to the pipeline; where F# AST becomes Fable IR. `Util.fs` co-changes with everything (89 partners) — worth knowing which helpers live here.

3. **`src/Fable.Transforms/FableTransforms.fs`** — optimizations on the IR: tail-call detection, trampolines, uncurrying. Read after IR, before the targets.

4. **`src/Fable.Transforms/Python/Fable2Python.Transforms.fs`** — most active file in the repo (57 commits/year). A good worked example of how a Fable2Target pass works. Read alongside `Fable2Python.Util.fs` — they are effectively one module.

5. **`src/Fable.Transforms/Replacements.fs`** (JS) + **`Python/Replacements.fs`** — how .NET BCL calls are mapped to the target language. Parity fixes land here; these two co-change 13 times a year.

6. **`src/Fable.Transforms/Transforms.Util.fs`** — 108 co-change partners; before modifying anything shared, check whether a helper already exists here.

7. **`src/Fable.Transforms/Beam/Fable2Beam.fs`** — if you're interested in BEAM: a worked example of graceful degradation (`WarnOnlyOnce`) instead of crashes; contrast with the Python and JS approach.

8. **`src/quicktest/QuickTest.fs`** (or target-specific variant) — not a file to read, but the **iteration entry point**. Edit here, run `./build.sh quicktest <target>` — seconds instead of minutes for a full test suite.

---

## 7. Limitations

**Time window:** 2025-06-16 – 2026-06-16. 321 commits, 237 usable (filtered: binaries, mega-commits >30 files, lockfiles, changelogs). The map does not distinguish stable from abandoned; code that has not changed may be mature or dead.

**Coupling method:** git co-change history only. For Rust, Dart, BEAM — **no import graph exists** (`Fable.Transforms.fsproj` references the FCS fork via DLL references; the standard `fsharp-analyzers` tool cannot build a TAST for those files). Co-change is the only available signal — treat as `observed`, not `verified`.

**Fable-library transpilation:** `src/fable-library-ts/*.fs` → `temp/fable-library-<target>/` couplings happen via regeneration. They do not show up in git co-change during normal commits; they only appear when someone rebuilds the library (`--force-fable-library`). The map does not count these separately.

**lib/fcs:** the F# Compiler Services fork in `lib/fcs/` is a black box. The map does not cover this layer at all — changes there are only visible through FCS fork update commits (ncave).

**What the map does NOT tell you:** anything about tests (`tests/<target>/`) — those files change mechanically alongside the compiler and are excluded from hub-file counts; about `temp/` build output; about performance trends; about downstream users of individual targets.

---

_Sources: artifact-1-territory.md (git history), artifact-2-structure.md (static analysis), artifact-3-contributors.md (contributor profiles). Map date: 2026-06-16._
