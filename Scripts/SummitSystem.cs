using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// Uluslararası Zirveler Sistemi (M62.3)
/// - Periyodik zirveler: G20, BM Genel Kurulu, NATO Zirvesi, AB Zirvesi, BRICS Zirvesi, ŞİÖ Zirvesi, Afrika Birliği, ASEAN, Arab Birliği, OPEC
/// - Koridor görüşmeleri (bilateral meetings on the sidelines)
/// - Ortak bildiri imzalama (Communiqué/Joint Statement)
/// - Masayı terk ederek milliyetçi tabandan oy kazanma (Walkout)
/// - Lider karizması, diplomasyet, ideoloji uyumu etkiler
/// - Deterministik RNG, A==B save/load koruması
/// </summary>
public static class SummitSystem
{
    // ===== Veri Modelleri =====

    /// <summary>
    /// Zirve türü.
    /// </summary>
    public enum SummitType
    {
        G20,                    // G20 liderler zirvesi (yıllık)
        UNGeneralAssembly,      // BM Genel Kurulu (yıllık, Eylül)
        NATOSummit,             // NATO zirvesi (yıllık)
        EUSummit,               // AB zirvesi (yıllık, Birleşik Başkanlık dönemi)
        BricsSummit,            // BRICS zirvesi (yıllık)
        SCOsummit,              // ŞİÖ zirvesi (yıllık)
        AUSummit,               // Afrika Birliği zirvesi (yıllık)
        ASEANSummit,            // ASEAN zirvesi (yıllık)
        ArabLeagueSummit,       // Arab Birliği zirvesi (yıllık)
        OPECSummit,             // OPEC zirvesi (çeyreklik)
        RegionalCustom          // Özel bölgesel zirve
    }

    /// <summary>
    /// Zirve katılımcısı.
    /// </summary>
    public class SummitParticipant
    {
        public string CountryId { get; set; }
        public bool IsHost { get; set; }
        public bool Attended { get; set; } = true;
        public bool WalkedOut { get; set; } = false;      // Masayı terk etti mi?
        public string WalkoutReason { get; set; }         // Terk sebebi
        public int BilateralMeetingsCount { get; set; }   // Yan görüşme sayısı
        public List<string> BilateralPartners { get; set; } = new(); // Yan görüşme partnerleri
    }

    /// <summary>
    /// Zirve sonucu imzalanan ortak bildiri.
    /// </summary>
    public class Communique
    {
        public string Id { get; set; }
        public SummitType SummitType { get; set; }
        public int Day { get; set; }
        public string Title { get; set; }
        public string Text { get; set; }
        public List<string> Signatories { get; set; } = new(); // İmzalayan ülkeler
        public List<string> NonSignatories { get; set; } = new(); // İmzalamayanlar (terk edenler hariç)
        public CommuniqueTone Tone { get; set; }
        public int SupportCount => Signatories.Count;
        public int OppositionCount => NonSignatories.Count;
    }

    public enum CommuniqueTone
    {
        Consensus,      // Uzlaşı metni (herkes memnun)
        Compromise,     // Taviz metni (bazı maddeler zayıf)
        Divisive,       // Bölücü metin (derin uyuşmazlıklar)
        Walkout         // Terk edilerek imzalanamadı
    }

    /// <summary>
    /// Zirve oturumu.
    /// </summary>
    public class SummitSession
    {
        public string Id { get; set; }
        public SummitType Type { get; set; }
        public string HostCountryId { get; set; }
        public int StartDay { get; set; }
        public int DurationDays { get; set; } = 2; // Genelde 2 gün
        public SummitState State { get; set; } = SummitState.Scheduled;
        public List<SummitParticipant> Participants { get; set; } = new();
        public Communique Communique { get; set; }
        public List<string> Outcomes { get; set; } = new(); // Sonuç özetleri
        public string FailureReason { get; set; }
    }

    public enum SummitState
    {
        Scheduled,    // Planlandı, henüz başlamadı
        InProgress,   // Devam ediyor
        Concluded,    // Tamamlandı (bildiri imzalandı/terk edildi)
        Cancelled     // İptal edildi
    }

    /// <summary>
    /// Yan görüşme (bilateral meeting on the sidelines).
    /// </summary>
    public class SidelinesMeeting
    {
        public string Id { get; set; }
        public string SummitId { get; set; }
        public string CountryA { get; set; }
        public string CountryB { get; set; }
        public int Day { get; set; }
        public SidelinesOutcome Outcome { get; set; }
        public List<NegotiationSystem.NegotiationItem> AgreedItems { get; set; } = new();
        public double SuccessScore { get; set; } // 0-100
    }

    public enum SidelinesOutcome
    {
        Success,          // Uzlaşıldı, madde imzalandı
        Partial,          // Kısmi uzlaşı
        Failed,           // Uzlaşılamadı
        Walkout           // Bir taraf terk etti
    }

    // ===== Konfigürasyon =====

    private class SummitConfig
    {
        public int G20FrequencyDays { get; set; } = 365;
        public int UNFrequencyDays { get; set; } = 365;
        public int NATOFrequencyDays { get; set; } = 365;
        public int EUFrequencyDays { get; set; } = 180; // Her 6 ay
        public int BRICSFrequencyDays { get; set; } = 365;
        public int SCOFrequencyDays { get; set; } = 365;
        public int AUFrequencyDays { get; set; } = 365;
        public int ASEAANFrequencyDays { get; set; } = 365;
        public int ArabLeagueFrequencyDays { get; set; } = 365;
        public int OPECFrequencyDays { get; set; } = 90;
        public double BaseAttendanceThreshold { get; set; } = 0.6; // %60 katılım şansı
        public double HostBonus { get; set; } = 0.15;
        public double IdeologyAlignmentBonus { get; set; } = 0.10;
        public double RelationBonus { get; set; } = 0.15;
        public double CharismaWeight { get; set; } = 0.30;
        public double DiplomacyWeight { get; set; } = 0.35;
        public double WalkoutThreshold { get; set; } = 0.3; // Düşük skorlarda terk
        public int MaxBilateralPerLeader { get; set; } = 3;
        public int SidelinesSuccessBase { get; set; } = 50;
    }

    private static SummitConfig _config;
    private static readonly Dictionary<string, SummitSession> _scheduledSummits = new();
    private static readonly List<SummitSession> _summitHistory = new();
    private static readonly List<SidelinesMeeting> _sidelinesMeetings = new();
    private static bool _initialized;
    private static bool _configLoaded;
    private static GameManager GM => GameManager.Instance;

    // ===== Public API =====

    public static IReadOnlyDictionary<string, SummitSession> ScheduledSummits => _scheduledSummits;
    public static IReadOnlyList<SummitSession> SummitHistory => _summitHistory;
    public static IReadOnlyList<SidelinesMeeting> SidelinesMeetings => _sidelinesMeetings;
    public static bool IsInitialized => _initialized;

    /// <summary>
    /// Sistemi başlatır (config yükler, ilk zirveleri planlar).
    /// </summary>
    public static void Initialize()
    {
        if (_initialized) return;
        LoadConfig();
        ScheduleInitialSummits();
        _initialized = true;
        GD.Print($"SummitSystem: başlatıldı — Planlı zirve={_scheduledSummits.Count}");
    }

    /// <summary>
    /// Yeni oyun için tam sıfırlama.
    /// </summary>
    public static void ResetForNewGame()
    {
        _scheduledSummits.Clear();
        _summitHistory.Clear();
        _sidelinesMeetings.Clear();
        _initialized = false;
        _configLoaded = false;
        GD.Print("SummitSystem: yeni oyun için sıfırlandı.");
    }

    /// <summary>
    /// Günlük tick: planlı zirveleri başlat, devam edenleri bitir.
    /// </summary>
    public static void DailyTick()
    {
        if (!_initialized) return;

        int today = GM?.TotalDays ?? 0;

        // Planlanmış zirveleri kontrol et
        var toStart = _scheduledSummits.Values.Where(s => s.StartDay == today && s.State == SummitState.Scheduled).ToList();
        foreach (var summit in toStart)
        {
            StartSummit(summit);
        }

        // Devam eden zirveleri kontrol et
        var inProgress = _summitHistory.Where(s => s.State == SummitState.InProgress).ToList();
        foreach (var summit in inProgress)
        {
            if (today >= summit.StartDay + summit.DurationDays)
            {
                ConcludeSummit(summit);
            }
            else
            {
                // Zirve sırasında yan görüşmeler
                ProcessSidelinesMeetings(summit, today);
            }
        }
    }

    // ===== Zirve Planlama =====

    static void LoadConfig()
    {
        if (_configLoaded) return;
        string path = "Data/summit.json";
        if (FileAccess.FileExists(path))
        {
            try
            {
                var json = FileAccess.GetFileAsString(path);
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                _config = JsonSerializer.Deserialize<SummitConfig>(json, options) ?? new SummitConfig();
                GD.Print($"SummitSystem: config yüklendi — {path}");
            }
            catch (Exception e)
            {
                GD.PrintErr($"SummitSystem: config okunamadı: {e.Message}");
                _config = new SummitConfig();
            }
        }
        else
        {
            _config = new SummitConfig();
            SaveConfig();
        }
        _configLoaded = true;
    }

    static void SaveConfig()
    {
        string path = "Data/summit.json";
        try
        {
            var options = new JsonSerializerOptions { WriteIndented = true };
            var json = JsonSerializer.Serialize(_config, options);
            using var file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
            file.StoreString(json);
        }
        catch (Exception e)
        {
            GD.PrintErr($"SummitSystem: config yazılamadı: {e.Message}");
        }
    }

    static void ScheduleInitialSummits()
    {
        int startDay = GM?.TotalDays ?? 0;

        // Her zirve türü için ilk tarih
        ScheduleRecurringSummit(SummitType.G20, startDay + 30, _config.G20FrequencyDays);
        ScheduleRecurringSummit(SummitType.UNGeneralAssembly, startDay + 60, _config.UNFrequencyDays);
        ScheduleRecurringSummit(SummitType.NATOSummit, startDay + 90, _config.NATOFrequencyDays);
        ScheduleRecurringSummit(SummitType.EUSummit, startDay + 45, _config.EUFrequencyDays);
        ScheduleRecurringSummit(SummitType.BricsSummit, startDay + 120, _config.BRICSFrequencyDays);
        ScheduleRecurringSummit(SummitType.SCOsummit, startDay + 150, _config.SCOFrequencyDays);
        ScheduleRecurringSummit(SummitType.AUSummit, startDay + 180, _config.AUFrequencyDays);
        ScheduleRecurringSummit(SummitType.ASEANSummit, startDay + 210, _config.ASEAANFrequencyDays);
        ScheduleRecurringSummit(SummitType.ArabLeagueSummit, startDay + 240, _config.ArabLeagueFrequencyDays);
        ScheduleRecurringSummit(SummitType.OPECSummit, startDay + 10, _config.OPECFrequencyDays);
    }

    static void ScheduleRecurringSummit(SummitType type, int firstDay, int frequencyDays)
    {
        // Sadece ilk 3 tekrarı planla (performans için)
        for (int i = 0; i < 3; i++)
        {
            int day = firstDay + i * frequencyDays;
            string id = $"{type}-Day{day}";
            if (!_scheduledSummits.ContainsKey(id))
            {
                _scheduledSummits[id] = new SummitSession
                {
                    Id = id,
                    Type = type,
                    StartDay = day,
                    State = SummitState.Scheduled
                };
            }
        }
    }

    // ===== Zirve Başlatma =====

    static void StartSummit(SummitSession summit)
    {
        summit.State = SummitState.InProgress;

        // Ev sahibini belirle (zorunlu: NATO=USA, EU=dönem başkanlığı, G20=dönem başkanlığı, BM=YK Genel Sekreteri proxy)
        summit.HostCountryId = DetermineHost(summit.Type);

        // Katılımcıları belirle
        summit.Participants = DetermineParticipants(summit.Type, summit.HostCountryId);

        GD.Print($"[Summit] Zirve BAŞLADI: {summit.Type} (Gün {summit.StartDay}) — Ev sahibi: {summit.HostCountryId}, Katılımcı: {summit.Participants.Count(p => p.Attended)}");
    }

    static string DetermineHost(SummitType type)
    {
        // Basit ev sahibi mantığı
        return type switch
        {
            SummitType.NATOSummit => "USA",
            SummitType.G20 => GetG20President(),
            SummitType.EUSummit => GetEUPresident(),
            SummitType.UNGeneralAssembly => "USA", // BM HQ
            SummitType.BricsSummit => "CHN",
            SummitType.SCOsummit => "CHN",
            SummitType.AUSummit => "ZAF",
            SummitType.ASEANSummit => "IDN",
            SummitType.ArabLeagueSummit => "SAU",
            SummitType.OPECSummit => "SAU",
            _ => "USA"
        };
    }

    static string GetG20President()
    {
        // Dönem başkanlığı ülkeleri (basit rotasyon)
        var presidents = new[] { "USA", "CHN", "IND", "BRA", "ZAF", "TUR", "IDN", "ARG", "MEX", "SAU", "FRA", "DEU", "GBR", "ITA", "JPN", "KOR", "AUS", "CAN", "RUS" };
        int cycle = (GM?.TotalDays ?? 0) / 365;
        return presidents[cycle % presidents.Length];
    }

    static string GetEUPresident()
    {
        var presidents = new[] { "FRA", "DEU", "ESP", "ITA", "POL", "NLD", "BEL", "AUT", "SWE", "CZE" };
        int cycle = ((GM?.TotalDays ?? 0) / 180) % presidents.Length;
        return presidents[cycle];
    }

    static List<SummitParticipant> DetermineParticipants(SummitType type, string hostId)
    {
        var participants = new List<SummitParticipant>();

        // Zirve türüne göre katılımcı listesi
        List<string> eligibleCountries = type switch
        {
            SummitType.G20 => GetG20Members(),
            SummitType.UNGeneralAssembly => CountryDatabase.All().Select(c => c.Id).ToList(),
            SummitType.NATOSummit => GetNATOMembers(),
            SummitType.EUSummit => GetEUMembers(),
            SummitType.BricsSummit => GetBRICSMembers(),
            SummitType.SCOsummit => GetSCOMembers(),
            SummitType.AUSummit => GetAUMembers(),
            SummitType.ASEANSummit => GetASEANMembers(),
            SummitType.ArabLeagueSummit => GetArabLeagueMembers(),
            SummitType.OPECSummit => GetOPECMembers(),
            _ => new List<string>()
        };

        foreach (var countryId in eligibleCountries)
        {
            var country = CountryDatabase.Get(countryId);
            if (country == null || country.IsAnnexed) continue;

            // Katılım kararı (deterministik)
            double attendChance = CalculateAttendanceChance(countryId, hostId, type);
            ulong seed = DeterministicRNG.HashString($"summit_attend:{type}:{countryId}:{GM?.TotalDays ?? 0}");
            double rng = (seed % 10000) / 10000.0;

            bool attends = rng < attendChance;

            participants.Add(new SummitParticipant
            {
                CountryId = countryId,
                IsHost = countryId == hostId,
                Attended = attends
            });
        }

        return participants;
    }

    static double CalculateAttendanceChance(string countryId, string hostId, SummitType type)
    {
        double chance = _config.BaseAttendanceThreshold;

        var country = CountryDatabase.Get(countryId);
        var host = CountryDatabase.Get(hostId);
        if (country == null || host == null) return chance;

        // Ev sahibi bonusu
        if (countryId == hostId) chance += _config.HostBonus;

        // İlişki etkisi
        int relation = DiplomacySystem.GetRelation(countryId, hostId);
        chance += Math.Clamp(relation / 100.0 * _config.RelationBonus, -0.15, 0.15);

        // İdeoloji uyumu
        if (string.Equals(country.Ideology, host.Ideology, StringComparison.OrdinalIgnoreCase))
            chance += _config.IdeologyAlignmentBonus;

        // Lider diplomasyet/karizma
        var leader = LeaderSystem.GetLeader(countryId);
        if (leader != null)
        {
            chance += (leader.Diplomacy - 50) / 100.0 * _config.DiplomacyWeight;
            chance += (leader.Charisma - 50) / 100.0 * _config.CharismaWeight;
        }

        // Dünya gerilimi cezası
        chance -= DiplomacySystem.WorldTension / 100.0 * 0.1;

        // Zirve türü özel: OPEC için petrol üreticisi bonusu
        if (type == SummitType.OPECSummit && IsOilProducer(countryId))
            chance += 0.2;

        return Math.Clamp(chance, 0.1, 0.95);
    }

    static List<string> GetG20Members() => new() { "USA", "CHN", "JPN", "DEU", "GBR", "IND", "FRA", "BRA", "ITA", "CAN", "RUS", "KOR", "AUS", "MEX", "IDN", "TUR", "SAU", "ZAF", "ARG", "EU" };
    static List<string> GetNATOMembers() => OrganizationSystem.Members("NATO").ToList() ?? new() { "USA", "GBR", "FRA", "DEU", "ITA", "CAN", "TUR", "POL", "ROU", "NLD", "BEL", "GRC", "PRT", "NOR", "DNK", "ISL", "LUX", "HUN", "CZE", "SVK", "SVN", "EST", "LVA", "LTU", "BGR", "HRV", "ALB", "MNE", "MKD" };
    static List<string> GetEUMembers() => OrganizationSystem.Members("EU").ToList() ?? new() { "FRA", "DEU", "ITA", "ESP", "POL", "ROU", "NLD", "BEL", "GRC", "CZE", "PRT", "SWE", "HUN", "AUT", "BGR", "DNK", "FIN", "SVK", "IRL", "HRV", "LTU", "SVN", "LVA", "EST", "CYP", "MLT" };
    static List<string> GetBRICSMembers() => OrganizationSystem.Members("BRICS").ToList() ?? new() { "BRA", "RUS", "IND", "CHN", "ZAF" };
    static List<string> GetSCOMembers() => OrganizationSystem.Members("SCO").ToList() ?? new() { "CHN", "RUS", "KAZ", "KGZ", "TJK", "UZB", "IND", "PAK", "IRN" };
    static List<string> GetAUMembers() => OrganizationSystem.Members("AU").ToList() ?? new() { "ZAF", "NGA", "EGY", "ETH", "KEN", "DZA", "MAR", "AGO", "GHA", "TZA", "SDN", "UGA", "CMR", "CIV", "TUN", "LBY", "SEN", "MLI", "BFA", "MWI", "ZMB", "SEN", "BEN", "RWA", "BDI", "TGO", "SLE", "LBR", "MRT", "NER", "GMB", "GNQ", "COG", "GAB", "CAF", "TCD", "COM", "STP", "SYC", "MUS", "MDG", "MUS", "CPV", "SWZ", "LSO", "BWA", "NAM", "SWZ" };
    static List<string> GetASEANMembers() => OrganizationSystem.Members("ASEAN").ToList() ?? new() { "IDN", "MYS", "THA", "VNM", "PHL", "SGP", "MMR", "KHM", "LAO", "BRN" };
    static List<string> GetArabLeagueMembers() => OrganizationSystem.Members("ARAB_LEAGUE").ToList() ?? new() { "SAU", "EGY", "IRQ", "JOR", "LBN", "SYR", "YEM", "OMN", "KWT", "QAT", "BHR", "ARE", "DZA", "MAR", "TUN", "LBY", "SDN", "SOM", "DJI", "COM", "MRT", "PSE" };
    static List<string> GetOPECMembers() => OrganizationSystem.Members("OPEC").ToList() ?? new() { "SAU", "IRN", "IRQ", "KWT", "ARE", "VEN", "LBY", "DZA", "NGA", "GAB", "GNQ", "COG" };

    static bool IsOilProducer(string countryId)
    {
        var oilProducers = new HashSet<string> { "USA", "SAU", "RUS", "IRN", "IRQ", "KWT", "ARE", "VEN", "NOR", "CAN", "CHN", "BRA", "MEX", "KAZ", "NGA", "LBY", "DZA", "QAT" };
        return oilProducers.Contains(countryId);
    }

    // ===== Zirve Sonlandırma =====

    static void ConcludeSummit(SummitSession summit)
    {
        // Ortak bildiri (Communique) oluştur
        summit.Communique = GenerateCommunique(summit);
        summit.State = SummitState.Concluded;

        // Geçmişe taşı
        _summitHistory.Insert(0, summit);
        if (_summitHistory.Count > 100) _summitHistory.RemoveAt(_summitHistory.Count - 1);

        GD.Print($"[Summit] Zirve TAMAMLANDI: {summit.Type} — Bildiri: {summit.Communique?.Tone}, İmza: {summit.Communique?.SupportCount}/{summit.Participants.Count}, Terk: {summit.Participants.Count(p => p.WalkedOut)}");
    }

    static Communique GenerateCommunique(SummitSession summit)
    {
        var communique = new Communique
        {
            Id = $"COMM-{summit.Type}-Day{summit.StartDay}",
            SummitType = summit.Type,
            Day = summit.StartDay + summit.DurationDays,
            Title = GetCommuniqueTitle(summit.Type),
            Tone = CommuniqueTone.Consensus
        };

        // Her katılımcı için imzalama kararı
        foreach (var p in summit.Participants.Where(p => p.Attended && !p.WalkedOut))
        {
            double signChance = CalculateSignChance(p.CountryId, summit);

            ulong seed = DeterministicRNG.HashString($"communique_sign:{summit.Id}:{p.CountryId}:{GM?.TotalDays ?? 0}");
            double rng = (seed % 10000) / 10000.0;

            if (rng < signChance)
            {
                communique.Signatories.Add(p.CountryId);
            }
            else
            {
                communique.NonSignatories.Add(p.CountryId);

                // Düşük şanslarda terk etme (walkout)
                if (rng < _config.WalkoutThreshold * 0.3)
                {
                    p.WalkedOut = true;
                    p.WalkoutReason = "Uyuşmazlık: bildiri ulusal çıkarlarımıza aykırı";
                    communique.Tone = CommuniqueTone.Walkout;
                    GD.Print($"[Summit] TERK: {p.CountryId} zirveyi terk etti — {summit.Type}");
                }
            }
        }

        // Ton belirleme
        if (communique.SupportCount == summit.Participants.Count(p => p.Attended))
            communique.Tone = CommuniqueTone.Consensus;
        else if (communique.NonSignatories.Count > communique.Signatories.Count)
            communique.Tone = CommuniqueTone.Divisive;
        else if (communique.NonSignatories.Count > 0)
            communique.Tone = CommuniqueTone.Compromise;

        communique.Text = GenerateCommuniqueText(summit.Type, communique.Tone, communique.Signatories.Count);

        return communique;
    }

    static double CalculateSignChance(string countryId, SummitSession summit)
    {
        double chance = 0.7; // Baz imzalama şansı

        var country = CountryDatabase.Get(countryId);
        var host = CountryDatabase.Get(summit.HostCountryId);
        if (country == null || host == null) return chance;

        // İlişki
        int relation = DiplomacySystem.GetRelation(countryId, summit.HostCountryId);
        chance += Math.Clamp(relation / 100.0 * 0.2, -0.2, 0.2);

        // İdeoloji
        if (string.Equals(country.Ideology, host.Ideology, StringComparison.OrdinalIgnoreCase))
            chance += 0.1;

        // Lider diplomasyet
        var leader = LeaderSystem.GetLeader(countryId);
        if (leader != null)
            chance += (leader.Diplomacy - 50) / 100.0 * 0.15;

        // Dünya gerilimi
        chance -= DiplomacySystem.WorldTension / 100.0 * 0.15;

        return Math.Clamp(chance, 0.2, 0.95);
    }

    static string GetCommuniqueTitle(SummitType type)
    {
        return type switch
        {
            SummitType.G20 => "G20 Liderler Bildirisi: Küresel Ekonomik İşbirliği",
            SummitType.UNGeneralAssembly => "BM Genel Kurulu Kararı: Uluslararası Barış ve Güvenlik",
            SummitType.NATOSummit => "NATO Zirvesi Ortak Bildirisi: Toplu Savunma ve Güvenlik",
            SummitType.EUSummit => "AB Zirvesi Sonuç Metni: Birlik Politikaları",
            SummitType.BricsSummit => "BRICS Liderler Bildirisi: Çok Kutbu Dünya",
            SummitType.SCOsummit => "ŞİÖ Zirvesi Bildirisi: Bölgesel Güvenlik",
            SummitType.AUSummit => "Afrika Birliği Zirvesi: Kıta Birlikleri",
            SummitType.ASEANSummit => "ASEAN Zirvesi Ortak Bildirisi: Güneydoğu Asya İşbirliği",
            SummitType.ArabLeagueSummit => "Arab Birliği Zirvesi: Arap Birlik ve Dayanışma",
            SummitType.OPECSummit => "OPEC Kararı: Petrol Piyasası Stabilizasyonu",
            _ => "Zirve Ortak Bildirisi"
        };
    }

    static string GenerateCommuniqueText(SummitType type, CommuniqueTone tone, int signatories)
    {
        string baseText = type switch
        {
            SummitType.G20 => "Küresel ekonomik büyüme, ticaret serbestleşmesi ve iklim finansmanı üzerinde uzlaşıldı.",
            SummitType.UNGeneralAssembly => "Uluslararası barış, güvenlik konseyi reformu ve sürdürülebilir kalkınma hedefleri.",
            SummitType.NATOSummit => "Toplu savunma taahhüdü, savunma harcamaları %2 GSYİH hedefi ve siber güvenlik.",
            SummitType.EUSummit => "Tek pazar derinleştirme, yeşil mutabakat ve göç yönetimi.",
            SummitType.BricsSummit => "Yerel para birimlerinde ticaret, yeni gelişim bankası fonları ve çok kutbu dünya.",
            SummitType.SCOsummit => "Bölgesel güvenlik, terörizmle mücadele ve enerji işbirliği.",
            SummitType.AUSummit => "Afrika Kıtası Serbest Ticaret Alanı, altyapı yatırımları ve gençlik istihdamı.",
            SummitType.ASEANSummit => "Güney Doğu Asya ekonomik bütünleşmesi, deniz güvenliği ve hava kalitesi.",
            SummitType.ArabLeagueSummit => "Filistin sorunu, Lübnan yardımı ve bölge ekonomik işbirliği.",
            SummitType.OPECSummit => "Petrol üretim kotaları, fiyat istikrarı ve yatırım güvenliği.",
            _ => "İşbirliği ve diyalog taahhüdü."
        };

        string toneText = tone switch
        {
            CommuniqueTone.Consensus => " Tüm taraflar tam uzlaşı sağladı.",
            CommuniqueTone.Compromise => " Bazı konularda tavizlerle uzlaşıldı.",
            CommuniqueTone.Divisive => " Derin uyuşmazlıklar devam ediyor.",
            CommuniqueTone.Walkout => " Birden fazla ülke terk etti, bildiri imzalanamadı.",
            _ => ""
        };

        return $"{baseText}{toneText} İmza: {signatories} ülke.";
    }

    // ===== Yan Görüşmeler (Sidelines Meetings) =====

    static void ProcessSidelinesMeetings(SummitSession summit, int currentDay)
    {
        if (summit.Participants.Count < 2) return;

        // Her lider için max yan görüşme
        var attendees = summit.Participants.Where(p => p.Attended && !p.WalkedOut).ToList();
        if (attendees.Count < 2) return;

        // Rastgele çiftler oluştur (deterministik)
        ulong seed = DeterministicRNG.HashString($"sidelines:{summit.Id}:{currentDay}");
        var rng = new LocalRng(seed);

        var shuffled = attendees.OrderBy(x => rng.NextUlong()).ToList();

        for (int i = 0; i < shuffled.Count - 1; i += 2)
        {
            if (i + 1 >= shuffled.Count) break;

            var a = shuffled[i];
            var b = shuffled[i + 1];

            // Her lider max yan görüşme sayısını kontrol et
            if (a.BilateralMeetingsCount >= _config.MaxBilateralPerLeader ||
                b.BilateralMeetingsCount >= _config.MaxBilateralPerLeader)
                continue;

            // Yan görüşme başlat
            var meeting = new SidelinesMeeting
            {
                Id = $"SIDELINE-{summit.Id}-{a.CountryId}-{b.CountryId}",
                SummitId = summit.Id,
                CountryA = a.CountryId,
                CountryB = b.CountryId,
                Day = currentDay
            };

            // Yan görüşme sonucunu belirle
            meeting.Outcome = ResolveSidelinesMeeting(meeting, summit.Type);
            meeting.SuccessScore = CalculateSidelinesScore(a.CountryId, b.CountryId, summit.Type);

            if (meeting.Outcome == SidelinesOutcome.Success || meeting.Outcome == SidelinesOutcome.Partial)
            {
                // Madde üret (basit: 1-2 madde)
                int itemCount = rng.NextInt(1, 3);
                for (int j = 0; j < itemCount; j++)
                {
                    meeting.AgreedItems.Add(GenerateRandomSidelinesItem(a.CountryId, b.CountryId, summit.Type));
                }
            }

            // İstatistik güncelle
            a.BilateralMeetingsCount++;
            b.BilateralMeetingsCount++;
            a.BilateralPartners.Add(b.CountryId);
            b.BilateralPartners.Add(a.CountryId);

            _sidelinesMeetings.Add(meeting);

            GD.Print($"[Summit] Yan görüşme: {summit.Type} — {a.CountryId} ↔ {b.CountryId} — {meeting.Outcome} (Skor: {meeting.SuccessScore:F1})");
        }
    }

    static SidelinesOutcome ResolveSidelinesMeeting(SidelinesMeeting meeting, SummitType summitType)
    {
        double score = meeting.SuccessScore;

        ulong seed = DeterministicRNG.HashString($"sidelines_resolve:{meeting.Id}:{GM?.TotalDays ?? 0}");
        double rng = (seed % 10000) / 10000.0;

        if (score >= 70 && rng < 0.8) return SidelinesOutcome.Success;
        if (score >= 50 && rng < 0.6) return SidelinesOutcome.Partial;
        if (score < 30 && rng < 0.3) return SidelinesOutcome.Walkout;
        return SidelinesOutcome.Failed;
    }

    static double CalculateSidelinesScore(string a, string b, SummitType summitType)
    {
        double score = _config.SidelinesSuccessBase;

        var ca = CountryDatabase.Get(a);
        var cb = CountryDatabase.Get(b);
        if (ca == null || cb == null) return score;

        // İlişki
        int relation = DiplomacySystem.GetRelation(a, b);
        score += relation / 100.0 * 20;

        // İdeoloji
        if (string.Equals(ca.Ideology, cb.Ideology, StringComparison.OrdinalIgnoreCase))
            score += 10;

        // Komşuluk
        if (NeighborSystem.IsReady && NeighborSystem.AreNeighbors(a, b))
            score += 5;

        // Lider diplomasyet
        var la = LeaderSystem.GetLeader(a);
        var lb = LeaderSystem.GetLeader(b);
        if (la != null) score += (la.Diplomacy - 50) / 100.0 * 10;
        if (lb != null) score += (lb.Diplomacy - 50) / 100.0 * 10;

        // Zirve türü bonusu
        if (summitType == SummitType.G20 || summitType == SummitType.UNGeneralAssembly)
            score += 5;

        // Dünya gerilimi cezası
        score -= DiplomacySystem.WorldTension / 100.0 * 10;

        return Math.Clamp(score, 0, 100);
    }

    static NegotiationSystem.NegotiationItem GenerateRandomSidelinesItem(string a, string b, SummitType summitType)
    {
        var items = new List<NegotiationSystem.NegotiationItem>
        {
            NegotiationSystem.CreateTradeAgreement(-10),
            NegotiationSystem.CreateEnergyDiscount(10, -10),
            NegotiationSystem.CreateMilitaryCooperation(15),
            NegotiationSystem.CreateDiplomaticSupport(10),
            NegotiationSystem.CreateIntelligenceSharing(10),
            NegotiationSystem.CreateNonAggression(15),
            NegotiationSystem.CreateCulturalExchange(8)
        };

        ulong seed = DeterministicRNG.HashString($"sidelines_item:{a}:{b}:{summitType}:{GM?.TotalDays ?? 0}");
        int idx = (int)(seed % (ulong)items.Count);
        return items[idx];
    }

    // ===== Save/Load =====

    public static SummitSave GetSaveData()
    {
        return new SummitSave
        {
            ScheduledSummits = _scheduledSummits.Values.ToArray(),
            SummitHistory = _summitHistory.ToArray(),
            SidelinesMeetings = _sidelinesMeetings.ToArray()
        };
    }

    public static void LoadSaveData(SummitSave data)
    {
        _scheduledSummits.Clear();
        _summitHistory.Clear();
        _sidelinesMeetings.Clear();

        if (data?.ScheduledSummits != null)
        {
            foreach (var s in data.ScheduledSummits)
                if (!string.IsNullOrEmpty(s.Id))
                    _scheduledSummits[s.Id] = s;
        }

        if (data?.SummitHistory != null)
            _summitHistory.AddRange(data.SummitHistory);

        if (data?.SidelinesMeetings != null)
            _sidelinesMeetings.AddRange(data.SidelinesMeetings);

        _initialized = true;
        GD.Print($"SummitSystem: state yüklendi — Planlı={_scheduledSummits.Count}, Geçmiş={_summitHistory.Count}, YanGörüşme={_sidelinesMeetings.Count}");
    }
}

// LocalRng for deterministic random in SummitSystem
struct LocalRng
{
    private ulong _state;
    public LocalRng(ulong seed) { _state = seed == 0 ? 0x9E3779B97F4A7C15UL : seed; }
    public ulong NextUlong()
    {
        ulong x = _state;
        x ^= x >> 12;
        x ^= x << 25;
        x ^= x >> 27;
        _state = x;
        return x * 0x2545F4914F6CDD1DUL;
    }
    public int NextInt(int min, int max)
    {
        if (min >= max) return min;
        return min + (int)((NextUlong() >> 33) % (ulong)(max - min));
    }
}

/// <summary>Save/Load DTO</summary>
public class SummitSave
{
    public SummitSystem.SummitSession[] ScheduledSummits { get; set; }
    public SummitSystem.SummitSession[] SummitHistory { get; set; }
    public SummitSystem.SidelinesMeeting[] SidelinesMeetings { get; set; }
}