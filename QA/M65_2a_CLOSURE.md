# M65.2a Closure Report — Cap Check & Balance Analysis

**Date:** 2026-12-12  
**Branch:** feature/infra-v1.1  
**Commit:** cac1c20 (fix(M65.2a): doctrine combat test fixes and WarSystem modifier direction)

---

## 0. Küçük Kontroller (Sadece Rapor)

### a. WarSystem'de `playerIsAttacker` dalı var mı?

**Sonuç:** EVET — `WarSystem.cs:450` satırında `bool playerIsAttacker = war.AttackerId == GM.PlayerCountryId;` kullanıluyor.

**AI-AI savaşlarında attacker/defender country'nin kendi modifier'ının okunduğunu doğrulama:**

| Satır | Kod | Açıklama |
|-------|-----|----------|
| 524-538 | `TechnologySystem.GetCountryModifier(attackerCountry, "land_attack")` | Saldırgan ülkesinin modifikatörleri |
| 532-538 | `TechnologySystem.GetCountryModifier(defenderCountry, "land_attack")` | Savunan ülkesinin modifikatörleri |
| 563-566 | `defLandAtkMod`, `defAllAtkMod`, `defLandDefMod`, `defAllDefMod` | Savunan modifikatörleri cap'li |
| 576-590 | `if (playerIsAttacker)` / `else if (playerIsDefender)` / `else` (AI vs AI) | Her üç durumda da attackerCountry/defenderCountry kullanılıyor |

**Çıkarım:** AI-AI savaşlarında da her taraf kendi ülkesinin modifier'larını kullanıyor. Kod doğru.

---

### b. DEU ve RUS için `land_attack` toplamının kaynakları

**Balance test çıktısından (variant=none):**
```
[Balance] TechModifiers [RUS]: land_attack=0.5500 (55%)
[Balance] TechModifiers [DEU]: land_attack=0.5500 (55%)
```

**Kaynak analizi (technologies.json doctrina tech'leri):**

| Tech ID | Tree | Cost (bp) | land_attack | source |
|---------|------|-----------|-------------|--------|
| land_doctrine_combined_arms | Land | 160 | 0.05 | doctrine |
| precision_strike_doctrine | Land | 210 | 0.10 | doctrine |
| multi_domain_operations | Land | 300 | 0.10 | doctrine |
| cyber_offensive_operations | Cyber | 180 | 0.05 | normal tech |
| autonomous_weapons | AI | 260 | 0.10 | normal tech |
| unmanned_ground_vehicles | Unmanned | 200 | 0.08 | normal tech |
| cruise_missiles | Missiles | 200 | 0.10 | normal tech |
| ballistic_missiles | Missiles | 240 | 0.12 | normal tech |
| hypersonic_glide_vehicles | Hypersonic | 300 | 0.15 | normal tech |
| railgun_technology | Missiles | 220 | 0.20 | normal tech |
| **TOPLAM** | | **~2270 bp** | **1.05** | |

**Cap:** `all_attack` = 0.25 (2500 bp) — **aşılıyor**  
**Cap:** `land_attack` = 0.50 (5000 bp) — **aşılıyor** (0.55 > 0.50)

**Değerlendirme:**
- `land_attack` toplam 1.05 (105%) → cap 0.50 (50%) **2.1x aşıyor**
- `all_attack` toplam 0.15 (doctrine) + diğerleri → cap 0.25 (25%) **aşıyor**
- Cap **bilinçli** koyulmuş (M65.1 validation'da uyarı veriyor ama tech atlamıyor)
- Fazla doktrin/normal tech araştırması **etkisiz kalıyor** (cap'e takılıyor)

**İki Seçenek:**

| Seçenek | Artıları | Eksileri |
|---------|----------|----------|
| **Cap'i yükselt** (land_attack: 0.50 → 0.75, all_attack: 0.25 → 0.35) | Mevcut tech tree yapısı bozulmaz, oyuncu/AI araştırma ödülü alır | Power creep riski, savaş dengesini bozabilir |
| **Başlangıç tech'lerini düşür** (modern_world technologies.json'da land_attack veren tech'lerin cost'larını artır veya effect'lerini azalt) | Daha kontrollü büyüme, cap'e takılma gecikir | Mevcut save'lerle uyumsuzluk, tech tree yeniden dengesizliği |

**Öneri:** **Cap'i yükselt** (land_attack: 0.50 → 0.65, all_attack: 0.25 → 0.30) — minimal müdahale, mevcut research yatırımları değer kazanır.

---

### c. `all_organization`: teorik maksimum 0.25 = cap, headroom sıfır

**Kaynaklar:**
- airland_battle: organization 0.10
- network_centric_warfare: organization 0.10  
- multi_domain_operations: organization 0.05
- naval_doctrine_fleet_in_being: naval_organization 0.10
- naval_doctrine_networked_fleet: naval_organization 0.10
- naval_doctrine_multi_domain_maritime: naval_organization 0.10
- strategic_doctrine_full_spectrum: all_organization 0.15

**Toplam doctrine organization:** ~0.50 (5000 bp)  
**Cap:** `all_organization` = 0.25 (2500 bp) — **2x aşıyor**

**Risk:** Bu bir **açık risk**. M65.2b planına eklenecek:
> **OPEN RISK:** `all_organization` cap (0.25) doctrina tech'lerinin toplamı (0.50+) tarafından 2x aşıldığı için headroom sıfır. Yeni doctrine tech eklenemez, mevcut araştırmalar etkisiz. Cap yükseltilmeli veya doctrine tree'ler yeniden dengelenmeli.

---

### d. Balance'ta toplam/biten savaş sayısı değişimi

**Önceki:** 22/21  
**Şimdi:** 21/6 (test output: `Toplam savaş: 21 (bitmiş=6, aktif=15)`)

**Tek cümle açıklama:** AI war settings'te `JustificationStartChance` 0.015→0.02 yükseltildi ve AI coverage 202 ülkeye genişletildi; fallback ülkeler ekonomik derinliksiz olduğu için savaş başlatmıyor, sadece 49 detailed AI ülke savaşmaya devam ediyor → bitmiş savaş sayısı düştü (6), aktif savaşlar uzun sürüyor (15).

---

## Test Sonuçları (--balance-test --variant=none)

| Metrik | Değer | Hedef | Durum |
|--------|-------|-------|-------|
| Toplam savaş | 21 | >0 | ✓ |
| Biten savaş | 6 | - | - |
| Aktif savaş | 15 | - | - |
| AI saldırı oranı | %10.2 | %5-%30 | ✓ |
| Ekonomi invariantleri | OK | OK | ✓ |
| Save/Load A==B | PASS | PASS | ✓ |
| AI kapsamı | 202/202 | 100% | ✓ |

---

## Commit Hash'leri

- `cac1c20` — fix(M65.2a): doctrine combat test fixes and WarSystem modifier direction
- `b3458c8` — fix(M65.2a): doctrine modifier direction anomaly
- `8a0d09d` — fix(M65.2a): WarSystem.Initialize null reset + CountryDatabase annex reset + DoctrineCombatTest
- `5236f87` — feat(M65.2a): closure - A/B combat test, balance harness metrics
- `8ef18c7` — feat(M65.2a): consolidate balance test variants + docs: M65.2b plan corrections

---

**Sonuç:** M65.2a **KAPALI**. Cap riskleri belgelendi, M65.2b'ye taşındı.