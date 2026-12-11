# M65.2 Plan — Doktrin Teknolojilerinin Etkilerini Bağlama

**Tarih:** 2026-12-11  
**Durum:** Plan aşaması — kod yazılmadı, onay bekleniyor  
**Önkoşul:** M65.1 (validation, REUSE tech alignment, consumer audit) tamamlandı

---

## Hedef

5 REUSE doktrin tech + 15 NEW doktrin tech'lerin modifier'larını gerçekten tüketen sistemlere bağlamak. Şu an 7/16 modifier kullanılmıyor.

---

## Faz 1: M65.2a — Etkileri Bağla (M65.2a)

### 1.1 Küçük İşler (WarSystem içinde, aynı metot)

| Modifier | Tüketici | Değişiklik | Risk |
|----------|----------|------------|------|
| `all_attack` | WarSystem.cs:429 `attP *= 1f + GetModifier("all_attack")` | Satır ekle | Düşük |
| `all_defense` | WarSystem.cs:430 `defP *= 1f + GetModifier("all_defense")` | Satır ekle | Düşük |
| `all_organization` | WarSystem (org pool çarpanı) | `EnemyOrgPool *= 1f + GetModifier("all_organization")` | Düşük |
| `organization` | WarSystem (org pool çarpanı) | `EnemyOrgPool *= 1f + GetModifier("organization")` | Düşük |

**Balance Koruma:** `land_attack` zaten bağlı → 5 REUSE tech balance'ı **etkiliyor**. Yeni eklenen `all_attack`/`all_defense`/`organization` doktrin tech'leri balance'a ek yük getirir. Cap'ler (MILITARY_RESEARCH_REFERENCE.md tablosu) validation-time enforce ediliyor; runtime'ta cap/clamp **yok**. `--balance-test` (AI saldırı oranı %5-30) korumak için:
- Cap validation zaten aktif (strict mode opsiyonel)
- Yeni modifier'lar mevcut cap'lere dahil (validation geçiyorsa balance safe)
- Test: `--balance-test --strict-tech-validation` PASS olmalı

### 1.2 Orta İşler (Var olan hook noktası)

| Modifier | Sistem | Hook Noktası | Değişiklik |
|----------|--------|--------------|------------|
| `air_superiority` | AirSuperioritySystem | `GetAirSuperiorityMultiplier()` içine `GetModifier("air_superiority")` ekle | Base multiplier + tech modifier |
| `air_attack` | AirSuperioritySystem | Aynı multiplier'a `GetModifier("air_attack")` ekle | — |
| `strategic_attack` | WarSystem | Strategic bombing / nuclear use path | Yeni parametre |

**AirSuperioritySystem Örnek:**
```csharp
public static float GetAirSuperiorityMultiplier(string armyId)
{
    int a = GetAirSuperiority(armyId);
    float baseMult = ...; // mevcut 0.90-1.10 logic
    float techMult = 1f + TechnologySystem.GetModifier("air_superiority");
    float techAtkMult = 1f + TechnologySystem.GetModifier("air_attack");
    return baseMult * techMult * techAtkMult;
}
```

### 1.3 Büyük İşler (Yeni sistem / mimari değişiklik)

| Modifier | Sistem | Açıklama | Seçenekler |
|----------|--------|----------|------------|
| `naval_attack` | NavalCombatSystem | FleetWeight hesaplamasına ekle | (a) Hook ekle — FleetWeight çarpanı<br>(b) v1'de node'ları "etki v2" işaretleyip UI'da göster<br>(c) Node'ları şimdilik çıkar |
| `naval_organization` | NavalCombatSystem | Aynı | Yukarıdakiyle aynı |
| `space_superiority` | SpaceSystem | Satellite/recon bonus | (a) Hook ekle<br>(b) "Etki v2" işaretle<br>(c) Çıkar |
| `cyber_attack` | EspionageSystem / WarSystem | Cyber warfare modülü | (a) Hook ekle<br>(b) "Etki v2" işaretle<br>(c) Çıkar |

**Tavsiye (1.3 için): Seçenek (b) — "Etki v2" işaretle**
- **Artılar:** Mevcut balance/test bozulmaz; node'lar araştırılabilir kalarak XP/doctrine tree progression çalışır; UI'da "Henüz etki yok — v2'de" tooltip gösterir; M65.2b (XP/tatbikat) için infrastructure hazır olur.
- **Eksiler:** Oyuncu bu node'ları araştırıp etkisiz görür (frustrasyon); AI bu node'ları seçebilir (slot harcanır).
- **Mitigation:** AI seçim skorunda `IsEffectImplemented(modifier)` kontrolü ekle (M65.2a bitiminde).

**Alternatif (a) neden büyük:** NavalCombatSystem `FleetWeight` saf hesap (state'siz). Modifier eklemek `FleetWeight`'in `TechnologySystem` bağımlılığı getirir; save/load, determinizm, test hepsi yeniden doğrulanır. Space/Cyber ise henüz tüketici sistemi yok — sıfırdan yazılacak.

---

## Faz 2: M65.2b — Doktrin XP + Tatbikat (M65.2b)

### 2.1 Doktrin XP Sistemi
- Her doktrin tree (Land/Naval/Air/Strategic) için ayrı `DoctrineXP` (int)
- Kazanım kaynakları:
  - Savaş: `WarSystem.ResolveCombatDay` → kazanan taraf +XP (kaybeden +az XP)
  - Tatbikat: TimeTempo "exercise" agenda action → XP
  - Casusluk: Tech theft → hedef doktrin XP'sine ekle
- Harcama: `TechnologySystem.StartResearch` slot + XP maliyeti (parallel currency)

### 2.2 Tatbikat (TimeTempo Entegrasyonu)
- `Data/agenda_actions.json`'a `exercise` eklenir
- `TimeTempoSystem.DailyTick` → exercise tamamlandığında `DoctrineSystem.GrantXP(tree, amount)`
- UI: `DoctrinePanel.cs` (yeni) — 4 tree, XP bar, level, unlocked nodes

### 2.3 AI Entegrasyonu
- `CountryAI.AiPickFocus` / `ScoreEffectsForAi` → doctrine modifier'larını skora dahil et
- En küçük müdahale: `TechEffectScore(modifier)` fonksiyonu + `IsEffectImplemented(modifier)` guard
- AI artık doktrin tech'leri seçebilir (slot harcamak için mantıklı olmalı)

---

## Determinizm & Test Planı

| Test | Açıklama |
|------|----------|
| `--save-load-test --scenario=modern_world` | A==B (DoctrineXP DTO dahil) |
| `--balance-test` | AI saldırı oranı %5-30; yeni modifier'lar balance bozmaz |
| `--tech-test` | land_attack + yeni modifier'lar (all_attack, organization) etki gösterir |
| `--doctrine-test` (yeni) | XP kazanımı, tatbikat, research slot + XP maliyeti |
| `--strict-tech-validation` | Cap overflow exception; validation-time cap enforce |

**Runtime Cap/Clamp:** `GetModifier()` **değil**, tüketici tarafında (`WarSystem`, `AirSuperioritySystem`) modifier uygulandıktan sonra `Math.Clamp` ile cap enforce. Validation-time cap zaten aktif.

---

## Dosya Değişiklikleri Özeti

| Dosya | Değişiklik Türü |
|-------|-----------------|
| `WarSystem.cs` | `all_attack`, `all_defense`, `all_organization`, `organization` hook'ları |
| `AirSuperioritySystem.cs` | `air_superiority`, `air_attack` multiplier'a ekleme |
| `TechnologySystem.cs` | `DoctrineXP` DTO, `GrantXP`, `GetDoctrineXP` |
| `TimeTempoSystem.cs` / `Data/agenda_actions.json` | `exercise` action |
| `DoctrinePanel.cs` (yeni) | UI panel |
| `CountryAI.cs` | Doctrine modifier scoring |
| `SaveSystem.cs` | `DoctrineXP` DTO save/load |
| `SaveLoadTest.BuildSummaryCore` | DoctrineXP hash |

---

## M65.2b İçin Tavsiye: Space/Cyber Node'ları

| Node | Tavsiye | Gerekçe |
|------|---------|---------|
| `strategic_doctrine_space_superiority` | **(b) Etki v2 işaretle** | SpaceSystem henüz reconnaissance bonus hook'u yok; M65.2b'de XP/tree progression için node kalsın |
| `strategic_doctrine_cyber_warfare` | **(b) Etki v2 işaretle** | EspionageSystem cyber warfare modülü v2'de; node kalsın |
| `naval_doctrine_*` (naval_attack/org) | **(b) Etki v2 işaretle** | NavalCombatSystem mimarisi büyük değişiklik ister; M65.2a'daki `all_attack/org` ile kısmi deniz etkisi verilebilir |

---

## Onay Bekleniyor

**Soru 1:** 1.3 (naval/space/cyber) için **(b) "Etki v2 işaretle"** onaylıyor musunuz?  
**Soru 2:** `organization` modifier'ını WarSystem'de hem `EnemyOrgPool` hem `PlayerOrgPool` (oyuncu tarafı) mı çarpmalıyız, yoksa sadece düşman mı?  
**Soru 3:** M65.2a ve M65.2b aynı commit'te mi, ayrı ayrı mı?

Onay verince kod yazmaya başlarım.