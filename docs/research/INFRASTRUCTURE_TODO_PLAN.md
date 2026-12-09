# Infrastructure (Altyapı) TODO Plan

**Mevcut Durum:** `EconomySystem.cs:298` — `case BuildType.Infrastructure: /* TODO M7: tedarik/altyapı etkisi */ break;`

---

## Plan Özeti

| Adım | Açıklama | Efor | Save/Load Riski | Etkilenen Testler |
|------|----------|------|-----------------|-------------------|
| **1** | **InfrastructureLevel alanı ekle** — `ProvinceEconomySystem.Weight` sınıfına `public int InfrastructureLevel = 0;` | **S** (1-2 saat) | **Düşük** — Weight zaten save/load ediliyor, yeni `int` alan otomatik çalışır | `--save-load-test` (A==B determinizm) |
| **2** | **ReconcileCountry'da dağıt** — Ülke toplam Infrastructure'ını il paylarına (FactoryW) göre dağıt | **S** (1 saat) | **Düşük** — Sadece dağıtım mantığı, veri modeli değişmez | `--save-load-test`, `--scenario-test` |
| **3** | **ApplyBuildCompletion efekt** — Infrastructure inşaatı bittiğinde `InfrastructureLevel++` ve etkileri uygula | **M** (3-4 saat) | **Düşük** — Mevcut BuildItem kuyruğu zaten save ediliyor | `--save-load-test`, `--balance-test` |
| **4** | **FactoryW bonusu** — Her InfrastructureLevel = +1 FactoryW payı (daha fazla fabrika slotu simülasyonu) | **S** (1 saat) | **Düşük** — Hesaplama sırasında çarpan | `--balance-test`, `--soak-test` |
| **5** | **SupplyNetworkManager entegrasyonu** — InfrastructureLevel → Supply throughput bonusu (+10%/seviye) | **M** (2-3 saat) | **Orta** — SupplySystem/SupplyNodeSystem değişikliği gerekebilir | `--save-load-test`, `--occupation-test` |
| **6** | **Motorized hız bonusu** — InfrastructureLevel → Motorized unit hızı (+%5/seviye) | **S** (1 saat) | **Düşük** — ArmySystem/EquipmentSystem hız hesaplaması | `--balance-test` |
| **7** | **UI göstergesi** — ProductionPanel/MapTooltip'te InfrastructureLevel göster | **S** (2 saat) | **Yok** — Sadece okuma, yazma yok | Manuel test (Editor F5) |

---

## Save/Load Risk Analizi

| Risk | Açıklama | Azaltma |
|------|----------|---------|
| **DTO uyumsuzluğu** | `Weight` sınıfına eklenen alan `LoadSaveData`'da varsayılan 0 olmalı | `InfrastructureLevel = dto.InfrastructureLevel ?? 0;` |
| **Enum sırası** | `BuildType` enum'ına yeni değer eklenirse (C7) sıralama korunmalı | Sona ekle, `BuildItemSave.Type` (int) olarak save edilir |
| **Determinizm** | Infrastructure dağıtımı `DeterministicRNG` kullanmalı | `ReconcileCountry` zaten deterministik paylama yapıyor |

---

## Etkilenen Testler (Çalıştırılacaklar)

```bash
# 1. Temel save/load determinizm
./Godot_mono.app/Contents/MacOS/Godot --headless --path . -- --save-load-test --scenario=modern_world

# 2. Denge testi (fabrika dağıtımı, supply)
./Godot_mono.app/Contents/MacOS/Godot --headless --path . -- --balance-test

# 3. Soak test (uzun süre stabilite)
./Godot_mono.app/Contents/MacOS/Godot --headless --path . -- --soak-test

# 4. Senaryo testi (modern_world akışı)
./Godot_mono.app/Contents/MacOS/Godot --headless --path . -- --scenario-test

# 5. İşgal testi (supply/altyapı etkisi)
./Godot_mono.app/Contents/MacOS/Godot --headless --path . -- --occupation-test
```

---

## Uygulama Sırası (Önerilen)

1. **Adım 1-2** (S, Low Risk) — Veri modeli ve dağıtım. 1 gün.
2. **Adım 3** (M, Low Risk) — İnşaat tamamlandığında efekt. 1 gün.
3. **Adım 4** (S, Low Risk) — FactoryW bonusu. 0.5 gün.
4. **Adım 5** (M, Medium Risk) — Supply entegrasyonu. 1-2 gün (M7 milestone'ıyla birleştirilebilir).
5. **Adım 6** (S, Low Risk) — Motorized bonus. 0.5 gün.
6. **Adım 7** (S, No Risk) — UI. 0.5 gün.

**Toplam Tahmini:** ~5-6 gün (M7 milestone kapsamında)

---

## Kod Konumları

| Dosya | Satır | Ne Yapılacak |
|-------|-------|--------------|
| `ProvinceEconomySystem.cs` | 68-93 | `Weight` sınıfına `InfrastructureLevel` ekle |
| `ProvinceEconomySystem.cs` | 314-348 | `ReconcileCountry`'da Infrastructure dağıt |
| `EconomySystem.cs` | 288-304 | `ApplyBuildCompletion`'da InfrastructureLevel++ ve etkileri tetikle |
| `EconomySystem.cs` | 179 | `constructionMult` hesaplamasına InfrastructureLevel çarpanı ekle (C3) |
| `SupplyNetworkManager.cs` / `SupplySystem.cs` | — | InfrastructureLevel → supply throughput bonusu |
| `ArmySystem.cs` / `EquipmentSystem.cs` | — | Motorized hız bonusu |
| `ProductionPanel.cs` / `WorldMap.cs` | — | UI gösterimi |