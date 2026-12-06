using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

/// <summary>
/// M60.4: Muhalefet Modu & Geri Dönüş Sistemi.
/// - Seçim kaybedildiğinde oyuncu "muhalefet lideri" olur, oyun devam eder.
/// - Meclis aksiyonları (soruşturma, teklif, güven oylaması), medya kampanyaları, protesto organizasyonu.
/// - Muhalefet desteği (OppositionSupport) birikir, sonraki seçimde iktidara dönme şansı artar.
/// - Otoriter rejimlerde: seçim iptali riski, darbe/ic savaş ihtimali.
/// - Deterministik (new Random() yok). Save/Load entegrasyonu.
/// </summary>
public static class OppositionSystem
{
    // ===== Muhalefet Desteği Verisi =====
    public class OppositionData
    {
        public string CountryId = "";
        public string PartyId = "";                 // muhalefet partisi ID'si
        public bool IsInOpposition = false;         // şu an muhalefette mi
        public long EnteredOppositionDay = 0;       // muhalefete girdiği gün
        public double Support = 25.0;               // muhalefet desteği % (0-100)
        public int ParliamentActionsCount = 0;      // meclis aksiyonu sayısı
        public int MediaActionsCount = 0;           // medya kampanyası sayısı
        public int ProtestActionsCount = 0;         // protesto sayısı
        public long LastParliamentActionDay = 0;    // son meclis aksiyonu günü
        public long LastMediaActionDay = 0;         // son medya aksiyonu günü
        public long LastProtestActionDay = 0;       // son protesto günü
        public int ScandalsExposed = 0;             // açığa çıkarılan skandal sayısı
        public bool ElectionCancelled = false;      // seçim iptal edildi mi (otoriter)
        public long ElectionCancelledDay = 0;       // seçim iptal günü
        public double CoupRisk = 0.0;               // darbe riski % (otoriter)
        public double CivilWarRisk = 0.0;           // iç savaş riski % (otoriter)
    }

    // ===== Aksiyon Türleri =====
    public enum OppositionActionType
    {
        ParliamentQuestion,   // Meclis soruşturması / sorgulama
        ParliamentProposal,   // Meclis teklifi / yasa tasarısı
        VoteOfConfidence,     // Güven oylaması talebi
        MediaCampaign,        // Medya kampanyası / basın açıklaması
        ProtestOrganization,  // Protesto / miting organizasyonu
        CoalitionBuilding,    // Diğer muhalefet partileriyle ittifak
        Whistleblowing        // İhbarda bulunma / belge sızırtma
    }

    // ===== Aksiyon Sonucu =====
    public class OppositionActionResult
    {
        public OppositionActionType Type;
        public bool Success;
        public double SupportChange;
        public string Description;
        public string[] Effects; // yan etkiler (ilişki, gerilim, vb.)
    }

    // ===== Konfigürasyon =====
    private class OppositionConfig
    {
        public double DefaultOppositionSupport = 25.0;
        public double SupportGainPerParliamentAction = 2.0;
        public double SupportGainPerMediaAction = 1.5;
        public double SupportGainPerProtestAction = 3.0;
        public double SupportLossPerScandal = -5.0;
        public double SupportLossPerMonthInOpposition = -0.5;
        public double MinOppositionSupport = 0.0;
        public double MaxOppositionSupport = 100.0;
        public int ParliamentActionCooldownDays = 7;
        public int MediaActionCooldownDays = 14;
        public int ProtestActionCooldownDays = 30;
        public double ReturnToPowerThreshold = 40.0;
        public double AuthoritarianCoupRiskBase = 10.0;
        public double AuthoritarianCoupRiskPerMonth = 2.0;
        public double AuthoritarianCivilWarRiskBase = 5.0;
        public double AuthoritarianCivilWarRiskPerMonth = 1.5;
        public double AuthoritarianElectionCancellationRisk = 15.0;
    }

    private const string ConfigPath = "res://Data/opposition.json";
    private static readonly JsonSerializerOptions _jsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        IncludeFields = true,
        WriteIndented = true
    };

    private static OppositionConfig _config = new();
    private static readonly Dictionary<string, OppositionData> _oppositionData = new();
    private static bool _initialized = false;

    // ===== Public API =====
    public static IReadOnlyDictionary<string, OppositionData> AllOppositionData => _oppositionData;

    /// <summary>Sistemi başlatır (GameManager._Ready'de çağrılır).</summary>
    public static void Initialize()
    {
        LoadConfig();
        _oppositionData.Clear();
        foreach (var c in CountryDatabase.All())
        {
            _oppositionData[c.Id] = new OppositionData
            {
                CountryId = c.Id,
                Support = _config.DefaultOppositionSupport
            };
        }
        _initialized = true;
        GD.Print($"[OppositionSystem] {_oppositionData.Count} ülke muhalefet sistemi başlatıldı.");
    }

    /// <summary>Yeni eklenen ülkeleri muhalefet sistemine ekler (lazy init).</summary>
    private static void EnsureInitialized()
    {
        if (!_initialized) return;
        foreach (var c in CountryDatabase.All())
        {
            if (!_oppositionData.ContainsKey(c.Id))
            {
                _oppositionData[c.Id] = new OppositionData
                {
                    CountryId = c.Id,
                    Support = _config.DefaultOppositionSupport
                };
            }
        }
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
                GD.PrintErr($"[OppositionSystem] Config dosyası yok: {ConfigPath} — varsayılanlar kullanılıyor");
                ApplyDefaults();
                return;
            }
            string json = Godot.FileAccess.GetFileAsString(ConfigPath);
            var cfg = JsonSerializer.Deserialize<OppositionConfig>(json, _jsonOpts);
            if (cfg != null) _config = cfg;
            GD.Print($"[OppositionSystem] Config yüklendi: opposition.json");
        }
        catch (Exception e)
        {
            GD.PrintErr($"[OppositionSystem] Config parse hatası: {e.Message} — varsayılanlar kullanılıyor");
            ApplyDefaults();
        }
    }

    private static void ApplyDefaults()
    {
        _config = new OppositionConfig();
    }

    /// <summary>Oyuncu bir ülke için muhalefete geçer (seçim kaybedildiğinde çağrılır).</summary>
    public static void EnterOpposition(string countryId, string partyId, long currentDay)
    {
        if (string.IsNullOrEmpty(countryId)) return;
        EnsureInitialized();
        if (!_oppositionData.ContainsKey(countryId)) return;

        var opp = _oppositionData[countryId];
        opp.IsInOpposition = true;
        opp.PartyId = partyId ?? "";
        opp.EnteredOppositionDay = currentDay;
        opp.Support = _config.DefaultOppositionSupport;
        opp.ParliamentActionsCount = 0;
        opp.MediaActionsCount = 0;
        opp.ProtestActionsCount = 0;
        opp.LastParliamentActionDay = 0;
        opp.LastMediaActionDay = 0;
        opp.LastProtestActionDay = 0;
        opp.ScandalsExposed = 0;
        opp.ElectionCancelled = false;
        opp.ElectionCancelledDay = 0;
        opp.CoupRisk = 0.0;
        opp.CivilWarRisk = 0.0;

        GD.Print($"[OppositionSystem] {countryId}: muhalefete geçildi (parti: {partyId}, gün: {currentDay}), başlangıç desteği: %{opp.Support:F1}");
    }

    /// <summary>Oyuncu iktidara döner (seçim kazandığında çağrılır).</summary>
    public static void ReturnToPower(string countryId, long currentDay)
    {
        if (string.IsNullOrEmpty(countryId)) return;
        EnsureInitialized();
        if (!_oppositionData.ContainsKey(countryId)) return;

        var opp = _oppositionData[countryId];
        bool wasInOpposition = opp.IsInOpposition;
        opp.IsInOpposition = false;
        opp.PartyId = "";
        opp.EnteredOppositionDay = 0;
        opp.Support = _config.DefaultOppositionSupport;
        opp.ElectionCancelled = false;

        GD.Print($"[OppositionSystem] {countryId}: iktidara dönüldü (gün: {currentDay})" + (wasInOpposition ? $" — muhalefet süresi: {currentDay - opp.EnteredOppositionDay} gün" : ""));
    }

    /// <summary>Mevcut muhalefet verisini alır.</summary>
    public static OppositionData GetOppositionData(string countryId)
    {
        if (string.IsNullOrEmpty(countryId)) return null;
        EnsureInitialized();
        _oppositionData.TryGetValue(countryId, out var opp);
        return opp;
    }

    /// <summary>Oyuncu muhalefette mi?</summary>
    public static bool IsInOpposition(string countryId)
    {
        var opp = GetOppositionData(countryId);
        return opp != null && opp.IsInOpposition;
    }

    /// <summary>Muhalefet desteğini alır (0-100).</summary>
    public static double GetOppositionSupport(string countryId)
    {
        var opp = GetOppositionData(countryId);
        return opp?.Support ?? 0.0;
    }

    // ===== Muhalefet Aksiyonları =====

    /// <summary>Meclis sorgulama / teklif aksiyonu.</summary>
    public static OppositionActionResult ParliamentAction(string countryId, long currentDay, string focus = "economy")
    {
        var opp = GetOppositionData(countryId);
        if (opp == null || !opp.IsInOpposition)
            return new OppositionActionResult { Type = OppositionActionType.ParliamentQuestion, Success = false, Description = "Muhalefette değilsiniz." };

        // Cooldown kontrolü
        if (currentDay - opp.LastParliamentActionDay < _config.ParliamentActionCooldownDays)
            return new OppositionActionResult { Type = OppositionActionType.ParliamentQuestion, Success = false, Description = $"Meclis aksiyonu için {(_config.ParliamentActionCooldownDays - (currentDay - opp.LastParliamentActionDay))} gün beklemelisiniz." };

        // Deterministik başarı şansı
        ulong hash = DeterministicRNG.HashString($"{countryId}_parliament_{currentDay}");
        double successChance = 0.4 + (opp.Support / 100.0) * 0.3; // %40-70 arası
        bool success = (hash % 100) < (successChance * 100);

        double supportChange = success ? _config.SupportGainPerParliamentAction : -0.5;
        opp.Support = Math.Clamp(opp.Support + supportChange, _config.MinOppositionSupport, _config.MaxOppositionSupport);
        opp.ParliamentActionsCount++;
        opp.LastParliamentActionDay = currentDay;

        string desc = success
            ? $"Meclis sorgulaması başarılı: {focus} konusunda hükümeti sıkıştırdınız. (+ %{supportChange:F1} destek)"
            : $"Meclis sorgulaması etkisiz: Hükümet cevap vermedi. (%{supportChange:F1} destek)";

        GD.Print($"[OppositionSystem] {countryId}: Meclis aksiyonu — {desc} (Destek: %{opp.Support:F1})");

        return new OppositionActionResult
        {
            Type = OppositionActionType.ParliamentQuestion,
            Success = success,
            SupportChange = supportChange,
            Description = desc,
            Effects = success ? new string[] { "government_pressure" } : Array.Empty<string>()
        };
    }

    /// <summary>Medya kampanyası / basın açıklaması.</summary>
    public static OppositionActionResult MediaCampaign(string countryId, long currentDay, string theme = "corruption")
    {
        var opp = GetOppositionData(countryId);
        if (opp == null || !opp.IsInOpposition)
            return new OppositionActionResult { Type = OppositionActionType.MediaCampaign, Success = false, Description = "Muhalefette değilsiniz." };

        if (currentDay - opp.LastMediaActionDay < _config.MediaActionCooldownDays)
            return new OppositionActionResult { Type = OppositionActionType.MediaCampaign, Success = false, Description = $"Medya kampanyası için {(_config.MediaActionCooldownDays - (currentDay - opp.LastMediaActionDay))} gün beklemelisiniz." };

        ulong hash = DeterministicRNG.HashString($"{countryId}_media_{currentDay}");
        double successChance = 0.5 + (opp.Support / 100.0) * 0.25; // %50-75 arası
        bool success = (hash % 100) < (successChance * 100);

        double supportChange = success ? _config.SupportGainPerMediaAction : -0.3;
        opp.Support = Math.Clamp(opp.Support + supportChange, _config.MinOppositionSupport, _config.MaxOppositionSupport);
        opp.MediaActionsCount++;
        opp.LastMediaActionDay = currentDay;

        string desc = success
            ? $"Medya kampanyası etkili: {theme} konusunda kamuoyu desteği kazandınız. (+ %{supportChange:F1} destek)"
            : $"Medya kampanyası dikkat çekmedi. (%{supportChange:F1} destek)";

        GD.Print($"[OppositionSystem] {countryId}: Medya kampanyası — {desc} (Destek: %{opp.Support:F1})");

        return new OppositionActionResult
        {
            Type = OppositionActionType.MediaCampaign,
            Success = success,
            SupportChange = supportChange,
            Description = desc,
            Effects = success ? new string[] { "public_opinion_shift" } : Array.Empty<string>()
        };
    }

    /// <summary>Protesto / miting organizasyonu.</summary>
    public static OppositionActionResult ProtestAction(string countryId, long currentDay, string demand = "election")
    {
        var opp = GetOppositionData(countryId);
        if (opp == null || !opp.IsInOpposition)
            return new OppositionActionResult { Type = OppositionActionType.ProtestOrganization, Success = false, Description = "Muhalefette değilsiniz." };

        if (currentDay - opp.LastProtestActionDay < _config.ProtestActionCooldownDays)
            return new OppositionActionResult { Type = OppositionActionType.ProtestOrganization, Success = false, Description = $"Protesto için {(_config.ProtestActionCooldownDays - (currentDay - opp.LastProtestActionDay))} gün beklemelisiniz." };

        ulong hash = DeterministicRNG.HashString($"{countryId}_protest_{currentDay}");
        double successChance = 0.35 + (opp.Support / 100.0) * 0.3; // %35-65 arası
        bool success = (hash % 100) < (successChance * 100);

        double supportChange = success ? _config.SupportGainPerProtestAction : -1.0;
        opp.Support = Math.Clamp(opp.Support + supportChange, _config.MinOppositionSupport, _config.MaxOppositionSupport);
        opp.ProtestActionsCount++;
        opp.LastProtestActionDay = currentDay;

        // Protesto başarılıysa hükümet baskısı artar (istikrar etkisi)
        string desc = success
            ? $"Protesto büyük katılımlı: '{demand}' talebiyle sokaklarda gösterdünüz. (+ %{supportChange:F1} destek)"
            : $"Protesto düşük katılımla geçti. (%{supportChange:F1} destek)";

        GD.Print($"[OppositionSystem] {countryId}: Protesto — {desc} (Destek: %{opp.Support:F1})");

        return new OppositionActionResult
        {
            Type = OppositionActionType.ProtestOrganization,
            Success = success,
            SupportChange = supportChange,
            Description = desc,
            Effects = success ? new string[] { "stability_hit", "government_pressure" } : Array.Empty<string>()
        };
    }

    /// <summary>Güven oylaması talebi (meclis çoğunluğu gerektirir).</summary>
    public static OppositionActionResult VoteOfConfidence(string countryId, long currentDay)
    {
        var opp = GetOppositionData(countryId);
        if (opp == null || !opp.IsInOpposition)
            return new OppositionActionResult { Type = OppositionActionType.VoteOfConfidence, Success = false, Description = "Muhalefette değilsiniz." };

        // Meclis sandalye dağılımına göre hesapla
        var rulingSeats = ParliamentSystem.Parties.Where(p => p.IsRuling).Sum(p => p.Seats);
        var oppositionSeats = ParliamentSystem.Parties.Where(p => !p.IsRuling).Sum(p => p.Seats);
        int totalSeats = ParliamentSystem.TotalSeats;
        int majorityThreshold = ParliamentSystem.MajorityThreshold;

        double seatRatio = totalSeats > 0 ? (double)oppositionSeats / totalSeats : 0.0;

        ulong hash = DeterministicRNG.HashString($"{countryId}_voteconf_{currentDay}");
        double successChance = 0.2 + seatRatio * 0.5 + (opp.Support / 100.0) * 0.2; // %20-90 arası
        bool success = (hash % 100) < (successChance * 100);

        double supportChange = success ? 5.0 : -3.0;
        opp.Support = Math.Clamp(opp.Support + supportChange, _config.MinOppositionSupport, _config.MaxOppositionSupport);

        string desc = success
            ? $"Güven oylaması BAŞARILI: Hükümet düştü, erken seçim gündeme geldi! (+ %{supportChange:F1} destek)"
            : $"Güven oylaması BAŞARISIZ: Hükümet meclis güvenini korudu. (%{supportChange:F1} destek)";

        GD.Print($"[OppositionSystem] {countryId}: Güven oylaması — {desc} (Destek: %{opp.Support:F1}, Meclis oranı: %{seatRatio * 100:F1})");

        return new OppositionActionResult
        {
            Type = OppositionActionType.VoteOfConfidence,
            Success = success,
            SupportChange = supportChange,
            Description = desc,
            Effects = success ? new string[] { "early_election_triggered", "government_fallen" } : Array.Empty<string>()
        };
    }

    /// <summary>Koalisyon kurma (diğer muhalefet partileriyle).</summary>
    public static OppositionActionResult CoalitionBuilding(string countryId, long currentDay)
    {
        var opp = GetOppositionData(countryId);
        if (opp == null || !opp.IsInOpposition)
            return new OppositionActionResult { Type = OppositionActionType.CoalitionBuilding, Success = false, Description = "Muhalefette değilsiniz." };

        ulong hash = DeterministicRNG.HashString($"{countryId}_coalition_{currentDay}");
        double successChance = 0.4 + (opp.Support / 100.0) * 0.3; // %40-70
        bool success = (hash % 100) < (successChance * 100);

        double supportChange = success ? 4.0 : -1.0;
        opp.Support = Math.Clamp(opp.Support + supportChange, _config.MinOppositionSupport, _config.MaxOppositionSupport);

        string desc = success
            ? "Muhalefet ittifakı kuruldu: Ortak aday ve program belirlendi. (+ %{supportChange:F1} destek)"
            : "İttifak görüşmeleri sonuçsuz kaldı. (%{supportChange:F1} destek)";

        GD.Print($"[OppositionSystem] {countryId}: Koalisyon — {desc} (Destek: %{opp.Support:F1})");

        return new OppositionActionResult
        {
            Type = OppositionActionType.CoalitionBuilding,
            Success = success,
            SupportChange = supportChange,
            Description = desc,
            Effects = success ? new string[] { "opposition_unity" } : Array.Empty<string>()
        };
    }

    /// <summary>İhbarda bulunma / belge sızırtma (skandal açığa çıkarma).</summary>
    public static OppositionActionResult Whistleblowing(string countryId, long currentDay)
    {
        var opp = GetOppositionData(countryId);
        if (opp == null || !opp.IsInOpposition)
            return new OppositionActionResult { Type = OppositionActionType.Whistleblowing, Success = false, Description = "Muhalefette değilsiniz." };

        ulong hash = DeterministicRNG.HashString($"{countryId}_whistle_{currentDay}");
        double successChance = 0.25 + (opp.Support / 100.0) * 0.2; // %25-45
        bool success = (hash % 100) < (successChance * 100);

        double supportChange = success ? 6.0 : -2.0;
        opp.Support = Math.Clamp(opp.Support + supportChange, _config.MinOppositionSupport, _config.MaxOppositionSupport);

        if (success) opp.ScandalsExposed++;

        string desc = success
            ? "Hükümet skandalı açığa çıkarıldı: Belgeler basına sızdırıldı, büyük tepki oluştu. (+ %{supportChange:F1} destek)"
            : "İhbar iddiaları kanıtlanamadı, ters köşe yazıları yapıldı. (%{supportChange:F1} destek)";

        GD.Print($"[OppositionSystem] {countryId}: İhbar — {desc} (Destek: %{opp.Support:F1}, Açığa çıkan skandal: {opp.ScandalsExposed})");

        return new OppositionActionResult
        {
            Type = OppositionActionType.Whistleblowing,
            Success = success,
            SupportChange = supportChange,
            Description = desc,
            Effects = success ? new string[] { "government_scandal", "stability_hit", "international_reputation_hit" } : Array.Empty<string>()
        };
    }

    // ===== Otoriter Rejim Özel Mantığı =====

    /// <summary>Otoriter rejimde seçim iptali / ertelendirme riskini kontrol eder.</summary>
    public static void CheckAuthoritarianRisks(string countryId, long currentDay)
    {
        var opp = GetOppositionData(countryId);
        if (opp == null || !opp.IsInOpposition) return;

        var consti = ConstitutionSystem.GetConstitution(countryId);
        if (consti == null) return;

        // Sadece otoriter rejimlerde (Monarchy, OneParty, Presidential dengan TermLength=0)
        bool isAuthoritarian = consti.GovernmentType == ConstitutionSystem.GovernmentType.Monarchy ||
                               consti.GovernmentType == ConstitutionSystem.GovernmentType.OneParty ||
                               (consti.GovernmentType == ConstitutionSystem.GovernmentType.Presidential && consti.TermLength <= 0);

        if (!isAuthoritarian) return;

        // Muhalefette geçen ay sayısı
        int monthsInOpposition = (int)((currentDay - opp.EnteredOppositionDay) / 30.0);
        if (monthsInOpposition <= 0) return;

        // Seçim iptali riski
        double electionCancelRisk = _config.AuthoritarianElectionCancellationRisk + monthsInOpposition * 0.5;
        ulong hash = DeterministicRNG.HashString($"{countryId}_cancel_election_{currentDay}");
        if ((hash % 1000) < (electionCancelRisk * 10))
        {
            opp.ElectionCancelled = true;
            opp.ElectionCancelledDay = currentDay;
            GD.Print($"[OppositionSystem] {countryId}: OTORİTER REJİM — Seçim iptal edildi/ertelendi! (Gün: {currentDay}, Risk: %{electionCancelRisk:F1})");

            // Seçim iptali -> darbe ve iç savaş riski artar
            opp.CoupRisk = _config.AuthoritarianCoupRiskBase + monthsInOpposition * _config.AuthoritarianCoupRiskPerMonth;
            opp.CivilWarRisk = _config.AuthoritarianCivilWarRiskBase + monthsInOpposition * _config.AuthoritarianCivilWarRiskPerMonth;

            // Darbe kontrolü
            hash = DeterministicRNG.HashString($"{countryId}_coup_{currentDay}");
            if ((hash % 1000) < (opp.CoupRisk * 10))
            {
                GD.Print($"[OppositionSystem] {countryId}: DARBE BAŞLADI! (Risk: %{opp.CoupRisk:F1})");
                // CoupSystem varsa tetikle, yoksa PoliticalUnrest'e darbe ekle
                PoliticalUnrestSystem.AddUnrestEvent(countryId, "coup_attempt", currentDay);
            }

            // İç savaş kontrolü - CivilWarSystem.Evaluate ile çöküş değerlendir
            hash = DeterministicRNG.HashString($"{countryId}_civilwar_{currentDay}");
            if ((hash % 1000) < (opp.CivilWarRisk * 10))
            {
                GD.Print($"[OppositionSystem] {countryId}: İÇ SAVAŞ RİSKİ YÜKSELDİ! (Risk: %{opp.CivilWarRisk:F1})");
                // PoliticalUnrest'a darbe girişimi ekle (bu da CivilWarSystem.Evaluate'yi tetikleyebilir)
                PoliticalUnrestSystem.AddUnrestEvent(countryId, "coup_attempt", currentDay);
                // CivilWarSystem.Evaluate doğrudan çağrılır (çöküş skoruna göre isyan başlatır)
                CivilWarSystem.Evaluate(countryId, currentDay);
            }
        }
    }

    // ===== Günlük Tick =====

    /// <summary>Günlük tick: muhalefet desteği azalır, otoriter riskler kontrol edilir.</summary>
    public static void DailyTick(GameManager gm)
    {
        if (!GameManager.IsAvailable || GameManager.Instance.PlayerCountryData == null) return;

        long currentDay = gm.TotalDays;
        string playerCountry = gm.PlayerCountryId;
        if (string.IsNullOrEmpty(playerCountry)) return;

        EnsureInitialized();
        if (!_oppositionData.TryGetValue(playerCountry, out var opp)) return;
        if (!opp.IsInOpposition) return;

        // Aylık destek kaybı (her 30 günde bir)
        if (currentDay % 30 == 0)
        {
            double monthlyLoss = _config.SupportLossPerMonthInOpposition;
            opp.Support = Math.Clamp(opp.Support + monthlyLoss, _config.MinOppositionSupport, _config.MaxOppositionSupport);
            GD.Print($"[OppositionSystem] {playerCountry}: Aylık muhalefet desteği kaybı: %{monthlyLoss:F1} (Yeni destek: %{opp.Support:F1})");
        }

        // Otoriter rejim riskleri
        CheckAuthoritarianRisks(playerCountry, currentDay);
    }

    // ===== Seçim Entegrasyonu =====

    /// <summary>Sonraki seçimde iktidara dönme şansını hesaplar (0-100).</summary>
    public static double GetReturnToPowerChance(string countryId)
    {
        var opp = GetOppositionData(countryId);
        if (opp == null || !opp.IsInOpposition) return 0.0;

        // Temel şans = muhalefet desteği * 0.8 (max %80)
        double baseChance = opp.Support * 0.8;

        // Meclis performansı bonusu
        double parliamentBonus = Math.Min(opp.ParliamentActionsCount * 0.5, 10.0);

        // Medya performansı bonusu
        double mediaBonus = Math.Min(opp.MediaActionsCount * 0.3, 5.0);

        // Protesto bonusu
        double protestBonus = Math.Min(opp.ProtestActionsCount * 0.8, 8.0);

        // Skandal açığa çıkarma bonusu
        double scandalBonus = opp.ScandalsExposed * 3.0;

        // Otoriter cezası
        double authoritarianPenalty = opp.ElectionCancelled ? 30.0 : 0.0;

        double chance = baseChance + parliamentBonus + mediaBonus + protestBonus + scandalBonus - authoritarianPenalty;
        return Math.Clamp(chance, 0.0, 100.0);
    }

    /// <summary>Seçim sonucu: kazandıysa iktidara dön, kaybettiyse muhalefette kal.</summary>
    public static void OnElectionResult(string countryId, bool won, long currentDay)
    {
        if (won)
        {
            ReturnToPower(countryId, currentDay);
        }
        else
        {
            // Kaybettiyse muhalefette kal, destek biraz düşer
            if (_oppositionData.TryGetValue(countryId, out var opp) && opp.IsInOpposition)
            {
                opp.Support = Math.Clamp(opp.Support - 5.0, _config.MinOppositionSupport, _config.MaxOppositionSupport);
                GD.Print($"[OppositionSystem] {countryId}: Seçim kaybedildi, muhalefette kalınıyor. Destek: %{opp.Support:F1}");
            }
        }
    }

    // ===== Save / Load =====

    public class OppositionSave
    {
        public CountryOppositionSave[] Countries = Array.Empty<CountryOppositionSave>();
    }

    public class CountryOppositionSave
    {
        public string CountryId = "";
        public string PartyId = "";
        public bool IsInOpposition = false;
        public long EnteredOppositionDay = 0;
        public double Support = 25.0;
        public int ParliamentActionsCount = 0;
        public int MediaActionsCount = 0;
        public int ProtestActionsCount = 0;
        public long LastParliamentActionDay = 0;
        public long LastMediaActionDay = 0;
        public long LastProtestActionDay = 0;
        public int ScandalsExposed = 0;
        public bool ElectionCancelled = false;
        public long ElectionCancelledDay = 0;
        public double CoupRisk = 0.0;
        public double CivilWarRisk = 0.0;
    }

    public static OppositionSave GetSaveData()
    {
        return new OppositionSave
        {
            Countries = _oppositionData.Select(kv => new CountryOppositionSave
            {
                CountryId = kv.Key,
                PartyId = kv.Value.PartyId,
                IsInOpposition = kv.Value.IsInOpposition,
                EnteredOppositionDay = kv.Value.EnteredOppositionDay,
                Support = kv.Value.Support,
                ParliamentActionsCount = kv.Value.ParliamentActionsCount,
                MediaActionsCount = kv.Value.MediaActionsCount,
                ProtestActionsCount = kv.Value.ProtestActionsCount,
                LastParliamentActionDay = kv.Value.LastParliamentActionDay,
                LastMediaActionDay = kv.Value.LastMediaActionDay,
                LastProtestActionDay = kv.Value.LastProtestActionDay,
                ScandalsExposed = kv.Value.ScandalsExposed,
                ElectionCancelled = kv.Value.ElectionCancelled,
                ElectionCancelledDay = kv.Value.ElectionCancelledDay,
                CoupRisk = kv.Value.CoupRisk,
                CivilWarRisk = kv.Value.CivilWarRisk
            }).ToArray()
        };
    }

    public static void LoadSaveData(OppositionSave save)
    {
        _oppositionData.Clear();
        if (save == null || save.Countries == null)
        {
            Initialize();
            return;
        }

        foreach (var c in save.Countries)
        {
            if (string.IsNullOrEmpty(c.CountryId)) continue;
            _oppositionData[c.CountryId] = new OppositionData
            {
                CountryId = c.CountryId,
                PartyId = c.PartyId,
                IsInOpposition = c.IsInOpposition,
                EnteredOppositionDay = c.EnteredOppositionDay,
                Support = c.Support,
                ParliamentActionsCount = c.ParliamentActionsCount,
                MediaActionsCount = c.MediaActionsCount,
                ProtestActionsCount = c.ProtestActionsCount,
                LastParliamentActionDay = c.LastParliamentActionDay,
                LastMediaActionDay = c.LastMediaActionDay,
                LastProtestActionDay = c.LastProtestActionDay,
                ScandalsExposed = c.ScandalsExposed,
                ElectionCancelled = c.ElectionCancelled,
                ElectionCancelledDay = c.ElectionCancelledDay,
                CoupRisk = c.CoupRisk,
                CivilWarRisk = c.CivilWarRisk
            };
        }

        // Eksik ülkeleri varsayılanla doldur
        foreach (var c in CountryDatabase.All())
        {
            if (!_oppositionData.ContainsKey(c.Id))
            {
                _oppositionData[c.Id] = new OppositionData
                {
                    CountryId = c.Id,
                    Support = _config.DefaultOppositionSupport
                };
            }
        }

        GD.Print($"[OppositionSystem] {_oppositionData.Count} ülke muhalefet durumu yüklendi. Muhalefette olan: {_oppositionData.Values.Count(o => o.IsInOpposition)}");
    }
}