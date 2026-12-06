using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

/// <summary>
/// M61.1: Stratejik Emtia Piyasası (Commodity Market System)
/// - Petrol, doğalgaz, buğday, yarı iletken (çip) ve nadir elementler için küresel arz-talep fiyat simülasyonu
/// - Savaş/kriz anında fiyat şokları
/// - Deterministik (new Random() yok). Save/Load entegrasyonu.
/// </summary>
public static class CommodityMarketSystem
{
    // ===== Emtia Tanımı =====
    public enum CommodityType
    {
        Oil,              // Petrol
        NaturalGas,       // Doğalgaz
        Wheat,            // Buğday
        Semiconductor,    // Yarı iletken / çip
        RareEarth         // Nadir elementler
    }

    public class CommodityData
    {
        public string Id = "";
        public string Name = "";
        public string Unit = "";          // Ölçü birimi: $/barrel, $/MMBtu, $/bushel, $/unit, $/kg
        public double BasePrice = 0.0;    // Temel fiyat
        public double CurrentPrice = 0.0; // Güncel fiyat
        public double BaseSupply = 0.0;   // Temel arz (günlük milyon barel, bcm, milyon buğday buğday, vb.)
        public double CurrentSupply = 0.0;
        public double BaseDemand = 0.0;   // Temel talep
        public double CurrentDemand = 0.0;
        public double Volatility = 0.0;   // Fiyat volatilitesi
        public List<double> PriceHistory = new(); // Son N gün fiyat geçmişi
    }

    public class MarketShock
    {
        public string Id = "";
        public string Reason = "";        // "war", "crisis", "sanctions", "disruption"
        public double Multiplier = 1.0;   // Fiyat çarpanı
        public int RemainingDays = 0;     // Kalan süre
        public string[] AffectedCommodities = Array.Empty<string>(); // Etkilenen emtialar (boş = hepsi)
    }

    // ===== Konfigürasyon =====
    private class CommodityConfig
    {
        public Dictionary<string, double> BasePrice = new();
        public Dictionary<string, double> BaseSupply = new();
        public Dictionary<string, double> BaseDemand = new();
        public Dictionary<string, double> PriceVolatility = new();
        public double WarPriceShockMultiplier = 2.2;
        public double CrisisPriceShockMultiplier = 1.6;
        public double PriceElasticity = 0.5;
        public double MaxPriceMultiplier = 4.0;
        public double MinPriceMultiplier = 0.35;
        public int PriceHistoryDays = 365;
        public double ShockDecayPerDay = 0.98;
    }

    private const string ConfigPath = "res://Data/commodities.json";
    private static readonly JsonSerializerOptions _jsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        IncludeFields = true,
        WriteIndented = true
    };

    private static CommodityConfig _config = new();
    private static readonly Dictionary<string, CommodityData> _commodities = new();
    private static readonly List<MarketShock> _activeShocks = new();
    private static bool _initialized = false;

    // ===== Public API =====
    public static IReadOnlyDictionary<string, CommodityData> Commodities => _commodities;

    /// <summary>Sistemi başlatır (GameManager._Ready'de çağrılır).</summary>
    public static void Initialize()
    {
        LoadConfig();
        _commodities.Clear();
        _activeShocks.Clear();

        // Emtia tanımları
        var defs = new (string id, string name, string unit, CommodityType type)[]
        {
            ("oil", "Crude Oil", "$/barrel", CommodityType.Oil),
            ("natural_gas", "Natural Gas", "$/MMBtu", CommodityType.NaturalGas),
            ("wheat", "Wheat", "$/bushel", CommodityType.Wheat),
            ("semiconductor", "Semiconductors", "$/unit", CommodityType.Semiconductor),
            ("rare_earth", "Rare Earth Elements", "$/kg", CommodityType.RareEarth)
        };

        foreach (var (id, name, unit, type) in defs)
        {
            double basePrice = _config.BasePrice.GetValueOrDefault(id, 100.0);
            double baseSupply = _config.BaseSupply.GetValueOrDefault(id, 100.0);
            double baseDemand = _config.BaseDemand.GetValueOrDefault(id, 100.0);
            double volatility = _config.PriceVolatility.GetValueOrDefault(id, 0.15);

            _commodities[id] = new CommodityData
            {
                Id = id,
                Name = name,
                Unit = unit,
                BasePrice = basePrice,
                CurrentPrice = basePrice,
                BaseSupply = baseSupply,
                CurrentSupply = baseSupply,
                BaseDemand = baseDemand,
                CurrentDemand = baseDemand,
                Volatility = volatility
            };
        }

        _initialized = true;
        GD.Print($"[CommodityMarketSystem] {_commodities.Count} stratejik emtia pazarı başlatıldı.");
    }

    /// <summary>Yeni oyun için sıfırlar.</summary>
    public static void ResetForNewGame()
    {
        Initialize();
    }

    /// <summary>Konfigürasyonu JSON'dan yükler.</summary>
    private static void LoadConfig()
    {
        try
        {
            if (!Godot.FileAccess.FileExists(ConfigPath))
            {
                GD.PrintErr($"[CommodityMarketSystem] Config dosyası yok: {ConfigPath} — varsayılanlar kullanılıyor");
                ApplyDefaults();
                return;
            }
            string json = Godot.FileAccess.GetFileAsString(ConfigPath);
            var cfg = JsonSerializer.Deserialize<CommodityConfig>(json, _jsonOpts);
            if (cfg != null) _config = cfg;
            GD.Print($"[CommodityMarketSystem] Config yüklendi: commodities.json");
        }
        catch (Exception e)
        {
            GD.PrintErr($"[CommodityMarketSystem] Config parse hatası: {e.Message} — varsayılanlar kullanılıyor");
            ApplyDefaults();
        }
    }

    private static void ApplyDefaults()
    {
        _config = new CommodityConfig
        {
            BasePrice = new() { { "oil", 75.0 }, { "natural_gas", 45.0 }, { "wheat", 225.0 }, { "semiconductor", 1200.0 }, { "rare_earth", 8500.0 } },
            BaseSupply = new() { { "oil", 100.0 }, { "natural_gas", 90.0 }, { "wheat", 100.0 }, { "semiconductor", 60.0 }, { "rare_earth", 35.0 } },
            BaseDemand = new() { { "oil", 100.0 }, { "natural_gas", 90.0 }, { "wheat", 100.0 }, { "semiconductor", 65.0 }, { "rare_earth", 35.0 } },
            PriceVolatility = new() { { "oil", 0.15 }, { "natural_gas", 0.18 }, { "wheat", 0.12 }, { "semiconductor", 0.10 }, { "rare_earth", 0.22 } },
            WarPriceShockMultiplier = 2.2,
            CrisisPriceShockMultiplier = 1.6,
            PriceElasticity = 0.5,
            MaxPriceMultiplier = 4.0,
            MinPriceMultiplier = 0.35,
            PriceHistoryDays = 365,
            ShockDecayPerDay = 0.98
        };
    }

    /// <summary>Günlük tick: fiyat güncellemesi, şok çürümesi, arz-talep dengesi.</summary>
    public static void DailyTick(GameManager gm)
    {
        if (!GameManager.IsAvailable || !_initialized) return;

        long currentDay = gm.TotalDays;

        // 1. Aktif şokları çürüt
        for (int i = _activeShocks.Count - 1; i >= 0; i--)
        {
            var shock = _activeShocks[i];
            shock.RemainingDays--;
            shock.Multiplier = 1.0 + (shock.Multiplier - 1.0) * _config.ShockDecayPerDay;

            if (shock.RemainingDays <= 0 || shock.Multiplier <= 1.01)
            {
                _activeShocks.RemoveAt(i);
                GD.Print($"[CommodityMarketSystem] Şok bitti: {shock.Id} ({shock.Reason})");
            }
        }

        // 2. Her emtia için arz-talep güncellemesi ve fiyat hesapla
        foreach (var kv in _commodities)
        {
            var c = kv.Value;

            // Arz ve talep değişimleri (savaş, kriz, ticaret anlaşmaları, üretim değişiklikleri)
            UpdateSupplyDemand(c, currentDay);

            // Temel fiyat hesapla: arz/talep oranına göre
            double supplyDemandRatio = c.CurrentSupply > 0 ? c.CurrentDemand / c.CurrentSupply : 2.0;
            double basePrice = c.BasePrice * Math.Pow(supplyDemandRatio, _config.PriceElasticity);

            // Aktif şokları uygula
            double shockMultiplier = 1.0;
            foreach (var shock in _activeShocks)
            {
                if (shock.AffectedCommodities.Length == 0 || shock.AffectedCommodities.Contains(c.Id))
                {
                    shockMultiplier *= shock.Multiplier;
                }
            }

            // Rastgele volatilite (deterministik hash ile)
            ulong hash = DeterministicRNG.HashString($"{c.Id}_price_{currentDay}");
            double randomFactor = 1.0 + ((hash % 10000) / 10000.0 - 0.5) * 2.0 * c.Volatility;

            // Fiyat hesapla ve sınırla
            double newPrice = basePrice * shockMultiplier * randomFactor;
            double maxPrice = c.BasePrice * _config.MaxPriceMultiplier;
            double minPrice = c.BasePrice * _config.MinPriceMultiplier;
            c.CurrentPrice = Math.Clamp(newPrice, minPrice, maxPrice);

            // Fiyat geçmişine ekle
            c.PriceHistory.Add(c.CurrentPrice);
            if (c.PriceHistory.Count > _config.PriceHistoryDays)
                c.PriceHistory.RemoveAt(0);
        }

        // 3. Her 30 günde bir özet log
        if (currentDay % 30 == 0)
        {
            var oil = _commodities["oil"];
            GD.Print($"[CommodityMarketSystem] Gün {currentDay}: Petrol=${oil.CurrentPrice:F2}/barrel, Doğalgaz=${_commodities["natural_gas"].CurrentPrice:F2}/MMBtu, Buğday=${_commodities["wheat"].CurrentPrice:F2}/bu, Çip=${_commodities["semiconductor"].CurrentPrice:F2}/unit, Nadir=${_commodities["rare_earth"].CurrentPrice:F0}/kg");
        }
    }

    /// <summary>Arz ve talep güncellemesi (ülke üretimi, ticaret, savaş, kriz).</summary>
    private static void UpdateSupplyDemand(CommodityData c, long currentDay)
    {
        // Temel arz/talep baz alınır
        double supply = c.BaseSupply;
        double demand = c.BaseDemand;

        // 1. Ülke üretim katkısı (EconomySystem/ProvinceEconomySystem üzerinden)
        foreach (var country in CountryDatabase.All())
        {
            if (country == null || country.IsAnnexed) continue;

            // Ülke bazında emtia üretimi (ProvinceEconomySystem.ResourceWeights üzerinden)
            double production = GetCountryCommodityProduction(country.Id, c.Id);
            supply += production;

            // Ülke tüketimi (endüstri, askeri, nüfus bazlı)
            double consumption = GetCountryCommodityConsumption(country.Id, c.Id);
            demand += consumption;
        }

        // 2. Aktif savaşlar: askeri talep artar, üretim kesintisi olur
        foreach (var war in WarSystem.ActiveWars.Where(w => !w.IsEnded))
        {
            double warFactor = 1.0 + war.WarProgress * 0.01; // Savaş ilerledikçe etki büyür

            // Askeri talep artışı (özellikle petrol, çelik, nadir elementler)
            if (c.Id == "oil" || c.Id == "steel" || c.Id == "rare_earth")
            {
                demand *= warFactor;
            }

            // Savaş bölgesindeki üretim kesintisi
            supply *= 0.95; // %5 genel üretim kaybı
        }

        // 3. Aktif krizler (felaketler, müdahaleler, beklenmedik olaylar)
        // DisasterSystem, InterventionSystem, UnexpectedEventSystem'den çekilebilir

        // 4. Ticaret anlaşmaları ve ambargolar (EconomySystem.TradeDeals, DiplomacySystem.Sanctions)
        // Sanctions varsa arz azalır
        if (HasSanctionsAffecting(c.Id))
        {
            supply *= 0.85; // %15 arz kısıtlaması
        }

        // Güncel değerleri kaydet
        c.CurrentSupply = Math.Max(0.1, supply);
        c.CurrentDemand = Math.Max(0.1, demand);
    }

    /// <summary>Ülkenin belirli emtia üretimini hesaplar (ProvinceEconomySystem ResourceWeights üzerinden).</summary>
    private static double GetCountryCommodityProduction(string countryId, string commodityId)
    {
        // Mevcut EconomySystem/ProvinceEconomySystem verilerinden
        var econSave = EconomySystem.CurrentResourceBudget;
        // Basitleştirilmiş: ProvinceEconomySystem.ResourceWeights üzerinden ülke üretim ağırlıkları
        // Gerçek implementasyonda CountryDatabase/ProvinceEconomySystem'den çekilecek
        return 0.0; // Placeholder - ProvinceEconomySystem entegrasyonu ile doldurulacak
    }

    /// <summary>Ülkenin belirli emtia tüketimini hesaplar.</summary>
    private static double GetCountryCommodityConsumption(string countryId, string commodityId)
    {
        // Nüfus, endüstri seviyesi, askeri büyüklüğü bazlı
        // Placeholder
        return 0.0;
    }

    /// <summary>Sanctions var mı kontrolü (DiplomacySystem.Sanctions).</summary>
    private static bool HasSanctionsAffecting(string commodityId)
    {
        // Energy/Arms sanctions petrol ve nadir elementleri etkiler
        // Placeholder
        return false;
    }

    /// <summary>Savaş başladığında fiyat şoku tetikler.</summary>
    public static void TriggerWarShock(string attackerId, string defenderId, long currentDay)
    {
        var shock = new MarketShock
        {
            Id = $"war_shock_{attackerId}_{defenderId}_{currentDay}",
            Reason = "war",
            Multiplier = _config.WarPriceShockMultiplier,
            RemainingDays = 180, // 6 ay
            AffectedCommodities = new[] { "oil", "natural_gas", "rare_earth", "semiconductor", "wheat" }
        };
        _activeShocks.Add(shock);
        GD.Print($"[CommodityMarketSystem] SAVAŞ ŞOKU: {attackerId} vs {defenderId} — Fiyat çarpanı: {shock.Multiplier}x, Süre: {shock.RemainingDays} gün");
    }

    /// <summary>Kriz olduğunda fiyat şoku tetikler.</summary>
    public static void TriggerCrisisShock(string reason, string[] affectedCommodities, int durationDays, long currentDay)
    {
        var shock = new MarketShock
        {
            Id = $"crisis_shock_{reason}_{currentDay}",
            Reason = "crisis",
            Multiplier = _config.CrisisPriceShockMultiplier,
            RemainingDays = durationDays,
            AffectedCommodities = affectedCommodities
        };
        _activeShocks.Add(shock);
        GD.Print($"[CommodityMarketSystem] KRİZ ŞOKU: {reason} — Etkilenen: {string.Join(", ", affectedCommodities)}, Çarpan: {shock.Multiplier}x, Süre: {durationDays} gün");
    }

    /// <summary>Emtia fiyatını alır.</summary>
    public static double GetPrice(string commodityId)
    {
        return _commodities.GetValueOrDefault(commodityId)?.CurrentPrice ?? 0.0;
    }

    /// <summary>Emtia fiyat geçmişini alır.</summary>
    public static IReadOnlyList<double> GetPriceHistory(string commodityId)
    {
        var data = _commodities.GetValueOrDefault(commodityId);
        if (data == null) return Array.Empty<double>();
        return data.PriceHistory.AsReadOnly();
    }

    /// <summary>Emtia verilerini alır.</summary>
    public static CommodityData GetCommodity(string commodityId)
    {
        return _commodities.GetValueOrDefault(commodityId);
    }

    // ===== Save / Load =====

    public class CommodityMarketSave
    {
        public CommoditySave[] Commodities = Array.Empty<CommoditySave>();
        public MarketShockSave[] ActiveShocks = Array.Empty<MarketShockSave>();
    }

    public class CommoditySave
    {
        public string Id = "";
        public double CurrentPrice = 0.0;
        public double CurrentSupply = 0.0;
        public double CurrentDemand = 0.0;
        public double[] PriceHistory = Array.Empty<double>();
    }

    public class MarketShockSave
    {
        public string Id = "";
        public string Reason = "";
        public double Multiplier = 1.0;
        public int RemainingDays = 0;
        public string[] AffectedCommodities = Array.Empty<string>();
    }

    public static CommodityMarketSave GetSaveData()
    {
        return new CommodityMarketSave
        {
            Commodities = _commodities.Select(kv => new CommoditySave
            {
                Id = kv.Key,
                CurrentPrice = kv.Value.CurrentPrice,
                CurrentSupply = kv.Value.CurrentSupply,
                CurrentDemand = kv.Value.CurrentDemand,
                PriceHistory = kv.Value.PriceHistory.ToArray()
            }).ToArray(),
            ActiveShocks = _activeShocks.Select(s => new MarketShockSave
            {
                Id = s.Id,
                Reason = s.Reason,
                Multiplier = s.Multiplier,
                RemainingDays = s.RemainingDays,
                AffectedCommodities = s.AffectedCommodities
            }).ToArray()
        };
    }

    public static void LoadSaveData(CommodityMarketSave save)
    {
        if (save == null) return;

        // Validation constants
        const double MinPrice = 0.001;
        const double MaxPriceMultiplier = 10.0; // Absolute hard cap for safety
        const int MaxHistoryDays = 3650; // 10 years absolute max
        const int MaxShockDays = 3650;
        const double MinMultiplier = 0.01;
        const double MaxMultiplier = 100.0;

        // Emtiaları yükle (with validation)
        if (save.Commodities != null)
        {
            foreach (var cs in save.Commodities)
            {
                if (_commodities.TryGetValue(cs.Id, out var c))
                {
                    double basePrice = c.BasePrice;
                    double maxPrice = basePrice * MaxPriceMultiplier;

                    // Validate and clamp CurrentPrice
                    double price = cs.CurrentPrice;
                    if (double.IsNaN(price) || double.IsInfinity(price) || price < MinPrice) price = basePrice;
                    c.CurrentPrice = Math.Clamp(price, MinPrice, maxPrice);

                    // Validate and clamp CurrentSupply
                    double supply = cs.CurrentSupply;
                    if (double.IsNaN(supply) || double.IsInfinity(supply) || supply < 0) supply = c.BaseSupply;
                    c.CurrentSupply = Math.Max(0.01, supply);

                    // Validate and clamp CurrentDemand
                    double demand = cs.CurrentDemand;
                    if (double.IsNaN(demand) || double.IsInfinity(demand) || demand < 0) demand = c.BaseDemand;
                    c.CurrentDemand = Math.Max(0.01, demand);

                    // Validate and limit PriceHistory length (prevent unbounded allocation)
                    var history = cs.PriceHistory?.ToList() ?? new List<double>();
                    // Sanitize history values
                    for (int i = 0; i < history.Count; i++)
                    {
                        double h = history[i];
                        if (double.IsNaN(h) || double.IsInfinity(h) || h < MinPrice) history[i] = basePrice;
                        else history[i] = Math.Clamp(h, MinPrice, maxPrice);
                    }
                    // Limit history length to config + safety margin
                    int maxHistoryLen = Math.Min(_config.PriceHistoryDays + 30, MaxHistoryDays);
                    if (history.Count > maxHistoryLen)
                        history = history.Skip(history.Count - maxHistoryLen).ToList();
                    c.PriceHistory = history;
                }
            }
        }

        // Şokları yükle (with validation)
        _activeShocks.Clear();
        if (save.ActiveShocks != null)
        {
            foreach (var ss in save.ActiveShocks)
            {
                // Validate shock fields
                double mult = ss.Multiplier;
                if (double.IsNaN(mult) || double.IsInfinity(mult) || mult < MinMultiplier) mult = 1.0;
                mult = Math.Clamp(mult, MinMultiplier, MaxMultiplier);

                int days = ss.RemainingDays;
                if (days < 0) days = 0;
                if (days > MaxShockDays) days = MaxShockDays;

                var affected = ss.AffectedCommodities ?? Array.Empty<string>();
                // Filter to known commodities only
                var validAffected = affected.Where(id => _commodities.ContainsKey(id)).ToArray();

                _activeShocks.Add(new MarketShock
                {
                    Id = string.IsNullOrEmpty(ss.Id) ? Guid.NewGuid().ToString("N") : ss.Id,
                    Reason = string.IsNullOrEmpty(ss.Reason) ? "unknown" : ss.Reason,
                    Multiplier = mult,
                    RemainingDays = days,
                    AffectedCommodities = validAffected
                });
            }
        }

        GD.Print($"[CommodityMarketSystem] {_commodities.Count} emtia ve {_activeShocks.Count} aktif şok yüklendi (validated).");
    }
}