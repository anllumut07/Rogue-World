# Occupation & Compliance System — Derinleştirme Tasarımı

**Durum:** Mevcut `OccupationSystem.cs` + `ResistanceSystem.cs` işlevsel (`--occupation-test`, `--resistance-test` PASS)  
**Hedef:** Orijinal **uyum (compliance)** değeri, **garnizon baskılama (suppression)** formülü, **işbirlikçi nüfus (collaboration)**, entegrasyon  
**Kural:** Tüm isimler, rakamlar, formüller **ORJİNALDİR** — HOI4'ten sadece genel mekanik fikri alınır

> ⚠️ **BU BELGEDEKİ TÜM SAYILAR ORİJİNALDİR, BALANCE TESTLERİYLE AYARLANACAK**  
> HOI4 sayısal değerleri (0.75, 0.083, 1.6, 0.016, 0.90, ^2/^3 kuvvetleri vb.) **KOPYALANMAMIŞTIR**.  
> Formül *yapıları* (ör. "direnci bir katsayıyla çarpıp clamp'e sokmak", "eksikliklerin kuvvet fonksiyonlarıyla çarpımı") benzer olabilir ama katsayılar, üstel değerler, fonksiyon formları **Rogue World'üne özgüdür** ve `Data/occupation.json` / `formulas.json` üzerinden calibrate edilecektir.

---

## 1. Mevcut Sistem Özeti

| Bileşen | Dosya | Özellikler |
|---|---|---|
| **OccupationSystem** | `OccupationSystem.cs` | Baskı tabanlı il ele geçirme, `PressureCost`, `MaxDailyProvinces`, `ExtractionEfficiency`, `ResistancePerOccupiedProvince`, `ResistancePerDayCap`, `LandBackDemandThreshold`, disrupted resource tracking, save/load |
| **ResistanceSystem** | `ResistanceSystem.cs` | Birikimli baskı (accumulated), kültür uyumsuzluğu (culture mismatch), özerklik rahatlaması, partizan eylemi (fabrika hasarı/stabilite kaybı), occupation resistance (M49.3), save/load |
| **Entegrasyon** | `ProvinceManager`, `ProvinceOwnershipSystem`, `CountryData`, `WarSystem`, `PeaceConferenceSystem` | İşgal kaydı → pre-war owner tutma, barışta il devri, compliance discount |

**Eksikler (kendi tasarımımıza göre):**
- ❌ **Compliance (Uyum) değeri** — ayrı bir state variable, büyüme/çürüme formülü, max compliance'da dengeleyici decay
- ❌ **Garnizon Baskılama (Suppression) formülü** — direncin bir fonksiyonu olarak hesaplanan gereken baskın, garnizon verimliliği (eksiklik tabanlı)
- ❌ **İşbirlikçi Nüfus (Collaboration)** — işbirliği değeri, teslim limitini etkiler, teslimde compliance'a dönüşür
- ❌ **Compliance → Resistance etkisi** — uyum arttıkça direncin hedef değerini düşürür
- ❌ **Barış/İddia/Çekirdek bonusları** — compliance büyümesinde claim/peace/core bonusları

---

## 2. Veri Modeli Genişletmesi

### 2.1 OccupationRecord — Yeni Alanlar

```csharp
// OccupationSystem.cs içine eklenecek
public class Occupation
{
    // Mevcut alanlar...
    public string ProvinceId = "";
    public string OccupierId = "";
    public string PreWarOwnerId = "";
    public string WarKey = "";
    public long Day = 0;
    public int DisruptedCiv = 0;
    public int DisruptedMil = 0;
    public int DisruptedDock = 0;
    // ... diğer disrupted resource alanları

    // === YENİ: Compliance & Collaboration ===
    public double Compliance = 0.0;           // 0-100, uyum değeri
    public double Collaboration = 0.0;        // 0-100, işbirliği değeri
    public long LastComplianceTick = 0;       // son compliance güncelleme günü
    public long LastCollaborationTick = 0;    // son collaboration güncelleme günü
}
```

### 2.2 OccupationSettings — Parametreler (Data/occupation.json)

```json
{
  "Version": 2,
  "Settings": {
    // Mevcut...
    "PressureCost": 400,
    "MaxDailyProvinces": 8,
    "ExtractionEfficiency": 0.45,
    "ResistancePerOccupiedProvince": 0.35,
    "ResistancePerDayCap": 6.0,
    "LandBackDemandThreshold": 40.0,
    "StrikeFactoryDamage": 1,
    "StrikeStabilityLoss": 0.25,

    // === YENİ: Compliance (Uyum) ===
    "ComplianceGrowthBase": 0.0,              // Günlük baz büyüme (config)
    "ComplianceGrowthMin": -100.0,
    "ComplianceGrowthMax": 100.0,
    "ComplianceGrowthAtPeace": 0.0,           // Barışta bonus (config)
    "ComplianceGrowthHasClaim": 0.0,          // İddia bonusu (config)
    "ComplianceGrowthHasCore": 0.0,           // Çekirdek toprak bonusu (config)
    "ComplianceDecayAtMax": 0.0,              // Max compliance'da dengeleyici decay (config, negatif)
    "ComplianceDecayPerExileLegitimacy": 0.0, // Exil legitimacy → decay (config, negatif)

    // === YENİ: Resistance Target Modifiers (Compliance etkisi) ===
    "ResistanceTargetBase": 0.0,              // Baz direnç hedefi (config)
    "ResistanceTargetModifierPerCompliance": 0.0, // Her % compliance → direnç hedefi değişimi (config, negatif)
    "ResistanceTargetModifierHasClaim": 0.0,  // İddia etkisi (config, negatif)
    "ResistanceTargetModifierHasCore": 0.0,   // Çekirdek etkisi (config, negatif)
    "ResistanceTargetModifierAtPeace": 0.0,   // Barış etkisi (config, negatif)
    "ResistanceTargetMinFloor": 0.0,          // Alt taban (config)

    // === YENİ: Collaboration (İşbirliği) ===
    "CollaborationGrowthBase": 0.0,           // Günlük baz büyüme (config)
    "CollaborationGrowthMax": 100.0,
    "SurrenderLimitReductionPerCollaboration": 0.0, // Her % collaboration → teslim limiti azaltma (config)
    "CompliancePerCollaborationAtCapitulation": 0.0, // Teslimde collaboration → compliance (config)

    // === YENİ: Garrison Suppression (Garnizon Baskılama) ===
    "SuppressionFactorPerResistance": 0.0,    // Direnç birimi başına gereken baskın katsayısı (config)
    "SuppressionLowerCap": 0.0,               // Alt limit (config)
    "SuppressionUpperCap": 0.0,               // Üst limit (config)
    "GarrisonManpowerEfficiencyExponent": 0.0, // Manpower eksiklik üstel katsayısı (config)
    "GarrisonEquipmentEfficiencyExponent": 0.0, // Equipment eksiklik üstel katsayısı (config)
    "GarrisonManpowerLossRateOnStrike": 0.0,  // Partizan eyleminde manpower kayıp oranı (config)
    "GarrisonEquipmentLossRateOnStrike": 0.0, // Partizan eyleminde equipment kayıp oranı (config)
    "MaxGarrisonHardnessOnStrike": 0.0        // Hardness üst limiti (hasar her zaman olsun) (config)
  }
}
```

### 2.3 Save/Load DTO (SaveSystem.cs)

```csharp
public class OccupationSaveData
{
    public OccupationEntry[] Entries;
}

public class OccupationEntry
{
    public string ProvinceId;
    public string OccupierId;
    public string PreWarOwnerId;
    public string WarKey;
    public long Day;
    // Mevcut disrupted alanlar...
    public double Compliance;
    public double Collaboration;
    public long LastComplianceTick;
    public long LastCollaborationTick;
}
```

---

## 3. Formüller ve Günlük Tick Mantığı

### 3.1 Compliance (Uyum) Büyümesi — Günlük

**Formül Yapısı:**
```
growth = BaseGrowth
       + (AtPeace ? PeaceBonus : 0)
       + (HasClaim ? ClaimBonus : 0)
       + (HasCore ? CoreBonus : 0)
       + ExileLegitimacy × ExileDecayFactor
       + (Compliance > Threshold ? MaxDecayFactor : 0)

growth = Clamp(growth, GrowthMin, GrowthMax)
Compliance = Clamp(Compliance + growth, 0, 100)
```

**Not:** Tüm bonus/decay katsayıları (`PeaceBonus`, `ClaimBonus`, `CoreBonus`, `ExileDecayFactor`, `MaxDecayFactor`, `Threshold`) `Data/occupation.json`'dan okunur. `BaseGrowth` varsayılan 0'dır; balance calibrate edilecektir.

### 3.2 Collaboration (İşbirliği) Büyümesi — Günlük

**Formül Yapısı:**
```
growth = BaseGrowth + IntelligenceBonus + PropagandaBonus + DiplomaticPressureBonus
growth = Clamp(growth, 0, GrowthMax)
Collaboration = Clamp(Collaboration + growth, 0, 100)
```

**Not:** `IntelligenceBonus` vb. gelecek `IntelligenceSystem` operatifleri tarafından eklenecek. `BaseGrowth` config'ten okunur.

### 3.3 Resistance Target (Direnç Hedefi) Hesabı — Compliance Etkisi

**Formül Yapısı:**
```
target = ResistanceTargetBase
       + Compliance × ComplianceModifier
       + (HasClaim ? ClaimModifier : 0)
       + (HasCore ? CoreModifier : 0)
       + (AtPeace ? PeaceModifier : 0)

target = Max(target, MinFloor)
```

**Not:** `ComplianceModifier` negatiftir (uyum arttıkça hedef düşer). Tüm modifierlar config'ten okunur.

### 3.4 Garnizon Baskılama (Suppression) Formülü

**Formül Yapısı:**
```
needed = Resistance × SuppressionFactorPerResistance
needed = Clamp(needed, SuppressionLowerCap, SuppressionUpperCap)
```

**Not:** `SuppressionFactorPerResistance` config'ten okunur (HOI4'ten farklı bir katsayı olacak). Lower/Upper cap config'ten.

### 3.5 Garnizon Verimliliği (Efficiency) — Eksiklik Tabanlı

**Formül Yapısı:**
```
manpowerDeficiency = Clamp(1 - currentManpower / requiredManpower, 0, 1)
equipDeficiency    = Clamp(1 - currentEquipment / requiredEquipment, 0, 1)

efficiency = (1 - manpowerDeficiency ^ ManpowerExponent)
           × (1 - equipDeficiency ^ EquipmentExponent)
```

**Not:** `ManpowerExponent` ve `EquipmentExponent` config'ten okunur (tamsayı olmak zorunda değil, reel olabilir). Bu Rogue World'üne özgü bir parametreleşmedir.

### 3.6 Partizan Eylemi Hasarı (Garnizon Kayıpları)

**Formül Yapısı:**
```
effectiveHardness = Min(template.Hardness, MaxHardnessOnStrike)

manpowerLost = template.Manpower × ManpowerLossRate × (1 - effectiveHardness)
manpowerLost = Min(manpowerLost, template.Manpower)

equipLost = template.Equipment × EquipmentLossRate × (1 - effectiveHardness)
equipLost = Min(equipLost, template.Equipment)
```

**Not:** `ManpowerLossRate`, `EquipmentLossRate`, `MaxHardnessOnStrike` config'ten okunur.

---

## 4. İşbirlikçi Nüfus (Collaboration) ve Teslim Etkisi

### 4.1 Teslim Limiti (Surrender Limit) Azaltma

**Formül Yapısı:**
```
baseLimit = BaseSurrenderLimit (config)
avgCollaboration = GetAverageCollaboration(countryId)

reducedLimit = baseLimit × (1 - avgCollaboration × SurrenderReductionPerCollaboration)
reducedLimit = Max(reducedLimit, MinSurrenderLimit)
```

**Not:** `SurrenderReductionPerCollaboration` config'ten okunur. `BaseSurrenderLimit` ve `MinSurrenderLimit` `Data/casus_belli.json` veya `Data/country.json`'dan gelir.

### 4.2 Teslimde Collaboration → Compliance Dönüşümü

**Formül Yapısı:**
```
if (Collaboration > 0)
{
    gainedCompliance = Collaboration × CompliancePerCollaborationAtCapitulation
    Compliance = Min(100, Compliance + gainedCompliance)
    Collaboration = 0
}
```

**Not:** `CompliancePerCollaborationAtCapitulation` config'ten okunur.

---

## 5. Entegrasyon Noktaları

| Sistem | Entegrasyon |
|---|---|
| `OccupationSystem` | Ana koordinatör: `DailyTickCompliance`, `DailyTickCollaboration`, `GetRequiredSuppression`, `GetGarrisonEfficiency`, save/load |
| `ResistanceSystem` | `DailyTick` içinde `occupation.Compliance` okur → `ResistanceTarget` hesaplar |
| `ProvinceManager` | İşgal kaydı oluştururken `Compliance=0, Collaboration=0` başlatır |
| `PeaceConferenceSystem` | `ApplyTerm(Annex/Puppet/Liberate)` → collaboration→compliance dönüşümü, `GetSurrenderLimit` collaboration etkisiyle |
| `CasusBelliSystem` | Teslim kontrolünde `GetSurrenderLimit()` collaboration etkisiyle çağrılır |
| `IntelligenceSystem` (gelecek) | Operatif "Control Trade", "Propaganda", "Diplomatic Pressure" → hedef province `CollaborationBonus` artırır |
| `CountryAI` | Garnizon dağıtımı: `GetRequiredSuppression`, `GetGarrisonEfficiency` kullanır |
| `SaveSystem` | `OccupationSaveData` DTO'ya `Compliance`, `Collaboration`, `LastComplianceTick`, `LastCollaborationTick` |
| `GameManager.ResetForNewGame()` | `OccupationSystem.Reset()` çağrılır |
| `SaveLoadTest.BuildSummaryCore()` | `occupation_compliance_avg`, `occupation_collaboration_avg`, `garrison_suppression_needed_total`, `garrison_efficiency_avg` hash'e katkı |

---

## 6. JSON Veri Dosyası (Data/occupation.json) — Şema

```json
{
  "Version": 2,
  "Settings": {
    "PressureCost": 400,
    "MaxDailyProvinces": 8,
    "ExtractionEfficiency": 0.45,
    "ResistancePerOccupiedProvince": 0.35,
    "ResistancePerDayCap": 6.0,
    "LandBackDemandThreshold": 40.0,
    "StrikeFactoryDamage": 1,
    "StrikeStabilityLoss": 0.25,

    "ComplianceGrowthBase": 0.0,
    "ComplianceGrowthMin": -100.0,
    "ComplianceGrowthMax": 100.0,
    "ComplianceGrowthAtPeace": 0.0,
    "ComplianceGrowthHasClaim": 0.0,
    "ComplianceGrowthHasCore": 0.0,
    "ComplianceDecayAtMax": 0.0,
    "ComplianceDecayPerExileLegitimacy": 0.0,

    "ResistanceTargetBase": 0.0,
    "ResistanceTargetModifierPerCompliance": 0.0,
    "ResistanceTargetModifierHasClaim": 0.0,
    "ResistanceTargetModifierHasCore": 0.0,
    "ResistanceTargetModifierAtPeace": 0.0,
    "ResistanceTargetMinFloor": 0.0,

    "CollaborationGrowthBase": 0.0,
    "CollaborationGrowthMax": 100.0,
    "SurrenderLimitReductionPerCollaboration": 0.0,
    "CompliancePerCollaborationAtCapitulation": 0.0,

    "SuppressionFactorPerResistance": 0.0,
    "SuppressionLowerCap": 0.0,
    "SuppressionUpperCap": 0.0,
    "GarrisonManpowerEfficiencyExponent": 0.0,
    "GarrisonEquipmentEfficiencyExponent": 0.0,
    "GarrisonManpowerLossRateOnStrike": 0.0,
    "GarrisonEquipmentLossRateOnStrike": 0.0,
    "MaxGarrisonHardnessOnStrike": 0.0
  }
}
```

> **Not:** Tüm değerler **0** placeholder olarak verilmiştir. Gerçek değerler `formulas.json` / `balance.yaml` calibrasyon sonrası `--balance-test` ve `--occupation-compliance-test` ile belirlenecektir.

---

## 7. Determinizm ve Save/Load

### 7.1 Deterministik Garantiler

- Compliance/Collaboration büyümesi: **RNG YOK** — tam formül tabanlı, `currentDay` ve `occupation` state'ine bağlı
- Garnizon verimliliği: `Math.Pow` deterministik (üstel config'ten okunur)
- Partizan eylemi hedef seçimi: `OrderBy(id).ToList()[0]` — deterministik
- Hardness cap: Sabit config `MaxGarrisonHardnessOnStrike`

### 7.2 Save/Load Doğrulama

```csharp
// SaveLoadTest.BuildSummaryCore() içine eklenecek
summary.Add("occupation_compliance_avg", _occupations.Values.Average(o => o.Compliance));
summary.Add("occupation_collaboration_avg", _occupations.Values.Average(o => o.Collaboration));
summary.Add("garrison_suppression_needed_total", _occupations.Values.Sum(o => GetRequiredSuppression(o.ProvinceId)));
summary.Add("garrison_efficiency_avg", _occupations.Values.Average(o => GetGarrisonEfficiency(o.ProvinceId)));
```

### 7.3 Test Planı (`--occupation-compliance-test`)

```csharp
private void RunOccupationComplianceTest()
{
    // 1. Savaş başlat (DEU vs POL), DEU işgal etsin
    // 2. N gün ilerlet → compliance büyümesi/azalması doğrula (config değerlerine göre)
    // 3. Garnizon kur: template manpower/equipment %X → efficiency hesapla (exponent config'ten)
    // 4. Partizan eylemi tetikle → garnizon kayıpları = template × LossRate × (1-hardness)
    // 5. Collaboration %Y yap → surrender limit = base × (1 - Y × ReductionPerCollab)
    // 6. Teslim et → collaboration → compliance dönüşümü doğrula
    // 7. Save → Load → A==B (hash karşılaştırması)
    // 8. Determinizm: aynı seed ile 2 koşu → birebir aynı compliance/collaboration/efficiency değerleri
}
```

---

## 8. Dosya Değişiklikleri Özeti

| Dosya | Değişiklik Türü |
|---|---|
| `Data/occupation.json` | Version 2, yeni compliance/collaboration/garrison parametreleri (hepsi 0 placeholder) |
| `Scripts/OccupationSystem.cs` | `Occupation` class genişletme, `DailyTickCompliance`, `DailyTickCollaboration`, `GetRequiredSuppression`, `GetGarrisonEfficiency`, save/load DTO güncelleme |
| `Scripts/ResistanceSystem.cs` | `DailyTick` içinde `occupation.Compliance` → `ResistanceTarget` etkisi |
| `Scripts/PeaceConferenceSystem.cs` | `FinishWar`/`EndWar` → collaboration→compliance dönüşümü, `GetSurrenderLimit` collaboration etkisi |
| `Scripts/CasusBelliSystem.cs` | `GetSurrenderLimit` collaboration etkisi |
| `Scripts/SaveSystem.cs` | `OccupationSaveData` DTO genişletme |
| `Scripts/GameManager.cs` | `ResetForNewGame`, `BuildSummaryCore`, `--occupation-compliance-test` |

---

## 9. İş Yükü Tahmini

| Bileşen | Gün |
|---|---|
| JSON şeması / parametreler (placeholder 0) | 0.5 |
| Compliance/Collaboration daily tick (config-driven) | 1.5 |
| Garnizon suppression/efficiency formülleri (config-driven exponent) | 1 |
| Partizan eylemi hasarı (hardness cap config) | 0.5 |
| Collaboration → surrender limit / capitulation | 1 |
| Resistance target compliance etkisi | 0.5 |
| Save/Load DTO / test / determinizm | 1.5 |
| **Toplam** | **~6.5 gün** |

---

## 10. UI Gereksinimleri (Gelecek)

| Panel | Özellik |
|---|---|
| **Occupation Panel** (yeni/genişletme) | Province listesi: Compliance % (bar), Collaboration % (bar), Resistance % (bar), Garnizon baskın ihtiyacı vs. mevcut, Verimlilik % |
| **Province Tooltip** (harita hover) | Compliance, Collaboration, Resistance, Garnizon durumu |
| **Country UI** | Ortalama compliance/collaboration, toplam garnizon baskın kapaklığı |

**Blender Asset İhtiyacı:** Yok (mevcut UI bileşenleri yeterli)

---

**Not:** Bu belge `OccupationSystem.cs` ve `ResistanceSystem.cs` **mevcut olduğu varsayımıyla** yazılmıştır. Sıfırdan yazım **değil**, mevcut sistemlerin derinleştirmesidir. Tüm sayısal değerler **0 placeholder**; Rogue World dengesi için `formulas.json` / `balance.yaml` calibrasyon sonrası `--balance-test` ve `--occupation-compliance-test` ile belirlenecektir. HOI4 sayısal değerleri **kopyalanmamıştır**.