# Known Issues (M67.6)

## Memory
- **historical_1936 Year 1 memory spike**: 139 MB → 355 MB in first year. Root cause not confirmed (test harness suspected), caps are **not** the cause.

## Performance
- **historical_1936 events-on ms/tick increases yearly**: 294 → 512 ms/tick over time. TradeRoutes not measured as contributor.

## Soak Tests
- **150+ wars/year in soak/events-on tests**: Not observed in actual gameplay mode.

## Disabled / Proxy Systems
- **GetResistance**: Country-wide proxy (not per-state).
- **Efficiency proxy**: Used instead of detailed calculation.
- **HasClaim / IsCore / ExileLegitimacy**: Disabled (stubs return false/0).

## Intel System
- **Design document**: Level structures may resemble HOI4. Will be redesigned from scratch before implementation — **no code written yet**.

## Editor Validation
- **F5 error count not verified**: Clean editor run not confirmed recently.