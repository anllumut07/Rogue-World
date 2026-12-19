# Focus Rewards — Tasarım Notu (M68.1)

**Amaç:** `FocusSystem.FocusEffects` sınıfını genişleterek HOI4'e yakın odak ödül çeşitliliği sağlamak. Mevcut efektler (PP, Stability, WarSupport, Fabrika, ResearchSlot, Manpower, Kaynak, Tension, Modifiers, TriggerEvent, WarGoalReduction) **korunur**, üzerine **yeni 5 ödül türü** eklenir.

> **Lisans Kuralı:** HOI4'ten isim/sayı/formül/ID/metin ALINMAZ. Katsayılar "tasarım hedefi" cümlesinden türetilir, `Data/focus_rewards.json`'dan okunur, kodda gömülü sayı yok.

---

## Mevcut Efekt Türleri (FocusEffects — korundu)

| Alan | Tür | Açıklama |
|------|-----|----------|
| `PoliticalPower` | `double` | Anlık PP ekle |
| `Stability` | `double` | Stabilite % puan (0-100 clamp) |
| `WarSupport` | `double` | War Support % puan (0-100 clamp) |
| `CivFactories` | `int` | Sivil fabrika sayısı |
| `MilFactories` | `int` | Askeri fabrika sayısı |
| `Dockyards` | `int` | Tersane sayısı |
| `ResearchSlots` | `int` | Araştırma slotu (max 5) |
| `Manpower` | `long` | Manpower havuzu |
| `Oil/Rubber/Steel/Aluminum/Tungsten/Chromium` | `int` | Günlük kaynak üretimi |
| `WorldTension` | `double` | Dünya gerilimi değişimi |
| `Modifiers` | `Dictionary<string,float>` | research_speed vb. TechnologySystem |
| `TriggerEvent` | `string` | EventSystem olay tetikleme |
| `WarGoalTarget` + `WarGoalReductionPercent` | `string`+`int` | Savaş ilanı PP indirimi |

---

## Yeni Ödül Türleri (5 adet — orijinal tasarım hedefleri)

### (a) Süreli Ulusal Etki (Timed National Effect)
> **Tasarım Hedefi:** Odak tamamlandığında N gün süren, ülke geneline etki eden bir bonus/ceza başlar. Süre dolunca etkisi tamamen kalkar. Birden fazla eşzamanlı sürel etki birikebilir (stack).

**Örnekler:** "Mobilization Focus" → 365 gün "+10% Manpower Recovery", "War Economy Focus" → 730 gün "+15% Factory Output", "Austerity Focus" → 180 gün "-5% Stability".

**Veri Modeli (JSON):**
```json
{
  "TimedEffects": [
    {
      "Id": "mobilization_bonus",
      "Name": "Mobilization Bonus",
      "Description": "Increased manpower recovery for 1 year",
      "DurationDays": 365,
      "Modifiers": { "manpower_recovery": 0.10, "factory_output": 0.05 }
    }
  ]
}
```

**Kod Yapısı (Yeni sınıf):**
```csharp
public class TimedNationalEffect
{
    public string EffectId;           // JSON'dan gelen Id
    public string Name;               // UI için
    public string Description;        // Tooltip için
    public int RemainingDays;         // Kalan süre (günlük -1)
    public Dictionary<string, float> Modifiers; // Etki çarpanları
}
```

**Kaydet/Yükle:** `FocusSystem.GetSaveData()` → `TimedEffects[]` dizisi. `LoadSaveData()` → yeniden uygula. Günlük tick'te `RemainingDays--`, 0 olunca listeden çıkar.

---

### (b) Anlık Bina İnsası (Instant Building Construction)
> **Tasarım Hedefi:** Odak tamamlandığında anında belirli sayıda bina (sivil/askeri fabrika, tersane, havaalanı, rötar, sentetik rafineri, radar) inşaat kuyruğunu atlayıp tamamlanır.

**Örnekler:** "Industrial Expansion" → +3 Civilian Factory, "Naval Rearmament" → +2 Dockyard, "Air Force Modernization" → +1 Air Base +1 Radar.

**Veri Modeli (JSON):**
```json
{
  "InstantBuildings": [
    { "BuildingType": "CivilianFactory", "Count": 3 },
    { "BuildingType": "Dockyard", "Count": 2 }
  ]
}
```

**BuildingType Enum (mevcut EconomySystem/BuildingSystem ile uyumlu):**
`CivilianFactory`, `MilitaryFactory`, `Dockyard`, `AirBase`, `RocketSite`, `SyntheticRefinery`, `RadarStation`, `Infrastructure`, `AntiAir`, `Fort`

**Kod:** `EconomySystem.CompleteBuildingInstantly(type, count)` — kuyruk atlanır, fabrika sayısı anında artar, manpower/ekipman harcanmaz.

---

### (c) Araştırma Bonusu (Research Bonus — Kategori/Süre/Kullanım Sayısı)
> **Tasarım Hedefi:** Belirli bir teknoloji kategorisinde (Infantry, Armor, Air, Naval, Industry, Electronics, Secret Weapons) N gün süren veya M kullanımlık bir araştırma hızı bonusu verir. HOI4'teki "Research Bonus" focus ödülüne karşılık gelir.

**Örnekler:** "Tank Development Program" → Armor kategorisinde 365 gün %25 hız bonusu, "Electronics Initiative" → Electronics kategorisinde 5 araştırma %30 bonusu.

**Veri Modeli (JSON):**
```json
{
  "ResearchBonuses": [
    {
      "Category": "Armor",
      "DurationDays": 365,
      "UsesRemaining": 0,        // 0 = süre bazlı, >0 = kullanım bazlı
      "SpeedBonusPercent": 25    // %25
    },
    {
      "Category": "Electronics",
      "DurationDays": 0,
      "UsesRemaining": 5,
      "SpeedBonusPercent": 30
    }
  ]
}
```

**Kod Yapısı:**
```csharp
public class ResearchBonusEffect
{
    public string Category;           // TechnologySystem kategori adı
    public int RemainingDays;         // Süre bazlı için
    public int UsesRemaining;         // Kullanım bazlı için
    public float SpeedBonusPercent;   // 0.25 = %25
}
```

**Entegrasyon:** `TechnologySystem.GetResearchSpeedMultiplier(category)` bu bonusları dahil eder. Günlük tick'te `RemainingDays--`, kullanımda `UsesRemaining--`.

---

### (d) Ekipman Stoksuna Ekleme (Equipment Stockpile Addition)
> **Tasarım Hedefi:** Odak tamamlandığında belirli ekipman türünden (Infantry Equipment, Support Equipment, Light Tank, Medium Tank, Fighter, etc.) anlık stok eklenir. HOI4'teki "Equipment Stockpile" focus ödülü.

**Örnekler:** "Small Arms Production" → +5000 Infantry Equipment, "Tank Production Initiative" → +200 Medium Tank, "Air Force Expansion" → +100 Fighter.

**Veri Modeli (JSON):**
```json
{
  "EquipmentStockpile": [
    { "EquipmentType": "InfantryEquipment", "Amount": 5000 },
    { "EquipmentType": "MediumTank", "Amount": 200 }
  ]
}
```

**Kod:** `EquipmentSystem.AddToStockpile(equipmentType, amount)` — mevcut stok sistemine anlık ekleme.

---

### (e) Ülkeye Özel Kural Bayrağı (Country Rule Flag)
> **Tasarım Hedefi:** Odak tamamlandığında ülkeye kalıcı veya süreli bir "kural bayrağı" (flag) ekler. Bu bayrak diğer sistemler tarafından sorgulanır (ör. "Volunteer Sending Allowed", "Nuclear Program Unlocked", "Conscription Law Bypass", "Puppet Creation Allowed").

**Örnekler:** "International Brigades Focus" → `CanSendVolunteers = true`, "Nuclear Ambitions" → `NuclearProgramUnlocked = true`, "Total Mobilization" → `ConscriptionLawBypass = true`.

**Veri Modeli (JSON):**
```json
{
  "CountryFlags": [
    { "Flag": "CanSendVolunteers", "DurationDays": 0, "Value": true },  // 0 = kalıcı
    { "Flag": "NuclearProgramUnlocked", "DurationDays": 0, "Value": true },
    { "Flag": "EmergencyPowers", "DurationDays": 180, "Value": true }   // 180 günlük
  ]
}
```

**Kod Yapısı:**
```csharp
public class CountryFlagEffect
{
    public string Flag;               // Bayrak adı
    public int DurationDays;          // 0 = kalıcı, >0 = süreli
    public bool Value;                // true/false
}
```

**Entegrasyon:** `CountryData.Flags` (Dictionary<string, CountryFlag>) — sistemler `CountryData.HasFlag("CanSendVolunteers")` ile sorgular.

---

## Veri Dosyası: `Data/focus_rewards.json`

Tüm yeni ödül türleri tek bir JSON dosyasında, odak ID'sine göre haritalanır:

```json
{
  "FocusRewards": {
    "GER_rearmament": {
      "TimedEffects": [...],
      "InstantBuildings": [...],
      "ResearchBonuses": [...],
      "EquipmentStockpile": [...],
      "CountryFlags": [...]
    },
    "USA_new_deal": {
      "TimedEffects": [...],
      "InstantBuildings": [...]
    }
  }
}
```

**Yükleme:** `FocusSystem.EnsureLoaded()` içinde `FocusRewards` dictionary'si yüklenir. `ApplyFocusEffects` odak ID'sine göre bu dictionary'den ek efektleri çeker ve uygular.

---

## Save/Load Entegrasyonu

| Yeni Alan | SaveSystem DTO | Notlar |
|-----------|----------------|--------|
| `TimedNationalEffect[]` | `FocusSave.TimedEffects` | Günlük tick'te azalır, 0'da silinir |
| `ResearchBonusEffect[]` | `FocusSave.ResearchBonuses` | Süre/kullanım bazlı azalır |
| `CountryFlagEffect[]` | `FocusSave.CountryFlags` | Kalıcı flag'ler country data'ya yazılır, süreli tick'te yönetilir |
| `InstantBuildings` | **Save edilmez** — anlık uygulanır, sadece loglanır |
| `EquipmentStockpile` | **Save edilmez** — anlık stok artırır, stok zaten save'de var |

---

## Test Kancası: `--focus-rewards-test`

Her ödül türü için deterministik test:
1. Odak başlat → tamamla → etkiler uygulanır mı?
2. Süreli etki: N gün sonra kalkar mı?
3. Araştırma bonusu: Kategori hızı artar mı? Süre/kullanım biter mi?
4. Save/Load A==B: İki senaryo (modern_world, historical_1936) için hash eşit mi?
5. Determinizm: Aynı seed ile iki koşu birebir aynı sonuç mu?

---

## Mevcut `--focus-test` Bozulmamalı

- `FocusSystem.EnableAutoPickTest()` ve `TickAiStates()` değişmez
- Sadece `ApplyFocusEffects` içine yeni ödül uygulamaları eklenir
- Yeni alanlar `FocusSave` DTO'suna eklenir, `LoadSaveData` onları okur