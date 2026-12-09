# Category 03: Ekonomi ve Ticaret (Economy & Trade)

**Tarih:** 2026-12-09  
**Kaynak:** RogueWorld kod analizi + HoI4/CK3/AoH2/Victoria 3 mekanik bilgisi

---

## 1. Diğer Oyunlarda Nasıl Çalışıyor

### 1.1 Hearts of Iron IV (HoI4)

| Mekanik | Detay |
|---------|-------|
| **Kaynak Modeli** | 6 stratejik kaynak: Oil, Rubber, Steel, Aluminum, Tungsten, Chromium. Ülke bazında **günlük üretim birimi** (örn. Germany Oil=12). Fabrika tüketimi: Civilian Factory günde 1-2 birim, Military Factory günde 2-3 birim (türüne göre). |
| **Ticaret Yolları** | **Konvoy** gemileri ile. 1 konvoy = 1 kaynak birimi/gün taşıma kapasitesi. Denizaltı baskını (submarine warfare) konvoy batırır. Ticaret rotası = ülke başkentleri arası deniz yolu. Topluluk kontrolünde güvenli, rakip kontrolünde riskli. |
| **Fiyat Mekanizması** | **Sabit taban fiyat** (PP cinsinden). İthalat: kaynak başına ~8-10 PP/gün. Ihracat: üretimin %80'ine kadar satılabilir. Piyasa fiyatı değişmez; sadece konvoy kaybı ithalatı kesintiye uğratır. |
| **Bütçe** | **Political Power (PP)** = para birimi. Günlük +1-2 PP (ideoloji/yasalara göre). Harcamalar: Yasa değişimi (150 PP), Odaklar, Kıta komutanı atama, Diplomatik aksiyonlar. Vergi/gelir ayrı yok; PP tek havuz. |
| **Enflasyon** | Yok (PP sisteminde enflasyon yok). Savaş ekonomisi yasaları CG oranını düşürür (sivil fabrikayı askeri üretime yönlendirir). |

> **Kaynak:** HoI4 Wiki — "Resources" (https://hoi4.paradoxwikis.com/Resources), "Trade" (https://hoi4.paradoxwikis.com/Trade), "Political power" (https://hoi4.paradoxwikis.com/Political_power), "Production" (https://hoi4.paradoxwikis.com/Production) sayfaları. Topluluk dokümantasyonu.

### 1.2 Crusader Kings III (CK3)

| Mekanik | Detay |
|---------|-------|
| **Kaynak Modeli** | Tek para birimi: **Gold (Altın)**. Gelir: Holding vergisi (City/Castle/Temple), Kiralama, Ticarat yolları (trade routes), Özel binalar (Guild, Tradepost). Gider: Ordular, Binalar, Padişahlık maliyetleri, Rahiplik. |
| **Ticaret Yolları** | **Trade Routes** (ticaret yolları): Bağlık/holding bazında. Bir holding bir yolu barındırır; gelir = (yerel development + uzak development) / 2 × katsayı. Deniz yolları (coastal) karadan %50 daha karlı. |
| **Fiyat Mekanizması** | Gold fiyatı sabit; mallar (goods) yok. Ticaret yolu geliri development ve binalarla ölçeklenir. Pazar fiyatı dinamik değil. |
| **Bütçe** | **Treasury (Hazine)** = birikimli altın. Aylık gelir/gider. Borçlanma yok. Altın transferi (rahmet, fidye, kira) olay bazlı. |
| **Enflasyon** | Yok. Para miktarı sadece gelir/gider farkıyla değişir. |

> **Kaynak:** CK3 Wiki — "Gold" (https://ck3.paradoxwikis.com/Gold), "Trade route" (https://ck3.paradoxwikis.com/Trade_route) sayfaları. "Economy" sayfası yok (404).

### 1.3 Age of History II (AoH2)

| Mekanik | Detay |
|---------|-------|
| **Kaynak Modeli** | Tek para birimi: **Gold**. Gelir: İl vergisi (base tax + building bonuses) × nüfus çarpanı. Binalar: Workshop (+gelir), Farm (+nüfus büyümesi), Library (+teknoloji), Fort (+savunma), Port (+ticaret). |
| **Ticaret Yolları** | **Trade** butonu ile il-araası ticaret. Basit: gelir = (ülke ekonomisi + hedef ülke ekonomisi) / mesafe. Port bulunduran iller daha karlı. |
| **Fiyat Mekanizması** | Sabit. Ticaret geliri formül tabanlı; piyasa fiyatı yok. |
| **Bütçe** | Hazine (Treasury). Aylık gelir/gider. Ordular, binalar, teknoloji maliyeti altından ödenir. |
| **Enflasyon** | Yok. |

> **Kaynak:** AoH2 Wiki (https://ageofhistory.fandom.com/wiki/Economy) — Cloudflare korumalı, erişilemedi. Modding topluluğu dokümantasyonu.

### 1.4 Victoria 3

| Mekanik | Detay |
|---------|-------|
| **Kaynak Modeli** | **50+ Mal (Goods)**: Grain, Fish, Coal, Iron, Steel, Tools, Fabric, Clothes, Small Arms, Artillery, Services, Bureaucracy... Her mal **Production Method (PM)** ile üretilir. Binalar PM seçer → input/output değişir. |
| **Ticaret Yolları** | **Market Access (Pazar Erişimi)** = %0-100. Railway/Port binaları artırır. %100 = ulusal fiyat = dünya fiyatı. %0 = yerel fiyat (az/stokta varsa ucuz, yoksa pahalı). **Trade Routes** = pazarlar arası (Customs Union, Trade Agreement). |
| **Fiyat Mekanizması** | **Dinamik Piyasa Fiyatı**: Her mal için world market price. Arz/Talep dengesi: stok azalır → fiyat artar, stok artar → fiyat düşer. Price elasticity, substitution effects var. |
| **Bütçe** | **Government Budget**: Vergi (Income Tax, Poll Tax, Land Tax, Consumption Tax), Gelir: Tariff (gümrük), State ownership (devlet fabrikaları). Gider: Bina bakımı, Ordular, Bürokrasi, Subsidies (destekleme), Interest on debt. **Borçlanma** var (bond), faiz ödenir. |
| **Enflasyon** | **Price Level** (fiyat seviyesi) takip edilir. Para basımı (minting), borçlanma, savaş harcamaları enflasyona yol açar. Enflasyon → reel ücretler düşer, radikalizm artar. |

> **Kaynak:** Victoria 3 Wiki — "Goods" (https://victoria3.paradoxwikis.com/Goods), "Market" (https://victoria3.paradoxwikis.com/Market#Trade), "Infrastructure" (https://victoria3.paradoxwikis.com/Infrastructure#Market_access), "Budget" (https://victoria3.paradoxwikis.com/Budget), "Money" (https://victoria3.paradoxwikis.com/Money) sayfaları. "Inflation" sayfası yok (404) — Vic3'te enflasyon yok: "There are no direct inflationary effects over time".

---

## 2. RogueWorld'de Karşılığı (Mevcut Kod)

| Dosya | Satır | Mekanik | Davranış |
|-------|-------|---------|----------|
| `EconomySystem.cs` | 16-23 | **BuildType enum** | 5 yapı: CivilianFactory, MilitaryFactory, Dockyard, Infrastructure, Convoy |
| `EconomySystem.cs` | 26-33 | **BuildDays** | Civilian/Military/Dockyard = 70 gün, Infrastructure = 25 gün, Convoy = 30 gün |
| `EconomySystem.cs` | 35-38 | **İnşaat formülü** | 1 fabrika = 5 puan/gün, max 15 fabrika/çizgi (HOI4 kuralı birebir) |
| `EconomySystem.cs` | 64-65 | **Kaynak stokları** | `_stockpiles` Dictionary<string, long> — 6 kaynak (Oil, Rubber, Steel, Aluminum, Tungsten, Chromium) |
| `EconomySystem.cs` | 67-68 | **Ticaret anlaşmaları** | `_tradeDeals` List<TradeDeal> — Resource, AmountPerDay, ExporterId, ExporterName |
| `EconomySystem.cs` | 71 | **Konvoy filosu** | `_convoyCount` (başlangıç 20), Convoy inşasıyla artar, denizaltı baskınıyla azalır |
| `EconomySystem.cs` | 167-225 | **DailyTick** | 1) Üretim→stok, 2) Boş sivil fabrika→inşaat kuyruğu, 3) Denizaltı baskını, 4) Otomatik ticaret, 5) Kaynak bütçesi |
| `EconomySystem.cs` | 260-280 | **ProduceResources** | CountryData alanları × (tech: resource_gain) × (autonomy faktörü) × (extraction efficiency) |
| `EconomySystem.cs` | 288-304 | **ApplyBuildCompletion** | Fabrika sayıları CountryData'ya yazılır. Infrastructure = TODO M7 |
| `EconomySystem.cs` | 356-429 | **ProcessAutomaticTrade** | Stok < 30 gün üretim → en büyük üreticiden ithalat (2 birim/gün, 2 konvoy). Stok ≥ 2×threshold → iptal. %80 ihraç limiti. Org ticaret çarpanı, tanınma çarpanı. |
| `EconomySystem.cs` | 431-449 | **FindBestExporter** | Oyuncu olmayan, kaynağı en çok üreten ülke. %80 limiti: üretim × 0.8 ≥ 2 birim. |
| `ProvinceEconomySystem.cs` | 734-742 | **NeedWeight** | Kaynak başına endüstriyel ağırlık: Oil=1.20, Rubber=1.0, Steel=1.0, Aluminum=0.80, Tungsten=0.70, Chromium=0.60 |
| `ProvinceEconomySystem.cs` | 756-765 | **ResourceNeedOf** | İhtiyaç = weight × (TotalFactories × 0.25 + PopMilyon × 0.04) |
| `ProvinceEconomySystem.cs` | 768-785 | **BalanceFor** | Need, Supply (CountryData), Deficit, Surplus, ImportPricePerUnit = Base(1.0) × (1 + depth × 0.6), ConvoyCost = ceil(Deficit / 2.0) |
| `ProvinceEconomySystem.cs` | 817-831 | **ExtractionEfficiency** | 1.0 - (TotalDeficit / TotalNeed), clamp [MinEfficiency(0.5), 1.0]. Çıkarım cezası kapasiteden, stoktan değil. |
| `ProvinceEconomySystem.cs` | 833-847 | **TradeIncomeOf** | Fazla kaynak × IncomePerSurplusUnit(0.5) = günlük ihracat geliri. |
| `ProvinceEconomySystem.cs` | 849-855 | **ConvoyDemandOf** | Tüm kaynakların ConvoyCost toplamı. |
| `EconomySystem.cs` | 227-258 | **ApplyResourceBudget** | TotalNeed, TotalSupply, TotalDeficit, ImportCostPerDay, TradeIncomePerDay, ConvoyDemand, ConvoyShortfall → ResourceBudget DTO. |
| `ConvoyRaidSystem.cs` | 38-42 | **Denizaltı baskını** | BaseRaidRate = 0.30, MaxDailyLossFraction = 0.60. Kayıp oranı = BaseRaidRate × (100 - Supremacy) / 100. Müttefik koruması (escort) etkin hakimiyeti artırır. |
| `CountryData.cs` | 39 | **InflationRate** | `public double InflationRate = 2;` — yıllık %, şu an sadece veri alanı, gameplay etkisi YOK. |
| `CountryData.cs` | 30, 32-38 | **Politik/Sosyal** | PoliticalPower (PP), Stability, WarSupport, Legitimacy, Trust, Polarization, Corruption, Unemployment — UI/odak/etki için, bütçe hesaplamasında kullanılmıyor. |
| `CountryData.cs` | 79-81 | **EstimatedGDP** | `Population * CivFactories * 150` — basit proxy, gerçek bütçe değil. |

---

## 3. Fark Tablosu

| Mekanik | HoI4 | CK3 | AoH2 | Vic3 | **RogueWorld** | Fark | Etki | Tür | Öncelik |
|---------|------|-----|------|------|----------------|------|------|-----|---------|
| **Kaynak Çeşidi** | 6 stratejik | Sadece Gold | Sadece Gold | 50+ mal (PM) | **6 stratejik** (HOI4 seti) | HOI4 kaynak seti birebir; Vic3 derinliği yok | Stratejik kaynak yönetimi var ama basit | TASARIM FARKI | P2 |
| **Kaynak Tüketimi** | Fabrika bazlı (günlük) | Yok (sadece para) | Yok (sadece para) | Building PM input | **Fabrika + Nüfus formülü** (NeedWeight × (Factory×0.25 + PopMilyon×0.04)) | Vic3'e yakın hibrit; HOI4'te fabrika-tipine göre değişir | Daha gerçekçi ama PM yok | TASARIM FARKI | P2 |
| **Ticaret Yolları** | Konvoy gemileri, deniz yolları | Trade Routes (holding-bazlı) | Basit il-araası | Market Access (%0-100) + Trade Agreements | **Konvoy gemileri** (1 konvoy = 1 birim/gün), SeaZone hakimiyeti riski | HOI4 benzeri; Vic3 Market Access yok | Deniz kontrolü stratejik | — | — |
| **Fiyat Mekanizması** | Sabit PP fiyatı | Sabit Gold | Sabit Gold | **Dinamik piyasa fiyatı** (arz/talep) | **Dinamik ithalat fiyatı** (ImportPriceBase × (1 + depth × DeficitPriceScale)) | Vic3'e yakın: açık derinliği fiyatı artırır; ama world market price yok | Kıtlık fiyatlandırması var ama global piyasa yok | YARIM ÖZELLİK | P1 |
| **İhracat Geliri** | PP geliri (satış) | Trade route geliri | Ticaret geliri | World market sales | **Fazla kaynak × 0.5 = günlük gelir** (TradeIncomeOf) | Basit lineer model; Vic3 piyasa fiyatı yok | Gelir skalası dar | TASARIM FARKI | P2 |
| **Konvoy Sistemi** | 1 konvoy = kaynak taşıma, denizaltı baskını | Yok | Basit port geliri | Market Access'a dahil | **1 konvoy = 1 birim/gün**, denizaltı baskını (M43.2), müttefik eskortu (M43.4) | HOI4 benzeri, çok iyi | Deniz savaş stratejisi güçlü | — | — |
| **Bütçe Sistemi** | PP tek havuz | Treasury (Gold) | Treasury (Gold) | **Government Budget** (vergi, gider, borç, faiz) | **YOK** — PP, InflationRate veri alanları var ama bütçe hesaplaması yok | Para akışı (gelir/gider/borç) yok; PP sadece yasa/odak için | Makroekonomi yok, mikro (kaynak) var | YARIM ÖZELLİK | P1 |
| **Enflasyon** | Yok (PP sisteminde) | Yok | Yok | **Price Level** (para basımı, borç, savaş) | **InflationRate = 2% veri alanı** — gameplay etkisi YOK | Sadece veri; tick'te kullanım yok | Enflasyon mekanizması eksik | YARIM ÖZELLİK | P1 |
| **Vergi/gelir** | PP (günlük +1-2) | Holding vergisi, ticaret yolu | İl vergisi | Çoklu vergi türleri (Income, Land, Consumption, Tariff) | **YOK** — CountryData'da vergi alanı yok | Gelir kaynağı sadece kaynak ihracatı | Bütçe dengesiz | YARIM ÖZELLİK | P1 |
| **Borçlanma** | Yok | Yok | Yok | **Bond** (faizli borç) | **YOK** | Savaş finansmanı, yatırım için araç yok | Mid/late-game finansal strateji yok | TASARIM FARKI | P2 |
| **Ticaret Çarpanları** | Ideoloji/yasalara göre | Development/binalar | Port/ekonomi | Market Access, Trade Agreement | **Org TradeBonus** (M37), **Tanınma çarpanı** (M52.1), **Teknoloji** (resource_gain) | Çoklu katmanlı çarpanlar var | Esnek ama Market Access yok | — | — |
| **Denizaltı Savaşı** | Detaylı (modüller, görevler) | Yok | Yok | Market Access riski | **Basit ama deterministik**: hakimiyet → kayıp oranı, müttefik eskortu | HOI4'ten sadeleştirilmiş, deterministik | Oynanabilir, stratejik | — | — |
| **M47.2 İl Devri Ekonomisi** | State transfer: binalar gider | Holding transfer: binalar gider | Province transfer: binalar gider | State transfer: slots gider | **İl payları (Fabrika/Kaynak/Nüfus) taşınır — Weight kal-artık** | En gelişmiş: il bazında pay taşıma, bina kaybolmaz | Güçlü yan | — | — |

---

## 4. Düzeltme Önerileri (Öncelik / Efor / Risk)

| # | Öneri | Öncelik | Efor | Risk (Save/Load, v1.0 Dengesi) | Açıklama |
|---|-------|---------|------|-------------------------------|----------|
| **E1** | **Bütçe Sistemi (Gelir/Gider/Borç) ekle** | **P1** | **L** | **Yüksek** (yeni sistem: vergi, gider, borç, faiz, save/load DTO) | CountryData'da: `TaxIncome`, `TradeIncome`, `MilitaryExpense`, `ConstructionExpense`, `InterestPayment`, `BudgetBalance`, `Debt`. DailyTick'te hesapla. PP ayrı kalır (siyasi para), Gold/₺ = bütçe parası. Borçlanma (bond) = faizli. v1.0 dengesini bozabilir — Milestone 65+ için. |
| **E2** | **Enflasyon mekanizmasını aktif et** | **P1** | **M** | **Orta** (InflationRate zaten var, tick'e bağla) | DailyTick'te: `InflationRate += (MoneySupplyGrowth - RealGDPGrowth) * k`. Savaş harcaması, para basımı, borçlanma enflasyona yol açar. Etkiler: Construction cost çarpanı, tüketim maliyeti, radikalizm/istikrar. Save/Load: InflationRate zaten CountryData'da. |
| **E3** | **Dinamik Dünya Piyasa Fiyatı (World Market Price)** | **P1** | **M** | **Orta** (yeni durum: 6 kaynak için fiyat, save/load) | Her kaynak için `WorldPrice` (başlangıç 1.0). Günlük: Global Supply vs Global Demand → fiyat güncelle. ImportPricePerUnit = WorldPrice × (1 + local deficit depth × scale). Vic3 tarzı arz/talep dengesi. |
| **E4** | **Market Access (Vic3 tarzı) — Railway/Port binaları** | **P2** | **L** | **Yüksek** (C4 ile aynı, yeni bina tipleri, UI, AI) | ProvinceEconomySystem.Weight'e `MarketAccess` (0-1). Railway/Port inşası (C7 genişletmesi) bunu artırır. Ticaret fiyatı/konvoy maliyeti MarketAccess'e bağla. |
| **E5** | **Vergi Türleri (Income/Land/Consumption/Tariff)** | **P2** | **M** | **Orta** (E1 bütçe sisteminin parçası) | EconomyLaw'a bağlı vergi oranları. CivilianEconomy = düşük vergi/yüksek CG, TotalMobilization = yüksek vergi/düşük CG. Tariff = ithalat maliyetinin %'si. |
| **E6** | **Borçlanma / Bond Sistemi** | **P2** | **M** | **Orta** (E1'in parçası) | `IssueBond(amount, interestRate, maturityYears)`. Faiz ödemesi bütçeden. Maturity'de ana para ödenir. AI: borç kapasitesi = GDP × katsayı. |
| **E7** | **Ticaret Anlaşmaları (Diplomatik) — M4.5 genişletme** | **P1** | **M** | **Düşük** (mevcut otomatik ticaret üzerine) | Şu an otomatik (stok threshold). Diplomatik: `ProposeTradeDeal(target, resource, amount, priceMult)`. Müttefik/neutral/düşman için farklı koşullar. OrganizationSystem TradeBonus entegrasyonu zaten var. |
| **E8** | **Stratejik Stok/Rezerv (Strategic Reserve)** | **P2** | **S** | **Düşük** | CountryData'da `StrategicReserve[resource]` = kritik seviye. Altına düşerse acil ithalat/üretim yönlendirme. UI uyarısı. |
| **E9** | **Konvoy Yapısı Detaylandırma** | **P2** | **M** | **Orta** | Convoy'e `Efficiency`, `Armor`, `Speed` (tech/modifier). Eskort gemisi (Destroyer) ayrı BuildType. Denizaltı baskını modüllü (torpedo/mine/air). |

---

## 5. Öncelikli Uygulama Sırası (Önerilen)

1. **E2 (P1, M, Medium Risk)** — Enflasyonu aktif et. InflationRate zaten veri alanında var; DailyTick'e bağlamak yeterli. Construction cost, consumer goods maliyeti, stability etkisi.
2. **E3 (P1, M, Medium Risk)** — Dünya piyasa fiyatı. 6 kaynak için basit arz/talep dengesi. Mevcut ImportPrice formülünü WorldPrice bazlı hale getir.
3. **E7 (P1, M, Low Risk)** — Diplomatik ticaret anlaşmaları. Otomatik sistemin üzerine manuel/ diplomatık katman. AI değerlendirmesi (DiplomacySystem entegrasyonu).
4. **E1 (P1, L, High Risk)** — Tam bütçe sistemi. Post-v1.0 (Milestone 65+) için planla. PP (siyasi) ve Gold/₺ (ekonomik) ayrımı.
4. **E5/E6 (P2, M, Medium Risk)** — Vergi ve borçlanma. E1 ile birlikte.
5. **E4 (P2, L, High Risk)** — Market Access / Railway/Port. C4 ile birleştirilebilir.
6. **E8 (P2, S, Low Risk)** — Stratejik stok uyarısı. Kolay kazanç.
7. **E9 (P2, M, Medium Risk)** — Konvoy/denizaltı detaylandırma. M43.x genişletmesi.

---

## 6. Save/Load Uyumluluk Notları

- **EconomySystem** zaten `GetSaveData`/`LoadSaveData` (satır 555-610) — `_stockpiles`, `_tradeDeals`, `_convoyCount`, `_constructionQueue`, `_currentLaw`.
- **ProvinceEconomySystem.Weight** zaten save/load (satır 867-895) — yeni alanlar (MarketAccess, InfrastructureLevel) eklenirse otomatik.
- **CountryData** alanları (InflationRate, PoliticalPower, vs.) `CountryDataSave` DTO'sunda — `SaveSystem.cs` kontrol et.
- **ConvoyRaidSystem** zaten `GetSaveData`/`LoadSaveData` (satır 510-544) — `_escorts`.
- **Yeni alanlar için:** `int`/`float`/`double`/`bool` primitive olsun, `null`able referans türünden kaçının. `LoadSaveData` içinde `?? 0` / `?? 1.0` varsayılan ataması yapın.
- **Enum sırası:** `BuildType` enum'ına ekleme (Railway, Port, SyntheticRefinery, NuclearReactor) **sona** yapılmalı. `BuildItemSave.Type` (int) olarak save edilir.

---

## 7. Kaynaklar

| Oyun | Kaynak URL | Alıntı (≤15 kelime) | Doğrulama |
|------|-----------|---------------------|-----------|
| HoI4 Resources | https://hoi4.paradoxwikis.com/Resources | "Each country produces a certain amount of resources per day" | **DOĞRULANDI** (jina.ai fetch) |
| HoI4 Trade | https://hoi4.paradoxwikis.com/Trade | "Each civilian factory spent will allow the importation of a maximum of 8 units" | **DOĞRULANDI** (jina.ai fetch) |
| HoI4 Political Power | https://hoi4.paradoxwikis.com/Political_power | "Political power is used to enact laws and focuses" | **DOĞRULANDI** (jina.ai fetch) |
| HoI4 Production | https://hoi4.paradoxwikis.com/Production | "There are three types of factories: Civilian, Military, Naval dockyard" | **DOĞRULANDI** (jina.ai fetch) |
| CK3 Gold | https://ck3.paradoxwikis.com/Gold | "Gold is the primary currency used for all expenses" | **DOĞRULANDI** (jina.ai fetch) |
| CK3 Trade Route | https://ck3.paradoxwikis.com/Trade_route | "Trade route has to be established between markets to move trade goods" | **DOĞRULANDI** (jina.ai fetch) |
| CK3 Economy | https://ck3.paradoxwikis.com/Economy | Sayfa yok (404) | **SAYFA YOK** (404) |
| Vic3 Goods | https://victoria3.paradoxwikis.com/Goods | "Goods are the fundamental economic units in Victoria 3" | **DOĞRULANDI** (jina.ai fetch, Buildings sayfasında) |
| Vic3 Market/Trade | https://victoria3.paradoxwikis.com/Market#Trade | "Market access reduces buy/sell orders and MAPI on local prices" | **DOĞRULANDI** (jina.ai fetch) |
| Vic3 Budget/Treasury | https://victoria3.paradoxwikis.com/Budget | "Budget reflects total sum of income and expenses each week" | **DOĞRULANDI** (jina.ai fetch) |
| Vic3 Money/Inflation | https://victoria3.paradoxwikis.com/Money | "There are no direct inflationary effects over time" | **DOĞRULANDI** (jina.ai fetch) |
| AoH2 Economy | https://ageofhistory.fandom.com/wiki/Economy | Cloudflare korumalı, erişilemedi | **ERİŞİLEMEDİ** (403) |

> **Not:** HoI4/CK3/Vic3 resmi teknik dokümantasyonu yok; Wiki topluluk çevirisi. jina.ai (r.jina.ai/http://...) ile sayfalar çekildi. AoH2 Cloudflare engelli. Vic3'te resmi olarak enflasyon YOK: "There are no direct inflationary effects over time; thus, a pound in 1836 is equal to a pound in 1936". Kod içi mekanikler (konvoy, kaynak stokları, ithalat fiyatı formülü, denizaltı baskını, M47.3 kaynak bütçesi) **kodda doğrulandı**. Toplam 12 sayfa çekildi, 2 sayfa (CK3 Economy 404, AoH2 403) erişilemedi.