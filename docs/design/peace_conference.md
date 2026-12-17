# Peace Conference System — Derinleştirme Tasarımı

**Durum:** Mevcut `PeaceConferenceSystem.cs` + `PeaceConferencePanel.cs` işlevsel (`--peace-conference-test` PASS)  
**Hedef:** HOI4 tarzı contest/teklif mekanizması, zamanlı efektler, gelişmiş AI pazarlığı eklemek  
**Kural:** Tüm isimler, rakamlar, formüller **ORJİNALDİR** — HOI4'ten sadece genel mekanik fikri alınır

---

## 1. Mevcut Sistem Özeti

| Bileşen | Dosya | Özellikler |
|---|---|---|
| **Core** | `PeaceConferenceSystem.cs` | 6 talep türü (Province, Annex, Puppet, Liberate, Reparations, Demilitarize), maliyet = BaseCost + CostPerUnit × Units, puan bütçesi, max 4 talep/deal, işgal-doğrulama, beyaz barış |
| **UI** | `PeaceConferencePanel.cs` | Talep listesi, maliyet gösterimi, puan bütçesi, onay/ret, beyaz barış butonu |
| **AI** | `CountryAI.cs` | `SuggestTerm` — puanı yeten en pahalı tek teklifi önerir (basit) |
| **Entegrasyon** | `WarSystem`, `OccupationSystem`, `ProvinceOwnershipSystem`, `DiplomacySystem`, `CasusBelliSystem`, `VictorySystem`, `ReleasableSystem` | Talep uygulama → il devri, fabrika/PP transferi, kapitülasyon, ateşkes, ilişki yumuşaması |

**Eksikler (HOI4 referansına göre):**
- ❌ **Contest / Refund mekanizması** — Birden fazla ülke aynı il için teklif verirse turn-based bidding, geri ödeme (refund) katsayıları
- ❌ **Zamanlı efektler (Timed Effects)** — Askerîsiz bölge (5 yıl), savaş tazminatı (5 yıl), kaynak hakları (5 yıl), endüstri demontajı — süre bitince etkisi kalkar
- ❌ **Kategori bazlı talep gruplandırma** — occupation/ideology/is_core/core_of_ally/has_claim/defensive_war/treaties/belonged_to_someone_else/events_or_focuses/continuous_political_action — UI filtreleme ve AI önceliği için
- ❌ **Gelişmiş AI pazarlık stratejisi** — Çoklu talep planlama, rakip tekliflerine karşı contest, ideoloji/claim/çekirdek/toprak önceliği, faction paylaşımı
- ❌ **Peace score distribution** — Kazananlar arası puan dağıtım sırası (turn-based), minor boost, contested refund factor per round
- ❌ **Truce / Capitulation etkileşimi** — Beyaz barış vs kapitülasyon ayrımı, truce süresi, capitulation bonus score

---

## 2. Veri Modeli Genişletmesi

### 2.1 Talep Tanımı (TermDefinition) — Yeni Alanlar

```json
{
  "Id": "demilitarize_zone",
  "Label": "Askerîsiz Bölge",
  "Kind": "timed_effect",
  "BaseCost": 50,
  "CostPerUnit": 10,
  "MaxUnits": 10,
  "RequiresScoreAtLeast": 20,
  "TensionCost": 0.2,
  "Category": "occupation",
  "TimedEffect": {
    "DurationDays": 1825,
    "EffectType": "demilitarize",
    "Description": "İl 5 yıl askerîsiz bölge statüsünde kalır; fabrika inşası ve askerî birlik konulamaz"
  }
}
```

**Yeni alanlar:**
| Alan | Tip | Açıklama |
|---|---|---|
| `Category` | string | Talep kategorisi (UI filtreleme, AI önceliği) |
| `TimedEffect` | object/null | `null` = kalıcı; dolu = zamanlı etki (süre, etki tipi, açıklama) |
| `Contestable` | bool | Başka ülke de talep edebilir mi? (varsayılan true) |
| `RefundFactor` | double[] | Contest sonrası geri ödeme katsayıları per round (örn. `[1.0, 0.92, 0.84, 0.76]`) |

### 2.2 LimitsDefinition — Yeni Alanlar

```json
{
  "MinScoreForAnyDemand": 10,
  "MaxTermsPerDeal": 4,
  "LiberateRemovesOverflow": true,
  "PeaceScoreDistribution": [0.2, 0.2, 0.2, 0.2, 0.2],
  "MinorBoostFraction": 0.05,
  "ContestRefundFactor": [1.0, 0.92, 0.84, 0.76],
  "PeaceCostFactorContestedBid": 1.20,
  "PeaceCostFactorUncontestedBidMin": 1.15,
  "PeaceCostFactorUncontestedBidMax": 1.60,
  "PeaceCostFactorUncontestedBidStep": 0.15,
  "PeaceCostFactorComplianceSteps": [[0, 1.0], [30, 0.9], [70, 0.8]]
}
```

### 2.3 DealResult — Yeni Alanlar

```csharp
public class DealResult
{
    // Mevcut alanlar...
    public List<ContestedResult> Contested { get; } = new();
    public List<TimedEffectInstance> TimedEffects { get; } = new();
    public Dictionary<string, int> ScoreDistribution { get; } = new(); // countryId -> earned score
}
```

### 2.4 Zamanlı Etki Örneği (TimedEffectInstance)

```csharp
public class TimedEffectInstance
{
    public string TermId = "";           // hangi talep
    public string ProvinceId = "";       // hedef il (province/state bazlı)
    public string EffectType = "";       // "demilitarize" | "reparations" | "resource_rights" | "dismantle_industry"
    public long EndDay = 0;              // CurrentDay + DurationDays
    public Dictionary<string, object> Parameters = new(); // etki parametreleri
}
```

---

## 3. Contest / Teklif Mekaniği

### 3.1 Temel Akış

```
1. Barış konferansı başlar → Kazananlar listesi (war score sırası)
2. Her tur (turn):
   a. Her kazanan bir talep seçer (veya pas geçer)
   b. Talep "Contestable" ise ve hedef il/ülke için birden fazla kazanan talep verdiyse → CONTEST
   c. Contest çözümü:
      - En yüksek teklif (Units × CostPerUnit + BaseCost) kazandıran alır
      - Diğerleri REFUND alır: RefundFactor[round] × harcadıkları puan
      - Kazananın maliyeti: PeaceCostFactorContestedBid (1.20) çarpımı
   d. Contest olmayan (tek teklif) talep:
      - Maliyet normal
      - Her tur bekletilirse (uncontested): CostPerUnit × PeaceCostFactorUncontestedBidStep artar (min/max clamp)
3. Puan bütçesi: PeaceScoreDistribution[turn] × TotalScore
4. MaxTermsPerDeal veya puan biterse bitirir
```

### 3.2 Contest Refund Formülü

```csharp
// Round 0 (ilk contest): %100 geri
// Round 1: %92 geri
// Round 2: %84 geri
// Round 3+: %76 geri

refund = spent_score * ContestRefundFactor[Math.Min(round, ContestRefundFactor.Length - 1)];
```

### 3.3 Maliyet Çarpanları

| Durum | Çarpan | Açıklama |
|---|---|---|
| Normal (tek teklif, ilk tur) | 1.0 | BaseCost + CostPerUnit × Units |
| Contested (birden fazla teklif) | `PeaceCostFactorContestedBid` (1.20) | Kazanan öder |
| Uncontested (tek teklif, bekletme) | `PeaceCostFactorUncontestedBidMin` (1.15) → +`Step` (0.15) per tur, max `Max` (1.60) | Her tur bekletince maliyet artar |
| Compliance discount (il işgalcide) | `PeaceCostFactorComplianceSteps` | 0-30% compliance: 1.0, 30-70%: 0.9, 70%+: 0.8 |

---

## 4. Zamanlı Etkiler (Timed Effects)

### 4.1 Etki Tipleri

| EffectType | Süre | Açıklama | Uygulama |
|---|---|---|---|
| `demilitarize` | 5 yıl (1825 gün) | İl askerîsiz bölge: askeri fabrika inşası/bölük konma yasak, mevcut askeri fabrikalar devre dışı | `ProvinceManager`/`BuildingSystem` hook — inşaa engelle, askeri fabrika çıktısını 0'la |
| `reparations` | 5 yıl | Yıllık sivil fabrika çıktısının %50'si kazanan transferi | `DailyTick` → her yıl `CountryData.CivFactories` transferi |
| `resource_rights` | 5 yıl | İl kaynak çıktısının %75'i kazananına gider | `ProvinceEconomySystem` hook — kaynak üretim payı yönlendirme |
| `dismantle_industry` | Kalıcı (anında) | İldeki askeri fabrikalar sepetlenir | `ApplyTerm` anında `BuildingSystem.RemoveFactory` |

### 4.2 Veri Yapısı ve Yürütme

```csharp
// PeaceConferenceSystem içine eklenecek
private static readonly List<TimedEffectInstance> _activeTimedEffects = new();

public static void DailyTickTimedEffects(long currentDay)
{
    var expired = _activeTimedEffects.Where(e => e.EndDay <= currentDay).ToList();
    foreach (var e in expired)
    {
        RemoveTimedEffect(e);
        _activeTimedEffects.Remove(e);
    }
    // Yıllık tazminat/transfer için yıl başı kontrolü
    if (currentDay % 360 == 0) ProcessYearlyReparations(currentDay);
}
```

### 4.3 Save/Load

```csharp
// SaveSystem.PeaceConferenceSaveData'a ekle
public TimedEffectInstance[] ActiveTimedEffects;
```

---

## 5. AI Pazarlık Stratejisi (Gelişmiş)

### 5.1 Mevcut Basit AI (`SuggestTerm`)

```csharp
// Şu an: puanı yeten en pahalı tek teklif
```

### 5.2 Yeni Strateji: `PlanDeal(War, winnerId, allWinners)`

```csharp
public class AIDealPlan
{
    public List<Demand> Demands = new();
    public double ExpectedScoreSpent = 0;
    public Dictionary<string, int> ContestedProvinces = new(); // provinceId -> expected contest round
}

public static AIDealPlan PlanDeal(WarSystem.War war, string winnerId, List<string> allWinnerIds)
{
    var plan = new AIDealPlan();
    float score = WarScoreSystem.ScoreForSide(war, winnerId);
    float budget = score * PeaceScoreDistribution[0]; // İlk tur bütçesi
    
    // 1. Öncelik listesi oluştur (kendi ideoloji/claim/core/işgal durumuna göre)
    var priorities = BuildPriorityList(war, winnerId, allWinnerIds);
    
    // 2. Her öncelik için: contest riski hesapla, bütçeye sığdır
    foreach (var p in priorities)
    {
        var check = Check(p.TermId, p.Units, budget);
        if (!check.Ok) continue;
        
        // Contest riski: başka kazanan da bu il/ülke için talep edebilir mi?
        double contestRisk = EstimateContestRisk(p, winnerId, allWinnerIds);
        double expectedCost = check.Cost * (contestRisk > 0 ? PeaceCostFactorContestedBid : 1.0);
        
        if (expectedCost <= budget + 0.001)
        {
            plan.Demands.Add(new Demand(p.TermId, p.Units));
            budget -= (float)expectedCost;
            plan.ExpectedScoreSpent += expectedCost;
            if (contestRisk > 0) plan.ContestedProvinces[p.ProvinceId] = 1;
        }
    }
    
    return plan;
}
```

### 5.3 Öncelik Kriterleri (Sıralı)

1. **Core state (çekirdek toprak)** — En yüksek
2. **Claimed state (iddialı toprak)** — Yüksek
3. **Occupied state (işgal edilmiş, compliance > 70%)** — Orta-yüksek
4. **Occupied state (compliance 30-70%)** — Orta
5. **Occupied state (compliance < 30%)** — Düşük (maliyet çarpanı 1.0)
6. **Uncontested non-core/non-claim** — En düşük
7. **Ideology/liberate/puppet** — Ideoloji uyumu varsa artar
8. **Reparations/Demilitarize** — Ekonomik/askeri hedeflere göre

### 5.4 Contest Risk Tahmini

```csharp
private static double EstimateContestRisk(PriorityItem p, string me, List<string> allWinners)
{
    int rivals = 0;
    foreach (var w in allWinners)
    {
        if (w == me) continue;
        var wCountry = CountryDatabase.Get(w);
        if (wCountry == null) continue;
        
        // Rakip de bu il/ülke için claim/core/ideoloji/faction paylaşımı varsa risk artar
        if (HasClaim(w, p.ProvinceId) || IsCore(w, p.ProvinceId) || SameFaction(w, me))
            rivals++;
    }
    return Math.Min(1.0, rivals * 0.3); // Basit heuristik
}
```

---

## 6. Entegrasyon Noktaları

| Sistem | Entegrasyon |
|---|---|
| `WarSystem` | Savaş bitişinde `PeaceConferenceSystem.StartConference(war)` çağrılır |
| `OccupationSystem` | `ClaimableProvinces` zaten var; compliance discount için `OccupationSystem.GetCompliance(provinceId)` eklenecek |
| `ProvinceOwnershipSystem` | İl devri aynı; `TimedEffectInstance` → `ProvinceManager` hook ile askerîsiz bölge/kaynak hakkı uygulanır |
| `BuildingSystem` | `dismantle_industry` → `BuildingSystem.RemoveFactory(provinceId, FactoryType.Military)` |
| `CountryData` | `reparations` yıllık transferi → `DailyTick` içinde `CountryData.CivFactories` arttırma/azaltma |
| `DiplomacySystem` | Tension cost uygulanıyor; truce/ilişki yumuşaması `FinishWar` içinde |
| `CasusBelliSystem` | `NotifyWarEnded` zaten çağrılıyor |
| `VictorySystem` | Capitulation record zaten yapılıyor |
| `SaveSystem` | `PeaceConferenceSaveData` → `ActiveTimedEffects`, `ContestedHistory` eklenecek |
| `GameManager.ResetForNewGame()` | `_activeTimedEffects.Clear()` |
| `SaveLoadTest.BuildSummaryCore()` | `timed_effects`, `contested_rounds` hash'e katkı |

---

## 7. UI Gereksinimleri (PeaceConferencePanel)

| Özellik | Mevcut | Yeni |
|---|---|---|
| Talep listesi | ✅ | Kategori sekmeli (occupation/ideology/core/claim/defensive/other) |
| Maliyet gösterimi | ✅ | Contest risk göstergesi (⚠), uncontested bekletme maliyeti artışı önişlemesi |
| Puan bütçesi | ✅ | Turn dağılımı gösterimi (PeaceScoreDistribution), minor boost bilgisi |
| Contest çözümü | ❌ | **YENİ:** Contest popup — "X ülkesi de talep etti. Devam et? Maliyet: 1.20×. Refund: %92 (1. tur)" |
| Zamanlı efektler | ❌ | **YENİ:** Talep detayında "Süre: 5 yıl", "Etki: Askeri fabrika inşası yasak" |
| AI teklifi | ❌ | **YENİ:** "AI Önerisi" butonu — `PlanDeal` sonucunu doldurur |
| Geçmiş/Log | ❌ | **YENİ:** "Geçmiş teklifler" sekmesi — hangi turda ne talep edildi, contest sonucu |

**Blender Asset İhtiyacı:** Yok (mevcut panel asset'leri yeterli; sadece layout/tabs değişir)

---

## 8. Save/Load ve Determinizm

### 8.1 Yeni DTO'lar

```csharp
// SaveSystem.cs
public class PeaceConferenceSaveData
{
    public TimedEffectInstance[] ActiveTimedEffects;
    public ContestedRecord[] ContestedHistory;
    public int CurrentTurn;
    public Dictionary<string, float> ScoreDistribution; // countryId -> earned score this conference
}

public class TimedEffectInstance
{
    public string TermId;
    public string ProvinceId;
    public string EffectType;
    public long EndDay;
    public Dictionary<string, string> Parameters; // string-string için JSON serileştirme kolaylığı
}

public class ContestedRecord
{
    public string ProvinceId;
    public string WinnerId;
    public List<string> LoserIds;
    public int Round;
    public double WinnerCost;
    public double[] LoserRefunds;
}
```

### 8.2 Determinizm Kontrolleri

- Contest çözümü: **RNG YOK** — en yüksek teklif kazananı (tek winner), eşitlikte `StringComparer.Ordinal` ile ProvinceId sırası
- Refund hesaplaması: Sabit dizi indeksi (`Round` bazlı), yuvarlama `Math.Round(..., 2)`
- Zamanlı efekt bitiş günü: `CurrentDay + DurationDays` — `CurrentDay` `GameManager.TotalDays` (deterministik)
- Maliyet çarpanları: Sabit sabitler (`PeaceCostFactorContestedBid` vb.) JSON'dan okunur

### 8.3 Test Planı (`--peace-conference-test`)

```csharp
// GameManager içine eklenecek test metodu
private void RunPeaceConferenceTest()
{
    // 1. İki ülke savaş başlat (DEU vs POL), DEU kazansın
    // 2. DEU için: il talep (claimli), ilhak, tazminat, askerîsiz bölge planla
    // 3. Contest simülasyonu: ikinci kazanan (ITA) aynı il için talep etsin
    // 4. ApplyDeal → contest çözülsün, refund doğrulansın
    // 5. Timed effect (demilitarize) uygulansın, DailyTick'te süre azalsın
    // 6. Save → Load → A==B (hash karşılaştırması)
    // 7. 5 yıl (1825 gün) ilerlet → timed effect bitmeli, efekt kalkmalı
    // 8. Uncontested bekletme maliyeti artışı doğrulansın
}
```

---

## 9. Dosya Değişiklikleri Özeti

| Dosya | Değişiklik Türü |
|---|---|
| `Data/peace_terms.json` | Yeni alanlar: Category, TimedEffect, Contestable, RefundFactor; Limits genişletme |
| `Scripts/PeaceConferenceSystem.cs` | Contest logic, timed effects, AI PlanDeal, DailyTickTimedEffects, Save/Load DTO |
| `Scripts/PeaceConferencePanel.cs` | Kategori sekmeleri, contest popup, timed effect detayı, AI önerisi butonu, geçmiş log |
| `Scripts/SaveSystem.cs` | `PeaceConferenceSaveData` DTO ekle |
| `Scripts/GameManager.cs` | `ResetForNewGame`/`BuildSummaryCore`/`RunPeaceConferenceTest` ekle |

---

## 10. İş Yükü Tahmini

| Bileşen | Gün |
|---|---|
| Veri modeli / JSON şeması | 1 |
| Contest mantığı + refund | 2 |
| Zamanlı efekt sistemi (uygulama + daily tick + save/load) | 2 |
| AI PlanDeal + contest risk | 2 |
| UI (kategori tabs, contest popup, timed effect detay) | 2 |
| Entegrasyon / test / determinizm doğrulama | 2 |
| **Toplam** | **~11 gün** |

---

**Not:** Bu belge `PeaceConferenceSystem.cs` **mevcut olduğu varsayımıyla** yazılmıştır. Sıfırdan yazım **değil**, mevcut sistemin derinleştirmesidir. Tüm sayısal değerler (1.20, 1825, 0.92, 1.15 vb.) **yer tutucudur**; Rogue World dengesi için `formulas.json` / `balance.yaml` üzerinden calibrate edilecektir.