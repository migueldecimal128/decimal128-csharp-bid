// The temporary D38 -> D48 switch (D48CsharpWorkOrder.md CS-14), Phase 3 to Phase 4
// only. `-p:D48=true` (e.g. `dotnet test -p:D48=true`) defines USE_D48 and routes exp /
// exp10 / ln / log10 / pow / pown / rootn through D48; default builds and CI stay on D38.
// `static readonly`, not `const`: a const false would make Roslyn flag the D48 arms as
// unreachable (CS0162), an error under TreatWarningsAsErrors. Tier-1 RyuJIT folds an
// initialized static readonly bool, so the dead arm costs nothing in steady state.
// Phase 4 deletes this class with the D38 arms.

namespace Decimal128.Internal;

internal static class D48Switch
{
#if USE_D48
    internal static readonly bool USE_D48 = true;
#else
    internal static readonly bool USE_D48 = false;
#endif
}
