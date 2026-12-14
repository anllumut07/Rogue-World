# M66 Plan — General Traits & Veterancy (HoI4-style)

**Branch:** feature/infra-v1.1  
**Date:** 2026-12-14  
**Status:** PLAN ONLY — no code changes yet

---

## 1. Mevcut Durum (ArmySystem.cs — 5 satır özeti)

- `Army` sınıfında `GeneralName` (string) + `GeneralSkill` (int 1-5) var; `CreateArmy()` içinde `DeterministicRNG.NextInt(1,6)` ile **rastgele atanıyor** ve **sonra değişmiyor**.
- `WarSystem.GetAverageGeneralSkill()` → oyuncu ordularının ortalama skill'i; savaşta **+5% attack/defense per skill point** (attacker/defender ayrı).
- Save/Load: `ArmySave` DTO `Armies[]` serialize ediyor → `GeneralName`, `GeneralSkill` korunuyor.
- UI: `ArmyPanel` ordu listesinde general adı + skill gösteriyor; atama/terfi UI'si **yok**.
- Trait, XP, level-up, veterancy **hiç yok** — skill statik.

---

## 2. Kapsam Önerisi (v1)

| Bileşen | Açıklama | Mevcut Hook / Yeni Hook |
|----------|----------|------------------------|
| **General XP Kazanımı** | Savaşta (her günlük çatışma tick'inde) + sahne komutunda (ofansif/cephe) XP kazanır. Mevcut `TechnologySystem` doctrine XP kaynağını (aynı `DeterministicRNG`, aynı `DailyTick` döngüsü) **tekrar kullanarak** — yeni RNG yok. | **Yeni hook:** `ArmySystem.OnCombatTick(armyId, isAttacker, damageDealt, damageTaken)` → XP verir. `WarSystem.ResolveCombatDay()` içinde çağrılır. |
| **Level-Up** | XP eşiği: 100/250/450/700/1000 (5 seviye). Level atladığında **+1 Skill** (max 5) + **trait seçimi** (aşağıda). | Mevcut `Army.GeneralSkill` artırılır; `Army` sınıfına `GeneralXP`, `GeneralLevel`, `Traits: List<string>` eklenir. Save/Load'a eklenir. |
| **Trait Sistemi (6-8 adet)** | Her trait bir **etki anahtarı** (effect key) taşır; tüketici sistemlerde `TechnologySystem.GetCountryModifier()` **gibi** merkezi bir `GetGeneralTraitModifier(countryId, key)` ile okunur. | **Yeni hook:** `ArmySystem.GetGeneralTraitModifiers(countryId)` → `Dictionary<string, float>` döner. Tüketiciler: `WarSystem` (attack/defense/org), `SupplySystem`, `MoraleSystem`, `AirSuperioritySystem`, `NavalCombat`. |
| **Save/Load + Determinizm** | `ArmySave` genişletilir: `GeneralXP`, `GeneralLevel`, `Traits[]`. Integer XP/level → deterministik. | `SaveSystem.ArmySave` DTO güncellenir; `SaveLoadTest.BuildSummaryCore()`'ya hash eklenir. |
| **AI General Atama/Terfi** | AI ülkeleri için: `CountryAI.TickGenerals()` → en yüksek XP'li komutanı terfi ettirir, trait seçer (heuristic: en çok ihtiyaç duyulan domain). | `CountryAI.cs` içine eklenir; `GameManager.DailyTick()`'ten çağrılır. |
| **UI — En Küçük Müdahale** | Mevcut `ArmyPanel`'de ordu satırına: XP barı, level, trait ikonları (tooltip). Yeni panel **yok**. | `ArmyPanel.cs` mevcut `List<Army>` render'ına 3 satır eklenir. |

---

## 3. Önerilen 8 Trait + Etki Anahtarı + Tüketicisi (Dosya:Satır)

| Trait (ID) | Görünen Ad | Etki Anahtarı (key) | Etki (bp) | Gerçek Tüketici (dosya:satır) | Yeni Hook Gerekir? |
|------------|------------|---------------------|-----------|-------------------------------|-------------------|
| `offensive` | Offensive Doctrine | `general_attack_bonus` | +500 (5%) | `WarSystem.cs:498-501` (attacker skill bonus satırı) | **Evet** — `GetGeneralTraitModifier(attackerCountry, "general_attack_bonus")` eklenir |
| `defensive` | Defensive Doctrine | `general_defense_bonus` | +500 (5%) | `WarSystem.cs:498-501` (defender skill bonus satırı) | **Evet** — aynı yukarıda |
| `logistics` | Logistics Expert | `general_supply_bonus` | +10% supply | `SupplySystem.cs:GetSupplyLevel()` / `GetCombatMultiplier()` | **Evet** — `SupplySystem.GetGeneralSupplyBonus(armyId)` |
| `terrain_specialist` | Terrain Specialist | `general_terrain_attack`, `general_terrain_defense` | +3% each | `WarSystem.cs:504-517` (terrain mod) | **Evet** — terrain mod'a general trait katkısı |
| `winter_specialist` | Winter Specialist | `general_winter_attrition_reduction` | -50% winter attrition | `ArmySystem.cs:430-439` (attrition) | **Evet** — attrition calc'a hook |
| `air_ground_coordination` | Air-Ground Coordination | `general_air_support_bonus` | +10% air mult | `AirSuperioritySystem.cs:GetAirSuperiorityMultiplier()` | **Evet** — air mult'a hook |
| `naval_coordination` | Naval Coordination | `general_naval_attack_bonus` | +5% naval attack | `NavalCombat.cs:ResolveCombatDay()` | **Evet** — naval combat'a hook |
| `trainer` | Trainer | `general_training_speed` | -15% training time | `ArmySystem.cs:704-708` (CalculateTrainingDays) | **Evet** — training calc'a hook |

> **Not:** Her trait **en fazla 1 kez** alınabilir; level-up'ta **seçim** yapılır (3 trait limiti). AI rastgele/heuristic seçer.

---

## 4. İki Seçenek Karşılaştırması

### (a) Sadece Skill Level-Up + 4 Trait
| Artı | Eksi |
|------|------|
| Kod değişikliği **minimal** (~200 satır): XP, level, 4 trait, save/load, AI, UI | Derinlik **sığ**: HoI4'ün 20+ trait'inden 4'ü; replay değer düşük |
| Mevcut `GeneralSkill` mantığına **birebir** oturur; risk düşük | `trainer`, `winter_specialist`, `naval_coordination` gibi **domain-specific** traitler çıkarıldığı için deniz/hava/iklim derinliği kaybolur |
| Test (`--war-test`, `--save-load-test`) **hızlı geçer** | AI trait seçimi basit kalır; stratejik çeşitlilik az |

### (b) Tam Trait Sistemi (6-8 Trait, Domain-Özel)
| Artı | Eksi |
|------|------|
| HoI4 parite: **karakter derinliği**,(role-play: "Rommel = offensive + terrain") | Kod **~600-800 satır**: 5 tüketici sistemine hook, trait UI tooltip, AI heuristic |
| Domain-specific traitler → **deniz/hava/iklim/lojistik** stratejisi açar | Yeni hook'lar **test surface** artırır; `--war-test` regressiyon riski |
| Modding/genişletilebilirlik: yeni trait = JSON + 1 hook | Save/Load hash genişletmesi, determinizm testi daha kapsamlı |

---

## 5. Tavsiye: **(b) Tam Trait Sistemi** — Sebep:

1. **M65 Doctrine sistemi** 4 ağaç/20 node yapıldı; general traitleri **doctrine'ün "insan tarafı"** — ikisi birbiriyle stacklenmeli (örn. `land_doctrine_maneuver_warfare` + `offensive` general = çarpım). Sadece 4 trait bu sinerjiyi yakalayamaz.
2. **Modern_world senaryosu** deniz/hava/uzay/kiber domainleri var; `naval_coordination`, `air_ground_coordination` olmadan general sistemi yarım kalır.
3. Kod tabanında **hook pattern** (`TechnologySystem.GetCountryModifier`, `SupplySystem.GetCombatMultiplier`, `AirSuperioritySystem.GetAirSuperiorityMultiplier`) zaten yerleşmiş — yeni `GetGeneralTraitModifier` aynı deseni takip eder, sürpriz yok.
4. AI heuristic basit: `CountryAI` zaten `AiPriority` skorlaması yapıyor; trait seçimi de `needed_domain` → `pick_best_trait_for_domain` ile 20 satır.
5. **Tek seferde yap, sonra genişletme maliyeti düşük**; M67+ (officer corps, marshal, staff) bu altyapıyı bekler.

---

## 6. Implementasyon Sırası (Plan — commit edilecek dosyalar)

| Adım | Dosya | Açıklama |
|------|-------|----------|
| 1 | `Scripts/ArmySystem.cs` | `Army` class: `GeneralXP`, `GeneralLevel`, `Traits: List<string>`; `AddGeneralXP()`, `CheckLevelUp()`, `GetGeneralTraitModifiers(countryId)` |
| 2 | `Scripts/SaveSystem.cs` | `ArmySave` DTO: `GeneralXP`, `GeneralLevel`, `Traits` eklenir; `BuildSummaryCore()` hash'e dahil |
| 3 | `Scripts/WarSystem.cs` | `ResolveCombatDay()`: attacker/defender country için `GetGeneralTraitModifier(..., "general_attack_bonus")` / `general_defense_bonus` okur; skill bonus satırına **ekle** (stack multiplicative) |
| 4 | `Scripts/SupplySystem.cs` | `GetCombatMultiplier(armyId)` / `GetSupplyLevel()`: `general_supply_bonus` uygular |
| 5 | `Scripts/AirSuperioritySystem.cs` | `GetAirSuperiorityMultiplier(armyId)`: `general_air_support_bonus` |
| 6 | `Scripts/NavalCombat.cs` | `ResolveCombatDay()`: `general_naval_attack_bonus` |
| 7 | `Scripts/ArmySystem.cs` (attrition) | `DailyTick()` attrition kısmı: `general_winter_attrition_reduction` |
| 8 | `Scripts/ArmySystem.cs` (training) | `CalculateTrainingDays()`: `general_training_speed` |
| 9 | `Scripts/CountryAI.cs` | `TickGenerals()`: AI ülkeleri için XP dağıtımı, level-up, trait seçimi |
| 10 | `Scripts/ArmyPanel.cs` | UI: ordu satırına XP bar, level badge, trait ikonları (hover tooltip) |
| 11 | `Scripts/GameManager.cs` | `--general-trait-test` hook (basit: 1 ordu, 10 gün savaş, XP/level/trait doğrula) |
| 12 | Test | `dotnet build` → `--war-test` → `--save-load-test` → `--general-trait-test` |

---

## 7. Acceptance Criteria (Definition of Done)

- [ ] `dotnet build` **0 error / 0 warning**
- [ ] `--war-test=RUS --country=DEU` **PASS** (regresiyon yok)
- [ ] `--save-load-test --scenario=modern_world` **PASS** (A==B determinizm, general XP/level/trait hash eşit)
- [ ] `--general-trait-test` **PASS** (XP kazanır, level atlar, trait seçer, bonus savaşta görünür)
- [ ] `PROJECT_STATE.md` güncellenir
- [ ] `git add -A && git commit -m "feat(M66): general traits & veterancy system" && git push origin gece-calisma`

---

*Plan tamamlandı. Seçim (a)/(b) kullanıcıya bırakılmıştır. Kod yazılmamıştır.*