# Artifact 3: Contributor Map & Contact Guide

_Session: June 2026. Picks up from artifact-2-structure.md. Analysis period: 2025-06-16 – 2026-06-16 (12 months); PHP expanded to 2021-06-16 – 2026-06-16 (60 months)._

---

## Top 5 Contributors — Last 12 Months

> Lines counted across all non-merge commits. Maxime Mangel's two git name variants (`Maxime Mangel` / `Mangel Maxime`, same email `me@mangelmaxime.fr`) are merged.

| Rank | Contributor | Lines + | Lines − | Key areas |
|------|-------------|--------:|--------:|-----------|
| 1 | **Dag Brattli** `dag@brattli.net` | +88,299 | −21,669 | **Python** — full annotation overhaul (PEP 695 type params, generic methods, ABC base classes), DU type redesign, Python 3.10+ match statements, async/task support, exception/closure fixes. **BEAM** — sole author: target alpha through production hardening (FFI/Emit, closures, control flow, actor `receive`, string ops, quotations). Cross-target: code-scanning warnings, LetRec inline fix. |
| 2 | **ncave** `777696+ncave@users.noreply.github.com` | +39,964 | −23,016 | **JS/TS** — Nullable Reference Types, `ObjectExpr` fixes, erasable syntax, typed arrays, TS import extensions. **Rust** — nullable types, `HashSet`, inline bindings, `Random`, generic args. **Dart** — `ResizeArray` equality, arithmetic tests. **Cross-target BCL parity** — `Array`, `List`, `Seq`, `Random`, `HashSet` completeness. FCS fork updates. |
| 3 | **Maxime Mangel** `me@mangelmaxime.fr` | +4,292 | −1,204 | **JS/TS quality** — `String.Concat`, `jsOptions` setter guard, `Exception.ToString`, zero-init structs, JSX string templates. **FSharp2Fable** — `[<InlineIfLambda>]`, `AttachMembers` inline expansion, `[<DefaultValue>]` zero-init for static fields. **Python** — `Unchecked.defaultof` semantics for structs/chars, `invalidArg` message format. |
| 4 | **Onur Gumus** `onur@outlook.com.tr` | +1,337 | −112 | **Cross-target features** — F# quotation support (`<@ … @>`) for JS/TS (#4474); `Guid.CreateVersion7` across targets (#4472). |
| 5 | **Davis** `davis.davalos.delosh@gmail.com` | +171 | −15 | **FSharp2Fable** — deep fix for generic parameter resolution in inline functions with static member constraints (#4160); affects all targets equally. |

**Notable concentration risk:** Dag Brattli's line count (88k+) is more than double ncave's (40k+) and an order of magnitude above everyone else. Python and BEAM each have a single point of expertise with no second contributor who could step in.

---

## Contributor Profiles

### Dag Brattli — `dag@brattli.net`
- **Commits (12 mo):** 180
- **Primary domains:** Python compiler, BEAM target
- **Python specifics:** Redesigned DU type (#4331), added ABC base classes (#4322), PEP 695 type parameter extraction (#4311), Python 3.10+ match statements (#4316), async `def` for `task {}` (#4299), exception closures (#4382), class-level annotations (#4199, #4291), snake-case naming (#4280), `[<ClassAttributes>]` (#4199)
- **BEAM specifics:** Shipped the alpha (#4340), then: atom-tagged DU tuples (#4354), Erlang `receive` (#4353, #4395), FFI/Emit fixes (#4416, #4426), try/catch and reraise (#4392), quotation support (#4398), standalone compiler support (#4644)
- **Cross-target:** Code-scanning warning batches (#4357, #4371), partial active pattern struct return (#4658), LetRec duplicate fix during inline expansion (#4592)

### ncave — `777696+ncave@users.noreply.github.com`
> Display name changed to "Слава Україні! Героям слава!" at some point; same identity throughout.
- **Commits (12 mo):** 60
- **Primary domains:** JS/TS, Rust, cross-target BCL parity, FCS fork maintenance
- **JS/TS specifics:** Nullable Reference Types (#4159, #4181), `ObjectExpr` abstract base (#4244, #4245), erasable syntax (#4235), typed arrays (#4227), TS import extension (#4235)
- **Rust specifics:** Nullable types (#4181), `HashSet` (#4523, #4526), inline bindings (#4449), `Random` (#4478), generic args (#4211, #4441)
- **Infrastructure:** FCS fork update (#4237, #4276), `.NET 10` target upgrade (#4275), `System.Exception` hierarchy (#4230)
- **PHP (60-mo):** 10 commits — infrastructure-level changes (formatting, FCS, linting) that touched PHP; not PHP-targeted feature work

### Maxime Mangel — `me@mangelmaxime.fr` (GitHub: @MangelMaxime)
- **Commits (12 mo):** ~70 (36 as "Maxime Mangel" + 34 as "Mangel Maxime")
- **Primary domains:** JS/TS correctness, FSharp2Fable shared layer, Python semantics
- **JS/TS specifics:** `String.Concat` spread fix (#4621), `jsOptions` setter guard (#4624), `Exception.ToString` (#4635), zero-init structs `Array.zeroCreate` (#4423), JSX string templates (#4383), `AttachMembers` inline at call sites (#4622)
- **FSharp2Fable:** `[<InlineIfLambda>]` (#4401), `[<DefaultValue>]` zero-init (#4418), record/value type constructor static backing fields (#4405)
- **Python:** `Unchecked.defaultof<_>` for declared entities, char null character, struct types; `invalidArg` format (#4662)

### Alfonso Garcia-Caro — `alfonso.garcia-caro@outlook.com`
- **Commits (12 mo):** 0
- **Commits (60 mo, PHP):** 29 — the largest single PHP contributor; created the PHP target and the `PhpCompiler` OOP class architecture
- **Historical role:** Original Fable creator. Designed the Fable IR (`Fable.AST/Fable.fs`), the FSharp2Fable pipeline, and the initial code generators for JS, Dart, and PHP.
- **Relevance now:** Decisions about deprecating PHP or redesigning its architecture need his input or at least acknowledgement; he is the sole author of the structural choices being evaluated.

### Jens Claes — `jens@datacamp.com`
- **Commits (12 mo):** 0
- **Commits (60 mo, PHP):** 6 — only PHP-specific feature contributor besides Alfonso: serialization type emit, unit param handling, `failwith` conversion, naming fixes
- **Relevance now:** Last active ~2–3 years ago. May have PHP production users at datacamp.com; worth a ping if deprecation notice is issued.

---

## Contact Guide: 5 Areas from artifact-2-structure.md

### Area 1 — PHP Target: Deprecate or Rewrite

| Contact | Priority | Reason |
|---------|----------|--------|
| **Alfonso Garcia-Caro** | Primary | Created the OOP `PhpCompiler` architecture and all PHP codegen. Only person who can legitimately call for deprecation or sign off on a rewrite scope. |
| **ncave** | Secondary | Active maintainer most likely to have an operational position on PHP's future. Touched PHP in 10 infrastructure commits over 60 months. |
| **Jens Claes** | Notify | May represent downstream PHP users; should receive a deprecation notice if that path is chosen. |

### Area 2 — `TODO: rethrow` Cross-Target Gap (Python:2724, PHP:1762)

| Contact | Priority | Reason |
|---------|----------|--------|
| **Dag Brattli** | Primary | Already solved the equivalent problem for BEAM (#4392, 3 months ago). Sole Python maintainer. Python fix can be modelled on his BEAM work. |
| **ncave** | Secondary | Added `System.Exception` hierarchy (#4230); understands cross-target exception representation. |

### Area 3 — BEAM `WarnOnlyOnce` Pattern: Design Intent

| Contact | Priority | Reason |
|---------|----------|--------|
| **Dag Brattli** | Only | Sole BEAM author. The `WarnOnlyOnce` + runtime-error-atom degradation pattern is entirely his design. No second contributor exists. |

### Area 4 — `FSharp2Fable` CRASH Guards → Structured Diagnostics

| Contact | Priority | Reason |
|---------|----------|--------|
| **ncave** | Primary | 88 commits to FSharp2Fable over 60 months; most active contributor in the shared layer today. Understands FCS fork constraints. |
| **Dag Brattli** | Secondary | 31 FSharp2Fable commits; deep structural changes (LetRec, InlineIfLambda). Can assess which guards are invariants vs. genuine gaps. |
| **Maxime Mangel** | Secondary | Precision fixes in the shared layer (AttachMembers, static fields). Should review any structured-diagnostics API change. |
| **Alfonso Garcia-Caro** | Consult | Original architect; design intent for the crash guards lives with him, but he is not active. |

### Area 5 — Python `transformClassAttribute | _ -> []` (line 3477)

| Contact | Priority | Reason |
|---------|----------|--------|
| **Dag Brattli** | Only | Implemented every class-generation feature in Python backend (`[<ClassAttributes>]` #4199, `DecorateTemplate` #4291, descriptor/meta-class refactor #4187, DU redesign #4331). He will know in seconds whether line 3477 is a stub or a regression. |

---

## Summary Contact Matrix

| Area | Primary | Secondary |
|------|---------|-----------|
| 1. PHP deprecation | Alfonso Garcia-Caro | ncave |
| 2. `TODO: rethrow` Python fix | Dag Brattli | ncave |
| 3. BEAM `WarnOnlyOnce` intent | Dag Brattli | — |
| 4. FSharp2Fable crash → diagnostics | ncave | Dag Brattli, Maxime Mangel |
| 5. Python silent class attribute | Dag Brattli | — |

**Three of five areas route to Dag Brattli as primary contact.** He is the single architect for both Python and BEAM, has already solved the analogous reraise problem in BEAM (#4392), and is the only source of design knowledge for several identified gaps. Any coordinated contributor outreach should start with him.

---

_Analysis period: 12 months (2025-06-16 – 2026-06-16); PHP expanded to 60 months (2021-06-16 – 2026-06-16). Bot/automation/coding-assistant commits filtered. Maxime Mangel name variants merged by email._
