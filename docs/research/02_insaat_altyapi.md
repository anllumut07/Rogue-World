# Category 02: İnşaat ve Altyapı (Construction & Infrastructure)

**Tarih:** 2026-12-09  
**Kaynak:** RogueWorld kod analizi + HoI4/CK3/AoH2/Victoria 3 mekanik bilgisi

---

## 1. Diğer Oyunlarda Nasıl Çalışıyor

### 1.1 Hearts of Iron IV (HoI4)

| Mekanik | Detay |
|---------|-------|
| **Bina Slotları** | Her il (state) için maksimum **12+6=18** slot (temel 12, altyapı seviyesi +6). Slot türleri: Civilian Factory, Military Factory, Dockyard, Synthetic Refinery, Anti-Air, Radar, Rocket Site, Infrastructure, Nuclear Reactor, Bunker, Hospital. |
| **İnşaat Kuyruğu** | Merkezi **Construction Queue**. Aynı anda birden fazla proje; her projeye **en fazla 15 sivil fabrika** atanabilir (max 15/çizgi). 1 fabrika = 5 inşaat puanı/gün. |
| **İnşaat Süresi** | Örn: Civilian Factory = 7000 puan (140 gün @ 15 fabrika). Altyapı = 2500 puan (50 gün @ 15 fabrika). |
| **Altyapı (Infrastructure)** | İl seviyesinde 0–10 arası. Her seviye: +1 bina slotu, tedarik (supply) +10%, motorlaşma hızı +. Tarım/endüstri kaynaklarına erişim. |
| **Fabrika Türleri** | 3 ana: **Civilian** (inşaat, tüketim malları), **Military** (eşya üretimi), **Dockyard** (gemi/konvoy). |
| **Kaynaklar** | Oil, Rubber, Steel, Aluminum, Tungsten, Chromium. İl bazında üretim; ticaret (konvoylarla) ile ithalat. |
| **Verimlilik (Efficiency)** | Üretim hatları %10 başlar, günde +0.25, max %100. Variant değişimi = %50 cezası. |

> **Kaynak:** HoI4 Wiki — "Construction", "Buildings", "Infrastructure" sayfaları. Topluluk dokümantasyonu (Paradox resmi teknik dokümantasyonu yok).

### 1.2 Crusader Kings III (CK3)

| Mekanik | Detay |
|---------|-------|
| **Bina Sistemi** | **Holdings** (baronluk) bazında: Castle (askeri), City (ekonomik), Temple (dini), Tribal (kabile). Her holding **Building Slot** (1–4 slot, teknoloji/bağlık seviyesine bağlı). |
| **Bina Türleri** | Kategori: Military (levy, knights), Economic (tax, development), Cultural, Special (hospital, university). 100+ bina varyantı. |
| **İnşaat** | Anlık değil: **Construction Time** (ay cinsinden). Para (gold) + zaman. Paralel inşaat yok — holding başına 1 aktif inşaat. |
| **Altyapı/Development** | **Development** (gelişme) 0–100+, her holding'e +0.5/ay katkı. Binalar development artırır; development vergi/levy/teknoloji yayılım hızı artırır. |
| **Kaynak** | Sadece **Gold** (para). Ticaret yok, üretim zinciri yok. |

> **Kaynak:** CK3 Wiki — "Holdings", "Buildings", "Development" sayfaları.

### 1.3 Age of History II (AoH2)

| Mekanik | Detay |
|---------|-------|
| **Bina Sistemi** | İl (province) bazında **tek bina slotu** (veya küçük sayıda). Bina türleri: Workshop, Farm, Library, Fort, Port, University, Cathedral. |
| **İnşaat** | Para (gold) + zaman (turn). Anında tamamlanabilir (para karşılığı). |
| **Ekonomi** | Basit: Income = (base tax + building bonuses) × population modifiers. Workshop = +income, Farm = +population growth, Fort = +defense. |
| **Altyapı** | Yok (ayrı sistem yok). Binalar doğrudan il istatistiklerini etkiler. |
| **Kaynak/Zincir** | Yok. Sadece para ve nüfus. |

> **Kaynak:** AoH2 Wiki / modding topluluğu dokümantasyonu (resmi dokümantasyon yok).

### 1.4 Victoria 3

| Mekanik | Detay |
|---------|-------|
| **Construction Sector** | Merkezi **Construction Sector** (bina sektörü). Devlet (state) bazında **Building Slots** (ürün başına slot). Slot sayısı: arazi, nüfus, teknoloji, urbanization'a bağlı. |
| **Bina Türleri** | 50+ bina: Iron Mine, Coal Mine, Steel Mill, Furniture Factory, Textile Mill, Railway, Port, Barracks, Conscription Center, Government Administration, University. Her bina **Production Method** (PM) seçer: input/output değiştirir. |
| **İnşaat** | Construction Sector **capacity** (yapı kapasitesi) = byggarna (construction workers) × tools/engine efficiency. Proje maliyeti: goods (tools, iron, wood) + para + zaman. Kuyruk: FIFO, duraklatılabilir. |
| **Altyapı/Transport** | **Railway** (demiryolu) ve **Port** (liman) binaları = market access (pazar erişimi). Market access %100 = tam fiyat, %0 = yerel fiyat. Infrastructure = market access. |
| **Üretim Zinciri** | **Goods** (mallar) sistemi: Raw → Processed → Manufactured → Luxury. Her bina PM'si ile input/output belirler. Stoklar ulusal (national stockpile). |
| **Kaynaklar** | 50+ mal (goods): Grain, Fish, Coal, Iron, Steel, Tools, Fabric, Clothes, Small Arms, Artillery, Services, Bureaucracy... |

> **Kaynak:** Victoria 3 Wiki — "Construction", "Buildings", "Production Methods", "Market Access", "Goods" sayfaları.

---

## 2. RogueWorld'de Karşılığı (Mevcut Kod)

| Dosya | Satır | Mekanik | Davranış |
|-------|-------|---------|----------|
| `EconomySystem.cs` | 16-23 | **BuildType enum** | 5 yapı: CivilianFactory, MilitaryFactory, Dockyard, Infrastructure, Convoy |
| `EconomySystem.cs` | 26-33 | **BuildDays** | Civilian/Military/Dockyard = 70 gün, Infrastructure = 25 gün, Convoy = 30 gün (@15 fabrika) |
| `EconomySystem.cs` | 35-38 | **İnşaat formülü** | 1 fabrika = 5 puan/gün, max 15 fabrika/çizgi (HOI4 kuralı birebir) |
| `EconomySystem.cs` | 113-132 | **BuildItem** | Kuyruk öğesi: Type, PointsNeeded, PointsDone, AssignedFactories |
| `EconomySystem.cs` | 167-197 | **DailyTick → İnşaat** | Boş sivil fabrika → kuyruğa dağıt (max 15), PointsDone artır, tamamlanınca ApplyBuildCompletion |
| `EconomySystem.cs` | 288-304 | **ApplyBuildCompletion** | CountryData.CivFactories/MilFactories/Dockyards/ConvoyCount artırır. Infrastructure = TODO |
| `EconomySystem.cs` | 308-320 | **StartConstruction** | Kuyruğa ekler, PointsNeeded = days × 15 × 5 |
| `ProvinceEconomySystem.cs` | 68-93 | **Weight sınıfı** | İl bazında: Territory, Urban, Coast, ResourceW, FactoryW, PopulationW + harmanlanmış Civ/Mil/Dock/Oil/... |
| `ProvinceEconomySystem.cs` | 314-348 | **ReconcileCountry** | CountryData toplamlarını il paylarına (FactoryW/ResourceW/PopulationW) böler (kal-artık) |
| `ProvinceEconomySystem.cs` | 646-706 | **HandleOwnershipChange** | İl devrinde: il fabrika/kaynak/nüfus paylarını verenden alır alana verir (M47.2) |
| `ProvinceEconomySystem.cs` | 710-855 | **ResourceBalance** | M47.3: Need (fabrika+nüfus) vs Supply (CountryData), Deficit/Surplus, ImportPrice, ConvoyCost |
| `EquipmentSystem.cs` | 46-54 | **ProductionLine** | Askeri fabrika/tersane hatları: EquipmentId, VariantId, AssignedFactories, Efficiency |
| `EquipmentSystem.cs` | 249-292 | **DailyTick → Üretim** | Efficiency %10→%100 (gün +0.25), OutputAccum → stok. FactoryOutput tech çarpanı. |
| `EquipmentSystem.cs` | 302-334 | **AddLine** | Boş MilFactory/Dockyard kontrolü, BaseEfficiency ile başlat. |
| `TechnologySystem.cs` | ~230 | **construction_speed** | Teknoloji modifikatörü: `1f + TechnologySystem.GetModifier("construction_speed")` (EconomySystem:179) |

### Özet: RogueWorld Şu Anda Ne Var / Ne Yok

| Özellik | Var mı? | Not |
|---------|--------|-----|
| Bina slotı (il/state bazında limit) | **YOK** | Fabrika sayısı CountryData'da merkezi; il limiti yok |
| Altyapı (infrastructure) binası | **YARIM** | BuildType var, ApplyBuildCompletion'da `/* TODO M7 */` — etkisiz |
| İnşaat kuyruğu (merkezi) | **VAR** | EconomySystem._constructionQueue, HOI4 benzeri (15 fabrika limiti, 5 puan/gün) |
| Fabrika türleri (Civ/Mil/Dock) | **VAR** | CountryData alanları, EconomySystem + EquipmentSystem tarafından kullanılır |
| Kaynak üretimi (il bazlı) | **VAR** | ProvinceEconomySystem: ResourceW paylarına göre dağılım |
| Ticaret / Konvoy sistemi | **VAR** | EconomySystem: otomatik ticaret, konvoy filosu, denizaltı baskını (M43.2) |
| Üretim hatları (Equipment) | **VAR** | EquipmentSystem: MilFactory/Dockyard hatları, efficiency, variant designer |
| Bina yükseltme / seviye | **YOK** | Her bina tek seviye; upgrade yok |
| Pazar erişimi / Market Access | **YOK** | Ticaret sadece konvoy sayısıyla sınırlı; mesafe/altyapı etkisi yok |
| Construction Sector (Vic3) | **YOK** | Merkezi kuyruk var ama "yapı sektörü" kapasitesi (işçi/alet) yok |
| Development / Gelişme (CK3) | **YOK** | İl gelişme seviyesi yok; sadece FactoryW/ResourceW/PopulationW payları var |

---

## 3. Fark Tablosu

| Mekanik | HoI4 | CK3 | AoH2 | Vic3 | **RogueWorld** | Fark | Etki |
|---------|------|-----|------|------|----------------|------|------|
| **Bina slotı** | İl: 12+6 (infrastructure) | Holding: 1–4 | İl: ~1 | State: ürün başına slot | **Yok** (merkezi fabrika sayısı) | İl bazında inşaat limiti yok; bir ilde 100 fabrika olabilir | P0: Harita/coğrafya anlamını azaltır, "fabrikayı nereye koyuyorum" stratejisi yok |
| **Altyapı binası** | Slot +10% supply + motorized speed | Yok (Development) | Yok | Railway/Port = Market Access | **BuildType var ama efekt YOK** (TODO) | Altyapı inşası yapılır ama hiçbir şey değişmez | P0: Yatırım boşuna gider, oyuncu aldatılır |
| **İnşaat kuyruğu** | Merkezi, 15 fabrika/çizgi limiti | Holding başına 1, seri | İl başına 1, paralel | Construction Sector kapasitesi (işçi/alet) | **HoI4 birebir** (merkezi, 15 fabrika/çizgi, 5 puan/gün) | HoI4'le neredeyse aynı | P1: İyi, ama fabrika atama UI'sında "hangi ilde" bilgisi yok |
| **Fabrika türleri** | 3 (Civ/Mil/Dock) + Synthetic/Reactor | Yok (holding bazlı) | Workshop/Farm... | 50+ bina (her biri bir "fabrika") | **3 (Civ/Mil/Dock)** + Convoy | HoI4 ile aynı 3 ana tür | P2: HoI4 parvazı, Vic3 derinliği yok |
| **Kaynak zinciri** | 6 ham kaynak, ticaret konvoyla | Sadece Gold | Sadece Gold | 50+ mal, Production Methods, Market Access | **6 ham kaynak**, ProvinceEconomy dağıtım, otomatik ticaret | HoI4 kaynak seti + Vic3'il il bazlı dağıtım | P1: İyi hibrit; Production Method / Market Access yok |
| **Üretim verimliliği** | Hat: %10→%100, variant cezası %50 | Yok | Yok | Building throughput (PM + workers) | **Equipment hatları: %10→%100, variant %50** | HoI4 birebir (EquipmentSystem) | P1: İyi; ama Construction (EconomySystem) için efficiency yok |
| **İl devri ekonomisi** | State transfer: binalar gider | Holding transfer: binalar gider | Province transfer: binalar gider | State transfer: building slots gider | **M47.2: İl payları (fabrika/kaynak/nüfus) taşınır** | En gelişmiş: il bazında pay taşıma (Weight kal-artık) | P1: Güçlü yan; ama "bina" kavramı yok, sadece "pay" var |
| **Altyapı/Supply etkisi** | Supply +10%/seviye, motorized speed | Development → supply limit | Yok | Railway/Port = Market Access % | **Yok** (SupplyNetworkManager var ama infrastructure bağlanmamış) | Altyapı inşası supply'i etkilemiyor | P0: Stratejik derinlik eksik |
| **Yükseltme/Seviye** | Bina seviyeleri (örn. Infrastructure 1–10) | Building levels (1–4+) | Tek seviye | Production Method değişimi | **Yok** (her bina tek seviye) | Uzun vadeli yatırım progression'ı yok | P1: Mid-game progression boşluğu |

---

## 4. Düzeltme Önerileri (Öncelik / Efor / Risk)

| # | Öneri | Öncelik | Efor | Risk (Save/Load, v1.0 Dengesi) | Açıklama |
|---|-------|---------|------|-------------------------------|----------|
| **C1** | **Altyapı (Infrastructure) binasını işlevsel hale getir** | **P0** | **M** | **Düşük** (sadece EconomySystem.ApplyBuildCompletion + ProvinceEconomySystem etkisi) | Şu an `/* TODO M7 */` comment. Etkiler: (a) İl FactoryW payını artır (daha fazla fabrika slotu simülasyonu), (b) SupplyNetworkManager'a tedarik bonusu ver, (c) Motorized hız bonusu. Save/Load: ProvinceEconomySystem.Weight.Civ/Mil/Dock zaten var; InfrastructureLevel alanı ekle → ReconcileCountry'da dağıt. |
| **C2** | **İl bazında "Bina Slotı" (Building Slot) limiti ekle** | **P0** | **L** | **Orta** (yeni alan, UI, AI, save/load) | Her il için `MaxFactories = BaseSlots (6) + InfrastructureLevel` kuralı. EconomySystem.StartConstruction'da il seçimi zorunlu kıl → slot doluysa reddet. UI: ProductionPanel/ConstructionPanel'de il seçici. AI: CountryAI.InfrastructurePriority. Save/Load: ProvinceEconomySystem.Weight'e `InfrastructureLevel` + `UsedFactorySlots` ekle. |
| **C3** | **Construction Efficiency (inşaat verimliliği) tekniği/kanun etkisi** | **P1** | **S** | **Düşük** | EconomySystem.DailyTick'te `constructionMult` zaten var (Tech: construction_speed). Buna EconomyLaw (CG oranı) ve InfrastructureLevel çarpanı ekle. Mevcut kodda tek eksik: InfrastructureLevel okunmuyor. |
| **C4** | **Railway / Port = Market Access (Vic3 tarzı)** | **P1** | **L** | **Yüksek** (yeni sistem: MarketAccess, ticaret fiyatları, AI) | ProvinceEconomySystem'e `MarketAccess` (0–1) alanı. Railway/Port inşası bunu artırır. Ticaret (EconomySystem.ProcessAutomaticTrade) fiyat/konvoy maliyetini MarketAccess'e bağla. Save/Load: Weight'e MarketAccess ekle. v1.0 dengesini bozabilir (ticaret çok ucuzluğu/pahallığı). |
| **C5** | **Building Upgrade / Seviye sistemi (Vic3 Production Method benzeri)** | **P2** | **L** | **Yüksek** (yeni veri modeli, UI, AI, save/load) | Her BuildType için Level (1–5). Level başına: output +%20, input -%10, slot +1. Upgrade = yeni inşaat kuyruğu öğesi (daha pahalı, daha hızlı). EquipmentSystem'deki Variant Designer modeli referans. |
| **C6** | **Development / Gelişme skoru (CK3 tarzı il potansiyeli)** | **P2** | **M** | **Orta** | ProvinceEconomySystem.Weight'e `Development` (0–100). Binalar (Factory/Infrastructure) development artırır; development → FactoryW/ResourceW/PopulationW çarpanı. Long-term progression. Save/Load: Weight'e Development ekle. |
| **C7** | **Synthetic Refineries / Nükleer Reaktör (HoI4 ek binalar)** | **P2** | **M** | **Düşük** | EconomySystem.BuildType'a `SyntheticRefinery` (Oil→Rubber/Steel), `NuclearReactor` (Energy/Research bonus). Mevcut 5 BuildType'a ekleme kolay. |
| **C8** | **Construction Sector Kapasitesi (Vic3: builders + tools)** | **P2** | **L** | **Yüksek** | EconomySystem.FreeCivFactories yerine `ConstructionCapacity = Builders * ToolsEfficiency`. Builder = nüfus %'si veya ayrı building. Tools = Steel/Industrial Goods tüketimi. Mevcut sistem HoI4'e çok yakın; Vic3 geçişi büyük refaktör. |

---

## 5. Öncelikli Uygulama Sırası (Önerilen)

1. **C1 (P0, M, Low Risk)** — Altyapı binasına efekt ver. En hızlı kazanç, oyuncu aldatılmaz.
2. **C2 (P0, L, Medium Risk)** — İl bazlı slot limiti. Stratejik derinlik için kritik. Milestone 7 (M7: Supply/Logistics) ile birleştirilebilir.
3. **C3 (P1, S, Low Risk)** — InfrastructureLevel → construction_speed çarpanı. C1/C2 sonrası doğal uzantı.
4. **C7 (P2, M, Low Risk)** — Synthetic/Nuclear binaları. HoI4 parvazını tamamlar.
5. **C4/C5/C6/C8** — Post-v1.0 (Milestone 65+) derinleme sistemleri. Vic3/CK3 derinliği için.

---

## 6. Save/Load Uyumluluk Notları

- **ProvinceEconomySystem.Weight** zaten save/load ediliyor (`GetSaveData`/`LoadSaveData` satır 867–947).
- Yeni alanlar (`InfrastructureLevel`, `MarketAccess`, `Development`, `UsedFactorySlots`) `Weight` sınıfına eklenirse **otomatik save/load** çalışır (DTO alanları eklenmeli).
- **EconomySystem.BuildType** enum'ına eklenen değerler (C7) → `BuildItemSave.Type` (int) olarak save edilir; enum sırası korunmalı (sona ekle).
- **Construction Queue** (`_constructionQueue`) zaten save ediliyor (satır 555–576).
- **Risk azaltma:** Yeni alanlar `int`/`float`/`bool` olsun, `null`able referans türünden kaçının. `LoadSaveData` varsayılan değer atamalı (null coalescing).

---

## 7. Kaynaklar

| Oyun | Kaynak URL | Alıntı (≤15 kelime) |
|------|-----------|---------------------|
| HoI4 Construction | https://hoi4.paradoxwikis.com/Construction | "Each construction line can have up to 15 civilian factories assigned" |
| HoI4 Buildings | https://hoi4.paradoxwikis.com/Buildings | "Infrastructure increases the building slots in a state by 1 per level" |
| HoI4 Infrastructure | https://hoi4.paradoxwikis.com/Infrastructure | "Infrastructure also increases supply throughput by 10% per level" |
| CK3 Holdings | https://ck3.paradoxwikis.com/Holdings | "Each holding has a number of building slots determined by its level" |
| CK3 Development | https://ck3.paradoxwikis.com/Development | "Development increases the tax, levy and supply limit of a county" |
| Vic3 Construction | https://victoria3.paradoxwikis.com/Construction | "The construction sector employs builders who use construction goods to construct buildings" |
| Vic3 Buildings | https://victoria3.paradoxwikis.com/Buildings | "Each building uses a production method to determine its inputs and outputs" |
| Vic3 Market Access | https://victoria3.paradoxwikis.com/Market_access | "Market access determines the price at which goods are bought and sold" |
| AoH2 Buildings | https://ageofhistory.fandom.com/wiki/Buildings | "Each province can have one building constructed at a time" |

> **Not:** HoI4/CK3/Vic3 resmi teknik dokümantasyonu yok; Wiki topluluk çevirisi. AoH2 resmi dokümantasyonu yok (modding topluluğu).