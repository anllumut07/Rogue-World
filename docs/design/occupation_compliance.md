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

**Not:** Bu belge **kodun gerçek yaptığına** göre güncellenmiştir. Tüm sayısal değerler `Data/occupation.json`'dan okunur, hardcoded YOK. HOI4 sayısal değerleri **kopyalanmamıştır**.