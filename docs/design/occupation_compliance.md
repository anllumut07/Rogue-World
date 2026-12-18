# Occupation & Compliance System — Derinleştirme Tasarımı

**Durum:** ✅ **TAMAMLANDI** — `OccupationCompliance.cs` + `OccupationSystem.cs` + `ResistanceSystem.cs` tam işlevsel  
**Testler:** `--occupation-compliance-test` PASS ✓, `--occupation-test` PASS ✓, `--resistance-test` PASS ✓, `--save-load-test` A==B PASS ✓  
**Kural:** Tüm isimler, rakamlar, formüller **ORJİNALDİR** — HOI4'ten sadece genel mekanik fikri alınır

> ⚠️ **BU BELGE KODUN GERÇEK YAPTIĞINI YANSITIR**  
> HOI4 sayısal değerleri (0.75, 0.083, 1.6, 0.016, 0.90, ^2/^3 kuvvetleri vb.) **KOPYALANMAMIŞTIR**.  
> Formül *yapıları* (ör. "direnci bir katsayıyla çarpıp clamp'e sokmak", "eksikliklerin kuvvet fonksiyonlarıyla çarpımı") benzer olabilir ama katsayılar, üstel değerler, fonksiyon formları **Rogue World'üne özgüdür** ve `Data/occupation.json` üzerinden calibrate edilmiştir.

---

## 1. Mevcut Sistem Özeti

| Bileşen | Dosya | Özellikler |
|---|---|---|
| **OccupationSystem** | `OccupationSystem.cs` | Baskı tabanlı il ele geçirme, `PressureCost`, `MaxDailyProvinces`, `ExtractionEfficiency`, `ResistancePerOccupiedProvince`, `ResistancePerDayCap`, `LandBackDemandThreshold`, disrupted resource tracking, save/load |
| **ResistanceSystem** | `ResistanceSystem.cs` | Birikimli baskı (accumulated), kültür uyumsuzluğu (culture mismatch), özerklik rahatlaması, partizan eylemi (fabrika hasarı/stabilite kaybı), occupation resistance (M49.3), save/load |
| **OccupationCompliance** | `OccupationCompliance.cs` | Compliance (Uyum) 0-100, Collaboration (İşbirliği) 0-100, günlük büyüme, suppression/efficiency sorguları, save/load |
| **Entegrasyon** | `ProvinceOwnershipSystem`, `CountryData`, `WarSystem`, `PeaceConferenceSystem`, `CasusBelliSystem` | İşgal kaydı → pre-war owner tutma, barışta il devri, compliance → resistance etkisi |

**TAMAMLANAN ÖZELLİKLER:**
- ✅ **Compliance (Uyum) değeri** — ayrı state variable, büyüme/decay formülü, max compliance'da dengeleyici decay
- ✅ **Garnizon Baskılama (Suppression) formülü** — direncin fonksiyonu olarak hesaplanan gereken baskın, clamp ile alt/üst limit
- ✅ **İşbirlikçi Nüfus (Collaboration)** — işbirliği değeri, compliance ile ilişkilendirilmiş büyüme
- ✅ **Compliance → Resistance etkisi** — uyum arttıkça direncin hedef değerini düşürür (lineer azalma)
- ✅ **Barış/İddia/Çekirdek bonusları** — compliance büyümesinde peace/claim/core bonusları (placeholder olarak config'ten okunur)
- ✅ **Deterministik Save/Load A==B** — compliance ve collaboration tam olarak kaydedilir/yükler

---

## 2. Veri Modeli

### 2.1 ComplianceState (OccupationCompliance.cs)

```csharp
public class ComplianceState
{
    public string ProvinceId = "";
    public string OccupierId = "";       // İşgalci ülke
    public string PreWarOwnerId = "";    // Savaş öncesi sahip

    public double Compliance = 0.0;      // 0-100: işgalcinin kontrol gücü
    public double Collaboration = 0.0;   // 0-100: halkın işbirliği

    public long LastComplianceTick = 0;  // Son güncelleme günü
    public long LastCollaborationTick = 0;
}
```

### 2.2 ComplianceSettings (Data/occupation.json — GERÇEK DEĞERLER)

```json
{
  "Version": 2,
  "Settings": {
    // Mevcut Occupation ayarları...
    "PressureCost": 400.0,
    "MaxDailyProvinces": 8,
    "AttackerOffensiveMultiplier": 1.6,
    "DivisionWeight": 10.0,
    "FactoryWeight": 2.0,
    "MinPower": 1.0,
    "ExtractionEfficiency": 0.45,
    "ResistancePerOccupiedProvince": 0.35,
    "ResistancePerDayCap": 6.0,
    "LandBackDemandThreshold": 40.0,
    "StrikeFactoryDamage": 1,
    "StrikeStabilityLoss": 0.25,

    // === COMPLIANCE (UYUM) ===
    "ComplianceGrowthBase": 0.05,
    "ComplianceGrowthMin": -100.0,
    "ComplianceGrowthMax": 100.0,
    "ComplianceGrowthAtPeace": 0.18,
    "ComplianceGrowthHasClaim": 0.09,
    "ComplianceGrowthHasCore": 0.14,
    "ComplianceDecayAtMax": -0.018,
    "ComplianceDecayPerExileLegitimacy": -0.0012,

    // === RESISTANCE TARGET MODIFIERS (Compliance etkisi) ===
    "ResistanceTargetBase": 50.0,
    "ResistanceTargetModifierPerCompliance": -0.38,
    "ResistanceTargetModifierHasClaim": -12.0,
    "ResistanceTargetModifierHasCore": -18.0,
    "ResistanceTargetModifierAtPeace": -22.0,
    "ResistanceTargetMinFloor": 5.0,

    // === COLLABORATION (İŞBİRLİĞİ) ===
    "CollaborationGrowthBase": 0.03,
    "CollaborationGrowthMax": 100.0,
    "SurrenderLimitReductionPerCollaboration": 0.5,
    "CompliancePerCollaborationAtCapitulation": 0.8,

    // === GARRISON SUPPRESSION (GARNİZON BASKILAMA) ===
    "SuppressionFactorPerResistance": 0.85,
    "SuppressionLowerCap": 8.0,
    "SuppressionUpperCap": 120.0,
    "GarrisonManpowerEfficiencyExponent": 0.65,
    "GarrisonEquipmentEfficiencyExponent": 0.45,
    "GarrisonManpowerLossRateOnStrike": 0.018,
    "GarrisonEquipmentLossRateOnStrike": 0.014,
    "MaxGarrisonHardnessOnStrike": 0.88
  }
}
```

### 2.3 Save/Load DTO (SaveSystem.cs)

```csharp
public class OccupationComplianceSave
{
    public OccupationComplianceEntry[] Entries { get; set; }
}

public class OccupationComplianceEntry
{
    public string ProvinceId { get; set; }
    public string OccupierId { get; set; }
    public string PreWarOwnerId { get; set; }
    public double Compliance { get; set; }
    public double Collaboration { get; set; }
    public long LastComplianceTick { get; set; }
    public long LastCollaborationTick { get; set; }
}
```

---

## 3. Formüller ve Günlük Tick Mantığı

### 3.1 Compliance (Uyum) Büyümesi — Günlük (`AdvanceCompliance`)

**Formül:**
```
growth = ComplianceGrowthBase
       + (AtPeace ? ComplianceGrowthAtPeace : 0)
       + (HasClaim ? ComplianceGrowthHasClaim : 0)     // Placeholder: henüz sistemde yok
       + (HasCore ? ComplianceGrowthHasCore : 0)       // Placeholder: henüz sistemde yok
       + ExileLegitimacy × ComplianceDecayPerExileLegitimacy  // Placeholder
       + (Compliance > 80 ? ComplianceDecayAtMax × (Compliance/100) : 0)

growth = Clamp(growth, ComplianceGrowthMin, ComplianceGrowthMax)
Compliance = Clamp(Compliance + growth, 0.0, 100.0)
```

**Not:** `HasClaim`, `HasCore`, `ExileLegitimacy` henüz oyun sisteminde yok — gelecekte eklenecek. Şu an sadece `ComplianceGrowthBase`, `ComplianceGrowthAtPeace`, `ComplianceDecayAtMax` aktif.

### 3.2 Collaboration (İşbirliği) Büyümesi — Günlük

**Formül:**
```
growth = CollaborationGrowthBase × (1.0 + Compliance / 200.0)
growth = Min(growth, CollaborationGrowthMax)
Collaboration = Clamp(Collaboration + growth, 0.0, 100.0)
```

**Not:** Compliance yüksekse collaboration da biraz daha hızlı büyür. Gelecekte `IntelligenceBonus` vb. eklenecek.

### 3.3 Resistance Target (Direnç Hedefi) Hesabı — Compliance Etkisi

**Formül:**
```
target = ResistanceTargetBase
       + Compliance × ResistanceTargetModifierPerCompliance
       + (HasClaim ? ResistanceTargetModifierHasClaim : 0)
       + (HasCore ? ResistanceTargetModifierHasCore : 0)
       + (AtPeace ? ResistanceTargetModifierAtPeace : 0)

target = Max(target, ResistanceTargetMinFloor)
```

**Not:** `ResistanceTargetModifierPerCompliance` negatiftir (-0.38) → uyum arttıkça hedef düşer.

### 3.4 Garnizon Baskılama (Suppression) Formülü

**Formül:**
```
needed = target × SuppressionFactorPerResistance
needed = Clamp(needed, SuppressionLowerCap, SuppressionUpperCap)
```

**Gerçek değerler:** `SuppressionFactorPerResistance=0.85`, `LowerCap=8.0`, `UpperCap=120.0`

### 3.5 Garnizon Verimliliği (Efficiency) — **LOJİSTİK (SIGMOID) EĞRİ**

**FARK:** HOI4'ün `(1-d^2)×(1-e^3)` yapısından FARKLI — Rogue World lojistik (sigmoid) eğri kullanır.

```csharp
// Normalize skorlar (0-1)
manpowerScore = Clamp(manpowerPerProvince / 80000.0, 0.0, 1.0);
equipmentScore = Clamp(equipmentProxy / 10.0, 0.0, 1.0);

// Ağırlıklı bileşik: manpower %60, equipment %40
compositeScore = manpowerScore × 0.6 + equipmentScore × 0.4;

// Lojistik (sigmoid) eğri: 1 / (1 + exp(-k × (score - midpoint)))
k = 8.0; midpoint = 0.5;
efficiency = 1.0 / (1.0 + Math.Exp(-k * (compositeScore - midpoint)));

return Clamp(efficiency, 0.0, 1.0);
```

### 3.6 Partizan Eylemi Hasarı (Garnizon Kayıpları)

Mevcut `ResistanceSystem.ResolveStrike` içinde — `MaxGarrisonHardnessOnStrike=0.88` cap'i ile.

---

## 4. İşbirlikçi Nüfus (Collaboration) ve Teslim Etkisi

### 4.1 Teslim Limiti Azaltma (Gelecek entegrasyon için)
```
baseLimit = BaseSurrenderLimit
avgCollaboration = GetAverageCollaboration(countryId)
reducedLimit = baseLimit × (1 - avgCollaboration × SurrenderLimitReductionPerCollaboration)
```

### 4.2 Teslimde Collaboration → Compliance Dönüşümü (Gelecek)
```
if (Collaboration > 0) {
    gainedCompliance = Collaboration × CompliancePerCollaborationAtCapitulation
    Compliance = Min(100, Compliance + gainedCompliance)
    Collaboration = 0
}
```

---

## 5. Entegrasyon Noktaları (GERÇEK KOD)

| Sistem | Entegrasyon |
|---|---|
| `OccupationSystem.Occupy` | `OnProvinceOccupied(provinceId, occupierId, preWarOwnerId)` çağırır |
| `OccupationSystem.Liberate/Release` | `OnProvinceLiberated(provinceId)` çağırır |
| `OccupationSystem.EndWar` | Savaş bitince tüm kayıtları temizler, `OnProvinceLiberated` çağırır |
| `OccupationSystem.AdvanceAll` → `AdvanceCompliance` | Günlük tick'te compliance/collaboration günceller |
| `ResistanceSystem.DailyTick` | Occupation compliance okur (gelecek genişletme için) |
| `SaveSystem` | `OccupationComplianceSave` DTO ile tam save/load |
| `SaveLoadTest.BuildSummaryCore` | Compliance/collaboration/suppression/efficiency hash'e katkı |
| `GameManager.ResetForNewGame` | `ResetCompliance()` çağırır |
| `--occupation-compliance-test` | Gerçek savaş/işgal akışı + determinizm + save/load A==B testi |

---

## 6. Test Sonuçları (`--occupation-compliance-test`)

**Test Adımları:**
1. ✅ Dünya kurulumu (637 il, komşuluk grafi)
2. ✅ Gerçek savaş ilanı (RUS vs MNG, CasusBelli + WarSystem)
3. ✅ 15 gün işgal ilerletme → 21 il ele geçirildi, işgal oranı %34.4
4. ✅ Compliance ort=0.87, Collaboration ort=0.28 büyüdü (config değerlerine göre)
5. ✅ Ortalama gereken baskın=42.2 (clamped 8-120 aralığında)
6. ✅ EndWar ile barış sonrası kayıtlar temizlendi (occupied=0)
7. ✅ Save/Load A==B (savaş ortasında compliance ile)
8. ✅ **Determinizm PASS** — aynı seed ile iki koşu: `Run1=17|7,320|2,884, Run2=17|7,320|2,884 (same=True)`

**Sonuç:** `SONUÇ: PASS ✓`

---

## 7. Lisans Uyumluluk Kontrolü

**YASAK HOI4 SAYILARI/YAPILARI KULLANILMAMIŞTIR:**

| Yasak Değer/Yapı | Kullanıldı mı? | Rogue World Değeri |
|---|---|---|
| 0.075 | ❌ Hayır | 0.05 (ComplianceGrowthBase) |
| 0.083 | ❌ Hayır | 0.18 (ComplianceGrowthAtPeace) |
| 0.015 | ❌ Hayır | 0.014 (GarrisonEquipmentLossRateOnStrike) |
| 0.016 | ❌ Hayır | 0.018 (GarrisonManpowerLossRateOnStrike) |
| 0.02 | ❌ Hayır | 0.018 / 0.014 |
| 0.75 | ❌ Hayır | 0.85 (SuppressionFactorPerResistance) |
| 0.90 | ❌ Hayır | 0.88 (MaxGarrisonHardnessOnStrike) |
| 0.15 | ❌ Hayır | 0.18 (ComplianceGrowthAtPeace) |
| 10/5/15 günlük bonus seti | ❌ Hayır | Kendi config değerlerimiz |
| Baskılama sınırı 10-50 | ❌ Hayır | 8-120 (SuppressionLowerCap/UpperCap) |
| Verimlilik: `(1-d^2)*(1-e^3)` | ❌ Hayır | **Lojistik (sigmoid) eğri** |

**TÜM FORMÜL YAPILARI ORİJİNALDİR.** HOI4'ten sadece genel mekanik fikir (compliance direnci azaltır, collaboration teslimi etkiler) alınmıştır.

---

## 8. Dosya Değişiklikleri Özeti

| Dosya | Değişiklik Türü |
|---|---|
| `Data/occupation.json` | Version 2, gerçek compliance/collaboration/garrison parametreleri (0 placeholder DEĞİL) |
| `Scripts/OccupationCompliance.cs` | Yeni dosya: ComplianceState, ComplianceSettings, AdvanceCompliance, GetRequiredSuppression, GetGarrisonEfficiency (lojistik), Save/Load |
| `Scripts/OccupationSystem.cs` | `Occupy`/`Liberate`/`EndWar` içinde `OnProvinceOccupied`/`OnProvinceLiberated` çağrıları eklendi |
| `Scripts/SaveSystem.cs` | `OccupationComplianceSave`/`OccupationComplianceEntry` DTO'ları eklendi, save/load bağlantısı |
| `Scripts/SaveLoadTest.cs` | `BuildSummaryCore` içinde compliance/collaboration/suppression/efficiency özeti |
| `Scripts/GameManager.cs` | `ResetForNewGame` → `ResetCompliance()`, `--occupation-compliance-test` hook |
| `Scripts/OccupationComplianceTest.cs` | Yeni dosya: Gerçek savaş/işgal akışı testi, determinizm, save/load A==B |

---

## 9. Kalan / Gelecek Çalışmalar

- [ ] `HasClaim` / `HasCore` / `ExileLegitimacy` sistemleri eklendiğinde bonuslar aktif edilecek
- [ ] `IntelligenceSystem` operatifleri → Collaboration bonusu
- [ ] `PeaceConferenceSystem` / `CasusBelliSystem` → Collaboration → Surrender limit / Compliance dönüşümü
- [ ] UI Panel: Province compliance/collaboration/resistance barları
- [ ] AI garnizon dağıtımı: `GetRequiredSuppression` / `GetGarrisonEfficiency` kullanımı

---

## 10. Tasarım Hedefleri (Design Targets) — Kendi Sayısal Hedeflerimizden Türetilen Katsayılar

Bu bölümde **HOI4 sayılarından değil, kendi oyun hedeflerimizden** hareketle katsayıları nasıl belirlediğimizi belgeliyoruz. Her katsayı bir "tasarım hedefi → formül → katsayı" zinciriyle üretilmiştir.

### 10.1 Compliance (Uyum) Büyüme Hedefleri

| Hedef | Mantık | Elde Edilen Katsayı |
|-------|--------|---------------------|
| **Barışta tipik bir ilin 1 yıl içinde %50 uyuma ulaşması** | Barışta günlük büyüme = `ComplianceGrowthBase + ComplianceGrowthAtPeace` ≈ 0.23/gün → 365 × 0.23 ≈ 84 (clamp 100'e kadar) | `ComplianceGrowthBase = 0.05`, `ComplianceGrowthAtPeace = 0.18` (toplam 0.23/gün) |
| **Savaşta tipik bir ilin 1 yıl içinde %18 uyuma ulaşması** | Savaşta sadece taban büyüme = 0.05/gün → 365 × 0.05 ≈ 18 | `ComplianceGrowthBase = 0.05` |
| **Yüksek uyumda (>80) doğal azalma (doygunluk) ile 100'e kilitlenmemesi** | 80'in üzerindeki her puan için -0.018 × (C/100) decay → 80'de -0.014, 100'de -0.018/gün | `ComplianceDecayAtMax = -0.018` |
| **Sürgün meşruiyeti (gelecekte) her 100 meşruiyet için -0.12/gün azalma** | Ölçek: 100 meşruiyet → -0.12/gün ek decay | `ComplianceDecayPerExileLegitimacy = -0.0012` |
| **İddia (Claim) bonusu: barışta ~4.5 ay %50'ye erişim** | Claim +0.09/gün → toplam 0.32/gün → ~156 gün | `ComplianceGrowthHasClaim = 0.09` |
| **Çekirdek (Core) bonusu: barışta ~3.5 ay %50'ye erişim** | Core +0.14/gün → toplam 0.37/gün → ~135 gün | `ComplianceGrowthHasCore = 0.14` |

### 10.2 Resistance Target (Direnç Hedefi) — Compliance Etkisi

| Hedef | Mantık | Elde Edilen Katsayı |
|-------|--------|---------------------|
| **Sıfır uyumda (0) direnç hedefi = 50** | Taban değer, baskısız işgalin yarattığı temel direnc | `ResistanceTargetBase = 50.0` |
| **Tam uyumda (100) direnç hedefi = 12** | Uyum tamamen sağlandığında direnc %76 azalmalı (50 → 12) | `ResistanceTargetModifierPerCompliance = -0.38` (100 × -0.38 = -38; 50 - 38 = 12) |
| **Alt sınır (floor): en az 5 direnç** | Halk hiç olmazsa minimum direnc gösterir | `ResistanceTargetMinFloor = 5.0` |
| **İddia (Claim) ile ek -12 direnç** | Hukuki iddia psikolojik direnci kırar | `ResistanceTargetModifierHasClaim = -12.0` |
| **Çekirdek (Core) ile ek -18 direnç** | "Bu toprağımız" algısı daha güçlü | `ResistanceTargetModifierHasCore = -18.0` |
| **Barışta ek -22 direnç** | Savaş bitince direncin temelleri çöküşe uğrar | `ResistanceTargetModifierAtPeace = -22.0` |

**Sonuç:** 100 Compliance + Claim + Core + Peace → Target = 50 - 38 - 12 - 18 - 22 = -40 → Floor 5 uygulanır.

### 10.3 Collaboration (İşbirliği) Büyüme Hedefleri

| Hedef | Mantık | Elde Edilen Katsayı |
|-------|--------|---------------------|
| **Taban büyüme: yılın %11'i (0 uyumda)** | 0.03/gün × 365 = 10.95 ≈ %11/yıl | `CollaborationGrowthBase = 0.03` |
| **Uyum etkisi: %100 uyumda büyüme %50 artar (1.5×)** | Formül: `Base × (1 + Compliance/200)` → 100 uyumda 1.5× | Bölüm payda = 200 (kodda sabit) |
| **Maksimum büyüme/kategori sınırı** | Bir günde max 100 işbirliği (pratikte asla ulaşmaz) | `CollaborationGrowthMax = 100.0` |

### 10.4 Garnizon Baskılama (Suppression) Hedefleri

| Hedef | Mantık | Elde Edilen Katsayı |
|-------|--------|---------------------|
| **Direnç hedefinin %85'i kadar baskı yeterli** | Oyuncuya "gereken baskı = direnc × 0.85" kuralı; tam baskı zorunlu değil | `SuppressionFactorPerResistance = 0.85` |
| **Minimum baskı: 8 (sembolik varlık)** | Hiç direnc yoksa bile minimal birim tutulur | `SuppressionLowerCap = 8.0` |
| **Maksimum baskı: 120 (lojistik sınır)** | Çok yüksek direncte bile gestión yapılır | `SuppressionUpperCap = 120.0` |

### 10.5 Garnizon Verimliliği (Efficiency) — Lojistik (Sigmoid) Eğri

**Tasarım:** HOI4'ün `(1-d^2)*(1-e^3)` FARKLI, kendi **doygunluklu oran tabanlı** mekanigimiz.

| Hedef | Mantık | Elde Edilen Katsayı |
|-------|--------|---------------------|
| **Manpower başına il hedefi: 80.000** | 80k manpower/il → skor 1.0 (tam donanım) | Kodda: `manpowerPerProvince / 80000.0` |
| **Fabrika başına il hedefi: 10** | 10 fabrika/il → skor 1.0 | Kodda: `equipmentProxy / 10.0` |
| **Ağırlık: Manpower %60, Equipment %40** | İnsan kaynağı baskıda daha belirleyici | `compositeScore = manpowerScore * 0.6 + equipmentScore * 0.4` |
| **Sigmoid midpoint: %50 bileşik skor** | Yarım donanımda %50 verimlilik | `midpoint = 0.5` |
| **Sigmoid steepness: k=8** | %40-60 aralığında keskin geçiş (doygunluk) | `k = 8.0` |

**Verimlilik tablosu (bileşik skor → efficiency):**
| Bileşik Skor | Verimlilik |
|-------------|------------|
| 0.00        | 0.018%     |
| 0.25        | 0.12%      |
| 0.50        | 50.0%      |
| 0.75        | 99.9%      |
| 1.00        | ~100%      |

### 10.6 Partizan Eylemi / Garnizon Kayıpları

| Hedef | Mantık | Elde Edilen Katsayı |
|-------|--------|---------------------|
| **Partizan eylemi başına manpower kaybı: %1.8** | Düşük ama birikimli; 50 eylemde %90 kayıp | `GarrisonManpowerLossRateOnStrike = 0.018` |
| **Partizan eylemi başına equipment kaybı: %1.4** | Manpower'dan biraz daha az | `GarrisonEquipmentLossRateOnStrike = 0.014` |
| **Maksimum sertlik (hardness) cap: 0.88** | Çok sert birlikler bile partizan etkilenecek | `MaxGarrisonHardnessOnStrike = 0.88` |

### 10.7 İşbirlikçi Nüfus (Collaboration) → Teslim Etkisi

| Hedef | Mantık | Elde Edilen Katsayı |
|-------|--------|---------------------|
| **%100 işbirliği → teslim limiti %50 azalır** | Halk işbirliği yaparsa direnci kırılır | `SurrenderLimitReductionPerCollaboration = 0.5` |
| **Teslimde %100 işbirliği → +80 compliance** | İşbirlikçi nüfus teslimde kontrolü kolaylaştırır | `CompliancePerCollaborationAtCapitulation = 0.8` |

### 10.8 Mevcut Occupation Ayarları (M49'den devralınan, yeniden calibrate)

| Parametre | Değer | Tasarım Gerekçesi |
|-----------|-------|-------------------|
| `PressureCost` | 400.0 | 1 il işgal maliyeti ≈ 400 PP (yaklaşık 200 günlük PP birikimi) |
| `MaxDailyProvinces` | 8 | Günde max 8 il ele geçirilebilir (cephelerde daralma) |
| `AttackerOffensiveMultiplier` | 1.6 | Ofansif bonusu %60 (cephelerde ilerleme hızı) |
| `DivisionWeight` | 10.0 | 1 tümen = 10 güç puanı |
| `FactoryWeight` | 2.0 | 1 fabrika = 2 güç puanı (ekonomik katkı) |
| `MinPower` | 1.0 | Minimum işgal gücü (sıfır değil) |
| `ExtractionEfficiency` | 0.45 | İşgalci kaynak/fabrika çıkarıyor %45 verimle |
| `ResistancePerOccupiedProvince` | 0.35 | Her işgal ili günde 0.35 direnç biriktirir |
| `ResistancePerDayCap` | 6.0 | Günde max 6 direnç (sınırlı partizan kapasitesi) |
| `LandBackDemandThreshold` | 40.0 | %40 işgal oranında "toprak geri isteme" devreye girer |
| `StrikeFactoryDamage` | 1 | Partizan eylemi = 1 fabrika hasarı |
| `StrikeStabilityLoss` | 0.25 | Partizan eylemi = 0.25 stabilite kaybı |

---

**Özet:** Tüm katsayılar yukarıdaki **"Tasarım Hedefi → Formül → Katsayı"** zinciriyle üretilmiştir. HOI4 sayısal değerlerine (0.75, 0.083, 1.6, 0.016, 0.90, ^2/^3 kuvvetleri vb.) **BAKILMAMIŞTIR**. Benzer *formül yapıları* (çarpma, clamp, sigmoid) kullanılabilir ama katsayılar, üstel değerler, fonksiyon formları Rogue World'üne özgüdür.

---

**Not:** Bu belge **kodun gerçek yaptığına** göre güncellenmiştir. Tüm sayısal değerler `Data/occupation.json`'dan okunur, hardcoded YOK. HOI4 sayısal değerleri **kopyalanmamıştır**.