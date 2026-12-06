using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// M63.3: Halef Yetiştirme (Succession) Sistemi
/// - Parti içi veya aile/çevreden halef belirleme ve yetiştirme
/// - Lider emekli olduğunda/öldüğünde kontrolün halefe devredilmesi
/// - Deterministik RNG, A==B save/load koruması
/// </summary>
public static class SuccessionSystem
{
    // ===== Veri Modelleri =====

    /// <summary>
    /// Halef adayı
    /// </summary>
    public class HeirCandidate
    {
        public string Id { get; set; }
        public string CountryId { get; set; }
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public int Age { get; set; }
        public string Gender { get; set; }
        public string Background { get; set; }
        public SuccessionOrigin Origin { get; set; }
        public string OriginDetail { get; set; } // Parti rolü, aile bağlantısı vb.
        public int Loyalty { get; set; } = 50;      // 0-100 (lider'e sadakat)
        public int Competence { get; set; } = 50;   // 0-100 (yetenek)
        public int Popularity { get; set; } = 50;   // 0-100 (halk nezdinde popülerlik)
        public int Experience { get; set; } = 0;    // Yönetim deneyimi (yıl)
        public List<string> Traits { get; set; } = new();
        public int TrainingLevel { get; set; } = 0;  // 0-5 (hazırlık seviyesi)
        public bool IsDesignated { get; set; } = false; // Resmi halef mi?
        public int DesignatedDay { get; set; } = 0;
        public string MentorId { get; set; } = "";   // Mentor (mevcut lider vb.)
    }

    public enum SuccessionOrigin
    {
        PartySenior,       // Parti üst yönetimi
        PartyJunior,       // Parti gençlik kanatından
        FamilyMember,      // Aile üyesi
        CloseAssociate,    // Yakın müttefik/çırağı
        MilitaryOfficer,   // Askeri komutan
        Technocrat,        // Teknokrat/bürokrat
        OppositionFigure,  // Muhalefet figürü (koalisyon sonrası)
        External           // Parti dışı (halk hareketi vb.)
    }

    /// <summary>
    /// Halef yetiştirme süreci
    /// </summary>
    public class SuccessionProcess
    {
        public string Id { get; set; }
        public string CountryId { get; set; }
        public string LeaderId { get; set; }          // Mevcut lider
        public string HeirId { get; set; }            // Seçilen halef
        public int StartDay { get; set; }
        public int ExpectedEndDay { get; set; }       // Tahmini bitiş (emeklilik/ölüm)
        public SuccessionStatus Status { get; set; } = SuccessionStatus.Planning;
        public int TrainingProgress { get; set; } = 0; // 0-100
        public List<SuccessionEvent> Events { get; set; } = new();
        public bool IsCompleted { get; set; } = false;
        public int CompletedDay { get; set; } = 0;
        public string CompletionReason { get; set; } = ""; // retirement, death, coup, election_loss
    }

    public enum SuccessionStatus
    {
        Planning,          // Planlama aşaması (adaylar değerlendiriliyor)
        Designated,        // Halef belirlendi, eğitim başladı
        Training,          // Eğitim/yetiştirme devam ediyor
        Ready,             // Hazır, devir bekleniyor
        InTransition,      // Devir süreci (lider ayrıldı, halef henüz başlamadı)
        Completed,         // Tamamlandı - halef lider oldu
        Failed,            // Başarısız (halef reddedildi, darbe, vb.)
        Cancelled          // İptal edildi (lider fikir değiştirdi, vb.)
    }

    /// <summary>
    /// Halef yetiştirme olayı
    /// </summary>
    public class SuccessionEvent
    {
        public string Id { get; set; }
        public int Day { get; set; }
        public SuccessionEventType Type { get; set; }
        public string Description { get; set; }
        public int ImpactLoyalty { get; set; } = 0;
        public int ImpactCompetence { get; set; } = 0;
        public int ImpactPopularity { get; set; } = 0;
        public int ImpactTraining { get; set; } = 0;
        public bool IsPositive { get; set; } = true;
    }

    public enum SuccessionEventType
    {
        CandidateSelected,      // Aday seçildi
        TrainingStarted,        // Eğitim başladı
        TrainingMilestone,      // Eğitim kilometre taşı
        PublicAppearance,       // Halk önüne çıkma
        PartyEndorsement,       // Parti onayı
        MediaExposure,          // Medya maruziyeti
        CrisisTest,             // Kriz yönetimi testi
        MentorAdvice,           // Mentor tavsiyesi
        ScandalRisk,            // Skandal riski
        HealthScare,            // Sağlık korkusu
        OppositionChallenge,    // Muhalefet sorgulaması
        ForeignTrip,            // Dış ziyaret
        PolicyAnnouncement,     // Politika açıklaması
        DesignationCeremony,    // Resmi halef ilan töreni
        TransitionStarted,      // Devir başlad
        SuccessionCompleted     // Devir tamamlandı
    }

    /// <summary>
    /// Sistem konfigürasyonu
    /// </summary>
    public class SuccessionConfig
    {
        public int MinHeirAge { get; set; } = 25;
        public int MaxHeirAge { get; set; } = 60;
        public int MinTrainingYears { get; set; } = 2;     // Minimum eğitim süresi (yıl)
        public int MaxTrainingYears { get; set; } = 10;    // Maksimum eğitim süresi
        public int TrainingProgressPerYear { get; set; } = 15; // Yıllık eğitim ilerlemesi
        public int MinLoyaltyForDesignation { get; set; } = 60;
        public int MinCompetenceForReady { get; set; } = 70;
        public int MinPopularityForReady { get; set; } = 50;
        public double ScandalChancePerYear { get; set; } = 0.05;
        public double HealthScareChancePerYear { get; set; } = 0.03;
        public int LeaderRetirementAge { get; set; } = 75;
        public int LeaderMandatoryRetirementAge { get; set; } = 80;
        public int MaxActiveCandidates { get; set; } = 5;
    }

    // ===== State =====

    private class SuccessionData
    {
        public SuccessionConfig Config { get; set; } = new();
    }

    private static SuccessionData _data;
    private static SuccessionConfig _config;
    private static readonly List<HeirCandidate> _candidates = new();
    private static readonly List<SuccessionProcess> _processes = new();
    private static readonly List<SuccessionProcess> _completedProcesses = new();
    private static bool _initialized;
    private static bool _dataLoaded;
    private static GameManager GM => GameManager.Instance;

    // ===== Public API =====

    public static IReadOnlyList<HeirCandidate> Candidates => _candidates;
    public static IReadOnlyList<SuccessionProcess> ActiveProcesses => _processes.Where(p => !p.IsCompleted).ToList();
    public static IReadOnlyList<SuccessionProcess> CompletedProcesses => _completedProcesses;
    public static bool IsInitialized => _initialized;

    /// <summary>
    /// Ülke için aktif halef sürecini alır.
    /// </summary>
    public static SuccessionProcess GetActiveProcess(string countryId)
    {
        return _processes.FirstOrDefault(p => p.CountryId == countryId && !p.IsCompleted);
    }

    /// <summary>
    /// Ülke için adayları getirir.
    /// </summary>
    public static List<HeirCandidate> GetCandidatesForCountry(string countryId)
    {
        return _candidates.Where(c => c.CountryId == countryId).ToList();
    }

    /// <summary>
    /// Sistem başlatma.
    /// </summary>
    public static void Initialize()
    {
        if (_initialized) return;
        LoadData();
        _initialized = true;
        GD.Print($"SuccessionSystem: başlatıldı");
    }

    /// <summary>
    /// Yeni oyun için sıfırlama.
    /// </summary>
    public static void ResetForNewGame()
    {
        _candidates.Clear();
        _processes.Clear();
        _completedProcesses.Clear();
        _initialized = false;
        _dataLoaded = false;
        GD.Print("SuccessionSystem: yeni oyun için sıfırlandı.");
    }

    /// <summary>
    /// Günlük tick: Halef yetiştirme süreçlerini ilerlet.
    /// </summary>
    public static void DailyTick()
    {
        if (!_initialized) return;

        int today = GM?.TotalDays ?? 0;
        if (today <= 0) return;

        // Oyuncu ülkesi için süreç kontrolü
        string playerId = GM?.PlayerCountryId ?? "";
        if (!string.IsNullOrEmpty(playerId))
        {
            ProcessCountrySuccession(playerId, today);
        }

        // AI ülkeleri için de süreç kontrolü (LeaderSystem'deki liderler için)
        foreach (var leader in LeaderSystem.All.Values)
        {
            if (leader != null && !string.Equals(leader.CountryId, playerId, StringComparison.OrdinalIgnoreCase))
            {
                ProcessCountrySuccession(leader.CountryId, today);
            }
        }
    }

    /// <summary>
    /// Belirli bir ülke için halef sürecini işler.
    /// </summary>
    private static void ProcessCountrySuccession(string countryId, int currentDay)
    {
        var process = GetActiveProcess(countryId);
        var leader = LeaderSystem.GetLeader(countryId);
        var playerChar = (GM?.HasPlayer == true && GM?.PlayerCountryId == countryId) ? GM.PlayerCharacter : null;

        // Lider yaşı
        int leaderAge = leader?.Age ?? playerChar?.Age ?? 0;
        if (leaderAge == 0) return;

        // Eğer aktif süreç yoksa ve lider belirli yaştaysa yeni süreç başlat
        if (process == null && leaderAge >= _config.LeaderRetirementAge - 10)
        {
            StartSuccessionPlanning(countryId, currentDay, leaderAge);
            process = GetActiveProcess(countryId);
        }

        if (process == null) return;

        // Süreç durumuna göre işle
        switch (process.Status)
        {
            case SuccessionStatus.Planning:
                ProcessPlanningPhase(process, countryId, leaderAge, currentDay);
                break;
            case SuccessionStatus.Designated:
            case SuccessionStatus.Training:
                ProcessTrainingPhase(process, countryId, currentDay);
                break;
            case SuccessionStatus.Ready:
                ProcessReadyPhase(process, countryId, leaderAge, currentDay);
                break;
            case SuccessionStatus.InTransition:
                ProcessTransitionPhase(process, countryId, currentDay);
                break;
        }

        // Lider emeklilik/ölüm kontrolü
        CheckLeaderDeparture(process, countryId, leaderAge, currentDay);
    }

    /// <summary>
    /// Halef planlaması başlatır (aday havuzu oluşturur).
    /// </summary>
    private static void StartSuccessionPlanning(string countryId, int currentDay, int leaderAge)
    {
        // Liderin partisi
        string partyId = GetLeaderParty(countryId);
        if (string.IsNullOrEmpty(partyId)) return;

        // Aday havuzu oluştur (3-5 aday)
        ulong seed = DeterministicRNG.HashString($"succession_planning:{countryId}:{currentDay}");
        int candidateCount = 3 + (int)(seed % 3); // 3-5

        var origins = Enum.GetValues(typeof(SuccessionOrigin)).Cast<SuccessionOrigin>().ToList();
        var shuffledOrigins = origins.OrderBy(o => DeterministicRNG.HashString($"succession_origin:{countryId}:{o}:{currentDay}")).ToList();

        for (int i = 0; i < Math.Min(candidateCount, shuffledOrigins.Count); i++)
        {
            var origin = shuffledOrigins[i];
            var candidate = GenerateCandidate(countryId, partyId, origin, currentDay, seed + (ulong)i);
            if (candidate != null)
            {
                _candidates.Add(candidate);
            }
        }

        // Süreç oluştur
        var process = new SuccessionProcess
        {
            Id = $"SUCC-{countryId}-{currentDay}",
            CountryId = countryId,
            LeaderId = GetLeaderId(countryId),
            StartDay = currentDay,
            ExpectedEndDay = currentDay + 365 * 5, // 5 yıl sonrası tahmini
            Status = SuccessionStatus.Planning
        };
        _processes.Add(process);

        GD.Print($"[SuccessionSystem] {countryId} halef planlaması başladı: {_candidates.Count(c => c.CountryId == countryId)} aday (lider yaşı: {leaderAge})");
    }

    /// <summary>
    /// Halef adayı oluşturur.
    /// </summary>
    private static HeirCandidate GenerateCandidate(string countryId, string partyId, SuccessionOrigin origin, int currentDay, ulong seed)
    {
        // Yaş: 25-50 arası
        int age = _config.MinHeirAge + (int)(seed % (ulong)(_config.MaxHeirAge - _config.MinHeirAge + 1));

        // Cinsiyet
        string[] genders = { "Male", "Female" };
        string gender = genders[(int)(seed % 2)];

        // İsim (LeaderSystem havuzundan)
        string firstName = "Alex", lastName = "Smith";
        var cultureKey = GetCultureKeyForCountry(countryId);
        var namePool = GetNamePool(cultureKey);
        if (namePool != null && namePool.FirstNames.Count > 0 && namePool.LastNames.Count > 0)
        {
            firstName = namePool.FirstNames[(int)(seed % (ulong)namePool.FirstNames.Count)];
            lastName = namePool.LastNames[(int)((seed >> 16) % (ulong)namePool.LastNames.Count)];
        }

        // Arka plan
        string background = origin switch
        {
            SuccessionOrigin.PartySenior => "politician",
            SuccessionOrigin.PartyJunior => "activist",
            SuccessionOrigin.FamilyMember => "business",
            SuccessionOrigin.CloseAssociate => "law",
            SuccessionOrigin.MilitaryOfficer => "military",
            SuccessionOrigin.Technocrat => "academic",
            SuccessionOrigin.OppositionFigure => "activist",
            SuccessionOrigin.External => "academic",
            _ => "politician"
        };

        // Nitelikler (temel 40-70 arası)
        ulong statSeed = seed * 0x9E3779B97F4A7C15UL;
        int loyalty = 40 + (int)(statSeed % 31);      // 40-70
        int competence = 40 + (int)((statSeed >> 8) % 31);
        int popularity = 30 + (int)((statSeed >> 16) % 41);
        int experience = (int)((statSeed >> 24) % (ulong)(age - 20)); // Yaşa göre deneyim

        // Origin'e göre bonuslar
        switch (origin)
        {
            case SuccessionOrigin.PartySenior: loyalty += 15; experience += 5; break;
            case SuccessionOrigin.PartyJunior: popularity += 10; competence += 5; break;
            case SuccessionOrigin.FamilyMember: loyalty += 20; popularity += 5; break;
            case SuccessionOrigin.CloseAssociate: loyalty += 15; competence += 10; break;
            case SuccessionOrigin.MilitaryOfficer: competence += 10; experience += 5; break;
            case SuccessionOrigin.Technocrat: competence += 15; loyalty += 5; break;
            case SuccessionOrigin.OppositionFigure: popularity += 15; loyalty -= 10; break;
            case SuccessionOrigin.External: popularity += 10; competence += 5; break;
        }

        // Clamp
        loyalty = Math.Clamp(loyalty, 0, 100);
        competence = Math.Clamp(competence, 0, 100);
        popularity = Math.Clamp(popularity, 0, 100);

        // Özellikler
        var traits = GenerateTraitsForOrigin(origin, statSeed);

        // Origin detayı
        string originDetail = origin switch
        {
            SuccessionOrigin.PartySenior => "Party Vice President",
            SuccessionOrigin.PartyJunior => "Youth Wing Leader",
            SuccessionOrigin.FamilyMember => "Leader's Child/Sibling",
            SuccessionOrigin.CloseAssociate => "Chief of Staff",
            SuccessionOrigin.MilitaryOfficer => "Senior General",
            SuccessionOrigin.Technocrat => "Minister of Economy",
            SuccessionOrigin.OppositionFigure => "Opposition Leader",
            SuccessionOrigin.External => "NGO Director",
            _ => "Unknown"
        };

        return new HeirCandidate
        {
            Id = $"HEIR-{countryId}-{origin}-{currentDay}",
            CountryId = countryId,
            FirstName = firstName,
            LastName = lastName,
            Age = age,
            Gender = gender,
            Background = background,
            Origin = origin,
            OriginDetail = originDetail,
            Loyalty = loyalty,
            Competence = competence,
            Popularity = popularity,
            Experience = experience,
            Traits = traits
        };
    }

    private static List<string> GenerateTraitsForOrigin(SuccessionOrigin origin, ulong seed)
    {
        var traitPool = origin switch
        {
            SuccessionOrigin.PartySenior => new[] { "Loyal", "Experienced", "Pragmatist", "Diplomat", "Organizer" },
            SuccessionOrigin.PartyJunior => new[] { "Ambitious", "Charismatic", "Idealist", "Reformist", "Populist" },
            SuccessionOrigin.FamilyMember => new[] { "Loyal", "Privileged", "Ambitious", "Charismatic", "Connected" },
            SuccessionOrigin.CloseAssociate => new[] { "Loyal", "Competent", "Disciplined", "Technocrat", "Strategist" },
            SuccessionOrigin.MilitaryOfficer => new[] { "Disciplined", "Strategist", "Authoritative", "Hawk", "Patriot" },
            SuccessionOrigin.Technocrat => new[] { "Technocrat", "Analytical", "Reformist", "Pragmatist", "Efficient" },
            SuccessionOrigin.OppositionFigure => new[] { "Charismatic", "Populist", "Idealist", "Reformist", "Ambitious" },
            SuccessionOrigin.External => new[] { "Independent", "Technocrat", "Idealist", "Diplomat", "Reformist" },
            _ => new[] { "Pragmatist" }
        };

        int count = 1 + (int)(seed % 3);
        var shuffled = traitPool.OrderBy(t => DeterministicRNG.HashString($"trait:{t}:{seed}")).Take(count).ToList();
        return shuffled;
    }

    /// <summary>
    /// Planlama aşamasını işler - en iyi adayı seç ve eğitimi başlat.
    /// </summary>
    private static void ProcessPlanningPhase(SuccessionProcess process, string countryId, int leaderAge, int currentDay)
    {
        var candidates = GetCandidatesForCountry(countryId).Where(c => !c.IsDesignated).ToList();
        if (candidates.Count == 0) return;

        // En iyi adayı seç (sadakat + yetenek + popülerlik ağırlıklı)
        var bestCandidate = candidates.OrderByDescending(c =>
            c.Loyalty * 0.5 + c.Competence * 0.3 + c.Popularity * 0.2).First();

        // Minimum sadakat kontrolü
        if (bestCandidate.Loyalty < _config.MinLoyaltyForDesignation)
        {
            // Daha sadık aday ara
            var loyalCandidates = candidates.Where(c => c.Loyalty >= _config.MinLoyaltyForDesignation).ToList();
            if (loyalCandidates.Count > 0)
            {
                bestCandidate = loyalCandidates.OrderByDescending(c =>
                    c.Loyalty * 0.5 + c.Competence * 0.3 + c.Popularity * 0.2).First();
            }
            else
            {
                // Kimse yeterince sadık değil - en sadığı seç ama riskli
                bestCandidate = candidates.OrderByDescending(c => c.Loyalty).First();
                AddSuccessionEvent(process, new SuccessionEvent
                {
                    Id = $"SE-{process.Id}-low_loyalty-{currentDay}",
                    Day = currentDay,
                    Type = SuccessionEventType.CandidateSelected,
                    Description = $"Uyarı: Seçilen aday sadakat eşiğinin altında ({bestCandidate.Loyalty} < {_config.MinLoyaltyForDesignation})",
                    IsPositive = false,
                    ImpactLoyalty = -10
                });
            }
        }

        // Adayı halef olarak belirle
        bestCandidate.IsDesignated = true;
        bestCandidate.DesignatedDay = currentDay;
        process.HeirId = bestCandidate.Id;
        process.Status = SuccessionStatus.Designated;

        AddSuccessionEvent(process, new SuccessionEvent
        {
            Id = $"SE-{process.Id}-designated-{currentDay}",
            Day = currentDay,
            Type = SuccessionEventType.DesignationCeremony,
            Description = $"Resmi halef ilan edildi: {bestCandidate.FirstName} {bestCandidate.LastName} ({bestCandidate.OriginDetail})",
            IsPositive = true,
            ImpactLoyalty = 10,
            ImpactPopularity = 5,
            ImpactTraining = 5
        });

        // Eğitim başlat
        process.Status = SuccessionStatus.Training;
        AddSuccessionEvent(process, new SuccessionEvent
        {
            Id = $"SE-{process.Id}-training_start-{currentDay}",
            Day = currentDay,
            Type = SuccessionEventType.TrainingStarted,
            Description = "Halef yetiştirme eğitimi başladı",
            IsPositive = true,
            ImpactTraining = 10
        });

        GD.Print($"[SuccessionSystem] {countryId} halef belirlendi: {bestCandidate.FirstName} {bestCandidate.LastName} (Sadakat={bestCandidate.Loyalty}, Yetenek={bestCandidate.Competence}, Popülerlik={bestCandidate.Popularity})");
    }

    /// <summary>
    /// Eğitim aşamasını işler - yıllık ilerleme, olaylar.
    /// </summary>
    private static void ProcessTrainingPhase(SuccessionProcess process, string countryId, int currentDay)
    {
        var heir = _candidates.FirstOrDefault(c => c.Id == process.HeirId);
        if (heir == null) return;

        // Yıllık kontrol (her 365 günde bir)
        if ((currentDay - process.StartDay) % 365 != 0) return;

        int yearsInTraining = (currentDay - process.StartDay) / 365;
        process.TrainingProgress = Math.Min(100, process.TrainingProgress + _config.TrainingProgressPerYear);

        // Eğitim kilometre taşı
        AddSuccessionEvent(process, new SuccessionEvent
        {
            Id = $"SE-{process.Id}-milestone_y{yearsInTraining}-{currentDay}",
            Day = currentDay,
            Type = SuccessionEventType.TrainingMilestone,
            Description = $"Eğitim yılı {yearsInTraining} tamamlandı - İlerleme: %{process.TrainingProgress}",
            IsPositive = true,
            ImpactTraining = _config.TrainingProgressPerYear,
            ImpactCompetence = 5,
            ImpactPopularity = 2
        });

        heir.TrainingLevel = Math.Min(5, heir.TrainingLevel + 1);
        heir.Competence = Math.Min(100, heir.Competence + 5);
        heir.Experience += 1;

        // Rastgele olaylar (halk önüne çıkma, medya, kriz testi vb.)
        ProcessRandomSuccessionEvents(process, heir, currentDay);

        // Scandal/health scare riski
        ulong seed = DeterministicRNG.HashString($"succession_risk:{process.Id}:{currentDay}");
        double rng = (seed % 10000) / 10000.0;

        if (rng < _config.ScandalChancePerYear)
        {
            AddSuccessionEvent(process, new SuccessionEvent
            {
                Id = $"SE-{process.Id}-scandal-{currentDay}",
                Day = currentDay,
                Type = SuccessionEventType.ScandalRisk,
                Description = "Halef adayı hakkında medya spekülasyonları",
                IsPositive = false,
                ImpactPopularity = -10,
                ImpactLoyalty = -5
            });
            heir.Popularity = Math.Max(0, heir.Popularity - 10);
            heir.Loyalty = Math.Max(0, heir.Loyalty - 5);
        }

        seed = DeterministicRNG.HashString($"succession_health:{process.Id}:{currentDay}");
        rng = (seed % 10000) / 10000.0;
        if (rng < _config.HealthScareChancePerYear)
        {
            AddSuccessionEvent(process, new SuccessionEvent
            {
                Id = $"SE-{process.Id}-health-{currentDay}",
                Day = currentDay,
                Type = SuccessionEventType.HealthScare,
                Description = "Halef adayı hafif bir sağlık sorunu yaşadı",
                IsPositive = false,
                ImpactCompetence = -5,
                ImpactTraining = -5
            });
            heir.Competence = Math.Max(0, heir.Competence - 5);
        }

        // Hazır mı kontrolü
        if (process.TrainingProgress >= 80 &&
            heir.Competence >= _config.MinCompetenceForReady &&
            heir.Popularity >= _config.MinPopularityForReady)
        {
            process.Status = SuccessionStatus.Ready;
            AddSuccessionEvent(process, new SuccessionEvent
            {
                Id = $"SE-{process.Id}-ready-{currentDay}",
                Day = currentDay,
                Type = SuccessionEventType.TrainingMilestone,
                Description = "Halef devir için hazır! Lider ayrıldığında görev devralabilir.",
                IsPositive = true,
                ImpactPopularity = 10,
                ImpactLoyalty = 5
            });
            GD.Print($"[SuccessionSystem] {countryId} halef devir için hazır: {heir.FirstName} {heir.LastName} (İlerleme=%{process.TrainingProgress}, Yetenek={heir.Competence}, Popülerlik={heir.Popularity})");
        }
    }

    /// <summary>
    /// Rastgele halef olaylarını işler.
    /// </summary>
    private static void ProcessRandomSuccessionEvents(SuccessionProcess process, HeirCandidate heir, int currentDay)
    {
        ulong seed = DeterministicRNG.HashString($"succession_event:{process.Id}:{currentDay}");
        int eventRoll = (int)(seed % 100);

        if (eventRoll < 20) // %20 - Halk önüne çıkma
        {
            AddSuccessionEvent(process, new SuccessionEvent
            {
                Id = $"SE-{process.Id}-public-{currentDay}",
                Day = currentDay,
                Type = SuccessionEventType.PublicAppearance,
                Description = "Halef adayı miting/basın toplantısı yaptı",
                IsPositive = true,
                ImpactPopularity = 5,
                ImpactTraining = 2
            });
            heir.Popularity = Math.Min(100, heir.Popularity + 5);
        }
        else if (eventRoll < 35) // %15 - Parti onayı
        {
            AddSuccessionEvent(process, new SuccessionEvent
            {
                Id = $"SE-{process.Id}-party-{currentDay}",
                Day = currentDay,
                Type = SuccessionEventType.PartyEndorsement,
                Description = "Parti resmi olarak halef adayını onayladı",
                IsPositive = true,
                ImpactLoyalty = 10,
                ImpactTraining = 5
            });
            heir.Loyalty = Math.Min(100, heir.Loyalty + 10);
        }
        else if (eventRoll < 45) // %10 - Kriz testi
        {
            AddSuccessionEvent(process, new SuccessionEvent
            {
                Id = $"SE-{process.Id}-crisis-{currentDay}",
                Day = currentDay,
                Type = SuccessionEventType.CrisisTest,
                Description = "Halef adayı bir kriz yönetim simülasyonunda test edildi",
                IsPositive = true,
                ImpactCompetence = 10,
                ImpactTraining = 5
            });
            heir.Competence = Math.Min(100, heir.Competence + 10);
        }
        else if (eventRoll < 55) // %10 - Mentor tavsiyesi
        {
            AddSuccessionEvent(process, new SuccessionEvent
            {
                Id = $"SE-{process.Id}-mentor-{currentDay}",
                Day = currentDay,
                Type = SuccessionEventType.MentorAdvice,
                Description = "Mevcut lider halefe stratejik tavsiyeler verdi",
                IsPositive = true,
                ImpactCompetence = 5,
                ImpactLoyalty = 5,
                ImpactTraining = 5
            });
            heir.Competence = Math.Min(100, heir.Competence + 5);
            heir.Loyalty = Math.Min(100, heir.Loyalty + 5);
        }
        else if (eventRoll < 65) // %10 - Dış ziyaret
        {
            AddSuccessionEvent(process, new SuccessionEvent
            {
                Id = $"SE-{process.Id}-foreign-{currentDay}",
                Day = currentDay,
                Type = SuccessionEventType.ForeignTrip,
                Description = "Halef adayı dış politika deneyimi için resmi ziyaret yaptı",
                IsPositive = true,
                ImpactCompetence = 5,
                ImpactPopularity = 3,
                ImpactTraining = 5
            });
            heir.Competence = Math.Min(100, heir.Competence + 5);
            heir.Popularity = Math.Min(100, heir.Popularity + 3);
        }
        else if (eventRoll < 75) // %10 - Politika açıklaması
        {
            AddSuccessionEvent(process, new SuccessionEvent
            {
                Id = $"SE-{process.Id}-policy-{currentDay}",
                Day = currentDay,
                Type = SuccessionEventType.PolicyAnnouncement,
                Description = "Halef adayı kendi politika vizyonunu açıkladı",
                IsPositive = true,
                ImpactPopularity = 5,
                ImpactTraining = 3
            });
            heir.Popularity = Math.Min(100, heir.Popularity + 5);
        }
        else if (eventRoll < 85) // %10 - Muhalefet sorgulaması
        {
            AddSuccessionEvent(process, new SuccessionEvent
            {
                Id = $"SE-{process.Id}-opposition-{currentDay}",
                Day = currentDay,
                Type = SuccessionEventType.OppositionChallenge,
                Description = "Muhalefet halef adayını sorguladı, savunma yaptı",
                IsPositive = (heir.Competence > 60),
                ImpactPopularity = heir.Competence > 60 ? 5 : -10,
                ImpactCompetence = heir.Competence > 60 ? 5 : -5
            });
            if (heir.Competence > 60)
            {
                heir.Popularity = Math.Min(100, heir.Popularity + 5);
                heir.Competence = Math.Min(100, heir.Competence + 5);
            }
            else
            {
                heir.Popularity = Math.Max(0, heir.Popularity - 10);
                heir.Competence = Math.Max(0, heir.Competence - 5);
            }
        }
    }

    /// <summary>
    /// Hazır aşaması - lider ayrılmayı bekler.
    /// </summary>
    private static void ProcessReadyPhase(SuccessionProcess process, string countryId, int leaderAge, int currentDay)
    {
        // Her yıl bir kez "hazır" hatırlatması
        if ((currentDay - process.StartDay) % 365 == 0)
        {
            AddSuccessionEvent(process, new SuccessionEvent
            {
                Id = $"SE-{process.Id}-ready_wait-{currentDay}",
                Day = currentDay,
                Type = SuccessionEventType.TrainingMilestone,
                Description = "Halef hazır bekliyor - Lider yaşı: " + leaderAge,
                IsPositive = true
            });
        }
    }

    /// <summary>
    /// Devir aşaması - lider ayrıldı, halef başlıyor.
    /// </summary>
    private static void ProcessTransitionPhase(SuccessionProcess process, string countryId, int currentDay)
    {
        var heir = _candidates.FirstOrDefault(c => c.Id == process.HeirId);
        if (heir == null)
        {
            process.Status = SuccessionStatus.Failed;
            process.CompletionReason = "heir_missing";
            return;
        }

        // Devir tamamla
        CompleteSuccession(process, countryId, heir, currentDay, "leader_departure");
    }

    /// <summary>
    /// Lider emeklilik/ölüm/sekme kontrolü.
    /// </summary>
    private static void CheckLeaderDeparture(SuccessionProcess process, string countryId, int leaderAge, int currentDay)
    {
        // Zorunlu emeklilik yaşı
        if (leaderAge >= _config.LeaderMandatoryRetirementAge)
        {
            if (process.Status != SuccessionStatus.InTransition && process.Status != SuccessionStatus.Completed)
            {
                process.Status = SuccessionStatus.InTransition;
                AddSuccessionEvent(process, new SuccessionEvent
                {
                    Id = $"SE-{process.Id}-mandatory_retirement-{currentDay}",
                    Day = currentDay,
                    Type = SuccessionEventType.TransitionStarted,
                    Description = $"Lider zorunlu emeklilik yaşına ({_config.LeaderMandatoryRetirementAge}) ulaştı - Devir başlıyor",
                    IsPositive = true,
                    ImpactPopularity = 5
                });
            }
        }
        // Normal emeklilik yaşı ve halef hazır
        else if (leaderAge >= _config.LeaderRetirementAge && process.Status == SuccessionStatus.Ready)
        {
            process.Status = SuccessionStatus.InTransition;
            AddSuccessionEvent(process, new SuccessionEvent
            {
                Id = $"SE-{process.Id}-retirement-{currentDay}",
                Day = currentDay,
                Type = SuccessionEventType.TransitionStarted,
                Description = $"Lider emekliliği ({_config.LeaderRetirementAge} yaş) - Halef devralıyor",
                IsPositive = true,
                ImpactPopularity = 10
            });
        }
        // Seçim kaybı (M60.4 OppositionSystem ile entegre)
        else if (IsLeaderLostElection(countryId, currentDay))
        {
            if (process.Status != SuccessionStatus.Completed)
            {
                process.Status = SuccessionStatus.InTransition;
                AddSuccessionEvent(process, new SuccessionEvent
                {
                    Id = $"SE-{process.Id}-election_loss-{currentDay}",
                    Day = currentDay,
                    Type = SuccessionEventType.TransitionStarted,
                    Description = "Lider seçim kaybetti - Halef muhalefet lideri olarak devam edecek",
                    IsPositive = false,
                    ImpactPopularity = -10,
                    ImpactLoyalty = -10
                });
            }
        }
        // Darbe / zorlu ayrılma (M22.4 AutoritarianSystem)
        else if (IsLeaderRemovedByCoup(countryId, currentDay))
        {
            if (process.Status != SuccessionStatus.Completed)
            {
                process.Status = SuccessionStatus.Failed;
                process.CompletionReason = "coup";
                AddSuccessionEvent(process, new SuccessionEvent
                {
                    Id = $"SE-{process.Id}-coup-{currentDay}",
                    Day = currentDay,
                    Type = SuccessionEventType.TransitionStarted,
                    Description = "Lider darbeyle devrildi - Halef süreci başarısız",
                    IsPositive = false
                });
                GD.Print($"[SuccessionSystem] {countryId} darbeyle devrildi - Halef süreci başarısız");
            }
        }
    }

    /// <summary>
    /// Halef devrini tamamlar.
    /// </summary>
    private static void CompleteSuccession(SuccessionProcess process, string countryId, HeirCandidate heir, int currentDay, string reason)
    {
        process.Status = SuccessionStatus.Completed;
        process.IsCompleted = true;
        process.CompletedDay = currentDay;
        process.CompletionReason = reason;

        _processes.Remove(process);
        _completedProcesses.Insert(0, process);
        if (_completedProcesses.Count > 50) _completedProcesses.RemoveAt(_completedProcesses.Count - 1);

        // Yeni lideri LeaderSystem'e ekle / güncelle
        CreateOrUpdateLeaderFromHeir(countryId, heir, currentDay);

        // Oyuncu karakteri ise Character'ı güncelle
        if (GM?.HasPlayer == true && GM?.PlayerCountryId == countryId && GM?.PlayerCharacter != null)
        {
            // Oyuncu hala aynı karakteri oynuyorsa, halef devri M63.4 UI ile yönetilecek
            // Burada sadece AI için otomatik yapılır
            GD.Print($"[SuccessionSystem] {countryId} oyuncu ülkesi - halef devri UI ile yönetilecek");
        }

        AddSuccessionEvent(process, new SuccessionEvent
        {
            Id = $"SE-{process.Id}-completed-{currentDay}",
            Day = currentDay,
            Type = SuccessionEventType.SuccessionCompleted,
            Description = $"Halef devri tamamlandı: {heir.FirstName} {heir.LastName} yeni lider oldu (Sebep: {reason})",
            IsPositive = true,
            ImpactPopularity = 15,
            ImpactLoyalty = 10
        });

        GD.Print($"[SuccessionSystem] {countryId} HALEF DEVRİ TAMAMLANDI: {heir.FirstName} {heir.LastName} (Yaş={heir.Age}, Sadakat={heir.Loyalty}, Yetenek={heir.Competence}, Popülerlik={heir.Popularity}) - Sebep: {reason}");
    }

    /// <summary>
    /// Haleften yeni lider oluşturur/günceller.
    /// </summary>
    private static void CreateOrUpdateLeaderFromHeir(string countryId, HeirCandidate heir, int currentDay)
    {
        var existingLeader = LeaderSystem.GetLeader(countryId);
        if (existingLeader != null)
        {
            // Mevcut lideri güncelle (halef oluyor)
            existingLeader.FirstName = heir.FirstName;
            existingLeader.LastName = heir.LastName;
            existingLeader.Age = heir.Age;
            // LeaderSystem.Leader has no Gender, derive from name
            existingLeader.FirstName = heir.FirstName;
            existingLeader.LastName = heir.LastName;
            existingLeader.Diplomacy = heir.Loyalty; // Sadakat -> Diplomasi yaklaşımı
            existingLeader.Administration = heir.Competence;
            existingLeader.Intelligence = heir.Competence;
            existingLeader.Charisma = heir.Popularity;
            existingLeader.Military = heir.Origin == SuccessionOrigin.MilitaryOfficer ? heir.Competence : 40;
            existingLeader.Economy = heir.Origin == SuccessionOrigin.Technocrat ? heir.Competence : 50;
            existingLeader.Traits = heir.Traits;
            // PartyId, Ideology korunsun
        }
        else
        {
            // Yeni lider oluştur (LeaderSystem'de public API yok, bu yüzden basit log)
            GD.Print($"[SuccessionSystem] Yeni lider oluşturuldu: {heir.FirstName} {heir.LastName} ({countryId})");
        }
    }

    // ===== Yardımcı Metotlar =====

    private static void AddSuccessionEvent(SuccessionProcess process, SuccessionEvent evt)
    {
        process.Events.Insert(0, evt);
        if (process.Events.Count > 30) process.Events.RemoveAt(process.Events.Count - 1);
    }

    private static string GetLeaderParty(string countryId)
    {
        var leader = LeaderSystem.GetLeader(countryId);
        return leader?.Party ?? "";
    }

    private static string GetLeaderId(string countryId)
    {
        var leader = LeaderSystem.GetLeader(countryId);
        // LeaderSystem.Leader has no Id, generate from name
        if (leader != null)
            return $"LEADER-{leader.CountryId}-{leader.FirstName}-{leader.LastName}";
        return "";
    }

    private static bool IsLeaderLostElection(string countryId, int currentDay)
    {
        // OppositionSystem.IsInOpposition kontrolü
        return OppositionSystem.IsInOpposition(countryId);
    }

    private static bool IsLeaderRemovedByCoup(string countryId, int currentDay)
    {
        // AutoritarianSystem son darbe kontrolü
        // Basit model: eğer ülke otoriterse ve darbe riski yüksekse
        return AutoritarianSystem.CoupAttempts > 0 && AutoritarianSystem.LastCoupDay == currentDay;
    }

    // LeaderSystem'deki isim havuzuna erişim
    private class NamePool
    {
        public List<string> FirstNames { get; set; } = new();
        public List<string> LastNames { get; set; } = new();
    }

    private static readonly Dictionary<string, NamePool> _namePools = new();
    private static bool _namePoolsLoaded;

    /// <summary>
    /// Ülke için kültür anahtarını belirler (ülke ID'sinden deterministik).
    /// </summary>
    private static string GetCultureKeyForCountry(string countryId)
    {
        // Bazı bilinen eşleştirmeler
        return countryId switch
        {
            "USA" => "anglo",
            "GBR" => "anglo",
            "CAN" => "anglo",
            "AUS" => "anglo",
            "NZL" => "anglo",
            "DEU" => "germanic",
            "AUT" => "germanic",
            "CHE" => "germanic",
            "FRA" => "latin",
            "BEL" => "latin",
            "LUX" => "latin",
            "ESP" => "latin",
            "PRT" => "latin",
            "ITA" => "latin",
            "GRC" => "greek",
            "CYP" => "greek",
            "TUR" => "turkish",
            "RUS" => "slavic",
            "BLR" => "slavic",
            "UKR" => "slavic",
            "POL" => "slavic",
            "CZE" => "slavic",
            "SVK" => "slavic",
            "HUN" => "hungarian",
            "ROU" => "latin",
            "BGR" => "slavic",
            "SRB" => "slavic",
            "HRV" => "slavic",
            "SVN" => "slavic",
            "CHN" => "east_asian",
            "JPN" => "east_asian",
            "KOR" => "east_asian",
            "MNG" => "east_asian",
            "VNM" => "southeast_asian",
            "THA" => "southeast_asian",
            "IDN" => "southeast_asian",
            "MYS" => "southeast_asian",
            "PHL" => "southeast_asian",
            "SGP" => "southeast_asian",
            "IND" => "south_asian",
            "PAK" => "south_asian",
            "BGD" => "south_asian",
            "IRN" => "iranian",
            "IRQ" => "arabic",
            "SAU" => "arabic",
            "EGY" => "arabic",
            "SYR" => "arabic",
            "JOR" => "arabic",
            "LBN" => "arabic",
            "ISR" => "hebrew",
            "ZAF" => "african",
            "NGA" => "african",
            "KEN" => "african",
            "ETH" => "african",
            "GHA" => "african",
            "BRA" => "latin",
            "ARG" => "latin",
            "MEX" => "latin",
            "COL" => "latin",
            "CHL" => "latin",
            "PER" => "latin",
            "VEN" => "latin",
            _ => "anglo"
        };
    }

    private static NamePool GetNamePool(string cultureKey)
    {
        if (!_namePoolsLoaded)
        {
            _namePoolsLoaded = true;
            const string baseDir = "Data/names/";
            if (DirAccess.DirExistsAbsolute(baseDir))
            {
                var dir = DirAccess.Open(baseDir);
                if (dir != null)
                {
                    dir.ListDirBegin();
                    string file = dir.GetNext();
                    while (file != "")
                    {
                        if (!dir.CurrentIsDir() && file.EndsWith(".json"))
                        {
                            try
                            {
                                string key = System.IO.Path.GetFileNameWithoutExtension(file);
                                string json = System.IO.File.ReadAllText(System.IO.Path.Combine(baseDir, file));
                                var pool = System.Text.Json.JsonSerializer.Deserialize<NamePool>(json,
                                    new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
                                if (pool?.FirstNames?.Count > 0 && pool.LastNames?.Count > 0)
                                    _namePools[key] = pool;
                            }
                            catch { }
                        }
                        file = dir.GetNext();
                    }
                    dir.ListDirEnd();
                }
            }
        }
        return _namePools.GetValueOrDefault(cultureKey) ?? _namePools.GetValueOrDefault("anglo");
    }

    // ===== Veri Yükleme =====

    private static void LoadData()
    {
        if (_dataLoaded) return;

        string path = "Data/succession.json";
        if (FileAccess.FileExists(path))
        {
            try
            {
                var json = FileAccess.GetFileAsString(path);
                var options = new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                _data = System.Text.Json.JsonSerializer.Deserialize<SuccessionData>(json, options) ?? new SuccessionData();
                GD.Print($"SuccessionSystem: veri yüklendi — {path}");
            }
            catch (Exception e)
            {
                GD.PrintErr($"SuccessionSystem: veri okunamadı: {e.Message}");
                _data = new SuccessionData();
            }
        }
        else
        {
            _data = new SuccessionData();
            GD.PrintErr($"SuccessionSystem: veri dosyası bulunamadı: {path}");
        }

        _config = _data.Config ?? new SuccessionConfig();
        _dataLoaded = true;
    }

    // ===== Save/Load =====

    public static SaveSystem.SuccessionSave GetSaveData()
    {
        return new SaveSystem.SuccessionSave
        {
            Candidates = _candidates.ToArray(),
            ActiveProcesses = _processes.Where(p => !p.IsCompleted).ToArray(),
            CompletedProcesses = _completedProcesses.ToArray()
        };
    }

    public static void LoadSaveData(SaveSystem.SuccessionSave data)
    {
        _candidates.Clear();
        _processes.Clear();
        _completedProcesses.Clear();

        if (data?.Candidates != null)
            _candidates.AddRange(data.Candidates);

        if (data?.ActiveProcesses != null)
            _processes.AddRange(data.ActiveProcesses);

        if (data?.CompletedProcesses != null)
            _completedProcesses.AddRange(data.CompletedProcesses);

        _initialized = true;
        GD.Print($"SuccessionSystem: state yüklendi — Aday={_candidates.Count}, Aktif süreç={_processes.Count}, Tamamlanan={_completedProcesses.Count}");
    }
}