# İstihbarat Ağı (Intel Network) — Orijinal Tasarım

**Durum:** 📋 **TASARIM AŞAMASI** — Kod henüz yazılmamış  
**Kapsam:** `EspionageSystem` derinleştirmesi — bölge bazlı istihbarat ağı, ajans seviyesi, tespit riski  
**Kural:** Tüm isimler, rakamlar, formüller **ORJİNALDİR** — HOI4'ten sadece genel mekanik fikri alınır

---

## 1. Mevcut Sistem Özeti (M29 + M51)

| Bileşen | Dosya | Özellikler |
|---|---|---|
| **EspionageSystem** | `EspionageSystem.cs` | Casus üretimi (kültür/dil/yatkınlık), 4 görev tipi (İstihbarat/Teknoloji Hırsızlığı/Sabotaj/Propaganda), eğitim kursları, kiralık havuz, karşı-istihbarat, yakalanma riski, diplomatik sonuçlar |
| **EspionageMissionSystem** | `EspionageMissionSystem.cs` | Görev ilerlemesi, efekt uygulama (istihbarat özeti/tech kredisi/fabrika hasarı/propaganda), counter-intel yavaşlatma, misilleme |

**Mevcut test:** `--espionage-mission-test` PASS ✓

---

## 2. Tasarım Hedefleri (Design Targets)

### 2.1 Bölge Bazlı İstihbarat Ağı (Regional Intel Network)

| Hedef | Mantık | Elde Edilecek Katsayı |
|-------|--------|----------------------|
| **Bir ajans birden fazla bölgede (region) operasyon yürütebilmeli** | Coğrafi yayılma maliyeti ve odaklanma mekanizması | Bölge başına temel maliyet, odaklanma bonusu/cezası |
| **Ağ seviyesi (Network Level) 1-5 arası** | Seviye arttıkça kapsama alanı, hızı, güvenliği artar | Seviye başına: +1 bölge kapasitesi, +%15 görev hızı, -%10 tespit riski |
| **Bölge kazanımları (Network Assets): güvenli evler, yerel ajanlar, siber erişim** | Somut yatırım → ölçülebilir avantaj | Her varlık türü: maliyet, bakım, etki (ör. güvenli ev = -%20 tespit riski o bölgede) |
| **Bölgeler arası hareket maliyeti** | Ajanları taşımak zaman/maliyet alır | Mesafe bazlı: komşu bölge = 3 gün, uzak bölge = 7-14 gün |

### 2.2 Ajans Seviyesi (Agency Level) ve Kurumsal Kapasite

| Hedef | Mantık | Elde Edilecek Katsayı |
|-------|--------|----------------------|
| **Ajans seviyesi 1-5: kurumsal olgunluk** | Deneyim birikimiyle artar, başarısızlıkla azalır | Seviye 1: temel kapasite, Seviye 5: global erişim, siber ofansif |
| **Yıllık bütçe ayrımı → seviye artışı** | Oyuncu kararının sonucu | 1 seviye = ~500 PP/yıl yatırım (dengeli) |
| **Başarısız operasyonlar seviyeyi düşürür** | Risk/ödül dengesi | Kritik başarısızlık = -1 seviye, normal = -0.2 seviye |

### 2.3 Tespit Riski (Detection Risk) Mekaniği

| Hedef | Mantık | Elde Edilecek Katsayı |
|-------|--------|----------------------|
| **Temel tespit riski: göreve ve hedefe göre** | Farklı görevler farklı risk profili | İstihbarat: %5/gün, Teknoloji: %12/gün, Sabotaj: %18/gün, Propaganda: %8/gün |
| **Hedef ülkenin counter-intel seviyesi riski çarpar** | Savunma etkinliği | Counter-intel 0 = x1.0, 50 = x0.5, 100 = x0.2 |
| **Casus yatkınlığı (affinity) riski etkiler** | Kültürel yakınlık gizliliği artırır | Yatkınlık 100% = x0.5 risk, 0% = x1.5 risk |
| **Ağ varlıkları (safehouse/vpn) riski azaltır** | Yatırımın karşılığı | Güvenli ev = -%20, Siber erişim = -%15 (bölge bazında) |
| **Aşamalı alarm: Düşük/Orta/Yüksek/Kritik** | Oyuncuya net geri bildirim | Eşikler: %15/%30/%50/%75 kümülatif risk |

---

## 3. Veri Modeli (Önerilen)

```csharp
// Bölge bazlı istihbarat ağı durumu
public class IntelNetworkState
{
    public string CountryId = "";
    public int AgencyLevel = 1;              // 1-5: kurumsal olgunluk
    public double AgencyExperience = 0.0;    // Seviye atlaması için XP
    public int BudgetPP = 0;                 // Yıllık istihbarat bütçesi (PP)
    
    // Bölge ağları
    public Dictionary<string, RegionalNetwork> Networks = new(); // regionId -> RegionalNetwork
}

public class RegionalNetwork
{
    public string RegionId = "";             // Coğrafi bölge (ör. "Western_Europe")
    public int NetworkLevel = 0;             // 0-5: bu bölgedeki yerleşim derinliği
    public double NetworkProgress = 0.0;     // Sonraki seviye için ilerleme (0-1)
    
    // Kazanımlar (Assets)
    public int Safehouses = 0;               // Güvenli ev sayısı
    public int LocalAgents = 0;              // Yerel ajan sayısı
    public int CyberAccess = 0;              // Siber erişim seviyesi
    
    // Operasyonel
    public List<string> ActiveOperatives = new(); // Bu bölgedeki casus ID'leri
    public double DetectionRisk = 0.0;       // Güncel kümülatif tespit riski (0-1)
    public int DaysSinceLastDetection = 0;   // Son tespitten geçen gün
}

// Casus genişletmesi
public class Operative
{
    // ... mevcut alanlar ...
    public string CurrentRegion = "";        // Şu anki operasyon bölgesi
    public string HomeRegion = "";           // Ana bölge (yatkınlık bonusu)
    public bool IsInTransit = false;         // Bölge değişiminde
    public int TransitDaysRemaining = 0;     // Kalan varış süresi
}
```

### Config Dosyası: `Data/intel_network.json`

```json
{
  "Version": 1,
  "Settings": {
    // Ajans seviyesi
    "AgencyBaseCostPP": 500.0,
    "AgencyXPPerLevel": [0, 100, 300, 700, 1500, 3000],
    "AgencyLevelMax": 5,
    "AgencyXPPerSuccessfulOp": 10.0,
    "AgencyXPLossPerFailure": 25.0,
    "AgencyXPLossPerCriticalFailure": 100.0,
    
    // Bölge ağı
    "RegionBaseCostPP": 200.0,
    "RegionLevelMax": 5,
    "RegionXPPerLevel": [0, 50, 150, 400, 1000, 2000],
    "RegionAdjacencyTravelDays": 3,
    "RegionNonAdjacentTravelDays": 10,
    
    // Varlık maliyetleri
    "SafehouseCostPP": 100.0,
    "SafehouseMaintenancePP": 5.0,
    "SafehouseDetectionReduction": 0.20,
    "LocalAgentCostPP": 150.0,
    "LocalAgentMaintenancePP": 8.0,
    "LocalAgentSpeedBonus": 0.15,
    "CyberAccessCostPP": 300.0,
    "CyberAccessMaintenancePP": 15.0,
    "CyberAccessDetectionReduction": 0.15,
    "CyberAccessTechTheftBonus": 0.25,
    
    // Tespit riski
    "BaseDetectionRiskPerDay": {
      "Intelligence": 0.05,
      "TechTheft": 0.12,
      "Sabotage": 0.18,
      "Propaganda": 0.08
    },
    "CounterIntelRiskMultiplier": 0.008,    // CI 100 -> x0.2
    "AffinityRiskMultiplier": 1.5,          // 0% affinity -> x1.5, 100% -> x0.5
    "DetectionThresholds": [0.15, 0.30, 0.50, 0.75], // Low/Medium/High/Critical
    
    // Operasyon
    "OperationBaseDurationDays": {
      "Intelligence": 30,
      "TechTheft": 60,
      "Sabotage": 45,
      "Propaganda": 40
    },
    "OperationSuccessBaseChance": 0.65,
    "CriticalFailureThreshold": 0.05
  }
}
```

---

## 4. Formüller ve Günlük Tick Mantığı

### 4.1 Ajans Seviyesi İlerlemesi

```
AgencyExperience += SuccessfulOpsToday * XPPerSuccessfulOp
AgencyExperience -= FailuresToday * XPPerFailure
AgencyExperience -= CriticalFailuresToday * XPPerCriticalFailure

while AgencyExperience >= AgencyXPPerLevel[AgencyLevel] and AgencyLevel < AgencyLevelMax:
    AgencyLevel++
    AgencyExperience -= AgencyXPPerLevel[AgencyLevel]

if AgencyLevel > 1 and AgencyExperience < 0:
    AgencyLevel--
    AgencyExperience += AgencyXPPerLevel[AgencyLevel]
```

### 4.2 Bölge Ağı Gelişimi

```
# Günlük yatırım (bütçeden otomatik veya manuel)
if BudgetAllocatedToRegion > 0:
    NetworkProgress += BudgetAllocatedToRegion / RegionLevelCost[NetworkLevel+1]
    
    while NetworkProgress >= 1.0 and NetworkLevel < RegionLevelMax:
        NetworkLevel++
        NetworkProgress -= 1.0
        # Seviye atlamada ücretsiz 1 güvenli ev veya 1 yerel ajan
```

### 4.3 Tespit Riski Hesabı (Günlük, Aktif Operasyon İçin)

```
baseRisk = BaseDetectionRiskPerDay[MissionType]        # örn 0.12 (TechTheft)
ciMultiplier = 1.0 - (TargetCounterIntel * CounterIntelRiskMultiplier)  # 0.2-1.0
affinityMultiplier = Lerp(1.5, 0.5, OperativeAffinity / 100.0)          # 0.5-1.5
assetReduction = 1.0 - (Safehouses * SafehouseDetectionReduction + 
                        CyberAccess * CyberAccessDetectionReduction)    # min 0.1

dailyRisk = baseRisk * ciMultiplier * affinityMultiplier * Max(assetReduction, 0.1)
DetectionRisk = Min(1.0, DetectionRisk + dailyRisk)

# Alarm seviyesi
if DetectionRisk >= 0.75: Alarm = Critical
elif DetectionRisk >= 0.50: Alarm = High
elif DetectionRisk >= 0.30: Alarm = Medium
elif DetectionRisk >= 0.15: Alarm = Low
else: Alarm = None
```

### 4.4 Operasyon Sonuçlanması

```
successChance = OperationSuccessBaseChance
              + (OperativeSkill / 100.0) * 0.25
              + (NetworkLevel / RegionLevelMax) * 0.15
              - DetectionRisk * 0.30

roll = DeterministicRNG.NextDouble()
if roll < CriticalFailureThreshold:
    Result = CriticalFailure
elif roll < successChance:
    Result = Success
else:
    Result = Failure

# Sonuç etkileri
if Success:     AgencyXP += XPPerSuccess; NetworkXP += RegionXPPerSuccess
if Failure:     AgencyXP -= XPPerFailure; DetectionRisk += 0.15
if Critical:    AgencyXP -= XPPerCritical; AgencyLevel--; DetectionRisk = 1.0; 
                DiplomaticIncident()
```

---

## 5. Mevcut Kodla Entegrasyon Noktaları

| Mevcut Sistem | Entegrasyon Türü | Açıklama |
|---|---|---|
| `EspionageSystem` | **Genişletme** | Operative sınıfına `CurrentRegion`, `HomeRegion`, `IsInTransit` alanları eklenecek. Görev atama `RegionNetwork` kontrolünden geçecek. |
| `EspionageMissionSystem` | **Genişletme** | `DetectionRisk` günlük tick'te artacak. Operasyon sonucu `AgencyLevel` ve `NetworkLevel` etkileyecek. |
| `EspionageSystem.Casus` | **Koruma** | Mevcut yatkınlık/egitim/kiralık havuz sistemi aynen kalır, sadece `Region` boyutu eklenir. |
| `CountryDatabase` | **Yeni alan** | `IntelAgencyLevel`, `IntelBudgetPP`, `IntelNetworks` (serialize edilecek). |
| `SaveSystem` | **Yeni DTO** | `IntelNetworkSave` / `IntelNetworkEntry` / `RegionalNetworkEntry` eklenecek. |
| `GameManager.ResetForNewGame` | **Kanca** | `IntelNetworkSystem.ResetForNewGame()` çağrılacak. |
| `GameManager.DailyTick` | **Kanca** | `IntelNetworkSystem.DailyTick(currentDay)` çağrılacak. |
| `--espionage-mission-test` | **Genişletme** | Yeni test: `--intel-network-test` (bölge ağı kurma, seviye atlama, tespit riski, save/load A==B). |

---

## 6. Test Planı (`--intel-network-test`)

| Adım | Açıklama | Kriter |
|---|---|---|
| 1 | Ajans seviyesi 1 → 2 (yıl içi bütçe ile) | XP birikimi, seviye atlaması deterministik |
| 2 | Bölge ağı kurma (Western Europe) | NetworkLevel 0→1, güvenli ev otomatik |
| 3 | Casus atama bölgeye, transit süresi | 3 gün komşu, 10 gün uzak |
| 4 | TechTheft operasyonu, tespit riski hesaplama | Günlük risk artışı, alarm seviyeleri |
| 5 | Başarılı operasyon → XP kazancı, seviye etkisi | AgencyXP, NetworkXP artışı |
| 6 | Başarısız operasyon → XP kaybı, risk artışı | AgencyXP azalması, DetectionRisk +0.15 |
| 7 | Kritik başarısızlık → seviye düşüş, diplomatik incident | AgencyLevel--, WorldTension artışı |
| 8 | Save/Load A==B (modern_world) | Tüm network state birebir yüklenir |
| 9 | Save/Load A==B (historical_1936) | Senaryo bağımsız determinizm |
| 10 | Determinizm: aynı seed, iki koşu birebir aynı | Run1 == Run2 tüm network state için |

---

## 7. UI Gösterimi (Gelecek)

| Panel/Tooltip | Gösterilecek Bilgi | Etiket |
|---|---|---|
| EspionagePanel → Network Tab | Ajans Seviyesi, XP, Bütçe | "Kurumsal Kapasite" |
| Bölge listesi | NetworkLevel, Varlıklar (Safehouse/Agent/Cyber), Risk | "Tahmini" (proxy) |
| Operasyon detayı | Günlük tespit riski, alarm seviyesi, başarı şansı | "Tahmini" |
| Casus detayı | Atanmış bölge, transit durumu | Gerçek (state-based) |

---

## 8. Lisans ve Orijinallik

- **Mekanik fikir:** "İstihbarat ağı kurma, bölge bazlı yayılma, tespit riski yönetimi" — genel strateji oyunu tropları, serbest.
- **Tüm sayısal değerler, formül yapıları, katsayı isimleri, eşikler:** Rogue World orijinal tasarımı, **HOI4 sayısal değerlerine bakılmamıştır**.
- **Tasarım yöntemi:** Önce "Hedef cümlesi" → sonra "Mantık" → en son "Katsayı" (Design Targets tablolarında belgelenmiştir).

---

## 9. Dosya Listesi (Yeni / Değişen)

| Dosya | Tür | Açıklama |
|---|---|---|
| `Data/intel_network.json` | Yeni | Config dosyası (yukarıdaki şema) |
| `Scripts/IntelNetworkSystem.cs` | Yeni | Ana sistem: AgencyLevel, RegionalNetworks, DailyTick, Save/Load |
| `Scripts/EspionageSystem.cs` | Değişen | Operative genişletmesi, görev atama entegrasyonu |
| `Scripts/EspionageMissionSystem.cs` | Değişen | DetectionRisk tick, operasyon sonucu Agency/Network XP |
| `Scripts/SaveSystem.cs` | Değişen | IntelNetworkSave DTO'ları |
| `Scripts/GameManager.cs` | Değişen | ResetForNewGame, DailyTick kancaları, `--intel-network-test` hook |
| `Scripts/IntelNetworkTest.cs` | Yeni | Test kancağı (yukarıdaki plan) |

---

## 10. Kalan / Sonraki Adımlar

- [ ] `Data/intel_network.json` oluşturup config değerlerini yaz
- [ ] `IntelNetworkSystem.cs` iskeleti (state, config yükleme, save/load)
- [ ] `EspionageSystem` / `EspionageMissionSystem` entegrasyonu
- [ ] `GameManager` kancaları ve test hook'u
- [ ] `--intel-network-test` PASS
- [ ] `--save-load-test` her iki senaryo A==B
- [ ] UI: EspionagePanel'e Network sekmesi

---

**Not:** Bu belge **tasarım aşamasındadır**. Kod yazılmadan önce tasarım hedefleri ve formüller onaylanmalıdır. Tüm sayısal değerler `Data/intel_network.json`'dan okunacak, kodda hardcoded YOK.