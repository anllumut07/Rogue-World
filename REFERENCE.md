# Reference Documentation

## bp Conversion Standard

**Runtime modifier'lar float, bp yalnızca validasyon birimidir.**

### Conversion Rules
- Float modifiers (e.g., `0.10`) are the runtime representation used by all consuming systems
- bp (base points) = float × 10,000 (e.g., `0.10` → `1000 bp`)
- bp is used **only for validation** (cap checks, tree totals) — not for runtime calculation
- Conversion uses `Math.Round(float * 10000)` to ensure deterministic integer bp values

### Why This Matters
- Determinism claim applies to **float modifier arithmetic** (multiplicative stacking via integer math: `(a * b) / 10000`)
- bp is a validation-time concept to enforce caps per doctrine tree
- No runtime system reads bp; all systems consume `TechnologySystem.GetModifier(key)` which returns float

---

*Last updated: 2026-12-11 (M65.1 closing)*