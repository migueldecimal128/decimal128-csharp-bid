# decimal128-csharp — Native C# Port Plan

*Draft 2026-07-02. A native, three-layer C# implementation of IEEE 754-2019
decimal128 — NOT a wrapper over `decimal128-c`. Governed by
`CrossPlatformArchitecture.md` (the cross-language constraint regime).*

## 0. Premises

- **Native, all three layers** (Primitive / Core / Wrapper) implemented in pure C#.
- **Reference precedence**: **Swift (`decimal128-swift`) is PRIMARY** — the canonical value-struct arm every other port was transliterated from. Secondary: **Rust** (similar value-struct newtype model) and **Go** (similar dword-aggregate value-struct model).
- **Constraint regime applies to the C# core** (§3 of the architecture doc): the C-mappable subset — `while`-only loops with a single `int` index, `if`-only branching, braces always, ASCII identifiers, C naming + the §8 mangling grammar, `SCREAMING_SNAKE_CASE` core enums with load-bearing integer values, no recursion (except `remainder*`, one level).
- **Validation**: Rosetta suite driven through xUnit unit tests.

## 1. Decisions (the `D-CS*` series)

- **D-CS1 — Namespace & Solution Layout**: Solution at `Decimal128.slnx`, main project `src/Decimal128`, tests `tests/Decimal128.Tests`, benchmarks `benchmark/Decimal128.Benchmarks`. Namespace is `Decimal128` for public wrapper APIs, and `Decimal128.Internal` for internal tiers.
- **D-CS2 — Dword Signedness**: Signed `long` (signed 64-bit) represents dwords. Cast to `ulong` or `System.UInt128` inside primitive bodies.
- **D-CS3 — Native 128-bit**: Target is `.NET 11`. We use C#'s native `System.UInt128` in the primitive layer.
- **D-CS4 — Memory Model**: Value-return. All result aggregates (`Quot128Residue`, `Quot256Rem64`, `U128`, `U256`, `Decimal128`) are returned by value as C# `readonly struct`s. No thread-local fill-in pool.
- **D-CS5 — U128 Representation**: A `readonly struct U128` wrapping `System.UInt128`, exposing `long dw0` and `long dw1` properties for Core.
- **D-CS6 — verify / demand / impossible**:
  - `verify(cond, msg)`: A conditional method decorated with `[Conditional("VERIFY_ENABLED")]` so calls are stripped in production.
  - `demand(cond, msg)`: production guard, throws or aborts.
  - `impossible(msg)`: unconditional production abort via `Environment.FailFast(msg)`.
- **D-CS7 — Enums**: Core enums are `long`-backed (or `int`-backed) C# `enum`s with `SCREAMING_SNAKE_CASE` case names and explicit underlying values.
- **D-CS8 — Int Width**: Core uses standard 32-bit `int` (or 64-bit `long`) for exponent/shifts.
- **D-CS9 — Context / Flags**: `DecContext` is a class carrying a mutable flag word. Passed as `DecContext?` for `_ctxnull`.
- **D-CS10 — Operators**: No operator overloading in core; wrapper `Decimal128` gets standard overloads (`+`, `-`, `*`, `/`, etc.) and helper methods.

## 2. Target Project File Structure

```
decimal128-csharp/
  Decimal128.slnx                 // solution file
  LICENSE                         // MIT License
  .gitignore                      // standard .NET gitignore
  README.md                       // markdown readme
  src/
    Decimal128/
      Decimal128.csproj           // core + wrapper library
      Decimal128.cs               // wrapper facade type
      Context.cs                  // DecContext
      Enums.cs                    // Rounding, IeeeClass, etc.
      Verify.cs                   // verify / demand / impossible
      Internal/                   // internal core/primitive namespaces
        Primitive/                // primitive tier
          U128.cs
          U256.cs
          Tier0.cs
          U128Arith.cs
          U128DivRem.cs
          U128Strip.cs
          U256AddSub.cs
          U256Mul.cs
          U256DivRem64.cs
          U256Double.cs
          MulPow10.cs
          DivPow10Barrett.cs
          DivPow10RecipMul128.cs
          ReciprocalDivMg.cs
          PrimitiveTables.cs
        Core/                     // core/math/print/interchange tiers
          D128.cs
          D38.cs
          Finalize.cs
          D128ArithAddSub.cs
          D128ArithMul.cs
          D128ArithDiv.cs
          D128ArithFma.cs
          D128ArithCompare.cs
          D128Sqrt.cs
          D128Exp.cs
          D128Log.cs
          D128Pow.cs
          D128Pown.cs
          D128Rootn.cs
          D128Compound.cs
          D128Print.cs
          D128Parse.cs
          D128SerdeBid.cs
          D128SerdeDpd.cs
          BasicFinance.cs
  tests/
    Decimal128.Tests/
      Decimal128.Tests.csproj     // test project
      RosettaTests.cs             // Rosetta runner
      WrapperTests.cs             // public API tests
  benchmark/
    Decimal128.Benchmarks/
      Decimal128.Benchmarks.csproj // console app for Benchmarks
      Program.cs
```

## 3. Phased Implementation Plan

- **Phase A**: Scaffolding (`Verify.cs`, `Enums.cs`, `Context.cs`, basic namespace structures).
- **Phase B**: Primitive layer (`U128.cs`, `U256.cs`, scalar primitives, pow10 tables, wide add/sub/mul/div).
- **Phase C**: Core layer foundation (`D128.cs`, `D38.cs`, `Finalize.cs`, BID/DPD ser/de).
- **Phase D**: Core arithmetic (`add`, `sub`, `mul`, `div`, `fma`, `sqrt`, `compare`).
- **Phase E**: Text parse and format (`parse`, `format`).
- **Phase F**: Recommended math & transcendentals (`exp`, `log`, `pow`, `pown`, `rootn`, `compound`).
- **Phase G**: Finance engine & public wrapper (`Decimal128` wrapper class, operator overloads, `Finance` facade).
- **Phase H**: Rosetta suite and test coverage validation.
