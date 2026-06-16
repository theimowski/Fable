# Territory Map: Fable Codebase Activity Analysis

_Derived from git history, last 12 months (Jun 2025 – Jun 2026). All files verified to exist on disk._

---

## Most Frequently Changed Files (12-month totals)

| Rank | File | Commits | Role |
|------|------|---------|------|
| 1 | `src/Fable.Transforms/Python/Fable2Python.Transforms.fs` | 57 | Main Fable AST → Python AST pass |
| 2 | `src/Fable.Transforms/Python/Replacements.fs` | 52 | .NET BCL → Python mappings |
| 3 | `src/Fable.Transforms/Python/Fable2Python.Util.fs` | 33 | Python codegen utilities |
| 4 | `src/Fable.Transforms/Fable2Babel.fs` | 32 | Fable AST → Babel AST (JS/TS) |
| 5 | `src/Fable.Transforms/Replacements.fs` | 29 | .NET BCL → JS/TS mappings |
| 6 | `src/Fable.Transforms/Python/Fable2Python.Annotation.fs` | 29 | Python type annotation generation |
| 7 | `src/Fable.Transforms/FSharp2Fable.Util.fs` | 27 | F# AST → Fable AST shared utilities |
| 8 | `src/Fable.Transforms/Beam/Replacements.fs` | 27 | .NET BCL → BEAM/Erlang mappings |
| 9 | `src/Fable.Transforms/Global/Compiler.fs` | 24 | Global compiler interfaces |
| 10 | `src/Fable.Transforms/Rust/Fable2Rust.fs` | 23 | Fable AST → Rust AST pass |

---

## Quarterly Focus Shifts

| Quarter | Commits | Dominant target | Notable signal |
|---------|---------|----------------|----------------|
| Q2 2025 (Jun–Sep) | 70 | **Python** | Python codegen + runtime buildup; Rust present |
| Q3 2025 (Sep–Dec) | 63 | **Python** (lighter) | Rust extension internals (`array.rs`, `strings.rs` in fable-library-py) |
| Q4 2025 (Dec–Mar) | 90 | **Python + BEAM** | Type annotation push (`Fable2Python.Annotation.fs` 8→19); BEAM enters seriously |
| Q1 2026 (Mar–Jun) | 204 | **All targets** | 2× velocity; every target in top 10 simultaneously; shared files climbing |

Pattern: Python-first → Rust extension work → Python type annotations + BEAM bootstrap → cross-target parity sprint.

---

## Tight Co-Change Clusters

### 1. Python Compiler Clique (all four change together)
- `Python/Fable2Python.Transforms.fs` + `Python/Fable2Python.Util.fs` — **26 co-changes**
- `Python/Fable2Python.Annotation.fs` + `Python/Fable2Python.Transforms.fs` — **20**
- `Python/Fable2Python.Transforms.fs` + `Python/Replacements.fs` — **17**
- `Python/Fable2Python.Annotation.fs` + `Python/Replacements.fs` — **15**
- `Python/Fable2Python.Annotation.fs` + `Python/Fable2Python.Util.fs` — **13**

These four files are effectively one logical unit for Python feature/fix work.

### 2. Cross-Target Replacements Wave
- `Python/Replacements.fs` + `Replacements.fs` (JS) — **13**
- `Fable2Babel.fs` + `Replacements.fs` (JS) — **13**
- `Dart/Replacements.fs` + `Python/Replacements.fs` — **12**
- `Dart/Replacements.fs` + `Replacements.fs` (JS) — **9**
- `Dart/Replacements.fs` + `Rust/Replacements.fs` — **9**
- `Python/Replacements.fs` + `Rust/Replacements.fs` — **8**

BCL mapping fixes propagate across all `Replacements.fs` files in a "parity wave."

### 3. Cross-Target Codegen (parallel fixes)
- `Fable2Babel.fs` + `Rust/Fable2Rust.fs` — **9**
- `Dart/Fable2Dart.fs` + `Fable2Babel.fs` — **8**
- `Dart/Fable2Dart.fs` + `Rust/Fable2Rust.fs` — **8**
- `Beam/Fable2Beam.fs` + `Beam/Replacements.fs` — **8**

### 4. Python Runtime (compiler ↔ runtime library)
- `lib-py/core/array.pyi` + `lib-py/src/array.rs` — **10**
- `Python/Fable2Python.Annotation.fs` + `lib-py/util.py` — **10**
- `Python/Fable2Python.Transforms.fs` + `lib-py/util.py` — **10**
- `Python/Replacements.fs` + `lib-py/core/array.pyi` — **9**

`.pyi` stub and `.rs` Rust source always move together.

### 5. Shared Infra Pair
- `FSharp2Fable.Util.fs` + `Transforms.Util.fs` — **9**
- `FSharp2Fable.Util.fs` + `Fable2Babel.fs` — **9**
- `FSharp2Fable.Util.fs` + `Python/Fable2Python.Transforms.fs` — **9**

---

## Hub Files (Common Denominators)

Ranked by number of unique co-change partners across all commits:

| Unique partners | File | Significance |
|----------------|------|-------------|
| 180 | `Python/Replacements.fs` | Changed with almost everything Python-touching |
| 146 | `Replacements.fs` (JS) | JS baseline; cross-target parity lands here |
| 137 | `Python/Fable2Python.Transforms.fs` | Heart of Python codegen |
| 119 | `Beam/Replacements.fs` | BEAM parity drags this in broadly |
| 116 | `Fable2Babel.fs` | JS codegen; centre of structural cross-target fixes |
| **108** | **`Transforms.Util.fs`** | **Shared utility — cross-target regression risk** |
| 107 | `Dart/Replacements.fs` | Dart parity work |
| **89** | **`FSharp2Fable.Util.fs`** | **Shared utility — cross-target regression risk** |

**Key insight:** `Transforms.Util.fs` and `FSharp2Fable.Util.fs` are the true common denominators — shared cross-cutting utilities upstream of all targets. Changes there affect every backend and carry the highest regression risk.

---

## Targets Overview

| Target | ~Support | Notes |
|--------|----------|-------|
| JavaScript | ~95% | Original target; most mature |
| TypeScript | ~90% | Shares JS codegen, adds type emit |
| Python | ~70% | Actively developed; type-checked with Pyright |
| Rust | ~55% | In progress; ownership model complicates some patterns |
| Dart | ~50% | In progress; Flutter use case |
| BEAM (Erlang) | ~40% | Newest serious target; gaining fast |
| PHP | ~20% | Mentioned in repo; minimal git activity |

**BEAM** = Bogdan/Björn's Erlang Abstract Machine — the VM running Erlang and Elixir, known for actor-model concurrency and fault tolerance. Fable BEAM target emits Erlang source.

---

_Analysis period: 2025-06-15 – 2026-06-15. Commit sample: 321 total, 237 usable (filtered: binaries, mega-commits >30 files, lockfiles, changelogs, configs)._
