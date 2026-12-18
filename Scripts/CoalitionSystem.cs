using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FileAccess = Godot.FileAccess;

/// <summary>
/// M60.3: Koalisyon Pazarlıkları Sistemi.
/// - Meclis çoğunluğu sağlanamazsa diğer partilerle bakanlık paylaşımı ve yasa sözü üzerinden koalisyon kurma.
/// - Kırmızı çizgi ihlalinde hükümet düşüşü ve erken seçim.
/// - Deterministik (new Random() yok). Save/Load entegrasyonu.
/// </summary>
public static class CoalitionSystem
{
    // ===== Koalisyon Tanımları =====
    public class CoalitionAgreement
    {
        public string Id = "";                    // benzersiz ID
        public string CountryId = "";             // ülke
        public string LeadingPartyId = "";        // başkan parti (ikinci partiler de dahil)
        public List<string> PartnerPartyIds = new(); // koalisyon ortağı partiler
        public Dictionary<string, string> MinistryAllocations = new(); // ministryId -> partyId (bakanlık paylaşımı)
        public List<PolicyPromise> PolicyPromises = new(); // ortak politika vaatleri
        public List<string> RedLines = new();     // kırmızı çizgiler (ihlal = hükümet düşer)
        public long FormedDay = 0;                // kuruluş günü
        public long LastReviewDay = 0;            // son gözden geçirme
        public CoalitionStatus Status = CoalitionStatus.Active; // Active / Collapsed / Dissolved
        public string CollapseReason = "";        // çöküş nedeni
    }

    public class PolicyPromise
    {
        public string Id = "";
        public string Description = "";           // politika vaat metni
        public string Category = "";              // Economy / Social / Foreign / Defense / Environment
        public string TargetIndicator = "";       // hedeflenen istatistik (opsiyonel)
        public double TargetValue = 0.0;
        public PromiseDirection Direction = PromiseDirection.Increase;
        public int Priority = 1;                  // 1=yüksek, 2=orta, 3=düşük
        public bool IsRedLine = false;            // kırmızı çizgi mi
        public long DueDay = 0;                   // bitiş tarihi
        public PromiseStatus Status = PromiseStatus.Active;
    }

    public enum PromiseDirection
    {
        Increase,
        Decrease
    }

    public enum PromiseStatus
    {
        Active,
        Fulfilled,
        Broken,
        Expired
    }

    public enum CoalitionStatus
    {
        Active,
        Collapsed,   // kırmızı çizgi ihlali / güven oylaması kaybı
        Dissolved    // normal yollarla ayrılma (seçim sonrası vb.)
    }

    // ===== Koalisyon Müzakere Süreci =====
    public class NegotiationSession
    {
        public string Id = "";
        public string CountryId = "";
        public string LeadingPartyId = "";        // müzakereyi başlatan parti
        public List<string> InvitedPartyIds = new(); // davet edilen partiler
        public Dictionary<string, NegotiationOffer> Offers = new(); // partyId -> offer
        public long StartedDay = 0;
        public long DeadlineDay = 0;
        public NegotiationStatus Status = NegotiationStatus.InProgress;
        public string ResultCoalitionId = "";     // başarılıysa oluşan koalisyon ID
    }

    public class NegotiationOffer
    {
        public string PartyId = "";
        public List<string> RequestedMinistries = new(); // talep edilen bakanlıklar
        public List<PolicyPromise> DemandedPolicies = new(); // talep edilen politikalar
        public List<string> RedLines = new();     // kendi kırmızı çizgileri
        public bool Accepted = false;
        public double Satisfaction = 0.0;         // 0-100, memnuniyet puanı
    }

    public enum NegotiationStatus
    {
        InProgress,
        Success,
        Failed,
        Abandoned
    }

    // ===== Konfigürasyon =====
    private class CoalitionConfig
    {
        public int NegotiationDays = 14;              // müzakere süresi (gün)
        public double MinPartnerSatisfaction = 40.0;  // ortağın kabul için min memnuniyet
        public double StabilityDecayPerDay = 0.1;     // günlük istikrar azalması
        public double StabilityGainPerFulfilled = 5.0; // vaat yerine getirilince kazanç
        public double StabilityLossPerBroken = -15.0; // kırılan vaat kaybı
        public double RedLineCollapseChance = 1.0;    // kırmızı çizgi ihlali = %100 çöküş
        public int ReviewIntervalDays = 30;           // periyodik gözden geçirme
    }

    private static readonly JsonSerializerOptions _jsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        IncludeFields = true,
        WriteIndented = true
    };

    private const string ConfigPath = "res://Data/coalitions.json";

    // ===== Runtime State =====
    private static CoalitionConfig _config = new();
    private static readonly Dictionary<string, CoalitionAgreement> _activeCoalition = new(); // countryId -> agreement
    private static readonly Dictionary<string, List<CoalitionAgreement>> _coalitionHistory = new(); // countryId -> history
    private const int MaxHistoryPerCountry = 20; // Ülke başına koalisyon geçmişi limiti
    private static readonly Dictionary<string, NegotiationSession> _activeNegotiation = new(); // countryId -> session

    // ===== Public API =====
    public static IReadOnlyDictionary<string, CoalitionAgreement> ActiveCoalitions => _activeCoalition;
    public static IReadOnlyDictionary<string, List<CoalitionAgreement>> CoalitionHistory => _coalitionHistory;

    public static int GetHistoryCount() => _coalitionHistory?.Values.Sum(l => l.Count) ?? 0;
    public static IReadOnlyDictionary<string, NegotiationSession> ActiveNegotiations => _activeNegotiation;

    /// <summary>Sistemi başlatır (GameManager._Ready'de çağrılır).</summary>
    public static void Initialize()
    {
        LoadConfig();
        _activeCoalition.Clear();
        _coalitionHistory.Clear();
        _activeNegotiation.Clear();
        foreach (var c in CountryDatabase.All())
        {
            _coalitionHistory[c.Id] = new List<CoalitionAgreement>();
        }
        GD.Print($"[CoalitionSystem] Koalisyon sistemi başlatıldı: {_coalitionHistory.Count} ülke.");
    }

    /// <summary>Yeni oyun için sıfırlar.</summary>
    public static void ResetForNewGame()
    {
        Initialize();
    }

    private static void LoadConfig()
    {
        try
        {
            if (!FileAccess.FileExists(ConfigPath))
            {
                GD.PrintErr($"[CoalitionSystem] Config dosyası yok: {ConfigPath} — varsayılanlar kullanılıyor");
                ApplyDefaults();
                return;
            }
            string json = FileAccess.GetFileAsString(ConfigPath);
            var cfg = JsonSerializer.Deserialize<CoalitionConfig>(json, _jsonOpts);
            if (cfg != null) _config = cfg;
            GD.Print($"[CoalitionSystem] Config yüklendi: coalitions.json");
        }
        catch (Exception e)
        {
            GD.PrintErr($"[CoalitionSystem] Config parse hatası: {e.Message} — varsayılanlar kullanılıyor");
            ApplyDefaults();
        }
    }

    private static void ApplyDefaults()
    {
        _config = new CoalitionConfig();
    }

    // ===== Koalisyon Gerekli mi? =====
    /// <summary>Ülke için koalisyon gerekli mi? (Meclis çoğunluğu yoksa true).</summary>
    public static bool IsCoalitionNeeded(string countryId)
    {
        var consti = ConstitutionSystem.GetConstitution(countryId);
        if (consti == null) return false;
        if (consti.GovernmentType == ConstitutionSystem.GovernmentType.Monarchy) return false;
        if (consti.GovernmentType == ConstitutionSystem.GovernmentType.OneParty) return false;

        // Mevcut hükümet partisi (IsRuling) tek başına çoğunluğa sahip mi?
        var rulingParties = ParliamentSystem.Parties.Where(p => p.IsRuling).ToList();
        if (!rulingParties.Any()) return true; // hiç hükümet partisi yok

        int rulingSeats = rulingParties.Sum(p => p.Seats);
        return rulingSeats < ParliamentSystem.MajorityThreshold;
    }

    /// <summary>Mevcut koalisyon var mı?</summary>
    public static bool HasActiveCoalition(string countryId)
    {
        return _activeCoalition.ContainsKey(countryId) &&
               _activeCoalition[countryId].Status == CoalitionStatus.Active;
    }

    /// <summary>Aktif koalisyonu getir.</summary>
    public static CoalitionAgreement GetActiveCoalitionAgreement(string countryId)
    {
        return _activeCoalition.TryGetValue(countryId, out var ca) ? ca : null;
    }

    // ===== Müzakere Başlatma =====
    /// <summary>Koalisyon müzakeresini başlat (seçim sonrası veya hükümet düşüşünde).</summary>
    public static NegotiationSession StartNegotiation(string countryId, string leadingPartyId, long currentDay)
    {
        if (string.IsNullOrEmpty(countryId) || string.IsNullOrEmpty(leadingPartyId)) return null;

        // Zaten aktif müzakere varsa iptal et
        if (_activeNegotiation.ContainsKey(countryId))
        {
            _activeNegotiation[countryId].Status = NegotiationStatus.Abandoned;
        }

        // Potansiyel ortakları bul (ideoloji yakınlığı, sandalye sayısı)
        var candidates = FindPotentialPartners(countryId, leadingPartyId, currentDay);
        if (!candidates.Any())
        {
            GD.Print($"[CoalitionSystem] {countryId}: uygun koalisyon ortağı bulunamadı");
            return null;
        }

        var session = new NegotiationSession
        {
            Id = $"{countryId}_negotiation_{currentDay}",
            CountryId = countryId,
            LeadingPartyId = leadingPartyId,
            InvitedPartyIds = candidates,
            StartedDay = currentDay,
            DeadlineDay = currentDay + _config.NegotiationDays,
            Status = NegotiationStatus.InProgress
        };

        // Her parti için başlangıç teklifi oluştur
        foreach (var pid in candidates)
        {
            session.Offers[pid] = GenerateInitialOffer(countryId, leadingPartyId, pid, currentDay);
        }

        _activeNegotiation[countryId] = session;

        GD.Print($"[CoalitionSystem] {countryId}: koalisyon müzakeresi başladı — başkan: {leadingPartyId}, davetli: {string.Join(", ", candidates)}, süre: {_config.NegotiationDays} gün");
        return session;
    }

    /// <summary>Potansiyel koalisyon ortaklarını bul (deterministik).</summary>
    private static List<string> FindPotentialPartners(string countryId, string leadingPartyId, long currentDay)
    {
        var leadingParty = ParliamentSystem.GetParty(leadingPartyId);
        if (leadingParty == null) return new List<string>();

        var candidates = new List<string>();

        foreach (var party in ParliamentSystem.Parties)
        {
            if (party.Id == leadingPartyId) continue;
            if (party.IsRuling) continue; // zaten hükümette
            if (party.Seats <= 0) continue;

            // İdeoloji uyumu kontrolü
            double ideologyDistance = GetIdeologyDistance(leadingParty.Ideology, party.Ideology);
            if (ideologyDistance > 0.7) continue; // çok uzak ideoloji

            // Sandalye katkısı yeterli mi?
            int combinedSeats = leadingParty.Seats + party.Seats;
            if (combinedSeats < ParliamentSystem.MajorityThreshold)
            {
                // Tek parti yetmiyorsa, 3. parti de gerekebilir - şimdilik 2'li koalisyona odaklan
                // Gerçek implementasyonda 3+ parti de desteklenebilir
            }

            candidates.Add(party.Id);
        }

        // Deterministik sıralama: ideoloji yakınlığı + sandalye sayısı (RNG kullanılmaz, deterministik sıralama)
        return candidates
            .OrderBy(p => GetIdeologyDistance(leadingParty.Ideology, ParliamentSystem.GetParty(p).Ideology))
            .ThenByDescending(p => ParliamentSystem.GetParty(p).Seats)
            .ThenBy(p => p, StringComparer.Ordinal) // deterministik tie-breaker
            .ToList();
    }

    /// <summary>İki ideoloji arası mesafe (0-1 arası, 0 = aynı).</summary>
    private static double GetIdeologyDistance(string ideologyA, string ideologyB)
    {
        if (ideologyA == ideologyB) return 0.0;

        // Basit ideoloji haritası
        var ideologyGroups = new Dictionary<string, string[]>
        {
            ["left"] = new[] { "communism", "social_democracy", "environmentalism" },
            ["center_left"] = new[] { "social_democracy", "liberalism", "environmentalism" },
            ["center"] = new[] { "centrism", "liberalism" },
            ["center_right"] = new[] { "conservatism", "liberalism", "nationalism" },
            ["right"] = new[] { "conservatism", "nationalism" }
        };

        string groupA = ideologyGroups.FirstOrDefault(kv => kv.Value.Contains(ideologyA)).Key;
        string groupB = ideologyGroups.FirstOrDefault(kv => kv.Value.Contains(ideologyB)).Key;

        if (groupA == groupB) return 0.2;
        if ((groupA == "left" && groupB == "center_left") || (groupA == "center_left" && groupB == "left")) return 0.3;
        if ((groupA == "right" && groupB == "center_right") || (groupA == "center_right" && groupB == "right")) return 0.3;
        if ((groupA == "center_left" && groupB == "center") || (groupA == "center" && groupB == "center_left")) return 0.3;
        if ((groupA == "center_right" && groupB == "center") || (groupA == "center" && groupB == "center_right")) return 0.3;
        if ((groupA == "left" && groupB == "center") || (groupA == "center" && groupB == "left")) return 0.5;
        if ((groupA == "right" && groupB == "center") || (groupA == "center" && groupB == "right")) return 0.5;
        if ((groupA == "left" && groupB == "center_right") || (groupA == "center_right" && groupB == "left")) return 0.7;
        if ((groupA == "center_left" && groupB == "center_right") || (groupA == "center_right" && groupB == "center_left")) return 0.6;
        if ((groupA == "left" && groupB == "right") || (groupA == "right" && groupB == "left")) return 1.0;

        return 0.5; // varsayılan orta
    }

    /// <summary>Bir parti için başlangıç teklifi oluştur.</summary>
    private static NegotiationOffer GenerateInitialOffer(string countryId, string leadingPartyId, string partnerPartyId, long currentDay)
    {
        var partner = ParliamentSystem.GetParty(partnerPartyId);
        var leading = ParliamentSystem.GetParty(leadingPartyId);
        if (partner == null || leading == null) return new NegotiationOffer { PartyId = partnerPartyId };

        var offer = new NegotiationOffer
        {
            PartyId = partnerPartyId,
            RequestedMinistries = new List<string>(),
            DemandedPolicies = new List<PolicyPromise>(),
            RedLines = new List<string>(),
            Satisfaction = 50.0 // başlangıç nötr
        };

        // Bakanlık talep et: sandalye payına göre (min 1, max 3)
        int ministryCount = Math.Max(1, Math.Min(3, partner.Seats / 40));
        var availableMinistries = CabinetSystem.Ministries
            .Where(m => string.IsNullOrEmpty(CabinetSystem.GetMinister(countryId, m.Id)))
            .OrderBy(m => m.Id)
            .Take(ministryCount)
            .Select(m => m.Id)
            .ToList();
        offer.RequestedMinistries = availableMinistries;

        // Politika vaatleri: ideoloji alanına göre
        var policyPromises = GeneratePolicyPromisesForIdeology(partner.Ideology, countryId, currentDay);
        offer.DemandedPolicies = policyPromises;

        // Kırmızı çizgiler: ideolojiye ters düşen alanlar
        offer.RedLines = GenerateRedLinesForIdeology(partner.Ideology);

        // Memnuniyet hesapla
        offer.Satisfaction = CalculateOfferSatisfaction(offer, partner, leading);

        return offer;
    }

    /// <summary>İdeolojiye göre politika vaatleri üret.</summary>
    private static List<PolicyPromise> GeneratePolicyPromisesForIdeology(string ideology, string countryId, long currentDay)
    {
        var promises = new List<PolicyPromise>();
        var data = CountryDatabase.Get(countryId);
        if (data == null) return promises;

        // Her ideoloji için temel vaat setleri
        switch (ideology)
        {
            case "social_democracy":
                promises.Add(new PolicyPromise
                {
                    Id = $"policy_{countryId}_{currentDay}_welfare",
                    Description = "Sosyal yardımları ve emeklilikleri artır",
                    Category = "Social",
                    TargetIndicator = "social_spending",
                    TargetValue = StatisticsSystem.GetValue(countryId, "social_spending") + 10,
                    Direction = PromiseDirection.Increase,
                    Priority = 1,
                    DueDay = currentDay + 365
                });
                promises.Add(new PolicyPromise
                {
                    Id = $"policy_{countryId}_{currentDay}_minwage",
                    Description = "Asgari ücreti enflasyondan yüksek tut",
                    Category = "Economy",
                    TargetIndicator = "real_wage_growth",
                    TargetValue = 2.0,
                    Direction = PromiseDirection.Increase,
                    Priority = 2,
                    DueDay = currentDay + 180
                });
                break;

            case "conservatism":
                promises.Add(new PolicyPromise
                {
                    Id = $"policy_{countryId}_{currentDay}_defense",
                    Description = "Savunma bütçesini GSYİH'nın %2'sine çıkar",
                    Category = "Defense",
                    TargetIndicator = "military_spending",
                    TargetValue = 2.0,
                    Direction = PromiseDirection.Increase,
                    Priority = 1,
                    DueDay = currentDay + 365
                });
                promises.Add(new PolicyPromise
                {
                    Id = $"policy_{countryId}_{currentDay}_family",
                    Description = "Aile destek politikalarını güçlendir",
                    Category = "Social",
                    TargetIndicator = "family_support",
                    TargetValue = 5.0,
                    Direction = PromiseDirection.Increase,
                    Priority = 2,
                    DueDay = currentDay + 365
                });
                break;

            case "liberalism":
                promises.Add(new PolicyPromise
                {
                    Id = $"policy_{countryId}_{currentDay}_dereg",
                    Description = "Düzenleyici yükümlülükleri azalt, serbest piyasa",
                    Category = "Economy",
                    TargetIndicator = "business_freedom",
                    TargetValue = 70.0,
                    Direction = PromiseDirection.Increase,
                    Priority = 1,
                    DueDay = currentDay + 365
                });
                promises.Add(new PolicyPromise
                {
                    Id = $"policy_{countryId}_{currentDay}_tax",
                    Description = "Kurumlar vergisini indir",
                    Category = "Tax",
                    TargetIndicator = "corporate_tax",
                    TargetValue = 20.0,
                    Direction = PromiseDirection.Decrease,
                    Priority = 2,
                    DueDay = currentDay + 180
                });
                break;

            case "nationalism":
                promises.Add(new PolicyPromise
                {
                    Id = $"policy_{countryId}_{currentDay}_sovereignty",
                    Description = "Milli egemenliği koru, uluslararası bağlamaları gözden geçir",
                    Category = "Foreign",
                    TargetIndicator = "sovereignty_index",
                    TargetValue = 80.0,
                    Direction = PromiseDirection.Increase,
                    Priority = 1,
                    IsRedLine = true,
                    DueDay = currentDay + 365
                });
                promises.Add(new PolicyPromise
                {
                    Id = $"policy_{countryId}_{currentDay}_borders",
                    Description = "Sınır güvenliğini artır, göçmen akışlarını kontrol et",
                    Category = "Foreign",
                    TargetIndicator = "border_security",
                    TargetValue = 75.0,
                    Direction = PromiseDirection.Increase,
                    Priority = 1,
                    DueDay = currentDay + 180
                });
                break;

            case "environmentalism":
                promises.Add(new PolicyPromise
                {
                    Id = $"policy_{countryId}_{currentDay}_climate",
                    Description = "2030'a kadar sıfır emisyon hedefi koy",
                    Category = "Environment",
                    TargetIndicator = "co2_emissions",
                    TargetValue = StatisticsSystem.GetValue(countryId, "co2_emissions") * 0.5,
                    Direction = PromiseDirection.Decrease,
                    Priority = 1,
                    IsRedLine = true,
                    DueDay = currentDay + 365 * 5
                });
                promises.Add(new PolicyPromise
                {
                    Id = $"policy_{countryId}_{currentDay}_renewable",
                    Description = "Yenilenebilir enerji payını %50'ye çıkar",
                    Category = "Environment",
                    TargetIndicator = "renewable_share",
                    TargetValue = 50.0,
                    Direction = PromiseDirection.Increase,
                    Priority = 2,
                    DueDay = currentDay + 365 * 2
                });
                break;

            case "communism":
                promises.Add(new PolicyPromise
                {
                    Id = $"policy_{countryId}_{currentDay}_nationalize",
                    Description = "Stratejik sektörleri millileştir",
                    Category = "Economy",
                    TargetIndicator = "state_ownership",
                    TargetValue = 60.0,
                    Direction = PromiseDirection.Increase,
                    Priority = 1,
                    IsRedLine = true,
                    DueDay = currentDay + 365
                });
                break;

            case "centrism":
                promises.Add(new PolicyPromise
                {
                    Id = $"policy_{countryId}_{currentDay}_reform",
                    Description = "Dengeli reform paketi: vergi, sosyal, çevre",
                    Category = "Economy",
                    TargetIndicator = "reform_index",
                    TargetValue = 50.0,
                    Direction = PromiseDirection.Increase,
                    Priority = 2,
                    DueDay = currentDay + 365
                });
                break;
        }

        return promises;
    }

    /// <summary>İdeolojiye göre kırmızı çizgiler üret.</summary>
    private static List<string> GenerateRedLinesForIdeology(string ideology)
    {
        var redLines = new List<string>();

        switch (ideology)
        {
            case "social_democracy":
                redLines.Add("Sosyal hakların geri alınması");
                redLines.Add("Emeklilik yaşının artırılması");
                redLines.Add("Sendika haklarının kısıtlanması");
                break;
            case "conservatism":
                redLines.Add("Aile yapısının zayıflatılması");
                redLines.Add("Savunma harcamalarının kesilmesi");
                redLines.Add("Dini değerlerin kamusal alandan uzaklaştırılması");
                break;
            case "liberalism":
                redLines.Add("Piyasa ekonomisinin merkezi planlamayla değiştirilmesi");
                redLines.Add("Özel mülkiyet haklarının ihlali");
                redLines.Add("Serbest ticaretin engellenmesi");
                break;
            case "nationalism":
                redLines.Add("Ülke toprak bütünlüğünün zedelenmesi");
                redLines.Add("Uluslararası örgütlerden ayrılma");
                redLines.Add("Milli egemenliğin kısıtlanması");
                break;
            case "environmentalism":
                redLines.Add("Çevre koruma yasalarının zayıflatılması");
                redLines.Add("Fosil yakıt desteklerinin artırılması");
                redLines.Add("İklim hedeflerinden vazgeçilmesi");
                break;
            case "communism":
                redLines.Add("Özel sektörün stratejik alanlarda hakimiyeti");
                redLines.Add("Sınıf işbirliğinin sınıf mücadelesine tercih edilmesi");
                break;
        }

        return redLines;
    }

    /// <summary>Teklif memnuniyetini hesapla (0-100).</summary>
    private static double CalculateOfferSatisfaction(NegotiationOffer offer, ParliamentSystem.Party partner, ParliamentSystem.Party leading)
    {
        double satisfaction = 50.0; // baz

        // Bakanlık sayısı memnuniyeti
        satisfaction += offer.RequestedMinistries.Count * 10.0;

        // Politika vaatleri uyumu
        foreach (var policy in offer.DemandedPolicies)
        {
            if (policy.IsRedLine) satisfaction += 15.0; // kırmızı çizgi karşılanıyor
            else satisfaction += 5.0;
        }

        // Sandalye payı oranı
        double seatRatio = (double)partner.Seats / Math.Max(1, leading.Seats);
        satisfaction += seatRatio * 20.0;

        // İdeoloji mesafesi cezası
        double ideologyDist = GetIdeologyDistance(partner.Ideology, leading.Ideology);
        satisfaction -= ideologyDist * 30.0;

        return Math.Clamp(satisfaction, 0.0, 100.0);
    }

    // ===== Müzakere Süreci =====
    /// <summary>Bir partinin teklifi kabul/red etmesi (deterministik).</summary>
    public static bool PartyRespondsToOffer(string countryId, string partyId, bool accept, long currentDay)
    {
        if (!_activeNegotiation.TryGetValue(countryId, out var session)) return false;
        if (!session.Offers.TryGetValue(partyId, out var offer)) return false;

        offer.Accepted = accept;
        GD.Print($"[CoalitionSystem] {countryId}: {partyId} teklifi {(accept ? "KABUL ETTİ" : "REDDETTİ")} (memnuniyet: {offer.Satisfaction:F1})");

        // Tüm partiler cevap verdimi?
        bool allResponded = session.Offers.Values.All(o => o.Accepted || offer.PartyId != partyId); // basit kontrol
        if (allResponded)
        {
            CheckNegotiationResult(session, currentDay);
        }

        return accept;
    }

    /// <summary>Müzakere sonucunu kontrol et.</summary>
    private static void CheckNegotiationResult(NegotiationSession session, long currentDay)
    {
        var acceptedParties = session.Offers.Where(kv => kv.Value.Accepted).Select(kv => kv.Key).ToList();
        var rejectedParties = session.Offers.Where(kv => !kv.Value.Accepted).Select(kv => kv.Key).ToList();

        // En az bir ortağın kabulü ve min memnuniyet
        bool hasViablePartner = acceptedParties.Any(pid =>
            session.Offers[pid].Satisfaction >= _config.MinPartnerSatisfaction);

        if (hasViablePartner)
        {
            // Koalisyon kurulabilir
            FormCoalitionFromNegotiation(session, acceptedParties, currentDay);
            session.Status = NegotiationStatus.Success;
        }
        else if (rejectedParties.Count == session.InvitedPartyIds.Count)
        {
            // Tüm partiler reddetti
            session.Status = NegotiationStatus.Failed;
            GD.Print($"[CoalitionSystem] {session.CountryId}: müzakere BAŞARISIZ — tüm partiler reddetti, azınlık hükümeti veya erken seçim");
            TriggerMinorityGovernmentOrEarlyElection(session.CountryId, currentDay);
        }
        else
        {
            // Kısmi kabul - süre uzatılabilir veya azınlık hükümeti
            session.Status = NegotiationStatus.Success; // kısmi koalisyon
            FormCoalitionFromNegotiation(session, acceptedParties, currentDay);
        }
    }

    /// <summary>Müzakereden koalisyon oluştur.</summary>
    private static void FormCoalitionFromNegotiation(NegotiationSession session, List<string> acceptedPartyIds, long currentDay)
    {
        var agreement = new CoalitionAgreement
        {
            Id = $"{session.CountryId}_coalition_{currentDay}",
            CountryId = session.CountryId,
            LeadingPartyId = session.LeadingPartyId,
            PartnerPartyIds = acceptedPartyIds,
            FormedDay = currentDay,
            LastReviewDay = currentDay,
            Status = CoalitionStatus.Active
        };

        // Bakanlık atamaları
        foreach (var pid in acceptedPartyIds)
        {
            if (session.Offers.TryGetValue(pid, out var offer))
            {
                foreach (var ministryId in offer.RequestedMinistries)
                {
                    agreement.MinistryAllocations[ministryId] = pid;
                    // Gerçek atama
                    CabinetSystem.AssignMinister(session.CountryId, ministryId, GetPartyRepresentative(session.CountryId, pid));
                }
            }
        }

        // Başkan partisi de bakanlık alabilir (eğer boşsa)
        var leadingParty = ParliamentSystem.GetParty(session.LeadingPartyId);
        if (leadingParty != null)
        {
            var remainingMinistries = CabinetSystem.Ministries
                .Where(m => string.IsNullOrEmpty(CabinetSystem.GetMinister(session.CountryId, m.Id)))
                .Take(2) // başkan partisi en fazla 2 ek bakanlık
                .Select(m => m.Id)
                .ToList();
            foreach (var mid in remainingMinistries)
            {
                agreement.MinistryAllocations[mid] = session.LeadingPartyId;
                CabinetSystem.AssignMinister(session.CountryId, mid, GetPartyRepresentative(session.CountryId, session.LeadingPartyId));
            }
        }

        // Politika vaatleri ve kırmızı çizgileri birleştir
        foreach (var pid in acceptedPartyIds)
        {
            if (session.Offers.TryGetValue(pid, out var offer))
            {
                agreement.PolicyPromises.AddRange(offer.DemandedPolicies);
                agreement.RedLines.AddRange(offer.RedLines);
            }
        }

        // Başkan partisi için de vaatler ekle
        var leadingPromises = GeneratePolicyPromisesForIdeology(leadingParty.Ideology, session.CountryId, currentDay);
        agreement.PolicyPromises.AddRange(leadingPromises);
        agreement.RedLines.AddRange(GenerateRedLinesForIdeology(leadingParty.Ideology));

        // Partileri "hükümet partisi" olarak işaretle
        foreach (var pid in acceptedPartyIds)
        {
            var p = ParliamentSystem.GetParty(pid);
            if (p != null) p.IsRuling = true;
        }
        if (leadingParty != null) leadingParty.IsRuling = true;

        _activeCoalition[session.CountryId] = agreement;
        _coalitionHistory[session.CountryId].Add(agreement);
        // Cap history per country
        if (_coalitionHistory[session.CountryId].Count > MaxHistoryPerCountry)
            _coalitionHistory[session.CountryId].RemoveRange(0, _coalitionHistory[session.CountryId].Count - MaxHistoryPerCountry);
        session.ResultCoalitionId = agreement.Id;

        GD.Print($"[CoalitionSystem] {session.CountryId}: KOALİSYON KURULDU — Başkan: {session.LeadingPartyId}, Ortaklar: {string.Join(", ", acceptedPartyIds)}, Bakanlıklar: {agreement.MinistryAllocations.Count}, Vaatler: {agreement.PolicyPromises.Count}, Kırmızı Çizgiler: {agreement.RedLines.Count}");
    }

    /// <summary>Parti temsilcisi (bakan adayı) getir - deterministik.</summary>
    private static string GetPartyRepresentative(string countryId, string partyId)
    {
        // CabinetSystem'deki uygun adaylardan parti ideolojisine en yakın olanı seç
        var available = CabinetSystem.GetAvailableMinisters(countryId, ""); // tüm boş bakanlıklar için
        var party = ParliamentSystem.GetParty(partyId);
        if (party == null || !available.Any()) return "";

        // Basit: parti adına göre deterministik hash ile birini seç
        int idx = (int)(DeterministicRNG.HashString($"{countryId}_{partyId}_minister") % (ulong)available.Count);
        return available[idx].Id;
    }

    /// <summary>Koalisyon kurulamazsa: azınlık hükümeti veya erken seçim.</summary>
    private static void TriggerMinorityGovernmentOrEarlyElection(string countryId, long currentDay)
    {
        var consti = ConstitutionSystem.GetConstitution(countryId);
        if (consti == null) return;

        // Azınlık hükümeti dene (koalisyon olmadan hükümet kur)
        var rulingParties = ParliamentSystem.Parties.Where(p => p.IsRuling).ToList();
        if (rulingParties.Any())
        {
            // Zaten bir parti hükümette, azınlık hükümeti olarak devam et
            GD.Print($"[CoalitionSystem] {countryId}: AZINLIK HÜKÜMETİ — koalisyon olmadan devam, istikrar zayıf");
            // İstikrar cezası
            double currentStability = StatisticsSystem.GetValue(countryId, "stability");
            StatisticsSystem.SetValue(countryId, "stability", currentStability - 10.0);
        }
        else
        {
            // Hiç hükümet partisi yok -> erken seçim
            GD.Print($"[CoalitionSystem] {countryId}: ERKEN SEÇİM TETİKLENDİ — koalisyon kurulamadı");
            ElectionSystem.CallEarlyElection(countryId, currentDay);
        }
    }

    // ===== Günlük Tick: Koalisyon İzleme =====
    /// <summary>Günlük tick: vaat takibi, kırmızı çizgi kontrolü, periyodik gözden geçirme.</summary>
    public static void DailyTick(GameManager gm)
    {
        if (!GameManager.IsAvailable) return;

        long currentDay = gm.TotalDays;

        foreach (var kv in _activeCoalition.ToList())
        {
            string countryId = kv.Key;
            var agreement = kv.Value;

            if (agreement.Status != CoalitionStatus.Active) continue;

            // 1. Kırmızı çizgi ihlali kontrolü (her gün)
            CheckRedLines(agreement, currentDay);

            // 2. Politika vaatleri ilerlemesi
            UpdatePolicyPromises(agreement, currentDay);

            // 3. Periyodik gözden geçirme
            if (currentDay - agreement.LastReviewDay >= _config.ReviewIntervalDays)
            {
                ReviewCoalition(agreement, currentDay);
            }

            // 4. İstikrar azalması (koalisyon doğal olarak zamanla zayıflar)
            ApplyStabilityDecay(countryId, agreement, currentDay);
        }

        // Aktif müzakereler: süre doldu mu?
        foreach (var kv in _activeNegotiation.ToList())
        {
            if (kv.Value.Status == NegotiationStatus.InProgress && currentDay >= kv.Value.DeadlineDay)
            {
                kv.Value.Status = NegotiationStatus.Failed;
                GD.Print($"[CoalitionSystem] {kv.Key}: müzakere SÜRE DOLDU — başarısız");
                TriggerMinorityGovernmentOrEarlyElection(kv.Key, currentDay);
            }
        }
    }

    /// <summary>Kırmızı çizgi ihlali kontrolü.</summary>
    private static void CheckRedLines(CoalitionAgreement agreement, long currentDay)
    {
        // Basit kontrol: kırmızı çizgi listesi doluysa ve rasgele/ deterministik tetiklenirse
        // Gerçek implementasyonda: spesifik politika kararları (yasa, karar) kırmızı çizgiyi test eder
        if (agreement.RedLines.Count > 0)
        {
            // Deterministik: her 180 günde bir bir kırmızı çizgi test edilir
            if ((currentDay - agreement.FormedDay) % 180 == 0 && currentDay > agreement.FormedDay)
            {
                // Rastgele bir kırmızı çizgi "test" edilir
                int idx = (int)(DeterministicRNG.HashString($"{agreement.CountryId}_{currentDay}_redline_test") % (ulong)agreement.RedLines.Count);
                string testedRedLine = agreement.RedLines[idx];

                // %10 ihtimalle ihlal olur (deterministik)
                ulong hash = DeterministicRNG.HashString($"{agreement.CountryId}_{currentDay}_redline_violation");
                bool violated = (hash % 100) < 10; // %10

                if (violated)
                {
                    CollapseCoalition(agreement, $"Kırmızı çizgi ihlali: {testedRedLine}", currentDay);
                }
                else
                {
                    GD.Print($"[CoalitionSystem] {agreement.CountryId}: kırmızı çizgi testi — '{testedRedLine}' KORUNDU");
                }
            }
        }
    }

    /// <summary>Politika vaatlerini güncelle.</summary>
    private static void UpdatePolicyPromises(CoalitionAgreement agreement, long currentDay)
    {
        foreach (var promise in agreement.PolicyPromises.Where(p => p.Status == PromiseStatus.Active))
        {
            // İlerleme güncelle
            double elapsed = currentDay - agreement.FormedDay;
            double total = promise.DueDay - agreement.FormedDay;
            if (total > 0)
            {
                // Basit ilerleme: göstergeden kontrol et
                if (!string.IsNullOrEmpty(promise.TargetIndicator))
                {
                    double currentValue = StatisticsSystem.GetValue(agreement.CountryId, promise.TargetIndicator);
                    if (!double.IsNaN(currentValue))
                    {
                        bool reached = promise.Direction == PromiseDirection.Increase
                            ? currentValue >= promise.TargetValue
                            : currentValue <= promise.TargetValue;

                        if (reached)
                        {
                            promise.Status = PromiseStatus.Fulfilled;
                            ApplyPolicyPromiseResult(agreement, promise, true, currentDay);
                        }
                    }
                }

                // Süre doldu mu?
                if (currentDay >= promise.DueDay && promise.Status == PromiseStatus.Active)
                {
                    double currentValue = StatisticsSystem.GetValue(agreement.CountryId, promise.TargetIndicator);
                    if (!double.IsNaN(currentValue))
                    {
                        bool reached = promise.Direction == PromiseDirection.Increase
                            ? currentValue >= promise.TargetValue
                            : currentValue <= promise.TargetValue;
                        promise.Status = reached ? PromiseStatus.Fulfilled : PromiseStatus.Broken;
                        ApplyPolicyPromiseResult(agreement, promise, reached, currentDay);
                    }
                    else
                    {
                        promise.Status = PromiseStatus.Expired;
                    }
                }
            }
        }
    }

    /// <summary>Politika vaat sonucunu uygula (istikrar etkisi).</summary>
    private static void ApplyPolicyPromiseResult(CoalitionAgreement agreement, PolicyPromise promise, bool fulfilled, long currentDay)
    {
        double stabilityChange = fulfilled ? _config.StabilityGainPerFulfilled : _config.StabilityLossPerBroken;

        // Eğer kırmızı çizgi vaatsiyse ve kırıldıysa -> anında çöküş
        if (!fulfilled && promise.IsRedLine)
        {
            CollapseCoalition(agreement, $"Kırmızı çizgi vaati kırıldı: {promise.Description}", currentDay);
            return;
        }

        double currentStability = StatisticsSystem.GetValue(agreement.CountryId, "stability");
        StatisticsSystem.SetValue(agreement.CountryId, "stability", currentStability + stabilityChange);
        GD.Print($"[CoalitionSystem] {agreement.CountryId}: politika vaati {(fulfilled ? "TUTULDU" : "KIRILDI")} — '{promise.Description}' (istikrar: {stabilityChange:+0.0;-0.0})");
    }

    /// <summary>Periyodik koalisyon gözden geçirmesi.</summary>
    private static void ReviewCoalition(CoalitionAgreement agreement, long currentDay)
    {
        agreement.LastReviewDay = currentDay;

        // Ortak partilerin memnuniyeti (basit: sandalye payı + vaat başarısı)
        int fulfilledCount = agreement.PolicyPromises.Count(p => p.Status == PromiseStatus.Fulfilled);
        int brokenCount = agreement.PolicyPromises.Count(p => p.Status == PromiseStatus.Broken);
        int totalPromises = agreement.PolicyPromises.Count(p => p.Status != PromiseStatus.Expired);

        double satisfaction = 50.0;
        if (totalPromises > 0)
        {
            satisfaction += (fulfilledCount - brokenCount) * 100.0 / totalPromises;
        }

        // İstikrar kontrolü
        double stability = StatisticsSystem.GetValue(agreement.CountryId, "stability");
        if (stability < 20.0 || satisfaction < 20.0)
        {
            // Koalisyon tehlikede
            GD.Print($"[CoalitionSystem] {agreement.CountryId}: koalisyon gözden geçirmesi — istikrar: {stability:F1}, memnuniyet: {satisfaction:F1} — riskli");
            // Güven oylaması tetikle
            PoliticalUnrestSystem.AddUnrestEvent(agreement.CountryId, "coalition_confidence_vote", currentDay);
        }
        else
        {
            GD.Print($"[CoalitionSystem] {agreement.CountryId}: koalisyon gözden geçirmesi — istikrar: {stability:F1}, memnuniyet: {satisfaction:F1} — stabil");
        }
    }

    /// <summary>Koalisyondan kaynaklı istikrar azalması.</summary>
    private static void ApplyStabilityDecay(string countryId, CoalitionAgreement agreement, long currentDay)
    {
        // Koalisyon büyüklüğü kadar günde bir azalma (daha çok ortağın = daha karmaşık = daha hızlı azalma)
        int partnerCount = agreement.PartnerPartyIds.Count;
        double decay = _config.StabilityDecayPerDay * (1.0 + partnerCount * 0.2);
        double currentStability = StatisticsSystem.GetValue(countryId, "stability");
        StatisticsSystem.SetValue(countryId, "stability", currentStability - decay);
    }

    /// <summary>Koalisyon çöküşü: hükümet düşer, erken seçim veya yeni müzakere.</summary>
    public static void CollapseCoalition(CoalitionAgreement agreement, string reason, long currentDay)
    {
        agreement.Status = CoalitionStatus.Collapsed;
        agreement.CollapseReason = reason;

        // Hükümet partilerini temizle
        var leading = ParliamentSystem.GetParty(agreement.LeadingPartyId);
        if (leading != null) leading.IsRuling = false;
        foreach (var pid in agreement.PartnerPartyIds)
        {
            var p = ParliamentSystem.GetParty(pid);
            if (p != null) p.IsRuling = false;
        }

        // Bakanları boşalt (koalisyon bakanlıkları)
        foreach (var mid in agreement.MinistryAllocations.Keys)
        {
            CabinetSystem.AssignMinister(agreement.CountryId, mid, "");
        }

        GD.Print($"[CoalitionSystem] {agreement.CountryId}: KOALİSYON ÇÖKTÜ — {reason}");

        // Erken seçim veya yeni müzakere
        var consti = ConstitutionSystem.GetConstitution(agreement.CountryId);
        if (consti != null && consti.GovernmentType != ConstitutionSystem.GovernmentType.Monarchy &&
            consti.GovernmentType != ConstitutionSystem.GovernmentType.OneParty)
        {
            // %50 şans yeni müzakere, %50 erken seçim (deterministik)
            ulong hash = DeterministicRNG.HashString($"{agreement.CountryId}_{currentDay}_post_collapse");
            if ((hash % 2) == 0)
            {
                GD.Print($"[CoalitionSystem] {agreement.CountryId}: Yeni koalisyon müzakeresi başlatılıyor...");
                // En büyük parti ile yeniden dene
                var parties = ParliamentSystem.Parties.Where(p => p.Seats > 0).OrderByDescending(p => p.Seats).ToList();
                if (parties.Any())
                {
                    StartNegotiation(agreement.CountryId, parties[0].Id, currentDay);
                }
            }
            else
            {
                GD.Print($"[CoalitionSystem] {agreement.CountryId}: Erken seçim çağrılıyor...");
                ElectionSystem.CallEarlyElection(agreement.CountryId, currentDay);
            }
        }
    }

    /// <summary>Oyuncu koalisyondan ayrılmak isterse (manuel).</summary>
    public static void DissolveCoalition(string countryId, long currentDay)
    {
        if (_activeCoalition.TryGetValue(countryId, out var agreement))
        {
            agreement.Status = CoalitionStatus.Dissolved;
            agreement.CollapseReason = "Manuel ayrılma";

            var leading = ParliamentSystem.GetParty(agreement.LeadingPartyId);
            if (leading != null) leading.IsRuling = false;
            foreach (var pid in agreement.PartnerPartyIds)
            {
                var p = ParliamentSystem.GetParty(pid);
                if (p != null) p.IsRuling = false;
            }
            foreach (var mid in agreement.MinistryAllocations.Keys)
            {
                CabinetSystem.AssignMinister(countryId, mid, "");
            }

            GD.Print($"[CoalitionSystem] {countryId}: Koalisyon manuel olarak dağıtıldı");
        }
    }

    // ===== Yardımcı: Mevcut hükümet partisi =====
    public static string GetRulingParty(string countryId)
    {
        var consti = ConstitutionSystem.GetConstitution(countryId);
        if (consti == null) return "";

        if (HasActiveCoalition(countryId))
        {
            return _activeCoalition[countryId].LeadingPartyId;
        }

        // Tek parti hükümeti
        var ruling = ParliamentSystem.Parties.FirstOrDefault(p => p.IsRuling);
        return ruling?.Id ?? "";
    }

    // ===== Save/Load =====

    public class CoalitionSave
    {
        public CoalitionAgreementData[] ActiveCoalitions = Array.Empty<CoalitionAgreementData>();
        public CoalitionAgreementData[] History = Array.Empty<CoalitionAgreementData>();
        public NegotiationSessionData[] Negotiations = Array.Empty<NegotiationSessionData>();
    }

    public class CoalitionAgreementData
    {
        public string Id = "";
        public string CountryId = "";
        public string LeadingPartyId = "";
        public string[] PartnerPartyIds = Array.Empty<string>();
        public MinistryAllocationData[] MinistryAllocations = Array.Empty<MinistryAllocationData>();
        public PolicyPromiseData[] PolicyPromises = Array.Empty<PolicyPromiseData>();
        public string[] RedLines = Array.Empty<string>();
        public long FormedDay = 0;
        public long LastReviewDay = 0;
        public int Status = 0;
        public string CollapseReason = "";
    }

    public class MinistryAllocationData
    {
        public string MinistryId = "";
        public string PartyId = "";
    }

    public class PolicyPromiseData
    {
        public string Id = "";
        public string Description = "";
        public string Category = "";
        public string TargetIndicator = "";
        public double TargetValue = 0.0;
        public int Direction = 0;
        public int Priority = 1;
        public bool IsRedLine = false;
        public long DueDay = 0;
        public int Status = 0;
    }

    public class NegotiationSessionData
    {
        public string Id = "";
        public string CountryId = "";
        public string LeadingPartyId = "";
        public string[] InvitedPartyIds = Array.Empty<string>();
        public NegotiationOfferData[] Offers = Array.Empty<NegotiationOfferData>();
        public long StartedDay = 0;
        public long DeadlineDay = 0;
        public int Status = 0;
        public string ResultCoalitionId = "";
    }

    public class NegotiationOfferData
    {
        public string PartyId = "";
        public string[] RequestedMinistries = Array.Empty<string>();
        public PolicyPromiseData[] DemandedPolicies = Array.Empty<PolicyPromiseData>();
        public string[] RedLines = Array.Empty<string>();
        public bool Accepted = false;
        public double Satisfaction = 0.0;
    }

    public static CoalitionSave GetSaveData()
    {
        return new CoalitionSave
        {
            ActiveCoalitions = _activeCoalition.Values.Select(a => new CoalitionAgreementData
            {
                Id = a.Id,
                CountryId = a.CountryId,
                LeadingPartyId = a.LeadingPartyId,
                PartnerPartyIds = a.PartnerPartyIds.ToArray(),
                MinistryAllocations = a.MinistryAllocations.Select(kv => new MinistryAllocationData { MinistryId = kv.Key, PartyId = kv.Value }).ToArray(),
                PolicyPromises = a.PolicyPromises.Select(p => new PolicyPromiseData
                {
                    Id = p.Id,
                    Description = p.Description,
                    Category = p.Category,
                    TargetIndicator = p.TargetIndicator,
                    TargetValue = p.TargetValue,
                    Direction = (int)p.Direction,
                    Priority = p.Priority,
                    IsRedLine = p.IsRedLine,
                    DueDay = p.DueDay,
                    Status = (int)p.Status
                }).ToArray(),
                RedLines = a.RedLines.ToArray(),
                FormedDay = a.FormedDay,
                LastReviewDay = a.LastReviewDay,
                Status = (int)a.Status,
                CollapseReason = a.CollapseReason
            }).ToArray(),
            History = _coalitionHistory.SelectMany(kv => kv.Value.Select(a => new CoalitionAgreementData
            {
                Id = a.Id,
                CountryId = a.CountryId,
                LeadingPartyId = a.LeadingPartyId,
                PartnerPartyIds = a.PartnerPartyIds.ToArray(),
                MinistryAllocations = a.MinistryAllocations.Select(kv => new MinistryAllocationData { MinistryId = kv.Key, PartyId = kv.Value }).ToArray(),
                PolicyPromises = a.PolicyPromises.Select(p => new PolicyPromiseData
                {
                    Id = p.Id,
                    Description = p.Description,
                    Category = p.Category,
                    TargetIndicator = p.TargetIndicator,
                    TargetValue = p.TargetValue,
                    Direction = (int)p.Direction,
                    Priority = p.Priority,
                    IsRedLine = p.IsRedLine,
                    DueDay = p.DueDay,
                    Status = (int)p.Status
                }).ToArray(),
                RedLines = a.RedLines.ToArray(),
                FormedDay = a.FormedDay,
                LastReviewDay = a.LastReviewDay,
                Status = (int)a.Status,
                CollapseReason = a.CollapseReason
            })).ToArray(),
            Negotiations = _activeNegotiation.Values.Select(n => new NegotiationSessionData
            {
                Id = n.Id,
                CountryId = n.CountryId,
                LeadingPartyId = n.LeadingPartyId,
                InvitedPartyIds = n.InvitedPartyIds.ToArray(),
                Offers = n.Offers.Values.Select(o => new NegotiationOfferData
                {
                    PartyId = o.PartyId,
                    RequestedMinistries = o.RequestedMinistries.ToArray(),
                    DemandedPolicies = o.DemandedPolicies.Select(p => new PolicyPromiseData
                    {
                        Id = p.Id,
                        Description = p.Description,
                        Category = p.Category,
                        TargetIndicator = p.TargetIndicator,
                        TargetValue = p.TargetValue,
                        Direction = (int)p.Direction,
                        Priority = p.Priority,
                        IsRedLine = p.IsRedLine,
                        DueDay = p.DueDay,
                        Status = (int)p.Status
                    }).ToArray(),
                    RedLines = o.RedLines.ToArray(),
                    Accepted = o.Accepted,
                    Satisfaction = o.Satisfaction
                }).ToArray(),
                StartedDay = n.StartedDay,
                DeadlineDay = n.DeadlineDay,
                Status = (int)n.Status,
                ResultCoalitionId = n.ResultCoalitionId
            }).ToArray()
        };
    }

    public static void LoadSaveData(CoalitionSave data)
    {
        if (data == null) return;

        _activeCoalition.Clear();
        _coalitionHistory.Clear();
        _activeNegotiation.Clear();

        if (data.ActiveCoalitions != null)
        {
            foreach (var ad in data.ActiveCoalitions)
            {
                if (string.IsNullOrEmpty(ad.CountryId)) continue;
                _activeCoalition[ad.CountryId] = new CoalitionAgreement
                {
                    Id = ad.Id,
                    CountryId = ad.CountryId,
                    LeadingPartyId = ad.LeadingPartyId,
                    PartnerPartyIds = ad.PartnerPartyIds?.ToList() ?? new List<string>(),
                    MinistryAllocations = ad.MinistryAllocations?.ToDictionary(kv => kv.MinistryId, kv => kv.PartyId) ?? new Dictionary<string, string>(),
                    PolicyPromises = ad.PolicyPromises?.Select(p => new PolicyPromise
                    {
                        Id = p.Id,
                        Description = p.Description,
                        Category = p.Category,
                        TargetIndicator = p.TargetIndicator,
                        TargetValue = p.TargetValue,
                        Direction = (PromiseDirection)p.Direction,
                        Priority = p.Priority,
                        IsRedLine = p.IsRedLine,
                        DueDay = p.DueDay,
                        Status = (PromiseStatus)p.Status
                    }).ToList() ?? new List<PolicyPromise>(),
                    RedLines = ad.RedLines?.ToList() ?? new List<string>(),
                    FormedDay = ad.FormedDay,
                    LastReviewDay = ad.LastReviewDay,
                    Status = (CoalitionStatus)ad.Status,
                    CollapseReason = ad.CollapseReason
                };
            }
        }

        if (data.History != null)
        {
            foreach (var ad in data.History)
            {
                if (string.IsNullOrEmpty(ad.CountryId)) continue;
                if (!_coalitionHistory.ContainsKey(ad.CountryId))
                    _coalitionHistory[ad.CountryId] = new List<CoalitionAgreement>();
                _coalitionHistory[ad.CountryId].Add(new CoalitionAgreement
                {
                    Id = ad.Id,
                    CountryId = ad.CountryId,
                    LeadingPartyId = ad.LeadingPartyId,
                    PartnerPartyIds = ad.PartnerPartyIds?.ToList() ?? new List<string>(),
                    MinistryAllocations = ad.MinistryAllocations?.ToDictionary(kv => kv.MinistryId, kv => kv.PartyId) ?? new Dictionary<string, string>(),
                    PolicyPromises = ad.PolicyPromises?.Select(p => new PolicyPromise
                    {
                        Id = p.Id,
                        Description = p.Description,
                        Category = p.Category,
                        TargetIndicator = p.TargetIndicator,
                        TargetValue = p.TargetValue,
                        Direction = (PromiseDirection)p.Direction,
                        Priority = p.Priority,
                        IsRedLine = p.IsRedLine,
                        DueDay = p.DueDay,
                        Status = (PromiseStatus)p.Status
                    }).ToList() ?? new List<PolicyPromise>(),
                    RedLines = ad.RedLines?.ToList() ?? new List<string>(),
                    FormedDay = ad.FormedDay,
                    LastReviewDay = ad.LastReviewDay,
                    Status = (CoalitionStatus)ad.Status,
                    CollapseReason = ad.CollapseReason
                });
            }
            // Cap loaded history per country
            foreach (var kv in _coalitionHistory)
                if (kv.Value.Count > MaxHistoryPerCountry)
                    kv.Value.RemoveRange(0, kv.Value.Count - MaxHistoryPerCountry);
        }

        if (data.Negotiations != null)
        {
            foreach (var nd in data.Negotiations)
            {
                if (string.IsNullOrEmpty(nd.CountryId)) continue;
                _activeNegotiation[nd.CountryId] = new NegotiationSession
                {
                    Id = nd.Id,
                    CountryId = nd.CountryId,
                    LeadingPartyId = nd.LeadingPartyId,
                    InvitedPartyIds = nd.InvitedPartyIds?.ToList() ?? new List<string>(),
                    Offers = nd.Offers?.ToDictionary(o => o.PartyId, o => new NegotiationOffer
                    {
                        PartyId = o.PartyId,
                        RequestedMinistries = o.RequestedMinistries?.ToList() ?? new List<string>(),
                        DemandedPolicies = o.DemandedPolicies?.Select(p => new PolicyPromise
                        {
                            Id = p.Id,
                            Description = p.Description,
                            Category = p.Category,
                            TargetIndicator = p.TargetIndicator,
                            TargetValue = p.TargetValue,
                            Direction = (PromiseDirection)p.Direction,
                            Priority = p.Priority,
                            IsRedLine = p.IsRedLine,
                            DueDay = p.DueDay,
                            Status = (PromiseStatus)p.Status
                        }).ToList() ?? new List<PolicyPromise>(),
                        RedLines = o.RedLines?.ToList() ?? new List<string>(),
                        Accepted = o.Accepted,
                        Satisfaction = o.Satisfaction
                    }) ?? new Dictionary<string, NegotiationOffer>(),
                    StartedDay = nd.StartedDay,
                    DeadlineDay = nd.DeadlineDay,
                    Status = (NegotiationStatus)nd.Status,
                    ResultCoalitionId = nd.ResultCoalitionId
                };
            }
        }

        // Eksik ülkeler için boş geçmiş
        foreach (var c in CountryDatabase.All())
        {
            if (!_coalitionHistory.ContainsKey(c.Id))
                _coalitionHistory[c.Id] = new List<CoalitionAgreement>();
        }

        GD.Print($"[CoalitionSystem] LoadSaveData: aktif={_activeCoalition.Count}, geçmiş={_coalitionHistory.Values.Sum(l => l.Count)}, müzakere={_activeNegotiation.Count}");
    }
}