using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

/// <summary>
/// M61.2: İkili Ticaret Anlaşmaları, Gümrük Tarifeleri & Ambargolar
/// - Serbest ticaret, gümrük birliği, imtiyazlı ticaret, stratejik ortaklık anlaşmaları
/// - Kategori bazlı gümrük tarifeleri ve dinamik tarife değişiklikleri
/// - Ambargolar (tam, silah, teknoloji, enerji, finansal) ve ticaret kısıtlamaları
/// - Uyuşmazlık çözme mekanizması (anti-damping, destek ihlali, FI hırsızlığı)
/// - Deterministik (new Random() yok). Save/Load entegrasyonu.
/// </summary>
public static class BilateralTradeSystem
{
    // ===== Veri Modelleri =====

    public enum TradeAgreementType
    {
        FreeTradeAgreement,      // Serbest Ticaret Anlaşması (FTA)
        CustomsUnion,            // Gümrük Birliği
        PreferentialTradeAgreement, // İmtiazlı Ticaret Anlaşması (PTA)
        StrategicPartnership     // Stratejik Ortaklık
    }

    public enum TariffCategory
    {
        RawMaterials,     // Hammaddeler
        IntermediateGoods, // Ara Mamüller
        ConsumerGoods,    // Tüketim Malları
        HighTech          // Yüksek Teknoloji
    }

    public enum EmbargoType
    {
        FullEmbargo,        // Tam Ambargo
        ArmsEmbargo,        // Silah Ambargosu
        TechnologyEmbargo,  // Teknoloji Ambargosu
        EnergyEmbargo,      // Enerji Ambargosu
        FinancialSanctions  // Finansal Yaptırımlar
    }

    public enum DisputeType
    {
        AntiDumping,
        SubsidyViolation,
        IPTheft,
        StandardsBarrier
    }

    public class TradeAgreement
    {
        public string Id = "";
        public TradeAgreementType Type;
        public string CountryA = "";
        public string CountryB = "";
        public int DaySigned = 0;
        public int DurationDays = 365;
        public bool Active = true;
        public int RelationDelta = 0;
        public float TensionEffect = 0f;

        // Anlaşma detayları
        public double TariffReduction = 1.0;      // 1.0 = %100 indirim (serbest ticaret)
        public bool QuotaRemoval = false;
        public bool StandardHarmonization = false;
        public bool CommonExternalTariff = false;
        public bool TechTransfer = false;
        public bool InvestmentProtection = false;

        // Etkiler
        public double TradeVolumeMultiplier = 1.0;
        public double GDPGrowthBonus = 0.0;
        public double ConsumerPriceReduction = 0.0;
        public double TechResearchBonus = 0.0;
        public double InvestmentBonus = 0.0;

        public string Key => $"{CountryA}-{CountryB}-{Type}";
    }

    public class TariffRate
    {
        public string CountryA = "";  // İhraç eden
        public string CountryB = "";  // İthal eden
        public TariffCategory Category;
        public string Product = "";   // Boş = kategori genel
        public double Rate = 0.10;    // %10 varsayılan
        public int DaySet = 0;
        public int LastChangedDay = 0;

        public string Key => $"{CountryA}->{CountryB}-{Category}-{Product}";
    }

    public class Embargo
    {
        public string Id = "";
        public EmbargoType Type;
        public string InitiatorId = "";   // Ambargoyu uygulayan
        public string TargetId = "";      // Hedef ülke
        public int DayStarted = 0;
        public int DurationDays = 180;
        public bool Active = true;
        public double TradeBlockMultiplier = 1.0;  // 1.0 = %100 blokaj
        public bool AssetFreeze = false;
        public bool FinancialBlock = false;
        public bool TravelBan = false;
        public TariffCategory[] TargetCategories = Array.Empty<TariffCategory>();
        public string[] TargetProducts = Array.Empty<string>();
        public int RelationDelta = 0;
        public float TensionEffect = 0f;
        public bool RequiresUNApproval = false;
        public bool UNApproved = false;

        public string Key => $"{InitiatorId}->{TargetId}-{Type}";
    }

    public class TradeDispute
    {
        public string Id = "";
        public DisputeType Type;
        public string ComplainantId = "";   // Şikayetçi
        public string RespondentId = "";    // Davalı
        public string Product = "";
        public int DayFiled = 0;
        public int ResolutionDays = 90;
        public int DaysRemaining = 90;
        public bool Active = true;
        public bool Resolved = false;
        public bool InFavorOfComplainant = false;
        public double ImposedTariff = 0.0;

        public string Key => $"{ComplainantId}->{RespondentId}-{Type}-{Product}";
    }

    public class TradeFlow
    {
        public string ExporterId = "";
        public string ImporterId = "";
        public string Product = "";
        public double VolumePerDay = 0.0;
        public double ValuePerDay = 0.0;
        public double AppliedTariff = 0.0;
        public bool BlockedByEmbargo = false;
        public bool UnderDispute = false;
    }

    // ===== Konfigürasyon =====

    private class TradeConfig
    {
        public double BaseTariffRate = 0.10;
        public double MaxTariffRate = 0.50;
        public double EmbargoPenaltyMultiplier = 3.0;
        public int FTAFormationCost = 100;
        public int CustomsUnionCost = 150;
        public int TradeDealDurationDays = 365;
        public int TariffChangeCooldownDays = 30;
        public int EmbargoDurationDays = 180;
        public bool MostFavoredNationClauses = true;
        public bool DisputeSettlementEnabled = true;

        public Dictionary<string, double> CategoryBaseRates = new()
        {
            { "RawMaterials", 0.05 },
            { "IntermediateGoods", 0.10 },
            { "ConsumerGoods", 0.15 },
            { "HighTech", 0.20 }
        };

        public Dictionary<string, int> AgreementCosts = new()
        {
            { "FreeTradeAgreement", 100 },
            { "CustomsUnion", 150 },
            { "PreferentialTradeAgreement", 50 },
            { "StrategicPartnership", 200 }
        };

        public Dictionary<string, int> AgreementDurations = new()
        {
            { "FreeTradeAgreement", 365 },
            { "CustomsUnion", 730 },
            { "PreferentialTradeAgreement", 365 },
            { "StrategicPartnership", 1095 }
        };

        public Dictionary<string, int> AgreementMinRelations = new()
        {
            { "FreeTradeAgreement", 30 },
            { "CustomsUnion", 50 },
            { "PreferentialTradeAgreement", 10 },
            { "StrategicPartnership", 60 }
        };
    }

    private const string ConfigPath = "res://Data/trade_agreements.json";
    private static readonly JsonSerializerOptions _jsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        IncludeFields = true,
        WriteIndented = true
    };

    private static TradeConfig _config = new();
    private static bool _initialized = false;

    // ===== Durum =====
    private static readonly Dictionary<string, TradeAgreement> _agreements = new();
    private static readonly Dictionary<string, TariffRate> _tariffs = new();
    private static readonly Dictionary<string, Embargo> _embargoes = new();
    private static readonly Dictionary<string, TradeDispute> _disputes = new();
    private static readonly List<TradeFlow> _tradeFlows = new();

    // ===== Public API =====

    public static IReadOnlyDictionary<string, TradeAgreement> Agreements => _agreements;
    public static IReadOnlyDictionary<string, TariffRate> Tariffs => _tariffs;
    public static IReadOnlyDictionary<string, Embargo> Embargoes => _embargoes;
    public static IReadOnlyDictionary<string, TradeDispute> Disputes => _disputes;
    public static IReadOnlyList<TradeFlow> TradeFlows => _tradeFlows;

    /// <summary>Sistemi başlatır (GameManager._Ready'de çağrılır).</summary>
    public static void Initialize()
    {
        LoadConfig();
        _agreements.Clear();
        _tariffs.Clear();
        _embargoes.Clear();
        _disputes.Clear();
        _tradeFlows.Clear();

        // Başlangıç gümrük tarifelerini ayarla (kategori bazlı varsayılanlar)
        InitializeDefaultTariffs();

        _initialized = true;
        GD.Print($"[BilateralTradeSystem] İkili ticaret sistemi başlatıldı — Anlaşma: {_agreements.Count}, Tarife: {_tariffs.Count}, Ambargo: {_embargoes.Count}");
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
                GD.PrintErr($"[BilateralTradeSystem] Config dosyası yok: {ConfigPath} — varsayılanlar kullanılıyor");
                ApplyDefaults();
                return;
            }
            string json = Godot.FileAccess.GetFileAsString(ConfigPath);
            var cfg = JsonSerializer.Deserialize<TradeConfigWrapper>(json, _jsonOpts);
            if (cfg != null)
            {
                _config = cfg.ToConfig();
                GD.Print($"[BilateralTradeSystem] Config yüklendi: trade_agreements.json");
            }
        }
        catch (Exception e)
        {
            GD.PrintErr($"[BilateralTradeSystem] Config parse hatası: {e.Message} — varsayılanlar kullanılıyor");
            ApplyDefaults();
        }
    }

    private static void ApplyDefaults()
    {
        _config = new TradeConfig();
    }

    /// <summary>Varsayılan gümrük tarifelerini başlatır.</summary>
    private static void InitializeDefaultTariffs()
    {
        var allCountries = CountryDatabase.All().ToList();
        foreach (var a in allCountries)
        {
            foreach (var b in allCountries)
            {
                if (a.Id == b.Id) continue;

                foreach (var cat in Enum.GetValues<TariffCategory>())
                {
                    string catName = cat.ToString();
                    double baseRate = _config.CategoryBaseRates.GetValueOrDefault(catName, 0.10);

                    var tariff = new TariffRate
                    {
                        CountryA = a.Id,
                        CountryB = b.Id,
                        Category = cat,
                        Rate = baseRate,
                        DaySet = GameManager.Instance?.TotalDays ?? 0,
                        LastChangedDay = GameManager.Instance?.TotalDays ?? 0
                    };
                    _tariffs[tariff.Key] = tariff;
                }
            }
        }
    }

    // ===== Günlük Tick =====

    /// <summary>Günlük tick: ambargo süresi, uyuşmazlık çözümü, anlaşma yenileme.</summary>
    public static void DailyTick(long currentDay)
    {
        if (!_initialized) return;

        // 1. Aktif ambargoları süresi dolunca kaldır
        for (int i = _embargoes.Count - 1; i >= 0; i--)
        {
            var embargo = _embargoes.Values.ElementAt(i);
            if (embargo.Active && currentDay - embargo.DayStarted >= embargo.DurationDays)
            {
                embargo.Active = false;
                GD.Print($"[BilateralTradeSystem] Ambargo süresi doldu: {embargo.Key}");
            }
        }

        // 2. Ticaret uyuşmazlıklarını çöz
        if (_config.DisputeSettlementEnabled)
        {
            foreach (var dispute in _disputes.Values.Where(d => d.Active && !d.Resolved))
            {
                dispute.DaysRemaining--;
                if (dispute.DaysRemaining <= 0)
                {
                    ResolveDispute(dispute, currentDay);
                }
            }
        }

        // 3. Anlaşma süreleri kontrol et (yenileme hatırlatması)
        foreach (var agreement in _agreements.Values.Where(a => a.Active))
        {
            int daysRemaining = agreement.DaySigned + agreement.DurationDays - (int)currentDay;
            if (daysRemaining == 30) // 30 gün önce uyar
            {
                GD.Print($"[BilateralTradeSystem] Anlaşma yakında dolacak: {agreement.Key} ({daysRemaining} gün kaldı)");
            }
            else if (daysRemaining <= 0)
            {
                agreement.Active = false;
                GD.Print($"[BilateralTradeSystem] Anlaşma süresi doldu: {agreement.Key}");
            }
        }

        // 4. Ticaret akışlarını yeniden hesapla (her 30 günde bir)
        if (currentDay % 30 == 0)
        {
            RecalculateTradeFlows(currentDay);
        }
    }

    // ===== Anlaşma İşlemleri =====

    /// <summary>İki ülke arasında ticaret anlaşması imzalar.</summary>
    public static bool SignTradeAgreement(string countryA, string countryB, TradeAgreementType type, long currentDay)
    {
        var a = CountryDatabase.Get(countryA);
        var b = CountryDatabase.Get(countryB);
        if (a == null || b == null || a.IsAnnexed || b.IsAnnexed || countryA == countryB)
            return false;

        // M52.1: Tanınmamış ülke FTA/Gümrük Birliği imzalayamaz
        if (type != TradeAgreementType.PreferentialTradeAgreement)
        {
            if (RecognitionSystem.WasBorn(countryA) && !RecognitionSystem.IsFullyRecognized(countryA))
            {
                GD.Print($"[BilateralTradeSystem] Anlaşma REDDEDİLDİ: {countryA} tam tanınmadı — {type} imzalayamaz");
                return false;
            }
            if (RecognitionSystem.WasBorn(countryB) && !RecognitionSystem.IsFullyRecognized(countryB))
            {
                GD.Print($"[BilateralTradeSystem] Anlaşma REDDEDİLDİ: {countryB} tam tanınmadı — {type} imzalayamaz");
                return false;
            }
        }

        // Aynı türde aktif anlaşma var mı?
        if (_agreements.Values.Any(x => x.Active &&
             ((x.CountryA == countryA && x.CountryB == countryB) || (x.CountryA == countryB && x.CountryB == countryA)) &&
             x.Type == type))
            return false;

        // İlişki kontrolü
        int relation = DiplomacySystem.GetRelation(countryA, countryB);
        int minRelation = _config.AgreementMinRelations.GetValueOrDefault(type.ToString(), 0);
        if (relation < minRelation)
        {
            GD.Print($"[BilateralTradeSystem] Anlaşma REDDEDİLDİ: {countryA}-{countryB} ilişki ({relation}) < minimum ({minRelation})");
            return false;
        }

        // PP maliyeti (her iki taraf da öder)
        int cost = _config.AgreementCosts.GetValueOrDefault(type.ToString(), 100);
        if (a.PoliticalPower < cost || b.PoliticalPower < cost)
            return false;

        a.PoliticalPower -= cost;
        b.PoliticalPower -= cost;

        // Anlaşma detaylarını konfigürasyondan al
        var agreementDef = GetAgreementDefinition(type);
        int duration = _config.AgreementDurations.GetValueOrDefault(type.ToString(), 365);

        // A<B sıralı kimlik
        string first = string.Compare(countryA, countryB, StringComparison.Ordinal) < 0 ? countryA : countryB;
        string second = string.Compare(countryA, countryB, StringComparison.Ordinal) < 0 ? countryB : countryA;
        string id = $"{first}-{second}-{type}-{currentDay}";

        // İlişki etkisi
        int relationDelta = type switch
        {
            TradeAgreementType.FreeTradeAgreement => 10,
            TradeAgreementType.CustomsUnion => 15,
            TradeAgreementType.PreferentialTradeAgreement => 5,
            TradeAgreementType.StrategicPartnership => 20,
            _ => 5
        };
        float tensionEffect = type == TradeAgreementType.StrategicPartnership ? -2f : -1f;

        // İki yönlü ilişkiye etki
        DiplomacySystem.ModifyRelation(countryA, countryB, relationDelta);
        DiplomacySystem.ModifyRelation(countryB, countryA, relationDelta);
        if (tensionEffect != 0f)
            DiplomacySystem.IncreaseTension(tensionEffect);

        // Gümrük tarifelerini güncelle
        UpdateTariffsForAgreement(countryA, countryB, type, true);

        var agreement = new TradeAgreement
        {
            Id = id,
            Type = type,
            CountryA = countryA,
            CountryB = countryB,
            DaySigned = (int)currentDay,
            DurationDays = duration,
            Active = true,
            RelationDelta = relationDelta,
            TensionEffect = tensionEffect,
            TariffReduction = agreementDef?.TariffReduction ?? 1.0,
            QuotaRemoval = agreementDef?.QuotaRemoval ?? false,
            StandardHarmonization = agreementDef?.StandardHarmonization ?? false,
            CommonExternalTariff = agreementDef?.CommonExternalTariff ?? false,
            TechTransfer = agreementDef?.TechTransfer ?? false,
            InvestmentProtection = agreementDef?.InvestmentProtection ?? false,
            TradeVolumeMultiplier = agreementDef?.Effects?.TradeVolumeMultiplier ?? 1.0,
            GDPGrowthBonus = agreementDef?.Effects?.GDPGrowthBonus ?? 0.0,
            ConsumerPriceReduction = agreementDef?.Effects?.ConsumerPriceReduction ?? 0.0,
            TechResearchBonus = agreementDef?.Effects?.TechResearchBonus ?? 0.0,
            InvestmentBonus = agreementDef?.Effects?.InvestmentBonus ?? 0.0
        };

        _agreements[id] = agreement;

        GD.Print($"[BilateralTradeSystem] Anlaşma imzalandı: {countryA} ↔ {countryB} ({type}, gün {currentDay}, " +
                 $"ilişki {relationDelta:+#;-#;0}, tension {tensionEffect:+#;-#;0}, süre {duration} gün)");
        return true;
    }

    /// <summary>Anlaşmayı iptal eder.</summary>
    public static bool CancelTradeAgreement(string agreementId)
    {
        if (!_agreements.TryGetValue(agreementId, out var agr) || !agr.Active) return false;

        agr.Active = false;

        // Geri alma cezası: ilişki düşüşü
        int relationPenalty = -Math.Abs(agr.RelationDelta) / 2;
        if (relationPenalty != 0)
        {
            DiplomacySystem.ModifyRelation(agr.CountryA, agr.CountryB, relationPenalty);
            DiplomacySystem.ModifyRelation(agr.CountryB, agr.CountryA, relationPenalty);
        }
        DiplomacySystem.IncreaseTension(2f);

        // Gümrük tarifelerini eski haline getir
        UpdateTariffsForAgreement(agr.CountryA, agr.CountryB, agr.Type, false);

        GD.Print($"[BilateralTradeSystem] Anlaşma iptal edildi: {agreementId}, ilişki {relationPenalty:+#;-#;0}");
        return true;
    }

    /// <summary>Anlaşma tanımını JSON'dan alır.</summary>
    private static AgreementDefinition GetAgreementDefinition(TradeAgreementType type)
    {
        try
        {
            if (!Godot.FileAccess.FileExists(ConfigPath)) return null;
            string json = Godot.FileAccess.GetFileAsString(ConfigPath);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("TradeAgreementTypes", out var types))
            {
                foreach (var t in types.EnumerateArray())
                {
                    if (t.GetProperty("Type").GetString() == type.ToString())
                    {
                        return new AgreementDefinition
                        {
                            TariffReduction = t.GetProperty("TariffReduction").GetDouble(),
                            QuotaRemoval = t.GetProperty("QuotaRemoval").GetBoolean(),
                            StandardHarmonization = t.GetProperty("StandardHarmonization").GetBoolean(),
                            CommonExternalTariff = t.TryGetProperty("CommonExternalTariff", out var cet) ? cet.GetBoolean() : false,
                            TechTransfer = t.TryGetProperty("TechTransfer", out var tt) ? tt.GetBoolean() : false,
                            InvestmentProtection = t.TryGetProperty("InvestmentProtection", out var ip) ? ip.GetBoolean() : false,
                            Effects = t.TryGetProperty("Effects", out var eff) ? new AgreementEffects
                            {
                                TradeVolumeMultiplier = eff.TryGetProperty("TradeVolumeMultiplier", out var tvm) ? tvm.GetDouble() : 1.0,
                                GDPGrowthBonus = eff.TryGetProperty("GDPGrowthBonus", out var gdp) ? gdp.GetDouble() : 0.0,
                                ConsumerPriceReduction = eff.TryGetProperty("ConsumerPriceReduction", out var cpr) ? cpr.GetDouble() : 0.0,
                                TechResearchBonus = eff.TryGetProperty("TechResearchBonus", out var trb) ? trb.GetDouble() : 0.0,
                                InvestmentBonus = eff.TryGetProperty("InvestmentBonus", out var ib) ? ib.GetDouble() : 0.0
                            } : new AgreementEffects()
                        };
                    }
                }
            }
        }
        catch { }
        return null;
    }

    private class AgreementDefinition
    {
        public double TariffReduction;
        public bool QuotaRemoval;
        public bool StandardHarmonization;
        public bool CommonExternalTariff;
        public bool TechTransfer;
        public bool InvestmentProtection;
        public AgreementEffects Effects = new();
    }

    private class AgreementEffects
    {
        public double TradeVolumeMultiplier = 1.0;
        public double GDPGrowthBonus = 0.0;
        public double ConsumerPriceReduction = 0.0;
        public double TechResearchBonus = 0.0;
        public double InvestmentBonus = 0.0;
    }

    /// <summary>Anlaşma için gümrük tarifelerini günceller.</summary>
    private static void UpdateTariffsForAgreement(string a, string b, TradeAgreementType type, bool applying)
    {
        double reduction = type switch
        {
            TradeAgreementType.FreeTradeAgreement => 1.0,
            TradeAgreementType.CustomsUnion => 1.0,
            TradeAgreementType.PreferentialTradeAgreement => 0.5,
            TradeAgreementType.StrategicPartnership => 0.7,
            _ => 0.0
        };

        foreach (var cat in Enum.GetValues<TariffCategory>())
        {
            var keyAB = $"{a}->{b}-{cat}-";
            var keyBA = $"{b}->{a}-{cat}-";

            if (_tariffs.TryGetValue(keyAB, out var t1))
            {
                if (applying) t1.Rate *= (1.0 - reduction);
                else t1.Rate = _config.CategoryBaseRates.GetValueOrDefault(cat.ToString(), 0.10);
                t1.LastChangedDay = GameManager.Instance?.TotalDays ?? 0;
            }
            if (_tariffs.TryGetValue(keyBA, out var t2))
            {
                if (applying) t2.Rate *= (1.0 - reduction);
                else t2.Rate = _config.CategoryBaseRates.GetValueOrDefault(cat.ToString(), 0.10);
                t2.LastChangedDay = GameManager.Instance?.TotalDays ?? 0;
            }
        }
    }

    // ===== Tarife İşlemleri =====

    /// <summary>İki ülke arasında belirli kategori/ürün için gümrük tarifesini ayarlar.</summary>
    public static bool SetTariff(string importerId, string exporterId, TariffCategory category, string product, double rate, long currentDay, bool bypassMFN = false)
    {
        var importer = CountryDatabase.Get(importerId);
        var exporter = CountryDatabase.Get(exporterId);
        if (importer == null || exporter == null || importer.IsAnnexed || exporter.IsAnnexed)
            return false;

        // Cooldown kontrolü
        string key = $"{exporterId}->{importerId}-{category}-{product}";
        double existingRate = 0.0;
        bool hasExisting = _tariffs.TryGetValue(key, out var existing);
        if (hasExisting)
        {
            existingRate = existing.Rate;
            if (currentDay - existing.LastChangedDay < _config.TariffChangeCooldownDays)
            {
                GD.Print($"[BilateralTradeSystem] Tarife değişikliği beklemede: {key} ({_config.TariffChangeCooldownDays - (currentDay - existing.LastChangedDay)} gün kaldı)");
                return false;
            }
        }
        else
        {
            // Yeni tarife - varsayılan kategori tarifesi
            existingRate = _config.CategoryBaseRates.GetValueOrDefault(category.ToString(), 0.10);
        }

        // Sınırları uygula
        rate = Math.Clamp(rate, 0.0, _config.MaxTariffRate);

        // MFN (En Çok Fayda Sağlanan Ulke) klözü: eğer aktif FTA/Gümrük Birliği varsa tek taraflı artırma engellenir
        // Ayrıca importer'ın diğer FTA/Gümrük Birliği ortaklarının tarifelerinden DÜŞÜK bir tarife ayarlanması da engellenir
        if (_config.MostFavoredNationClauses && !bypassMFN)
        {
            // 1. Bu çift arasında aktif FTA/Gümrük Birliği varsa artırma engellenir
            bool hasDirectFTA = _agreements.Values.Any(x => x.Active &&
                ((x.CountryA == importerId && x.CountryB == exporterId) || (x.CountryA == exporterId && x.CountryB == importerId)) &&
                (x.Type == TradeAgreementType.FreeTradeAgreement || x.Type == TradeAgreementType.CustomsUnion));

            if (hasDirectFTA && rate > existingRate)
            {
                GD.Print($"[BilateralTradeSystem] MFN klözü: {importerId}-{exporterId} arası FTA varken tarife artırılamaz");
                return false;
            }

            // 2. Importer'ın diğer FTA/Gümrük Birliği ortakları varsa, onların tarifesinden DÜŞÜK ayarlanamaz
            // (MFN ilkesi: en düşük tarife tüm ortaklara uygulanmalı)
            var otherFTAs = _agreements.Values.Where(x => x.Active &&
                ((x.CountryA == importerId && x.CountryB != exporterId) || (x.CountryB == importerId && x.CountryA != exporterId)) &&
                (x.Type == TradeAgreementType.FreeTradeAgreement || x.Type == TradeAgreementType.CustomsUnion)).ToList();

            foreach (var otherFTA in otherFTAs)
            {
                string otherPartner = otherFTA.CountryA == importerId ? otherFTA.CountryB : otherFTA.CountryA;
                string otherKey = $"{otherPartner}->{importerId}-{category}-{product}";
                if (_tariffs.TryGetValue(otherKey, out var otherTariff))
                {
                    if (rate < otherTariff.Rate)
                    {
                        GD.Print($"[BilateralTradeSystem] MFN klözü: {importerId}->{exporterId} ({category}/{product}) tarife %{rate*100:F1}, " +
                                 $"diğer FTA ortak {otherPartner} için %{otherTariff.Rate*100:F1}'dan düşük olamaz");
                        return false;
                    }
                }
            }
        }

        var tariff = new TariffRate
        {
            CountryA = exporterId,
            CountryB = importerId,
            Category = category,
            Product = product,
            Rate = rate,
            DaySet = (int)currentDay,
            LastChangedDay = (int)currentDay
        };
        _tariffs[key] = tariff;

        // İlişki etkisi (tarife artışı = ilişki düşüşü)
        if (rate > existingRate)
        {
            int delta = (int)Math.Round((rate - existingRate) * -50); // Her %1 artış = -0.5 ilişki
            DiplomacySystem.ModifyRelation(importerId, exporterId, delta);
            DiplomacySystem.ModifyRelation(exporterId, importerId, delta);
        }

        GD.Print($"[BilateralTradeSystem] Tarife ayarlandı: {exporterId} → {importerId} ({category}/{product}) = %{rate*100:F1}");
        return true;
    }

    /// <summary>İthalatçı için uygulanan etkin tarife oranını alır (anlaşmalar + ambargolar dahil).</summary>
    public static double GetEffectiveTariff(string importerId, string exporterId, string product, TariffCategory category)
    {
        string key = $"{exporterId}->{importerId}-{category}-{product}";
        if (_tariffs.TryGetValue(key, out var tariff))
        {
            double rate = tariff.Rate;

            // Aktif ambargo var mı? (UNApproved olanlar hariç)
            var embargo = _embargoes.Values.FirstOrDefault(e => e.Active && e.UNApproved &&
                e.InitiatorId == importerId && e.TargetId == exporterId &&
                (e.TargetCategories.Length == 0 || e.TargetCategories.Contains(category) ||
                 (e.TargetProducts.Length > 0 && e.TargetProducts.Contains(product))));

            if (embargo != null)
            {
                rate = Math.Min(1.0, rate * _config.EmbargoPenaltyMultiplier); // Ambargo cezası
            }

            return rate;
        }

        // Varsayılan kategori tarifesi
        return _config.CategoryBaseRates.GetValueOrDefault(category.ToString(), 0.10);
    }

    // ===== Ambargo İşlemleri =====

    /// <summary>Ambargo uygular.</summary>
    public static bool ImposeEmbargo(string initiatorId, string targetId, EmbargoType type, int durationDays, long currentDay)
    {
        var initiator = CountryDatabase.Get(initiatorId);
        var target = CountryDatabase.Get(targetId);
        if (initiator == null || target == null || initiator.IsAnnexed || target.IsAnnexed || initiatorId == targetId)
            return false;

        // Aynı türde aktif ambargo var mı?
        if (_embargoes.Values.Any(e => e.Active && e.InitiatorId == initiatorId && e.TargetId == targetId && e.Type == type))
            return false;

        // İlişki kontrolü
        int relation = DiplomacySystem.GetRelation(initiatorId, targetId);
        var embargoDef = GetEmbargoDefinition(type);
        int minRelation = embargoDef?.MinRelation ?? -50;
        if (relation > minRelation)
        {
            GD.Print($"[BilateralTradeSystem] Ambargo REDDEDİLDİ: {initiatorId}-{targetId} ilişki ({relation}) > minimum ({minRelation})");
            return false;
        }

        // PP maliyeti
        int cost = embargoDef?.CostPP ?? 50;
        if (initiator.PoliticalPower < cost) return false;
        initiator.PoliticalPower -= cost;

        // BM onayı gerekli mi?
        bool unApproved = false;
        if (embargoDef?.RequiresUNApproval == true)
        {
            // BM Güvenlik Konseyi'da veto hakkı olan ülkelerden biri initiator ise onaylı say
            var vetoCountries = new[] { "USA", "RUS", "CHN", "FRA", "GBR" };
            unApproved = vetoCountries.Contains(initiatorId);
            if (!unApproved)
            {
                GD.Print($"[BilateralTradeSystem] Ambargo BM onayı bekliyor: {initiatorId} -> {targetId} ({type})");
            }
        }

        string id = $"{initiatorId}-{targetId}-{type}-{currentDay}";
        var embargo = new Embargo
        {
            Id = id,
            Type = type,
            InitiatorId = initiatorId,
            TargetId = targetId,
            DayStarted = (int)currentDay,
            DurationDays = durationDays > 0 ? durationDays : (embargoDef?.DurationDays ?? 180),
            Active = true,
            TradeBlockMultiplier = embargoDef?.TradeBlockMultiplier ?? 1.0,
            AssetFreeze = embargoDef?.AssetFreeze ?? false,
            FinancialBlock = embargoDef?.FinancialBlock ?? false,
            TravelBan = embargoDef?.TravelBan ?? false,
            TargetCategories = embargoDef?.TargetCategories ?? Array.Empty<TariffCategory>(),
            TargetProducts = embargoDef?.TargetProducts ?? Array.Empty<string>(),
            RelationDelta = embargoDef?.RelationDelta ?? -20,
            TensionEffect = embargoDef?.TensionEffect ?? 5f,
            RequiresUNApproval = embargoDef?.RequiresUNApproval ?? false,
            UNApproved = unApproved
        };

        _embargoes[id] = embargo;

        // İlişki ve gerilim etkisi
        DiplomacySystem.ModifyRelation(initiatorId, targetId, embargo.RelationDelta);
        DiplomacySystem.ModifyRelation(targetId, initiatorId, embargo.RelationDelta);
        DiplomacySystem.IncreaseTension(embargo.TensionEffect);

        GD.Print($"[BilateralTradeSystem] Ambargo uygulandı: {initiatorId} → {targetId} ({type}, gün {currentDay}, " +
                 $"süre {embargo.DurationDays} gün, ilişki {embargo.RelationDelta:+#;-#;0}, gerilim {embargo.TensionEffect:+#;-#;0})");
        return true;
    }

    /// <summary>Ambargo tanımını JSON'dan alır.</summary>
    private static EmbargoDefinition GetEmbargoDefinition(EmbargoType type)
    {
        try
        {
            if (!Godot.FileAccess.FileExists(ConfigPath)) return null;
            string json = Godot.FileAccess.GetFileAsString(ConfigPath);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("EmbargoTemplates", out var embargoes))
            {
                foreach (var e in embargoes.EnumerateArray())
                {
                    if (e.GetProperty("Type").GetString() == type.ToString())
                    {
                        return new EmbargoDefinition
                        {
                            TradeBlockMultiplier = e.GetProperty("TradeBlockMultiplier").GetDouble(),
                            AssetFreeze = e.GetProperty("AssetFreeze").GetBoolean(),
                            FinancialBlock = e.GetProperty("FinancialBlock").GetBoolean(),
                            TravelBan = e.GetProperty("TravelBan").GetBoolean(),
                            TargetCategories = e.TryGetProperty("TargetCategories", out var tc)
                                ? tc.EnumerateArray().Select(x => Enum.Parse<TariffCategory>(x.GetString())).ToArray()
                                : Array.Empty<TariffCategory>(),
                            TargetProducts = e.TryGetProperty("TargetProducts", out var tp)
                                ? tp.EnumerateArray().Select(x => x.GetString()).ToArray()
                                : Array.Empty<string>(),
                            DurationDays = e.GetProperty("DurationDays").GetInt32(),
                            CostPP = e.GetProperty("CostPP").GetInt32(),
                            MinRelation = e.GetProperty("MinRelation").GetInt32(),
                            TensionEffect = e.GetProperty("WorldTensionIncrease").GetSingle(),
                            RequiresUNApproval = e.GetProperty("RequiresUNApproval").GetBoolean(),
                            RelationDelta = -20 // Default, can be customized per type
                        };
                    }
                }
            }
        }
        catch { }
        return null;
    }

    private class EmbargoDefinition
    {
        public double TradeBlockMultiplier;
        public bool AssetFreeze;
        public bool FinancialBlock;
        public bool TravelBan;
        public TariffCategory[] TargetCategories;
        public string[] TargetProducts;
        public int DurationDays;
        public int CostPP;
        public int MinRelation;
        public float TensionEffect;
        public bool RequiresUNApproval;
        public int RelationDelta;
    }

    /// <summary>Ambargoyu kaldırır.</summary>
    public static bool LiftEmbargo(string embargoId)
    {
        if (!_embargoes.TryGetValue(embargoId, out var embargo) || !embargo.Active) return false;

        embargo.Active = false;

        // İlişki yarım geri döner
        int recovery = -embargo.RelationDelta / 2;
        if (recovery != 0)
        {
            DiplomacySystem.ModifyRelation(embargo.InitiatorId, embargo.TargetId, recovery);
            DiplomacySystem.ModifyRelation(embargo.TargetId, embargo.InitiatorId, recovery);
        }

        GD.Print($"[BilateralTradeSystem] Ambargo kaldırıldı: {embargoId}");
        return true;
    }

    // ===== Ticaret Uyuşmazlıkları =====

    /// <summary>Ticaret uyuşmazlığı başlatır.</summary>
    public static bool FileDispute(string complainantId, string respondentId, DisputeType type, string product, long currentDay)
    {
        var complainant = CountryDatabase.Get(complainantId);
        var respondent = CountryDatabase.Get(respondentId);
        if (complainant == null || respondent == null || complainant.IsAnnexed || respondent.IsAnnexed)
            return false;

        if (!_config.DisputeSettlementEnabled) return false;

        string key = $"{complainantId}->{respondentId}-{type}-{product}";
        if (_disputes.ContainsKey(key)) return false;

        var disputeDef = GetDisputeDefinition(type);
        int resolutionDays = disputeDef?.ResolutionDays ?? 90;

        var dispute = new TradeDispute
        {
            Id = key,
            Type = type,
            ComplainantId = complainantId,
            RespondentId = respondentId,
            Product = product,
            DayFiled = (int)currentDay,
            ResolutionDays = resolutionDays,
            DaysRemaining = resolutionDays,
            Active = true
        };

        _disputes[key] = dispute;

        // İlişki etkisi
        DiplomacySystem.ModifyRelation(complainantId, respondentId, -10);
        DiplomacySystem.ModifyRelation(respondentId, complainantId, -10);
        DiplomacySystem.IncreaseTension(1f);

        GD.Print($"[BilateralTradeSystem] Uyuşmazlık açıldı: {complainantId} → {respondentId} ({type}, {product}, {resolutionDays} gün)");
        return true;
    }

    private static void ResolveDispute(TradeDispute dispute, long currentDay)
    {
        dispute.Resolved = true;
        dispute.Active = false;
        dispute.DaysRemaining = 0;

        // Deterministik çözüm: hash tabanlı
        ulong hash = DeterministicRNG.HashString($"{dispute.Key}_resolve_{currentDay}");
        double probability = 0.5; // %50 şans

        // Şikayetçinin ekonomik gücüne göre ayarla
        var complainant = CountryDatabase.Get(dispute.ComplainantId);
        var respondent = CountryDatabase.Get(dispute.RespondentId);
        if (complainant != null && respondent != null)
        {
            double compStrength = complainant.CivFactories + complainant.MilFactories * 0.5;
            double respStrength = respondent.CivFactories + respondent.MilFactories * 0.5;
            if (respStrength > 0)
            {
                probability = Math.Clamp(0.3 + (compStrength / respStrength - 1.0) * 0.2, 0.2, 0.8);
            }
        }

        dispute.InFavorOfComplainant = (hash % 100) / 100.0 < probability;

        if (dispute.InFavorOfComplainant)
        {
            // Ceza tarife uygula
            var def = GetDisputeDefinition(dispute.Type);
            dispute.ImposedTariff = def?.TariffIfProven ?? 0.25;

            // Tarifeyi uygula (MFN bypass ile - uyuşmazlık cezaları MFN'dan muaf)
            bool tariffApplied = SetTariff(dispute.RespondentId, dispute.ComplainantId, GetCategoryForProduct(dispute.Product), dispute.Product, dispute.ImposedTariff, currentDay, bypassMFN: true);
            if (!tariffApplied)
            {
                GD.PrintErr($"[BilateralTradeSystem] HATA: Uyuşmazlık ceza tarife uygulanamadı: {dispute.Key}");
            }

            GD.Print($"[BilateralTradeSystem] Uyuşmazlık çözüldü (şikayetçi lehine): {dispute.Key}, ceza tarife: %{dispute.ImposedTariff*100:F1}");
        }
        else
        {
            GD.Print($"[BilateralTradeSystem] Uyuşmazlık çözüldü (davalı lehine): {dispute.Key}");
        }
    }

    private static DisputeDefinition GetDisputeDefinition(DisputeType type)
    {
        try
        {
            if (!Godot.FileAccess.FileExists(ConfigPath)) return null;
            string json = Godot.FileAccess.GetFileAsString(ConfigPath);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("DisputeTypes", out var disputes))
            {
                foreach (var d in disputes.EnumerateArray())
                {
                    if (d.GetProperty("Type").GetString() == type.ToString())
                    {
                        return new DisputeDefinition
                        {
                            ResolutionDays = d.GetProperty("ResolutionDays").GetInt32(),
                            TariffIfProven = d.GetProperty("TariffIfProven").GetDouble()
                        };
                    }
                }
            }
        }
        catch { }
        return null;
    }

    private class DisputeDefinition
    {
        public int ResolutionDays;
        public double TariffIfProven;
    }

    private static TariffCategory GetCategoryForProduct(string product)
    {
        return product.ToLower() switch
        {
            "oil" or "naturalgas" or "rareearth" or "wheat" or "rubber" or "steel" or "aluminum" or "tungsten" or "chromium" => TariffCategory.RawMaterials,
            "semiconductor" or "chemicals" or "machineryparts" => TariffCategory.IntermediateGoods,
            "textiles" or "electronics" or "foodproducts" or "vehicles" => TariffCategory.ConsumerGoods,
            _ => TariffCategory.HighTech
        };
    }

    // ===== Ticaret Akışı Hesaplama =====

    private static void RecalculateTradeFlows(long currentDay)
    {
        _tradeFlows.Clear();

        var allCountries = CountryDatabase.All().ToList();
        foreach (var exporter in allCountries)
        {
            if (exporter.IsAnnexed) continue;

            foreach (var importer in allCountries)
            {
                if (importer.IsAnnexed || importer.Id == exporter.Id) continue;

                // Her kategori için ticaret akışı hesapla
                foreach (var cat in Enum.GetValues<TariffCategory>())
                {
                    double tariff = GetEffectiveTariff(importer.Id, exporter.Id, "", cat);

                    // Ambargo kontrolü (sadece onaylanmış ambargolar)
                    bool blocked = _embargoes.Values.Any(e => e.Active && e.UNApproved && e.InitiatorId == importer.Id && e.TargetId == exporter.Id &&
                        (e.TargetCategories.Length == 0 || e.TargetCategories.Contains(cat)));

                    if (blocked) continue;

                    // Temel ticaret hacmi (basitleştirilmiş)
                    double baseVolume = 10.0; // Günde 10 birim

                    // Anlaşma çarpanı
                    double agreementMult = 1.0;
                    var agreement = _agreements.Values.FirstOrDefault(a => a.Active &&
                        ((a.CountryA == exporter.Id && a.CountryB == importer.Id) || (a.CountryA == importer.Id && a.CountryB == exporter.Id)));
                    if (agreement != null)
                    {
                        agreementMult = agreement.TradeVolumeMultiplier;
                    }

                    double volume = baseVolume * agreementMult * (1.0 - tariff);
                    if (volume < 0.1) continue;

                    double value = volume * CommodityMarketSystem.GetPrice(GetCommodityForCategory(cat));

                    _tradeFlows.Add(new TradeFlow
                    {
                        ExporterId = exporter.Id,
                        ImporterId = importer.Id,
                        Product = cat.ToString(),
                        VolumePerDay = volume,
                        ValuePerDay = value,
                        AppliedTariff = tariff,
                        BlockedByEmbargo = blocked
                    });
                }
            }
        }
    }

    private static string GetCommodityForCategory(TariffCategory cat)
    {
        return cat switch
        {
            TariffCategory.RawMaterials => "oil",
            TariffCategory.IntermediateGoods => "semiconductor",
            TariffCategory.ConsumerGoods => "wheat",
            TariffCategory.HighTech => "semiconductor",
            _ => "oil"
        };
    }

    // ===== Ekonomik Etki Hesaplamaları (Diğer sistemler tarafından çağrılır) =====

    /// <summary>Ülke için gümrük geliri hesaplar (günlük).</summary>
    public static double GetDailyTariffRevenue(string countryId)
    {
        double revenue = 0.0;
        foreach (var flow in _tradeFlows.Where(f => f.ImporterId == countryId))
        {
            revenue += flow.ValuePerDay * flow.AppliedTariff;
        }
        return revenue;
    }

    /// <summary>Ülke için ticaret hacmi artışı/azalışı çarpanını alır.</summary>
    public static double GetTradeVolumeMultiplier(string countryId)
    {
        double mult = 1.0;
        foreach (var agr in _agreements.Values.Where(a => a.Active && (a.CountryA == countryId || a.CountryB == countryId)))
        {
            mult *= agr.TradeVolumeMultiplier;
        }
        return mult;
    }

    /// <summary>Ülke için GSYİH büyüme bonusu alır.</summary>
    public static double GetGDPGrowthBonus(string countryId)
    {
        double bonus = 0.0;
        foreach (var agr in _agreements.Values.Where(a => a.Active && (a.CountryA == countryId || a.CountryB == countryId)))
        {
            bonus += agr.GDPGrowthBonus;
        }
        return bonus;
    }

    /// <summary>Ülke için tüketici fiyatı indirimi alır.</summary>
    public static double GetConsumerPriceReduction(string countryId)
    {
        double reduction = 0.0;
        foreach (var agr in _agreements.Values.Where(a => a.Active && (a.CountryA == countryId || a.CountryB == countryId)))
        {
            reduction += agr.ConsumerPriceReduction;
        }
        return Math.Min(reduction, 0.5); // Max %50
    }

    /// <summary>Ülke için teknoloji araştırma bonusu alır.</summary>
    public static double GetTechResearchBonus(string countryId)
    {
        double bonus = 0.0;
        foreach (var agr in _agreements.Values.Where(a => a.Active && (a.CountryA == countryId || a.CountryB == countryId)))
        {
            bonus += agr.TechResearchBonus;
        }
        return bonus;
    }

    /// <summary>Ülke için yatırım bonusu alır.</summary>
    public static double GetInvestmentBonus(string countryId)
    {
        double bonus = 0.0;
        foreach (var agr in _agreements.Values.Where(a => a.Active && (a.CountryA == countryId || a.CountryB == countryId)))
        {
            bonus += agr.InvestmentBonus;
        }
        return bonus;
    }

    /// <summary>Ülke ambargo altındaysa ticaret engeli çarpanını döndürür.</summary>
    public static double GetEmbargoTradeBlockMultiplier(string importerId, string exporterId)
    {
        var embargo = _embargoes.Values.FirstOrDefault(e => e.Active && e.UNApproved && e.InitiatorId == importerId && e.TargetId == exporterId);
        if (embargo != null) return embargo.TradeBlockMultiplier;
        return 1.0;
    }

    // ===== Getters (UI için) =====

    public static bool IsInitialized => _initialized;

    public static List<TradeAgreement> GetAgreementsFor(string countryId) =>
        _agreements.Values.Where(a => a.Active && (a.CountryA == countryId || a.CountryB == countryId)).ToList();

    public static List<Embargo> GetActiveEmbargoesFor(string countryId) =>
        _embargoes.Values.Where(e => e.Active && (e.InitiatorId == countryId || e.TargetId == countryId)).ToList();

    public static List<TradeDispute> GetActiveDisputesFor(string countryId) =>
        _disputes.Values.Where(d => d.Active && (d.ComplainantId == countryId || d.RespondentId == countryId)).ToList();

    // ===== Save/Load =====

    public class BilateralTradeSave
    {
        public TradeAgreementSave[] Agreements = Array.Empty<TradeAgreementSave>();
        public TariffRateSave[] Tariffs = Array.Empty<TariffRateSave>();
        public EmbargoSave[] Embargoes = Array.Empty<EmbargoSave>();
        public TradeDisputeSave[] Disputes = Array.Empty<TradeDisputeSave>();
    }

    public class TradeAgreementSave
    {
        public string Id = "";
        public int Type = 0;
        public string CountryA = "";
        public string CountryB = "";
        public int DaySigned = 0;
        public int DurationDays = 0;
        public bool Active = true;
        public int RelationDelta = 0;
        public float TensionEffect = 0f;
        public double TariffReduction = 1.0;
        public bool QuotaRemoval = false;
        public bool StandardHarmonization = false;
        public bool CommonExternalTariff = false;
        public bool TechTransfer = false;
        public bool InvestmentProtection = false;
        public double TradeVolumeMultiplier = 1.0;
        public double GDPGrowthBonus = 0.0;
        public double ConsumerPriceReduction = 0.0;
        public double TechResearchBonus = 0.0;
        public double InvestmentBonus = 0.0;
    }

    public class TariffRateSave
    {
        public string CountryA = "";
        public string CountryB = "";
        public int Category = 0;
        public string Product = "";
        public double Rate = 0.10;
        public int DaySet = 0;
        public int LastChangedDay = 0;
    }

    public class EmbargoSave
    {
        public string Id = "";
        public int Type = 0;
        public string InitiatorId = "";
        public string TargetId = "";
        public int DayStarted = 0;
        public int DurationDays = 0;
        public bool Active = true;
        public double TradeBlockMultiplier = 1.0;
        public bool AssetFreeze = false;
        public bool FinancialBlock = false;
        public bool TravelBan = false;
        public int[] TargetCategories = Array.Empty<int>();
        public string[] TargetProducts = Array.Empty<string>();
        public int RelationDelta = 0;
        public float TensionEffect = 0f;
        public bool RequiresUNApproval = false;
        public bool UNApproved = false;
    }

    public class TradeDisputeSave
    {
        public string Id = "";
        public int Type = 0;
        public string ComplainantId = "";
        public string RespondentId = "";
        public string Product = "";
        public int DayFiled = 0;
        public int ResolutionDays = 0;
        public int DaysRemaining = 0;
        public bool Active = true;
        public bool Resolved = false;
        public bool InFavorOfComplainant = false;
        public double ImposedTariff = 0.0;
    }

    public static BilateralTradeSave GetSaveData()
    {
        return new BilateralTradeSave
        {
            Agreements = _agreements.Values.Select(a => new TradeAgreementSave
            {
                Id = a.Id,
                Type = (int)a.Type,
                CountryA = a.CountryA,
                CountryB = a.CountryB,
                DaySigned = a.DaySigned,
                DurationDays = a.DurationDays,
                Active = a.Active,
                RelationDelta = a.RelationDelta,
                TensionEffect = a.TensionEffect,
                TariffReduction = a.TariffReduction,
                QuotaRemoval = a.QuotaRemoval,
                StandardHarmonization = a.StandardHarmonization,
                CommonExternalTariff = a.CommonExternalTariff,
                TechTransfer = a.TechTransfer,
                InvestmentProtection = a.InvestmentProtection,
                TradeVolumeMultiplier = a.TradeVolumeMultiplier,
                GDPGrowthBonus = a.GDPGrowthBonus,
                ConsumerPriceReduction = a.ConsumerPriceReduction,
                TechResearchBonus = a.TechResearchBonus,
                InvestmentBonus = a.InvestmentBonus
            }).ToArray(),
            Tariffs = _tariffs.Values.Select(t => new TariffRateSave
            {
                CountryA = t.CountryA,
                CountryB = t.CountryB,
                Category = (int)t.Category,
                Product = t.Product,
                Rate = t.Rate,
                DaySet = t.DaySet,
                LastChangedDay = t.LastChangedDay
            }).ToArray(),
            Embargoes = _embargoes.Values.Select(e => new EmbargoSave
            {
                Id = e.Id,
                Type = (int)e.Type,
                InitiatorId = e.InitiatorId,
                TargetId = e.TargetId,
                DayStarted = e.DayStarted,
                DurationDays = e.DurationDays,
                Active = e.Active,
                TradeBlockMultiplier = e.TradeBlockMultiplier,
                AssetFreeze = e.AssetFreeze,
                FinancialBlock = e.FinancialBlock,
                TravelBan = e.TravelBan,
                TargetCategories = e.TargetCategories.Select(c => (int)c).ToArray(),
                TargetProducts = e.TargetProducts,
                RelationDelta = e.RelationDelta,
                TensionEffect = e.TensionEffect,
                RequiresUNApproval = e.RequiresUNApproval,
                UNApproved = e.UNApproved
            }).ToArray(),
            Disputes = _disputes.Values.Select(d => new TradeDisputeSave
            {
                Id = d.Id,
                Type = (int)d.Type,
                ComplainantId = d.ComplainantId,
                RespondentId = d.RespondentId,
                Product = d.Product,
                DayFiled = d.DayFiled,
                ResolutionDays = d.ResolutionDays,
                DaysRemaining = d.DaysRemaining,
                Active = d.Active,
                Resolved = d.Resolved,
                InFavorOfComplainant = d.InFavorOfComplainant,
                ImposedTariff = d.ImposedTariff
            }).ToArray()
        };
    }

    public static void LoadSaveData(BilateralTradeSave save)
    {
        if (save == null) return;

        // Validation constants
        const double MinTariffRate = 0.0;
        const double MaxTariffRate = 1.0;
        const double MaxTradeBlockMultiplier = 10.0;
        const int MinDurationDays = 1;
        const int MaxDurationDays = 3650; // 10 years
        // const int MaxHistoryDays = 3650; // reserved for future validation

        _agreements.Clear();
        if (save.Agreements != null)
        {
            foreach (var a in save.Agreements)
            {
                // Validate country existence
                if (CountryDatabase.Get(a.CountryA) == null || CountryDatabase.Get(a.CountryB) == null)
                {
                    GD.PrintErr($"[BilateralTradeSystem] LoadSaveData: Geçersiz ülke ID - Anlaşma atlanıyor: {a.Id}");
                    continue;
                }
                if (!Enum.IsDefined(typeof(TradeAgreementType), a.Type))
                {
                    GD.PrintErr($"[BilateralTradeSystem] LoadSaveData: Geçersiz anlaşma tipi - Anlaşma atlanıyor: {a.Id}");
                    continue;
                }
                if (a.DurationDays < MinDurationDays || a.DurationDays > MaxDurationDays)
                {
                    GD.PrintErr($"[BilateralTradeSystem] LoadSaveData: Geçersiz süre - Anlaşma atlanıyor: {a.Id}");
                    continue;
                }
                // Clamp rates
                double tariffReduction = Math.Clamp(a.TariffReduction, 0.0, 1.0);
                double tradeVolumeMult = Math.Clamp(a.TradeVolumeMultiplier, 0.5, 3.0);
                double gdpBonus = Math.Clamp(a.GDPGrowthBonus, -0.1, 0.1);
                double priceReduction = Math.Clamp(a.ConsumerPriceReduction, 0.0, 0.5);
                double techBonus = Math.Clamp(a.TechResearchBonus, 0.0, 0.5);
                double investBonus = Math.Clamp(a.InvestmentBonus, 0.0, 0.5);

                // Check duplicate
                if (_agreements.ContainsKey(a.Id))
                {
                    GD.PrintErr($"[BilateralTradeSystem] LoadSaveData: Duplicate anlaşma ID - Atlanıyor: {a.Id}");
                    continue;
                }

                _agreements[a.Id] = new TradeAgreement
                {
                    Id = a.Id,
                    Type = (TradeAgreementType)a.Type,
                    CountryA = a.CountryA,
                    CountryB = a.CountryB,
                    DaySigned = a.DaySigned,
                    DurationDays = a.DurationDays,
                    Active = a.Active,
                    RelationDelta = Math.Clamp(a.RelationDelta, -100, 100),
                    TensionEffect = Math.Clamp(a.TensionEffect, -10f, 10f),
                    TariffReduction = tariffReduction,
                    QuotaRemoval = a.QuotaRemoval,
                    StandardHarmonization = a.StandardHarmonization,
                    CommonExternalTariff = a.CommonExternalTariff,
                    TechTransfer = a.TechTransfer,
                    InvestmentProtection = a.InvestmentProtection,
                    TradeVolumeMultiplier = tradeVolumeMult,
                    GDPGrowthBonus = gdpBonus,
                    ConsumerPriceReduction = priceReduction,
                    TechResearchBonus = techBonus,
                    InvestmentBonus = investBonus
                };
            }
        }

        _tariffs.Clear();
        if (save.Tariffs != null)
        {
            foreach (var t in save.Tariffs)
            {
                // Validate
                if (CountryDatabase.Get(t.CountryA) == null || CountryDatabase.Get(t.CountryB) == null)
                {
                    GD.PrintErr($"[BilateralTradeSystem] LoadSaveData: Geçersiz ülke ID - Tarife atlanıyor: {t.CountryA}->{t.CountryB}");
                    continue;
                }
                if (!Enum.IsDefined(typeof(TariffCategory), t.Category))
                {
                    GD.PrintErr($"[BilateralTradeSystem] LoadSaveData: Geçersiz kategori - Tarife atlanıyor");
                    continue;
                }
                double rate = Math.Clamp(t.Rate, MinTariffRate, MaxTariffRate);
                if (t.DaySet < 0 || t.LastChangedDay < 0)
                {
                    GD.PrintErr($"[BilateralTradeSystem] LoadSaveData: Geçersiz gün - Tarife atlanıyor");
                    continue;
                }

                var tariff = new TariffRate
                {
                    CountryA = t.CountryA,
                    CountryB = t.CountryB,
                    Category = (TariffCategory)t.Category,
                    Product = t.Product,
                    Rate = rate,
                    DaySet = t.DaySet,
                    LastChangedDay = t.LastChangedDay
                };
                // Check duplicate
                if (_tariffs.ContainsKey(tariff.Key))
                {
                    GD.PrintErr($"[BilateralTradeSystem] LoadSaveData: Duplicate tarife key - Atlanıyor: {tariff.Key}");
                    continue;
                }
                _tariffs[tariff.Key] = tariff;
            }
        }

        _embargoes.Clear();
        if (save.Embargoes != null)
        {
            foreach (var e in save.Embargoes)
            {
                // Validate
                if (CountryDatabase.Get(e.InitiatorId) == null || CountryDatabase.Get(e.TargetId) == null)
                {
                    GD.PrintErr($"[BilateralTradeSystem] LoadSaveData: Geçersiz ülke ID - Ambargo atlanıyor: {e.Id}");
                    continue;
                }
                if (!Enum.IsDefined(typeof(EmbargoType), e.Type))
                {
                    GD.PrintErr($"[BilateralTradeSystem] LoadSaveData: Geçersiz ambargo tipi - Atlanıyor: {e.Id}");
                    continue;
                }
                if (e.DurationDays < MinDurationDays || e.DurationDays > MaxDurationDays)
                {
                    GD.PrintErr($"[BilateralTradeSystem] LoadSaveData: Geçersiz ambargo süresi - Atlanıyor: {e.Id}");
                    continue;
                }
                double tradeBlockMult = Math.Clamp(e.TradeBlockMultiplier, 0.0, MaxTradeBlockMultiplier);
                float tensionEffect = (float)Math.Clamp(e.TensionEffect, -10f, 50f);
                int relationDelta = Math.Clamp(e.RelationDelta, -100, 100);

                // Validate categories
                var validCategories = new List<TariffCategory>();
                if (e.TargetCategories != null)
                {
                    foreach (var catInt in e.TargetCategories)
                    {
                        if (Enum.IsDefined(typeof(TariffCategory), catInt))
                            validCategories.Add((TariffCategory)catInt);
                    }
                }

                // Check duplicate
                if (_embargoes.ContainsKey(e.Id))
                {
                    GD.PrintErr($"[BilateralTradeSystem] LoadSaveData: Duplicate ambargo ID - Atlanıyor: {e.Id}");
                    continue;
                }

                _embargoes[e.Id] = new Embargo
                {
                    Id = e.Id,
                    Type = (EmbargoType)e.Type,
                    InitiatorId = e.InitiatorId,
                    TargetId = e.TargetId,
                    DayStarted = e.DayStarted,
                    DurationDays = e.DurationDays,
                    Active = e.Active,
                    TradeBlockMultiplier = tradeBlockMult,
                    AssetFreeze = e.AssetFreeze,
                    FinancialBlock = e.FinancialBlock,
                    TravelBan = e.TravelBan,
                    TargetCategories = validCategories.ToArray(),
                    TargetProducts = e.TargetProducts ?? Array.Empty<string>(),
                    RelationDelta = relationDelta,
                    TensionEffect = tensionEffect,
                    RequiresUNApproval = e.RequiresUNApproval,
                    UNApproved = e.UNApproved
                };
            }
        }

        _disputes.Clear();
        if (save.Disputes != null)
        {
            foreach (var d in save.Disputes)
            {
                // Validate
                if (CountryDatabase.Get(d.ComplainantId) == null || CountryDatabase.Get(d.RespondentId) == null)
                {
                    GD.PrintErr($"[BilateralTradeSystem] LoadSaveData: Geçersiz ülke ID - Uyuşmazlık atlanıyor: {d.Id}");
                    continue;
                }
                if (!Enum.IsDefined(typeof(DisputeType), d.Type))
                {
                    GD.PrintErr($"[BilateralTradeSystem] LoadSaveData: Geçersiz uyuşmazlık tipi - Atlanıyor: {d.Id}");
                    continue;
                }
                if (d.ResolutionDays < 1 || d.ResolutionDays > MaxDurationDays)
                {
                    GD.PrintErr($"[BilateralTradeSystem] LoadSaveData: Geçersiz çözüm süresi - Uyuşmazlık atlanıyor: {d.Id}");
                    continue;
                }
                double imposedTariff = Math.Clamp(d.ImposedTariff, 0.0, MaxTariffRate);

                // Check duplicate
                if (_disputes.ContainsKey(d.Id))
                {
                    GD.PrintErr($"[BilateralTradeSystem] LoadSaveData: Duplicate uyuşmazlık ID - Atlanıyor: {d.Id}");
                    continue;
                }

                _disputes[d.Id] = new TradeDispute
                {
                    Id = d.Id,
                    Type = (DisputeType)d.Type,
                    ComplainantId = d.ComplainantId,
                    RespondentId = d.RespondentId,
                    Product = d.Product,
                    DayFiled = d.DayFiled,
                    ResolutionDays = d.ResolutionDays,
                    DaysRemaining = Math.Max(0, d.DaysRemaining),
                    Active = d.Active,
                    Resolved = d.Resolved,
                    InFavorOfComplainant = d.InFavorOfComplainant,
                    ImposedTariff = imposedTariff
                };
            }
        }

        _tradeFlows.Clear();

        GD.Print($"[BilateralTradeSystem] State yüklendi — Anlaşma: {_agreements.Count}, Tarife: {_tariffs.Count}, Ambargo: {_embargoes.Count}, Uyuşmazlık: {_disputes.Count}");
    }

    // JSON wrapper for config deserialization
    private class TradeConfigWrapper
    {
        public GlobalSettings GlobalSettings { get; set; }
        public List<TradeAgreementTypeDef> TradeAgreementTypes { get; set; }
        public List<TariffCategoryDef> TariffCategories { get; set; }
        public List<EmbargoTemplateDef> EmbargoTemplates { get; set; }
        public List<DisputeTypeDef> DisputeTypes { get; set; }

        public TradeConfig ToConfig()
        {
            var cfg = new TradeConfig();
            if (GlobalSettings != null)
            {
                cfg.BaseTariffRate = GlobalSettings.BaseTariffRate;
                cfg.MaxTariffRate = GlobalSettings.MaxTariffRate;
                cfg.EmbargoPenaltyMultiplier = GlobalSettings.EmbargoPenaltyMultiplier;
                cfg.FTAFormationCost = GlobalSettings.FTAFormationCost;
                cfg.CustomsUnionCost = GlobalSettings.CustomsUnionCost;
                cfg.TradeDealDurationDays = GlobalSettings.TradeDealDurationDays;
                cfg.TariffChangeCooldownDays = GlobalSettings.TariffChangeCooldownDays;
                cfg.EmbargoDurationDays = GlobalSettings.EmbargoDurationDays;
                cfg.MostFavoredNationClauses = GlobalSettings.MostFavoredNationClauses;
                cfg.DisputeSettlementEnabled = GlobalSettings.DisputeSettlementEnabled;
            }
            return cfg;
        }
    }

    private class GlobalSettings
    {
        public double BaseTariffRate { get; set; }
        public double MaxTariffRate { get; set; }
        public double EmbargoPenaltyMultiplier { get; set; }
        public int FTAFormationCost { get; set; }
        public int CustomsUnionCost { get; set; }
        public int TradeDealDurationDays { get; set; }
        public int TariffChangeCooldownDays { get; set; }
        public int EmbargoDurationDays { get; set; }
        public bool MostFavoredNationClauses { get; set; }
        public bool DisputeSettlementEnabled { get; set; }
    }

    private class TradeAgreementTypeDef
    {
        public string Type { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public double TariffReduction { get; set; }
        public bool QuotaRemoval { get; set; }
        public bool StandardHarmonization { get; set; }
        public bool CommonExternalTariff { get; set; }
        public bool TechTransfer { get; set; }
        public bool InvestmentProtection { get; set; }
        public int CostPP { get; set; }
        public int DurationDays { get; set; }
        public bool Renewable { get; set; }
        public int MinRelation { get; set; }
        public bool RequiresRecognition { get; set; }
        public AgreementEffectsDef Effects { get; set; }
    }

    private class AgreementEffectsDef
    {
        public double TradeVolumeMultiplier { get; set; }
        public double GDPGrowthBonus { get; set; }
        public double ConsumerPriceReduction { get; set; }
        public double TechResearchBonus { get; set; }
        public double InvestmentBonus { get; set; }
    }

    private class TariffCategoryDef
    {
        public string Category { get; set; }
        public string Name { get; set; }
        public string[] Products { get; set; }
        public double BaseRate { get; set; }
        public string StrategicImportance { get; set; }
    }

    private class EmbargoTemplateDef
    {
        public string Type { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public double TradeBlockMultiplier { get; set; }
        public bool AssetFreeze { get; set; }
        public bool FinancialBlock { get; set; }
        public bool TravelBan { get; set; }
        public string[] TargetCategories { get; set; }
        public string[] TargetProducts { get; set; }
        public int DurationDays { get; set; }
        public int CostPP { get; set; }
        public int MinRelation { get; set; }
        public float WorldTensionIncrease { get; set; }
        public bool RequiresUNApproval { get; set; }
    }

    private class DisputeTypeDef
    {
        public string Type { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public int ResolutionDays { get; set; }
        public double TariffIfProven { get; set; }
    }
}