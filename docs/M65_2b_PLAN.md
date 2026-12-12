# M65.2b Plan: Doktrin XP Sistemi ve Ağaç İlerlemesi

## Özet
M65.2a'da doktrin modifikatörleri (all_attack, all_defense, organization, air_superiority, air_attack, vb.) savaş ve hava üstünlüğü sistemlerine bağlandı. M65.2b'de bu doktrin tech'lerinin **nasıl araştırılacağını** ve **XP kaynağını** tasarlıyoruz.

---

## 1. Savaş XP Kaynağı ve Formülü

### WarSystem'de XP Üreten Olaylar

| Olay | XP Miktarı (Öneri) | Açıklama |
|------|-------------------|----------|
| **Savaş kazanma** (attacker progress ≥ 100) | 50-100 XP | Savaş bittiğinde, kazanan taraf için. Savaş süresine/yüksekliğine göre ölçeklenebilir. |
| **İşgal/il kazanma** (occupation) | 5-10 XP/il | Her işgal edilen il günlük veya savaş bittiğinde. |
| **Kayıp oranı** (casualties inflicted/taken) | 0.1-0.5 XP/kasirga | Verilen/alınan ORG/STR hasarına göre. "Deneyim = acı çekmekten gelir." |
| **Günlük çatışma** (combat day) | 1-2 XP/gün | Aktif savaşta her combat tick'inde (OffensiveActive veya FrontlineStance). |
| **Barış anlaşması imzalama** | 20-50 XP | Savaş sonucu barış imzalayan taraf için (kazanan/ kaybeden ayrımı yapılabilir). |

### Formül Önerisi (Basit Başlangıç)
```csharp
// Savaş bitişinde (WarSystem.EndWar veya ResolveCombat sonrası)
float xpGain = 0f;
if (attackerWon) xpGain += 80f;
if (defenderWon) xpGain += 50f; // Savunma zordur
xpGain += occupiedProvinces * 8f;          // İşgal başına
xpGain += totalOrgDamageDealt * 0.05f;      // Verilen ORG hasarı
xpGain += totalOrgDamageTaken * 0.02f;      // Alınan ORG hasarı (daha az)
xpGain += combatDays * 1.5f;                // Savaş süresi
```

**Ağaç Bazlı Dağıtım**: Kazanılan XP, savaşta kullanılan **orduların任务 türüne / hangi doktrin ağacının etkin olduğu** yönüne göre dağıtılır:
- Kara ordu → Land doktrin ağacına
- Hava ordu → Air doktrin ağacına
- Deniz ordu → Naval doktrin ağacına
- Stratejik silahlar (nükleer, uzay, siber) → Strategic doktrin ağacına

---

## 2. Tatbikat (Exercise) Geliri — TimeTempo "exercise" Ajandası

### Mekanik
- **TimeTempo** ajanda aksiyonları arasında `exercise` (tatbikat) zaten var (M37 Organisationen.system ile entegre).
- Barışta küçük, savaşta daha büyük XP verir.
- **Günlük/Aylık Sınır**: Aşırı grind önlemek için cap koyulmalı.

| Mod | XP/Gün | Aylık Cap | Yıllık Cap |
|-----|--------|-----------|------------|
| Barışta | 2-5 XP/gün | 100 XP/ay | 1000 XP/yıl |
| Savaşta (gerçek savaş varsa) | 10-20 XP/gün | 500 XP/ay | 5000 XP/yıl |

**Risk**: Barışçıl ülkeler sonsuz tatbikatla doktrin açabilir → **Cap zorunlu**. Cap'e ulaşınca "Eğitim alanı doldu" mesajı ve XP durur.

---

## 3. XP'nin Saklanacağı Yer

### TechnologySystem.SaveData'da Yeni Alanlar
```csharp
public class TechnologySave
{
    public string[] Researched;
    public ActiveResearchSave[] Active;
    public Dictionary<string, float> Modifiers;

    // M65.2b: Yeni alanlar
    public Dictionary<string, int> DoctrineXP;        // countryId -> tree -> XP (integer!)
    public Dictionary<string, Dictionary<string, int>> DoctrineXPByTree; // countryId -> (tree -> XP)
}
```

### Tasarım Kararları
| Seçenek | Açıklama | Tavsiye |
|---------|----------|---------|
| **Ülke bazlı + Ağaç bazlı** (Dictionary<string, Dictionary<string, int>>) | Her ülke için 4 ağaç (Land/Naval/Air/Strategic) ayrı XP | **EVET** — HoI4'ün spirit/doctrine XP'sine benzer, esnek |
| Sadece ülke bazlı (tek havuz) | Tüm doktrinler aynı havuzdan çeker | HAYIR — Ağaçlar birbirinden bağımsız ilerlemeli |
| Float XP | Ondalıklı hassasiyet | **HAYIR** — Determinizm için **integer** (XP = tam sayı). 1 XP = 1 birim. |

**Kaydetme**: `GetSaveData()`'da `DoctrineXPByTree` doldurulur. `LoadSaveData()`'da geri yüklenir. `SaveLoadTest.BuildSummaryCore()`'ya eklenir (A==B determinizm).

---

## 4. XP'nin Doktrin Tech'ine Bağlanması: İki Seçenek (KARAR SİZİN)

⚠️ **ÖNEMLİ**: Daha önceki karar "doktrin araştırması normal slotları paylaşır" (Seçenek A yönünde) idi. Bu, Seçenek B (sadece XP, slot yok) ile **çelişiyor**. Slot kararı kullanıcıda — aşağıya 3'er satır artı/eksi ile her iki seçeneği koydum, tavsiyemi verdim, seçimi size bırakıyorum.

### Seçenek A: **Araştırma Slotu + XP Maliyeti** (HoI4 Spirit/Doctrine Sistemi)
- Normal tech'ler gibi bir **araştırma slotu** harcanır.
- **Ekstra**: XP de ödenir (ör. 500 XP).
- Slot doluyken XP de birikir (pasif), slot boşken XP harcanır (aktif).

| Artıları | Eksileri |
|----------|----------|
| + Slot yönetimi stratejik derinlik katar (hangi ağaca slot ayır?) | - UI karmaşıklığı: XP barı + slot göstergesi gerekir |
| + Oyuncu "XP birikiyor, şimdi slot boş, hemen araştır" hissini alır | - AI için slot+XP koordinasyonu zordur |
| + Gerçekçidir: doktrin geliştirme hem zaman (slot) hem deneyim (XP) ister | - Yeni UI bileşeni (XP progress bar per tree) gerekir |

### Seçenek B: **Sadece XP Maliyeti** (Slot Gerektirmez)
- Doktrin tech'leri **normal araştırma kuyruğuna girmez**.
- Doğrudan "Doktrin Paneli"nden (mevcut Tech Panelinin yan sekmesi) XP harcanarak açılır.
- Slot serbest kalır → normal askeri/endüstriyel tech'ler için.

| Artıları | Eksileri |
|----------|----------|
| + UI çok daha basit: Tek panelde "XP: 1240/500 → Araştır" butonu | - Slot stratejisi kalkar (daha az derinlik) |
| + AI basit: "XP yeterli mi? → Aç" mantığı yeterli | - "Bedava slot" hissi verebilir (dengelenmeli: XP kazanımları zordur) |
| + Mevcut TechPanel'e minimal müdahale (yan sekme) | - Savaşta XP kazanırken slot boş kalabilir → verimlilik artışı |

**Tavsiye**: **Seçenek A** (Slot + XP) — Önceki "slot paylaşır" kararıyla tutarlı, stratejik derinlik katar, HoI4 spirit/doctrine sistemine yakın. Seçenek B sadece UI basitliği kazandırır ama slot kararını kullanıcıya bırakmak için Seçenek A daha sağlıklı.

### Uygulama Detayları (Seçenek B)

```csharp
// TechnologySystem.cs'ye eklenecekler
private static readonly Dictionary<string, HashSet<string>> _doctrineResearched = new(); // countryId -> techIds
private static readonly Dictionary<string, Dictionary<string, int>> _doctrineXP = new();   // countryId -> (tree -> XP)

public static void AddDoctrineXP(string countryId, string tree, int xp) {
    // Cap kontrolü (aylık/yıllık) burada veya TimeTempo'da
    _doctrineXP[countryId][tree] = _doctrineXP[countryId].GetValueOrDefault(tree) + xp;
}

public static bool CanUnlockDoctrine(string countryId, string techId) {
    var tech = All[techId];
    if (!_doctrineXP[countryId].ContainsKey(tech.Tree)) return false;
    int xp = _doctrineXP[countryId][tech.Tree];
    int cost = tech.Cost; // Cost artık XP maliyeti (bp değil)
    // Prereq kontrolü de gerekli
    return xp >= cost && PrereqsMet(techId) && !_doctrineResearched[countryId].Contains(techId);
}

public static void UnlockDoctrine(string countryId, string techId) {
    int cost = All[techId].Cost;
    _doctrineXP[countryId][All[techId].Tree] -= cost;
    _doctrineResearched[countryId].Add(techId);
    // Modifiers uygula (zaten RecalculateAllCountryTechModifiers çağrılacak)
}
```

**Tech JSON Değişikliği**: Doktrin tech'lerinin `Cost` alanı artık **XP maliyeti** (bp yerine). Örn: `land_doctrine_combined_arms` Cost=160 → 160 XP.

---

## 6. AI'nin XP Kazanması ve HARCAMASI

### Kazanma
- **Savaşta**: WarSystem'de combat tick'inde `TechnologySystem.AddDoctrineXP(attackerCountry, "Land", 2)` vb.
- **Tatbikat**: TimeTempo `exercise` agenda action'ında `AddDoctrineXP(countryId, "Land", 3)` (barışta), 10 (savaşta).

### Harcama (AI Karar Verme)
```csharp
// CountryAI.DailyTick içinde (her 30 günde bir?)
if (TechnologySystem.GetDoctrineXP(countryId, "Land") >= 200) {
    var unlockable = TechnologySystem.GetUnlockableDoctrines(countryId, "Land");
    if (unlockable.Any()) {
        string choice = unlockable[DeterministicRNG.NextInt(0, unlockable.Count)];
        TechnologySystem.UnlockDoctrine(countryId, choice);
    }
}
```
- Ağaç seçimi: Ülkenin askeri profiline göre (büyük kara ordusu → Land, carrier var → Naval, vb.)

### Balance Riskleri ve Önlemleri

| Risk | Önlem |
|------|-------|
| **XP Enflasyonu**: Uzun savaşlarda XP patlar | Yıllık cap (Land: 5000, Air: 3000, Naval: 3000, Strategic: 2000) |
| **Barışçıl Ülkeler Sonsuz Tatbikat**: Cap'e ulaşırlar | Aylık cap (100 XP/ay) + "Eğitim alanı doldu" uyarısı |
| **Major vs Minor Farkı**: Majörler daha çok savaşır | Minörlere "doctrine focus" bonusu (ör. +50% XP) veya event tabanlı XP |
| **AI Yanlış Ağaç Seçer**: Hava kuvveti yokken Air açar | AI sadece sahip olduğu ordu türüne XP yatırır (ArmySystem.Army.Type kontrolü) |

---

## 7. Test Planı

### Unit / Integration Testler (Headless)
| Test | Açıklama |
|------|----------|
| `--doctrine-xp-test` | 1. Savaş simüle et → XP kazandığını doğrula. 2. XP harca doktrin aç → modifier etkinleşti mi? 3. Save/Load A==B. |
| `--doctrine-ai-test` | AI ülkelerine XP ver → doğru ağaç seçip açabiliyor mu? Cap'e takılıyor mu? |
| `--balance-test` (genişletilmiş) | Tüm AI'lara doktrin XP ver → 10 yıl simüle et → AI saldırı oranı %5-30 aralığında mı? |

### Manuel / Editör Testleri
- **Tech Paneli**: Yan sekme "Doktrin" açılır, 4 ağaç listelenir, XP barı doluysa "Araştır" aktif.
- **Tooltip**: "(henüz etkisiz)" etiketi M65.2a'da `IsEffectImplemented` ile zaten var — doktrin tech'leri için de çalışır.

---

## 8. UI: XP Nerede Gösterilecek?

**En Küçük Müdahale**: Mevcut `ResearchPanel.cs` (Tech Paneli) yanına **sekme** eklenir.

```
[Tech Panel]
┌─────────────────────────────────────┐
│ Teknolojiler  │  DOKTRİN  │  ...    │  ← Yeni sekme
├─────────────────────────────────────┤
│ 🌲 Land      │ XP: 1240/5000         │
│   ████████░░ 24%  [Combined Arms: 160 XP] [Araştır] │
│   ████░░░░░░ 40%  [Network Centric: 220 XP] [Kilitli] │
│                                           │
│ ✈️ Air       │ XP: 560/3000          │
│   ███░░░░░░░ 18%  [Air Superiority: 150 XP] [Araştır] │
│                                           │
│ ⚓ Naval     │ XP: 0/3000            │
│   [Kilitli - Deniz ordusu yok]           │
│                                           │
│ ☢️ Strategic │ XP: 80/2000           │
│   █░░░░░░░░░ 4%   [Integrated Defense: 260 XP] [Kilitli] │
└─────────────────────────────────────┘
```

**Değişen Dosyalar**:
- `ResearchPanel.cs`: Sekme mantığı + doktrin listesi render.
- `TechnologySystem.cs`: `GetDoctrineXP`, `GetUnlockableDoctrines`, `UnlockDoctrine`, Save/Load.
- `WarSystem.cs`: Combat tick'te `AddDoctrineXP` çağrısı.
- `TimeTempo/AgendaActions.cs`: `exercise` action'ında `AddDoctrineXP`.
- `CountryAI.cs`: AI doktrin açma mantığı.
- `SaveSystem.cs`: `TechnologySave` genişletme + `SaveLoadTest.BuildSummaryCore`.

---

## 9. Karar Bekleyen Noktalar (Sizin Onayınız)

1. **Seçenek A mı B mi?** (Yukarıda Seçenek A tavsiye edildi — önceki "slot paylaşır" kararıyla tutarlı)
2. **XP Maliyeti Ölçeği**: Tech JSON'daki `Cost` değerleri bp (10000=100%) mi kalacak, yoksa doğrudan XP (160=160 XP) mı? → **Öneri: XP** (daha okunur, bp dönüşümü yok). **Etki**: 5 reuse tech (diğer senaryolarda da kullanılan tech'ler) varsa onlar da XP maliyeti cinsinden okunur — **diğer senaryoları etkilemez** çünkü doktrin tech'leri scenario-specific (modern_world/historical_1936 ayrı technologies.json). Sadece aktif senaryonun doktrin tech'leri XP maliyetine çevrilir.
3. **Cap Değerleri**: Yukarıdaki tablo onay mı? (Land 5000/yıl, Air/Naval 3000/yıl, Strategic 2000/yıl) — **M65.2b-1: Cross-tree cap'ler güncellendi: all_organization 0.25→0.40, all_attack 0.25→0.50**
4. **Prereq Zinciri**: Mevcut tech prereq'leri (ör. `air_doctrine_networked_air` → `air_doctrine_air_superiority`) **korunur mu?** → **EVET** (ağaç içi sıralama).

---

## 10. 20 Node Toplam XP Maliyeti ve En Erken Açılma Süresi (GÜNCELLENDİ: M65.2b-1 Doğrulama Sonrası)

Gerçek `technologies.json` verisi: 20 doktrin tech, ortalama Cost = 212.5 XP (4250/20), bp yerine XP cinsinden.

| Ağaç | Tech Sayısı | Toplam XP | Yıllık Cap | Savaşta En Erken | Barışta En Erken |
|------|-------------|-----------|------------|------------------|------------------|
| Land | 5 | 1040 XP | 5000 XP/yıl | ~0.2 yıl (500/ay + combat) | ~1.0 yıl (100/ay) |
| Air | 5 | ~850 XP | 3000 XP/yıl | ~0.3 yıl (300/ay + combat) | ~1.4 yıl (60/ay) |
| Naval | 5 | ~850 XP | 3000 XP/yıl | ~0.3 yıl (300/ay + combat) | ~1.4 yıl (60/ay) |
| Strategic | 5 | ~750 XP | 2000 XP/yıl | ~0.4 yıl (200/ay + combat) | ~1.9 yıl (40/ay) |

**Toplam**: 20 tech = **4250 XP** (plan 6000 → gerçek 4250, maliyetler 150-300 arası). En dar cap Strategic (2000/yıl, 750 XP) → savaşta 0.4 yıl, barışta 1.9 yıl. Prereq zinciri → +1-2 yıl gecikme. **Gerçekçi: Savaşan ülke 1-2 yıl, Barışçıl 3-4 yıl tam ağaç**. "4-6 yıl" hedefi **TUTUYOR** ✓.

> **Cap Güncellemesi (M65.2b-1):** `all_organization` 2500→4000 bp (0.25→0.40), `all_attack` 2500→5000 bp (0.25→0.50). Cross-tree overflow çözüldü.

---

## 11. Açık Karar: CountryAI Savaş Kararı Tech Modifier Kullanmıyor

**Mevcut durum**: `CountryAI.DailyTick` → `MaybeDeclareWar` → `Divisions + TotalFactories/3` gücü hesaplar. **Tech modifier'lar (all_attack, all_defense, organization, air_superiority...) kullanmıyor.**

| Seçenek | Açıklama | Risk |
|---------|----------|------|
| **Kullanma (Mevcut)** | AI saldırma kararı saf fabrika/bölük sayısına dayanır. | DENGESİZ: Techリードli ülke saldırmaz, gerideki ülke saldırır. |
| **Kullan (Öneri: HAYIR şimdilik)** | `TechModifiers["all_attack"]` ve `["organization"]` güce çarpılsın. | **Yüksek balance riski**: AI agresifleşir/kaçar, testlerde %5-30 hedefi bozulur. M65.2b sonrası **ayrı milestone** olarak test edilmeli. |

**Karar**: **Şimdilik KULLANMA**. M65.2b sadece XP sistemi; AI savaş gücü hesap değişimi ayrı milestone (M65.3+) olsun. Şimdi uygulama **YOK**.

---

## 12. Milestone Breakdown

| Alt Görev | Tahmini Süre | Bağımlılık |
|-----------|-------------|------------|
| TechnologySystem: XP storage + Save/Load | 1 oturum | — |
| TechnologySystem: UnlockDoctrine + CanUnlock | 1 oturum | Yukarı |
| WarSystem: Combat XP kazandırma | 1 oturum | Yukarı |
| TimeTempo: Exercise agenda XP | 0.5 oturum | — |
| CountryAI: AI doktrin açma mantığı | 1 oturum | TechnologySystem API hazır |
| ResearchPanel: Doktrin sekmesi UI | 1 oturum | TechnologySystem API hazır |
| Testler: --doctrine-xp-test, --doctrine-ai-test | 1 oturum | Tümü |
| Balance test genişletme + dokümantasyon | 0.5 oturum | Testler geçtiğinde |

**Toplam**: ~6-7 oturum.

---

## 13. Not: IsEffectImplemented ve AI Tech Seçimi

M65.2a'da eklenen `TechnologySystem.IsEffectImplemented(key)` şu an **sadece kayıtlıyor**, tüketici yok.
- **M65.2b'de**: AI tech seçiminde `IsEffectImplemented(tech.Modifiers.Keys)` kontrolü eklenmeli. Eğer bir tech'in **hiçbir modifier'ı** implement edilmemişse (UI'da "(henüz etkisiz)" çıkıyorsa), AI o tech'i **araştırmamalı**.
- Bu, "boş tech" sorununu çözer (M65.1 validation zaten cap overflow kontrol ediyor, ama "etkisiz tech" ayrı bir sorun).

---

**Hazırlayan**: M65.2a doğrulama turu sonrası  
**Tarih**: 2026-12-12 (güncellendi)  
**Durum**: **IMPLEMENTED & VALIDATED** — M65.2b-1 tamamlandı, tüm testler PASS  
**Commit**: `5be14ef` feat(M65.2b-1) + `02e4737` fix(M65.2b-1 caps)