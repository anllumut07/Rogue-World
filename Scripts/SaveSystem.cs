using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// Kaydet/Yükle merkezi sistemi (M12).
/// - user://saves/slot_1.json ... slot_10.json + auto_save.json
/// - Her slot: Version, tarih, oyuncu ülke, hız, RNG state, tüm sistem state'leri
/// - Atomik yazma: .tmp → Move (bozulma koruması)
/// - Yükleme: parse → validate → apply (başarısızsa "Kayıt yüklenemedi", oyun bozulmaz)
/// - Float/double tam hassasiyet (System.Text.Json default round-trip)
/// - Auto-save: her yıl Ocak 1 günü
/// </summary>
public static class SaveSystem
{
    private const int SaveVersion = 2; // v2: senaryo id + başlangıç tarihi eklendi (M17.1)
    private const string SavesDir = "user://saves";
    public const int MaxSlots = 10; // LoadGamePanel slot listesi için public

    private static readonly JsonSerializerOptions _jsonOpts = new()
    {
        WriteIndented = true,
        IncludeFields = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    // ===== Pending load (ana menü akışı) =====
    // Ana menüden LOAD seçilince slot buraya yazılır, sahne game.tscn'e değişir,
    // Game._Ready pending'i görüp load eder. -1 = yok, 0 = auto-save, 1-10 = slot.
    public static int PendingLoadSlot { get; set; } = -1;

    // ===== Mevcut slot (M15.3) =====
    // Oyunun yüklendiği / son kaydedildiği slot. -1 = yeni oyun (henüz slot yok),
    // 0 = auto-save, 1-10 = slot. Save paneli açılınca bu slot önseçili gelir.
    public static int CurrentSlot { get; set; } = -1;

    // ===== DTO: Kök kayıt dosyası =====
    public class SaveFile
    {
        public int Version { get; set; }
        public string GameDate { get; set; }
        public int TotalDays { get; set; }
        public string PlayerCountryId { get; set; }
        public string PlayerCountryName { get; set; }
        public int Speed { get; set; }
        public bool IsPlayerCountryLocked { get; set; }
        public ulong RngState { get; set; }
        public string SavedAt { get; set; }
        public string SlotName { get; set; } // M15.3: kullanıcı verdiği kayıt adı
        public string ScenarioId { get; set; }             // M17.1: v2 — aktif senaryo id
        public string ScenarioStartDate { get; set; }      // M17.1: v2 — senaryo başlangıç tarihi (yyyy-MM-dd)
        public CountryData[] Countries { get; set; }
        public EconomySave Economy { get; set; }
        public TechnologySave Technology { get; set; }
        public EquipmentSave Equipment { get; set; }
        public ArmySave Army { get; set; }
        public WarSave War { get; set; }
        public SupplySave Supply { get; set; } // M39.1: ikmal durumu
        public NavalInvasionSave NavalInvasion { get; set; } // M39.2: deniz invazyonu durumu
        public MoraleSave Morale { get; set; } // M39.3: ordu morali durumu
        public AirSuperioritySave AirSuperiority { get; set; } // M39.4: hava üstünlüğü durumu
        public NavalCombatSave NavalCombat { get; set; }
        public ConvoyRaidSave ConvoyRaid { get; set; } // M43.4: müttefik konvoy koruması // M43.3: deniz çatışması filo hasarı
        public CultureSave Culture { get; set; } // M44.2: il kültür/nüfus katmanı
        public ProvinceEconomySave ProvinceEconomy { get; set; } // M47.4: il ekonomi ağırlık katmanı
        public int MapViewMode { get; set; } // M46.4: harita modu (int enum)
        public string MapViewCultureHighlight { get; set; } // M46.4: kültür vurgusu
        public FormableSave Formable { get; set; } // M44.3: sürmekte olan kurgu ülke kurulumları
        public ReleasableSave Releasable { get; set; } // M44.4: ilhak/kukla kayıtları
        public RecognitionSave Recognition { get; set; } // M48.3: yeni doğan ülkelerin tanınması
        public OccupationSave Occupation { get; set; } // M49.1: savaşta ele geçirilen iller + baskı
        public OccupationComplianceSave OccupationCompliance { get; set; } // M67: uyum/işbirliği
        public AutonomySave Autonomy { get; set; } // M45.2: bağımlı özerklik seviyeleri
        public ResistanceSave Resistance { get; set; } // M45.3: il bazlı direniş durumu
        public CivilWarSave CivilWar { get; set; } // M50.1: aktif isyanlar ve patlak geçmişi
        public VictorySystem.VictorySave Victory { get; set; } // M41.2: zafer koşulu durumu
        public DiplomacySave Diplomacy { get; set; }
        public CasusBelliSave CasusBelli { get; set; } // M17A: gerekçe/ateşkes/meşruiyet
        public FocusSave Focus { get; set; }
        public EventSave Events { get; set; }
        public DecisionSave Decisions { get; set; }
        public AiSave Ai { get; set; }
        public TimeTempoSystem.TimeTempoSave TimeTempo { get; set; } // M16: zaman/tempo/ajanda
        public LeaderSave Leaders { get; set; } // M17.2: kurgusal liderler
        public Dictionary<string, string> ProvinceOwners { get; set; } // M18.5: il sahipliği (provinceId -> countryId)
        public StatisticsSystem.IndicatorsSave Statistics { get; set; } // M20.1: istatistik gösterge değerleri
        public BudgetSystem.BudgetSave Budget { get; set; } // M20.2: bütçe (vergi, harcama, borç, faiz)
        public PublicSatisfactionSystem.SatisfactionSave PublicSatisfaction { get; set; } // M20.3: grup memnuniyeti
        public CabinetSystem.CabinetSave Cabinet { get; set; } // M21.1: bakanlık atamaları (ülke -> ministryId -> ministerId)
        public LawSystem.LawSave Law { get; set; } // M22.2: aktif yasalar ve birikmiş etkilere göre indirimler
        public ParliamentSystem.ParliamentSave Parliament { get; set; } // M22.3: partiler, sandalye, veto, koalisyon, referandum
        public AutoritarianSystem.AutoritarianSave Autoritarian { get; set; } // M22.4: parti kongresi ve darbe riski
        public ElectionSystem.ElectionSave Election { get; set; } // M23.1: seçim takvimi (son seçim günü)
        public ElectionCampaignSystem.CampaignSave ElectionCampaign { get; set; } // M23.2: kampanya aksiyonları ve vaatler
        public PoliticalUnrestSystem.PoliticalUnrestSave PoliticalUnrest { get; set; } // M23.4: protesto, grev, güven oylaması, erken seçim, darbe
        public CharacterSave Character { get; set; } // M24.1: oyuncu karakteri
        public CareerSystem.CareerSave Career { get; set; } // M25.1: oyuncu kariyer durumu
        public MilitaryCareerSystem.MilitaryCareerSave MilitaryCareer { get; set; } // M25.2: asker kariyer durumu
        public EducationSystem.EducationSave Education { get; set; } // M25.3: eğitim modül durumu
        public DisasterSystem.DisasterSave Disasters { get; set; } // M26.1: afetler (aktif + geçmiş kayıt)
        public InterventionSystem.InterventionSave Interventions { get; set; } // M26.3: müdahaleler (aktif + geçmiş kayıt)
        public UnexpectedEventSystem.UnexpectedEventSave UnexpectedEvents { get; set; } // M26.4: beklenmedik olaylar (aktif + geçmiş kayıt)
        public SocialMediaSave SocialMedia { get; set; } // M28.1: gündem/tweet kayıtları
        public SocialProfileSave SocialProfile { get; set; } // M28.2: kurgusal sosyal medya profilleri
        public EspionageSystem.EspionageSave Espionage { get; set; } // M29.1: casusluk v2 — casus nitelik kayıtları
        public SettingsSystem.SettingsSave Settings { get; set; } // M13.4: ayarlar kalıcılığı (ses/ekran/oyun)
        public SpaceSystem.SpaceSave Space { get; set; } // M30.1: uzay programı — görev durumları
        public NuclearProgramSystem.NuclearSave Nuclear { get; set; } // M31.2: nükleer program aşamaları
        public OrganizationSystem.OrganizationSave Organization { get; set; } // M37: uluslararası örgüt üyeliği ve Madde 5 durumu
        public AdvisorSystem.AdvisorsSave Advisors { get; set; } // M53: danışman ekibi
        public ClimateSystem.ClimateSave Climate { get; set; } // M55: iklim, çevre ve enerji geçişi
        public MigrationSystem.MigrationSave Migration { get; set; } // M56: göç ve mülteci krizleri
        public JudiciarySystem.JudiciarySave Judiciary { get; set; } // M57.1: yargı sistemi — dava, hakim, presedens
        public ArmyMoraleSystem.ArmyMoraleSystemSave ArmyMorale { get; set; } // M58.1: ordu morali, ikmal hatları, özel kuvvetler, psikolojik savaş
        public LocalizationSystem.LocalizationSave Localization { get; set; } // M59.1: yerelleştirme — dil tercihi
        public PromiseSystem.PromiseSave Promise { get; set; } // M60.1: seçim vaatleri ve güvenilirlik
        public DebateSystem.DebateSave Debate { get; set; } // M60.2: münazara geçmişi ve basın baskısı
        public CoalitionSystem.CoalitionSave Coalition { get; set; } // M60.3: koalisyon pazarlıkları
        public OppositionSystem.OppositionSave Opposition { get; set; } // M60.4: muhalefet modu & geri dönüş
        public CommodityMarketSystem.CommodityMarketSave CommodityMarket { get; set; } // M61.1: stratejik emtia piyasası
        public BilateralTradeSystem.BilateralTradeSave BilateralTrade { get; set; } // M61.2: ikili ticaret anlaşmaları, tarifeler, ambargolar
        public TradeRouteSystem.TradeRouteSave TradeRoutes { get; set; } // M61.3: ticaret koridorları ve SeaZone entegrasyonu
        public CentralBankSystem.CentralBankSave CentralBank { get; set; } // M61.4: merkez bankası ve IMF
        public NegotiationSave Negotiation { get; set; } // M62.1: çok maddeli pazarlık masası
        public SummitSave Summit { get; set; } // M62.3: uluslararası zirveler
        public DonorSave Donor { get; set; } // M63.1: kampanya bağışçıları
        public AgingSave Aging { get; set; } // M63.2: karakter yaşlanması, sağlık & enerji
        public SuccessionSave Succession { get; set; } // M63.3: halef yetiştirme
    }

    // ===== Economy DTOs =====
    public class EconomySave
    {
        public int CurrentLaw { get; set; }
        public int ConvoyCount { get; set; }
        public BuildItemSave[] Queue { get; set; }
        public Dictionary<string, long> Stockpiles { get; set; }
        public TradeDealSave[] TradeDeals { get; set; }
    }
    public class BuildItemSave
    {
        public int Type { get; set; }
        public int PointsNeeded { get; set; }
        public int PointsDone { get; set; }
        public int AssignedFactories { get; set; }
    }
    public class TradeDealSave
    {
        public string Resource { get; set; }
        public int AmountPerDay { get; set; }
        public string ExporterId { get; set; }
        public string ExporterName { get; set; }
    }

    // ===== Technology DTOs =====
    public class TechnologySave
    {
        public string[] Researched { get; set; }
        public ActiveResearchSave[] Active { get; set; }
        public Dictionary<string, float> Modifiers { get; set; }

        // M65.2b: Doctrine XP storage — countryId -> (tree -> XP)
        public Dictionary<string, Dictionary<string, int>> DoctrineXPByTree { get; set; }
    }
    public class ActiveResearchSave
    {
        public string TechId { get; set; }
        public float ProgressDays { get; set; }
    }

    // ===== Equipment DTOs =====
    public class EquipmentSave
    {
        public int VariantCounter { get; set; }
        public EquipmentSystem.ProductionLine[] Lines { get; set; }
        public EquipmentSystem.EquipmentVariant[] Variants { get; set; }
        public Dictionary<string, long> Stocks { get; set; }
    }

    // ===== Army DTOs =====
    public class ArmySave
    {
        public int TemplateCounter { get; set; }
        public int DivisionCounter { get; set; }
        public int ArmyCounter { get; set; }
        public ArmySystem.DivisionTemplate[] Templates { get; set; }
        public ArmySystem.Division[] Divisions { get; set; }
        public ArmySystem.Army[] Armies { get; set; }
        public TrainingItemSave[] TrainingQueue { get; set; }
    }
    public class TrainingItemSave
    {
        public string Id { get; set; }
        public string TemplateId { get; set; }
        public string TemplateName { get; set; }
        public int TotalDays { get; set; }
        public int DaysLeft { get; set; }
    }

    // ===== War DTOs =====
    public class WarSave
    {
        public WarEntry[] Wars { get; set; }
        public Dictionary<string, int> WarGoalReductions { get; set; }
    }
    public class WarEntry
    {
        public string Id { get; set; }
        public string AttackerId { get; set; }
        public string DefenderId { get; set; }
        public string DefenderName { get; set; }
        public int StartDay { get; set; }
        public int EnemyDivisions { get; set; }
        public float EnemyOrgPool { get; set; }
        public float WarProgress { get; set; }
        public bool OffensiveActive { get; set; }
        public bool FrontlineStance { get; set; }
        public long PlayerCasualties { get; set; }
        public long EnemyCasualties { get; set; }
        public float PlayerOrgDamage { get; set; }
        public float EnemyOrgDamage { get; set; }
        public bool IsEnded { get; set; }
        public string EndReason { get; set; }
        // M42.1: savaş puanı durumu
        public int StartEnemyDivisions { get; set; }
        public int StartEnemyFactories { get; set; }
        public int AttackerBattlesWon { get; set; }
        public int DefenderBattlesWon { get; set; }
        public bool AttackerCapitulated { get; set; }
        public bool DefenderCapitulated { get; set; }
    }

    // ===== Supply DTOs (M39.1) =====
    public class SupplySave
    {
        public SupplyEntry[] States { get; set; }
    }
    public class SupplyEntry
    {
        public string ArmyId { get; set; }
        public string CountryId { get; set; }
        public string ProvinceId { get; set; }
        public float SupplyLevel { get; set; }
        public int DaysOutOfSupply { get; set; }
    }

    // ===== Ordu morali DTOs (M39.3) =====
    public class MoraleSave
    {
        public MoraleEntry[] States { get; set; }
    }
    public class MoraleEntry
    {
        public string ArmyId { get; set; }
        public int Morale { get; set; }
    }

    // ===== Hava üstünlüğü DTOs (M39.4) =====
    public class AirSuperioritySave
    {
        public AirSuperiorityEntry[] States { get; set; }
    }
    public class AirSuperiorityEntry
    {
        public string ArmyId { get; set; }
        public int AirSuperiority { get; set; }
    }

    // ===== Deniz çatışması DTOs (M43.3) =====
    public class NavalCombatSave
    {
        public NavalCombatEntry[] Damage { get; set; }
    }
    public class NavalCombatEntry
    {
        public string CountryId { get; set; }
        public float Damage { get; set; }
    }

    // ===== Konvoy koruması DTOs (M43.4) =====
    public class ConvoyRaidSave
    {
        public ConvoyEscortEntry[] Escorts { get; set; }
    }
    public class ConvoyEscortEntry
    {
        public string ProtectedId { get; set; }
        public string ProtectorId { get; set; }
    }

    // ===== İl kültür katmanı DTOs (M44.2) =====
    public class CultureSave
    {
        public CultureEntry[] Records { get; set; }
    }
    public class CultureEntry
    {
        public string ProvinceId { get; set; }
        public string CountryId { get; set; }
        public string Culture { get; set; }
        public long Population { get; set; }
    }

    // ===== İl ekonomi ağırlık katmanı DTOs (M47.4) =====
    public class ProvinceEconomySave
    {
        public ProvinceEconomyEntry[] Weights { get; set; }
    }
    public class ProvinceEconomyEntry
    {
        public string ProvinceId { get; set; }
        public string CountryId { get; set; }
        public float Territory { get; set; }
        public float Urban { get; set; }
        public float Coast { get; set; }
        public float ResourceW { get; set; }
        public float FactoryW { get; set; }
        public float PopulationW { get; set; }
        public int InfrastructureLevel { get; set; }
        public int Civ { get; set; }
        public int Mil { get; set; }
        public int Dock { get; set; }
        public int Oil { get; set; }
        public int Rubber { get; set; }
        public int Steel { get; set; }
        public int Aluminum { get; set; }
        public int Tungsten { get; set; }
        public int Chromium { get; set; }
        public long Population { get; set; }
    }


    // ===== Kurgu ülke kurma DTOs (M44.3) =====
    public class FormableSave
    {
        public FormablePendingEntry[] Pending { get; set; }
    }
    public class FormablePendingEntry
    {
        public string CountryId { get; set; }
        public string FormableId { get; set; }
        public float DaysElapsed { get; set; }
        public float DaysRequired { get; set; }
    }

    // ===== Bağımsız çıkarma kayıtları DTOs (M44.4) =====
    public class ReleasableSave
    {
        public ReleasableSubjectEntry[] Subjects { get; set; }
        public ReleasableDemandEntry[] Demands { get; set; } // M48.2
    }
    public class ReleasableDemandEntry
    {
        public string CountryId { get; set; }
        public string OverlordId { get; set; }
        public long FirstRaisedDay { get; set; }
        public long LastRaisedDay { get; set; }
        public int RaiseCount { get; set; }
        public long LastResponseDay { get; set; }
        public int ResponseCount { get; set; }
        public string LastResponse { get; set; }
        public bool Open { get; set; }
        public bool SelfResolved { get; set; }
    }
    public class ReleasableSubjectEntry
    {
        public string CountryId { get; set; }
        public string OverlordId { get; set; }
        public bool IsPuppet { get; set; }
        public string[] ProvinceIds { get; set; }
        public int FactoriesTaken { get; set; }
        public int CivTaken { get; set; }
        public int MilTaken { get; set; }
        public int DockTaken { get; set; }
    }

    // ===== Tanınma DTOs (M48.3) =====
    public class RecognitionSave
    {
        public RecognitionBirthEntry[] Births { get; set; }
        public string[] Recognitions { get; set; }
    }
    public class RecognitionBirthEntry
    {
        public string CountryId { get; set; }
        public string ParentId { get; set; }
        public long BirthDay { get; set; }
        public string Reason { get; set; }
    }

    // ===== İl işgali DTOs (M49.1) =====
    public class OccupationSave
    {
        public OccupationEntry[] Occupied { get; set; }
        public OccupationPressureEntry[] Pressures { get; set; }
    }
    public class OccupationEntry
    {
        public string ProvinceId { get; set; }
        public string OccupierId { get; set; }
        public string PreWarOwnerId { get; set; }
        public string WarKey { get; set; }
        public long Day { get; set; }
        // M49.3: kısmi çıkarım — işgalcinin kullanamadığı kapasite (yükleme
        // sonrası dünya toplamının korunması için kayda yazılır)
        public int DisruptedCiv { get; set; }
        public int DisruptedMil { get; set; }
        public int DisruptedDock { get; set; }
        public int DisruptedOil { get; set; }
        public int DisruptedRubber { get; set; }
        public int DisruptedSteel { get; set; }
        public int DisruptedAluminum { get; set; }
        public int DisruptedTungsten { get; set; }
        public int DisruptedChromium { get; set; }
        public long DisruptedPopulation { get; set; }

        // M67: Compliance (Uyum) & Collaboration (İşbirliği)
        public double Compliance { get; set; }
        public double Collaboration { get; set; }
        public long LastComplianceTick { get; set; }
        public long LastCollaborationTick { get; set; }
    }
    public class OccupationPressureEntry
    {
        public string WarKey { get; set; }
        public double Attacker { get; set; }
        public double Defender { get; set; }
        public long Day { get; set; }
    }

    // ===== M67: Occupation Compliance & Collaboration DTOs =====
    public class OccupationComplianceSave
    {
        public OccupationComplianceEntry[] Entries { get; set; }
    }
    public class OccupationComplianceEntry
    {
        public string ProvinceId { get; set; }
        public string OccupierId { get; set; }
        public string PreWarOwnerId { get; set; }
        public double Compliance { get; set; }
        public double Collaboration { get; set; }
        public long LastComplianceTick { get; set; }
        public long LastCollaborationTick { get; set; }
    }

    // ===== Özerklik DTOs (M45.2) =====
    public class AutonomySave
    {
        public AutonomySubjectEntry[] Subjects { get; set; }
    }
    public class AutonomySubjectEntry
    {
        public string CountryId { get; set; }
        public string OverlordId { get; set; }
        public double Level { get; set; }
        public long LastChangeDay { get; set; }
        public int GrantCount { get; set; }
        public int RevokeCount { get; set; }
        public double LastDailyDrift { get; set; }
    }

    // ===== Direniş DTOs (M45.3) =====
    public class ResistanceSave
    {
        public ResistanceEntry[] Entries { get; set; }
    }
    public class ResistanceEntry
    {
        public string CountryId { get; set; }
        public string OverlordId { get; set; }
        public double Accumulated { get; set; }
        public double LastDailyRate { get; set; }
        public int StrikeCount { get; set; }
        public string LastStrikeProvinceId { get; set; }
        // M49.3: işgal direnci (bağımlılık zincirinden bağımsız)
        public bool IsOccupied { get; set; }
        public int OccupiedDays { get; set; }
        public double OccupationRate { get; set; }
    }

    // ===== İç çatışma DTOs (M50.1) =====
    public class CivilWarSave
    {
        public CivilWarEntry[] Rebellions { get; set; }
        public CivilWarOutbreakDay[] LastOutbreak { get; set; }
    }
    public class CivilWarEntry
    {
        public string CountryId { get; set; }
        public long StartDay { get; set; }
        public string RebelCulture { get; set; }
        public string[] Provinces { get; set; }
        public string RebelCountryId { get; set; }
        public string RebelCountryName { get; set; }
        public bool CountrySpawned { get; set; }
        public long SpawnDay { get; set; }
        // M50.3: yayılım/yatışma geçmişi — özet hash'ine girer.
        public int JoinedCount { get; set; }
        public int LeftCount { get; set; }
    }
    public class CivilWarOutbreakDay
    {
        public string CountryId { get; set; }
        public long Day { get; set; }
    }


    // ===== Deniz invazyonu DTOs (M39.2) =====
    public class NavalInvasionSave
    {
        public NavalInvasionEntry[] Invasions { get; set; }
    }
    public class NavalInvasionEntry
    {
        public string Id { get; set; }
        public string NavyId { get; set; }
        public string OriginProvinceId { get; set; }
        public string TargetProvinceId { get; set; }
        public string[] DivisionIds { get; set; }
        public int DaysRemaining { get; set; }
        public int TotalDays { get; set; }
        public int State { get; set; } // NavalInvasionSystem.InvasionState (int)
    }

    // ===== Diplomacy DTOs =====
    public class DiplomacySave
    {
        public float WorldTension { get; set; }
        public DiplomacySystem.Faction[] Factions { get; set; }
        public DiplomacySystem.Relation[] Relations { get; set; }
        public DiplomacySystem.Guarantee[] Guarantees { get; set; }
        public string[] NonAggressionPacts { get; set; }
        public string[] MilitaryAccess { get; set; }
        public string[] NavalAccess { get; set; }
        public DiplomacySystem.DiplomacyMeeting[] Meetings { get; set; } // M27.1: görüşma geçmişi
        public DiplomacySystem.Agreement[] Agreements { get; set; }       // M27.2: anlaşma geçmişi
        public DiplomacySystem.PressEvent[] PressEvents { get; set; }      // M27.3: basın etkinliği geçmişi
        public DiplomacySystem.Sanction[] Sanctions { get; set; }          // M27.4: yaptirim geçmişi
    }

    // ===== Casus Belli DTOs (M17A) =====
    public class CasusBelliSave
    {
        public CasusBelliJustificationSave[] Justifications { get; set; }
        public CasusBelliTruceSave[] Truces { get; set; }
        public Dictionary<string, float> Legitimacy { get; set; }
    }
    public class CasusBelliJustificationSave
    {
        public string CountryId { get; set; }
        public string TargetId { get; set; }
        public string TypeId { get; set; }
        public int BuildDaysLeft { get; set; }
        public bool IsAutomatic { get; set; }
        public bool Exposed { get; set; }
        public int UltimatumDaysLeft { get; set; }
        public bool IsConsumed { get; set; }
    }
    public class CasusBelliTruceSave
    {
        public string Key { get; set; }
        public int EndDay { get; set; }
    }

    // ===== Focus DTOs =====
    public class FocusSave
    {
        public CountryFocusStateSave[] States { get; set; }
        // M68.1: FocusRewards verisi
        public FocusSystem.FocusRewardsSaveData Rewards { get; set; }
    }
    public class CountryFocusStateSave
    {
        public string CountryId { get; set; }
        public string[] Completed { get; set; }
        public string ActiveId { get; set; }
        public int ActiveDays { get; set; }
        public bool AiExhausted { get; set; }
    }

    // ===== Event DTOs =====
    public class EventSave
    {
        public CountryEventStateSave[] States { get; set; }
    }

    // ===== M28.1: Sosyal Medya / Gündem DTO =====
    public class SocialMediaSave
    {
        public SocialMediaSystem.Tweet[] Tweets { get; set; }
    }

    // ===== M28.2: Kurgusal Sosyal Medya Profili DTO =====
    public class SocialProfileSave
    {
        public SocialProfileSystem.SocialProfile[] Profiles { get; set; }
    }

    public class CountryEventStateSave
    {
        public string CountryId { get; set; }
        public string[] FiredEventIds { get; set; }
        public string[] CompletedEventIds { get; set; }
    }

    // ===== Decision DTOs =====
    public class DecisionSave
    {
        public CountryDecisionStateSave[] States { get; set; }
    }
    public class CountryDecisionStateSave
    {
        public string CountryId { get; set; }
        public ActiveDecisionSave[] Active { get; set; }
        public Dictionary<string, int> Cooldowns { get; set; }
        public string[] Completed { get; set; }
    }
    public class ActiveDecisionSave
    {
        public string DecisionId { get; set; }
        public int DaysElapsed { get; set; }
        public int TotalDays { get; set; }
    }

    // ===== AI DTOs =====
    public class AiSave
    {
        public AiStateSave[] States { get; set; }
        public string[] AiCountryIds { get; set; }
        public int Cursor { get; set; }
    }
    public class AiStateSave
    {
        public string CountryId { get; set; }
        public int BuildType { get; set; }
        public int BuildPoints { get; set; }
        public float ResearchProgress { get; set; }
        public int ResearchCompleted { get; set; }
        public int Divisions { get; set; }
        public int TrainingDaysLeft { get; set; }
        public int DivisionsInTraining { get; set; }
        public string FactionId { get; set; }
        public int LastDecisionDay { get; set; }
        public int LastMoveDay { get; set; } // M19.8: AI ordusu hareket cooldown'u
        public int LastPeaceDay { get; set; } // M42.4: AI barış değerlendirme cooldown'u
        public int LastFormableDay { get; set; } // M48.1: ulus kurma değerlendirme cooldown'u
        public int LastDoctrineUnlockDay { get; set; } // M65.2b-2: AI doktrin kilit açma cooldown'u
        public bool AiExhausted { get; set; }
    }

    // ===== Leader DTOs (M17.2) =====
    public class LeaderSave
    {
        public LeaderSystem.Leader[] Leaders { get; set; }
    }

    // ===== Character DTOs (M24.1) =====
    public class CharacterSave
    {
        public string Id { get; set; }
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public int Age { get; set; }
        public string Gender { get; set; }
        public string BirthCountryId { get; set; }
        public string CultureKey { get; set; }
        public string Background { get; set; }
        public int Diplomacy { get; set; }
        public int Administration { get; set; }
        public int Intelligence { get; set; }
        public int Charisma { get; set; }
        public int Military { get; set; }
        public int Economy { get; set; }
        public int Law { get; set; }
        public string[] Traits { get; set; }
        public string SkinTone { get; set; }
        public string HairColor { get; set; }
        public string ClothingStyle { get; set; }
        public int Health { get; set; }
        public string SpouseId { get; set; } = "";
        public bool IsMarried { get; set; }
        // M25.4: aday olma kriterleri alanları
        public string PartyId { get; set; } = "";
        public int Recognition { get; set; }
        public int Reputation { get; set; }
        public bool HasCriminalRecord { get; set; }
    }

    // ===== M63.2: Character Aging DTOs =====
    public class AgingSave
    {
        public HealthStateEntry[] HealthStates { get; set; }
    }

    public class HealthStateEntry
    {
        public string CountryId { get; set; }
        public CharacterAgingSystem.HealthState State { get; set; }
    }

    // ===== M63.3: Succession DTOs =====
    public class SuccessionSave
    {
        public SuccessionSystem.HeirCandidate[] Candidates { get; set; }
        public SuccessionSystem.SuccessionProcess[] ActiveProcesses { get; set; }
        public SuccessionSystem.SuccessionProcess[] CompletedProcesses { get; set; }
    }

    // ===== Yardımcı: Dosya yolları =====
    private static string SlotPath(int slot, bool auto = false)
    {
        if (auto) return $"{SavesDir}/auto_save.json";
        if (slot < 1 || slot > MaxSlots) throw new ArgumentOutOfRangeException(nameof(slot), "Slot 1-10");
        return $"{SavesDir}/slot_{slot}.json";
    }

    private static string Globalized(string path) => ProjectSettings.GlobalizePath(path);

    private static void EnsureSavesDir()
    {
        var dir = Globalized(SavesDir);
        if (!Directory.Exists(dir))
            Directory.CreateDirectory(dir);
    }

    // ===== KAYDET =====
    public static void SaveGame(int slot, string slotName = null)
    {
        if (!GameManager.IsAvailable || !GameManager.Instance.HasPlayer)
        {
            GD.PrintErr("[SaveSystem] Kaydet başarısız: oyuncu ülke seçmemiş");
            return;
        }
        if (slot < 1 || slot > MaxSlots)
        {
            GD.PrintErr($"[SaveSystem] Kaydet başarısız: geçersiz slot {slot} (1-10)");
            return;
        }
        WriteSave(SlotPath(slot), $"slot {slot}", slotName);
        CurrentSlot = slot; // M15.3: son kaydedilen slot
    }

    // Auto-save (Ocak 1 günü çağrılır) — slot yerine auto_save.json kullanır
    public static void AutoSave()
    {
        if (!GameManager.IsAvailable || !GameManager.Instance.HasPlayer) return;
        WriteSave(SlotPath(0, auto: true), "auto-save", "Auto Save");
        CurrentSlot = 0;
    }

    // M15.3: Kayıt silme (slot 0 = auto, 1-10 = slot). UI onay penceresiyle çağırır.
    public static void DeleteSave(int slot)
    {
        string path = Globalized(SlotPath(slot, auto: slot == 0));
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
                GD.Print($"[SaveSystem] Kayıt silindi: {(slot == 0 ? "auto-save" : $"slot {slot}")}");
            }
        }
        catch (Exception e)
        {
            GD.PrintErr($"[SaveSystem] Silme HATA: {e.Message}");
        }
    }

    private static void WriteSave(string relPath, string label, string slotName = null)
    {
        var gm = GameManager.Instance;

        // Açık EventPopup varsa callback OLMAKSIZIN kapat — seçenekler uygulanmasın,
        // kayıt sırasında state değişmesin
        if (EventPopup.IsOpen)
            EventPopup.ForceCloseForLoad();

        var save = new SaveFile
        {
            Version = SaveVersion,
            GameDate = gm.CurrentDate.ToString("yyyy-MM-dd"),
            TotalDays = gm.TotalDays,
            PlayerCountryId = gm.PlayerCountryId,
            PlayerCountryName = gm.PlayerCountryData?.Name ?? gm.PlayerCountryId,
            Speed = gm.Speed,
            IsPlayerCountryLocked = gm.IsPlayerCountryLocked,
            RngState = DeterministicRNG.GetState(),
            SavedAt = DateTime.UtcNow.ToString("o"),
            SlotName = slotName, // M15.3: kullanıcı adı (null → UI varsayılan üretir)
            ScenarioId = ScenarioSystem.ActiveId, // M17.1: v2 alan
            ScenarioStartDate = ScenarioSystem.ActiveStartDate.ToString("yyyy-MM-dd"), // M17.1
            Countries = CountryDatabase.All().ToArray(),
            Economy = EconomySystem.GetSaveData(),
            Technology = TechnologySystem.GetSaveData(),
            Equipment = EquipmentSystem.GetSaveData(),
            Army = ArmySystem.GetSaveData(),
            War = WarSystem.GetSaveData(),
            Supply = SupplySystem.GetSaveData(), // M39.1: ikmal durumu
            NavalInvasion = NavalInvasionSystem.GetSaveData(), // M39.2: deniz invazyonu durumu
            Morale = MoraleSystem.GetSaveData(), // M39.3: ordu morali durumu
            AirSuperiority = AirSuperioritySystem.GetSaveData(), // M39.4: hava üstünlüğü durumu
            NavalCombat = NavalCombatSystem.GetSaveData(),
            ConvoyRaid = ConvoyRaidSystem.GetSaveData(), // M43.4: müttefik konvoy koruması // M43.3: deniz çatışması filo hasarı
            Culture = ProvinceCultureSystem.GetSaveData(), // M44.2: il kültür/nüfus katmanı
            ProvinceEconomy = ProvinceEconomySystem.GetSaveData(), // M47.4: il ekonomi ağırlık katmanı
            MapViewMode = WorldMap.Instance != null ? (int)WorldMap.Instance.CurrentMapMode : 0,
            MapViewCultureHighlight = WorldMap.Instance?.CultureHighlight ?? "",
            Formable = FormableSystem.GetSaveData(), // M44.3: sürmekte olan kurgu ülke kurulumları
            Releasable = ReleasableSystem.GetSaveData(), // M44.4: ilhak/kukla kayıtları
            Recognition = RecognitionSystem.GetSaveData(), // M48.3: tanınma kayıtları
            Occupation = OccupationSystem.GetSaveData(), // M49.1: işgal kayıtları + baskı
            OccupationCompliance = OccupationSystem.GetComplianceSaveData(), // M67: uyum/işbirliği
            Autonomy = AutonomySystem.GetSaveData(), // M45.2: özerklik seviyeleri
            Resistance = ResistanceSystem.GetSaveData(), // M45.3: direniş durumu
            CivilWar = CivilWarSystem.GetSaveData(), // M50.1: isyan durumu
            Victory = VictorySystem.GetSaveData(), // M41.2: zafer koşulu durumu
            Diplomacy = DiplomacySystem.GetSaveData(),
            CasusBelli = CasusBelliSystem.GetSaveData(),
            Focus = FocusSystem.GetSaveData(),
            Events = EventSystem.GetSaveData(),
            Decisions = DecisionSystem.GetSaveData(),
            Ai = CountryAI.GetSaveData(),
            TimeTempo = TimeTempoSystem.GetSaveData(), // M16
            Leaders = LeaderSystem.GetSaveData(), // M17.2: kurgusal liderler
            ProvinceOwners = ProvinceOwnershipSystem.GetSaveData(), // M18.5: il sahipliği
            Statistics = StatisticsSystem.GetSaveData(), // M20.1: istatistik gösterge değerleri
            Budget = BudgetSystem.GetSaveData(), // M20.2: bütçe (vergi, harcama, borç, faiz)
            PublicSatisfaction = PublicSatisfactionSystem.GetSaveData(), // M20.3: grup memnuniyeti
            Cabinet = CabinetSystem.GetSaveData(), // M21.1: bakanlık atamaları
            Law = LawSystem.GetSaveData(), // M22.2: aktif yasalar ve birikmiş etkilere göre indirimler
            Parliament = ParliamentSystem.GetSaveData(), // M22.3: partiler, sandalye, veto, koalisyon, referandum
            Autoritarian = AutoritarianSystem.GetSaveData(), // M22.4: parti Kongresi ve darbe riski
            Election = ElectionSystem.GetSaveData(), // M23.1: seçim takvimi
            ElectionCampaign = ElectionCampaignSystem.GetSaveData(), // M23.2: kampanya aksiyonları ve vaatler
            PoliticalUnrest = PoliticalUnrestSystem.GetSaveData(), // M23.4: protesto, grev, güven oylaması, erken seçim, darbe
            Character = CharacterSaveFrom(gm.PlayerCharacter), // M24.1: oyuncu karakteri
            Career = CareerSystem.GetSaveData(), // M25.1: oyuncu kariyer durumu
            MilitaryCareer = MilitaryCareerSystem.GetSaveData(), // M25.2: asker kariyer durumu
            Education = EducationSystem.GetSaveData(), // M25.3: eğitim modül durumu
            Disasters = DisasterSystem.GetSaveData(), // M26.1: afetler (aktif + geçmiş kayıt)
            Interventions = InterventionSystem.GetSaveData(), // M26.3: müdahaleler (aktif + geçmiş kayıt)
            UnexpectedEvents = UnexpectedEventSystem.GetSaveData(), // M26.4: beklenmedik olaylar (aktif + geçmiş kayıt)
            SocialMedia = SocialMediaSystem.GetSaveData(), // M28.1: gündem/tweet kayıtları
            SocialProfile = SocialProfileSystem.GetSaveData(), // M28.2: kurgusal sosyal medya profilleri
            Espionage = EspionageSystem.GetSaveData(), // M29.1: casusluk v2 — casus nitelik kayıtları
            Settings = SettingsSystem.GetSaveData(), // M13.4: ayarlar kalıcılığı
            Space = SpaceSystem.GetSaveData(), // M30.1: uzay programı — görev durumları
            Nuclear = NuclearProgramSystem.GetSaveData(), // M31.2: nükleer program aşamaları
            Organization = OrganizationSystem.GetSaveData(), // M37: uluslararası örgüt üyeliği ve Madde 5 durumu
            Advisors = AdvisorSystem.GetSaveData(), // M53: danışman ekibi
            Climate = ClimateSystem.GetSaveData(), // M55: iklim, çevre ve enerji geçişi
            Migration = MigrationSystem.GetSaveData(), // M56: göç ve mülteci krizleri
            Judiciary = JudiciarySystem.GetSaveData(), // M57.1: yargı sistemi — dava, hakim, presedens
            ArmyMorale = ArmyMoraleSystem.GetSaveData(), // M58.1: ordu morali, ikmal hatları, özel kuvvetler, psikolojik savaş
            Promise = PromiseSystem.GetSaveData(), // M60.1: seçim vaatleri ve güvenilirlik
            Debate = DebateSystem.GetSaveData(), // M60.2: münazara geçmişi ve basın baskısı
            Coalition = CoalitionSystem.GetSaveData(), // M60.3: koalisyon pazarlıkları
            Opposition = OppositionSystem.GetSaveData(), // M60.4: muhalefet modu & geri dönüş
            CommodityMarket = CommodityMarketSystem.GetSaveData(), // M61.1: stratejik emtia piyasası
            BilateralTrade = BilateralTradeSystem.GetSaveData(), // M61.2: ikili ticaret anlaşmaları, tarifeler, ambargolar
            TradeRoutes = TradeRouteSystem.GetSaveData(), // M61.3: ticaret koridorları ve SeaZone entegrasyonu
            CentralBank = CentralBankSystem.GetSaveData(), // M61.4: merkez bankası ve IMF
            Negotiation = NegotiationSystem.GetSaveData(), // M62.1: çok maddeli pazarlık masası
            Summit = SummitSystem.GetSaveData(), // M62.3: uluslararası zirveler
            Donor = DonorSystem.GetSaveData(), // M63.1: kampanya bağışçıları
            Aging = CharacterAgingSystem.GetSaveData(), // M63.2: karakter yaşlanması, sağlık & enerji
            Succession = SuccessionSystem.GetSaveData(), // M63.3: halef yetiştirme
        };

        EnsureSavesDir();
        string dstPath = Globalized(relPath);
        string tmpPath = dstPath + ".tmp";

        try
        {
            string json = JsonSerializer.Serialize(save, _jsonOpts);
            File.WriteAllText(tmpPath, json);
            File.Move(tmpPath, dstPath, true);
            GD.Print($"[SaveSystem] Oyun kaydedildi: {label} → {dstPath} ({new FileInfo(dstPath).Length:N0} byte)");
        }
        catch (Exception e)
        {
            GD.PrintErr($"[SaveSystem] Kaydetme HATA ({label}): {e.Message}");
            try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
        }
    }

    // ===== YÜKLE =====
    public static bool LoadGame(int slot)
    {
        bool ok = LoadGameInternal(SlotPath(slot), $"slot {slot}");
        if (ok) CurrentSlot = slot; // M15.3: son yüklenen slot
        return ok;
    }

    public static bool LoadAutoSave()
    {
        bool ok = LoadGameInternal(SlotPath(0, auto: true), "auto-save");
        if (ok) CurrentSlot = 0;
        return ok;
    }

    // M12 doğrulama testi (--save-load-test): slot 1-10'a dokunmadan ayrı dosyaya
    // kaydeder — normal oyunda asla çağrılmaz, Load menüsünde görünmez.
    private const string TestFileName = "test_save.json";
    public static void SaveTestFile() => WriteSave($"{SavesDir}/{TestFileName}", "test_save");
    public static bool LoadTestFile() => LoadGameInternal($"{SavesDir}/{TestFileName}", "test_save");
    public static void DeleteTestFile()
    {
        try { File.Delete(Globalized($"{SavesDir}/{TestFileName}")); } catch { }
    }

    private static bool LoadGameInternal(string relPath, string sourceLabel)
    {
        string path = Globalized(relPath);

        // Parse & validate
        SaveFile save;
        try
        {
            if (!File.Exists(path))
            {
                GD.PrintErr($"[SaveSystem] Yükleme başarısız: {sourceLabel} dosyası yok ({path})");
                return false;
            }

            string json = File.ReadAllText(path);
            save = JsonSerializer.Deserialize<SaveFile>(json, _jsonOpts);
            if (save == null) throw new InvalidDataException("JSON boş/null");

            // M17.1: Sürüm kontrolü — v1 kayıtları modern_world olarak kabul et, v2 için senaryo doğrula
            if (save.Version < 1 || save.Version > SaveVersion)
            {
                GD.PrintErr($"[SaveSystem] Yükleme başarısız: sürüm uyumsuz — kayıt v{save.Version}, oyun v{SaveVersion}");
                return false;
            }
        }
        catch (Exception e)
        {
            GD.PrintErr($"[SaveSystem] Yükleme başarısız (parse): {sourceLabel} — {e.Message}");
            return false;
        }

        // M17.1: Aktif senaryoyu kaydedene göre ayarla (v1 kayıtlarda ScenarioId yok → modern_world)
        string scenarioId = save.Version >= 2 && !string.IsNullOrEmpty(save.ScenarioId) ? save.ScenarioId : "modern_world";
        if (!ScenarioSystem.SetActive(scenarioId))
        {
            GD.PrintErr($"[SaveSystem] Yükleme başarısız: senaryo bulunamadı: {scenarioId}");
            return false;
        }

        // Apply
        try
        {
            // 0) Açık popup'ı kapat (callback olmadan)
            if (EventPopup.IsOpen)
                EventPopup.ForceCloseForLoad();

            // 1) CountryDatabase önce — her sistem CountryData referansı üzerine kurulu
            CountryDatabase.LoadSaveData(save.Countries);

            // 2) GameManager çekirdek state (tarih, oyuncu ülke, kilit, hız)
            GameManager.Instance.ApplyLoadedState(
                DateTime.Parse(save.GameDate),
                save.TotalDays,
                save.PlayerCountryId
            );
            GameManager.Instance.ApplyLoadedRuntime(save.Speed, save.IsPlayerCountryLocked);

            // 3) RNG state
            DeterministicRNG.LoadState(save.RngState);

            // 4) Sistemler
            EconomySystem.LoadSaveData(save.Economy);
            TechnologySystem.LoadSaveData(save.Technology);
            EquipmentSystem.LoadSaveData(save.Equipment);
            ArmySystem.LoadSaveData(save.Army);
            WarSystem.LoadSaveData(save.War);
            SupplySystem.LoadSaveData(save.Supply); // M39.1: ikmal durumu
            NavalInvasionSystem.LoadSaveData(save.NavalInvasion); // M39.2: deniz invazyonu durumu
            MoraleSystem.LoadSaveData(save.Morale); // M39.3: ordu morali durumu
            AirSuperioritySystem.LoadSaveData(save.AirSuperiority);
            NavalCombatSystem.LoadSaveData(save.NavalCombat);
            ConvoyRaidSystem.LoadSaveData(save.ConvoyRaid); // M43.4: müttefik konvoy koruması // M43.3: deniz çatışması filo hasarı // M39.4: hava üstünlüğü durumu
            if (save.Culture != null)
                ProvinceCultureSystem.LoadSaveData(save.Culture); // M44.2: il kültür/nüfus katmanı

            // M47.4: il ekonomi ağırlık katmanı — harmanlanmış payla birlikte yüklenir.
            // Kayıt yoksa (eski kayıt) ağırlıklar CountryData'dan yeniden türetilir.
            if (save.ProvinceEconomy != null)
                ProvinceEconomySystem.LoadSaveData(save.ProvinceEconomy);

            // M46.4: harita görünümü — harita düğümü sahne kurulmadan önce yüklenirse
            // durum WorldMap'te bekler, WorldMap._Ready onu alır. Harita zaten
            // açıksa (headless test) anında uygulanır.
            if (WorldMap.Instance != null)
            {
                WorldMap.Instance.CurrentMapMode = (WorldMap.MapMode)save.MapViewMode;
                WorldMap.Instance.CultureHighlight = save.MapViewCultureHighlight;
                WorldMap.Instance.ApplyMapViewState();
            }
            if (save.Formable != null)
                FormableSystem.LoadSaveData(save.Formable); // M44.3: sürmekte olan kurgu ülke kurulumları
            if (save.Releasable != null)
                ReleasableSystem.LoadSaveData(save.Releasable); // M44.4: ilhak/kukla kayıtları
                RecognitionSystem.LoadSaveData(save.Recognition); // M48.3: tanınma kayıtları
                OccupationSystem.LoadSaveData(save.Occupation); // M49.1: işgal + baskı durumu
                if (save.OccupationCompliance != null)
                    OccupationSystem.LoadComplianceSaveData(save.OccupationCompliance); // M67: uyum/işbirliği
                AutonomySystem.LoadSaveData(save.Autonomy); // M45.2: özerklik seviyeleri
                ResistanceSystem.LoadSaveData(save.Resistance); // M45.3: direniş durumu
            CivilWarSystem.LoadSaveData(save.CivilWar); // M50.1: isyan durumu
            VictorySystem.ApplySave(save.Victory); // M41.2: zafer koşulu durumu
            DiplomacySystem.LoadSaveData(save.Diplomacy);
            CasusBelliSystem.LoadSaveData(save.CasusBelli);
            FocusSystem.LoadSaveData(save.Focus);
            EventSystem.LoadSaveData(save.Events);
            DecisionSystem.LoadSaveData(save.Decisions);
            CountryAI.LoadSaveData(save.Ai);
            TimeTempoSystem.LoadSaveData(save.TimeTempo); // M16: ajanda/aylık rapor
            LeaderSystem.LoadSaveData(save.Leaders); // M17.2: kurgusal liderler
            ProvinceOwnershipSystem.LoadSaveData(save.ProvinceOwners); // M18.5: il sahipliği
            StatisticsSystem.LoadSaveData(save.Statistics); // M20.1: istatistik gösterge değerleri
            BudgetSystem.LoadSaveData(save.Budget); // M20.2: bütçe (vergi, harcama, borç, faiz)
            PublicSatisfactionSystem.LoadSaveData(save.PublicSatisfaction); // M20.3: grup memnuniyeti
            CabinetSystem.LoadSaveData(save.Cabinet); // M21.1: bakanlık atamaları
            LawSystem.LoadSaveData(save.Law); // M22.2: aktif yasalar ve birikmiş etkilere göre indirimler

            // M57.1: Yargı Sistemi — dava, hakim, presedens
            if (save.Judiciary != null)
                JudiciarySystem.LoadSaveData(save.Judiciary);
            else
                JudiciarySystem.ResetForNewGame(); // Eski kayıtlarda judiciary yoksa yeni başlat

            // M58.1: Ordu Morali ve İkmal Hatları Sistemi — morale, veteränlık, ikmal hatları, özel kuvvetler, psikolojik savaş
            if (save.ArmyMorale != null)
                ArmyMoraleSystem.LoadSaveData(save.ArmyMorale);
            else
                ArmyMoraleSystem.ResetForNewGame(); // Eski kayıtlarda army morale yoksa yeni başlat

            // M59.1: Yerelleştirme Sistemi — TR/EN dil desteği
            if (save.Localization != null)
                LocalizationSystem.LoadSaveData(save.Localization);
            else
                LocalizationSystem.ResetForNewGame(); // Eski kayıtlarda localization yoksa yeni başlat

            ParliamentSystem.LoadSaveData(save.Parliament); // M22.3: partiler, sandalye, veto, koalisyon, referandum
            AutoritarianSystem.LoadSaveData(save.Autoritarian); // M22.4: parti Kongresi ve darbe riski
            ElectionSystem.LoadSaveData(save.Election); // M23.1: seçim takvimi
            ElectionCampaignSystem.LoadSaveData(save.ElectionCampaign); // M23.2: kampanya aksiyonları ve vaatler
            PoliticalUnrestSystem.LoadSaveData(save.PoliticalUnrest); // M23.4: protesto, grev, güven oylaması, erken seçim, darbe

            // M24.1: oyuncu karakteri — kayıtta varsa geri yüklenir
            if (save.Character != null)
            {
                var character = CharacterSaveTo(save.Character);
                GameManager.Instance.SetCharacter(character);
                GD.Print($"[SaveSystem] Oyuncu karakteri yüklendi: {character.FullName} (köken={character.Background}, yaş={character.Age})");
            }

            // M25.1: oyuncu kariyer durumu — kayıtta varsa geri yüklenir
            CareerSystem.LoadSaveData(save.Career);

            // M25.2: asker kariyer durumu — kayıtta varsa geri yüklenir
            MilitaryCareerSystem.LoadSaveData(save.MilitaryCareer);

            // M25.3: eğitim modül durumu — kayıtta varsa geri yüklenir
            EducationSystem.LoadSaveData(save.Education);

            // M26.1: afetler — kayıtta varsa geri yüklenir
            DisasterSystem.LoadSaveData(save.Disasters);

            // M26.3: müdahaleler — kayıtta varsa geri yüklenir
            InterventionSystem.LoadSaveData(save.Interventions);

            // M26.4: beklenmedik olaylar — kayıtta varsa geri yüklenir
            UnexpectedEventSystem.LoadSaveData(save.UnexpectedEvents);

            // M28.1: gündem/tweet kayıtları — kayıtta varsa geri yüklenir
            SocialMediaSystem.LoadSaveData(save.SocialMedia);

            // M28.2: kurgusal sosyal medya profilleri — kayıtta varsa geri yüklenir
            SocialProfileSystem.LoadSaveData(save.SocialProfile);

            // M29.1: casusluk v2 — casus nitelik kayıtları — kayıtta varsa geri yüklenir
            EspionageSystem.LoadSaveData(save.Espionage);

            // M13.4: ayarlar kalıcılığı — kayıtta varsa geri yüklenir
            SettingsSystem.LoadSaveData(save.Settings);

            // M30.1: uzay programı — görev durumları — kayıtta varsa geri yüklenir
            SpaceSystem.LoadSaveData(save.Space);

            // M31.2: nükleer program — aşama durumu — kayıtta varsa geri yüklenir
            NuclearProgramSystem.LoadSaveData(save.Nuclear);

            // M37: uluslararası örgüt — üyelik ve Madde 5 durumu — kayıtta varsa geri yüklenir
            OrganizationSystem.LoadSaveData(save.Organization);

            // M53: danışman ekibi — kayıtta varsa geri yüklenir
            if (save.Advisors != null)
                AdvisorSystem.LoadSaveData(save.Advisors);

            // M55: iklim sistemi — kayıtta varsa geri yüklenir
            if (save.Climate != null)
                ClimateSystem.LoadSaveData(save.Climate);

            // M56: göç ve mülteci krizleri — kayıtta varsa geri yüklenir
            if (save.Migration != null)
                MigrationSystem.LoadSaveData(save.Migration);

            // M60.1: seçim vaatleri ve güvenilirlik — kayıtta varsa geri yüklenir
            if (save.Promise != null)
                PromiseSystem.LoadSaveData(save.Promise);

            // M60.2: münazara geçmişi ve basın baskısı — kayıtta varsa geri yüklenir
            if (save.Debate != null)
                DebateSystem.LoadSaveData(save.Debate);

            // M60.3: koalisyon pazarlıkları — kayıtta varsa geri yüklenir
            if (save.Coalition != null)
                CoalitionSystem.LoadSaveData(save.Coalition);

            // M60.4: muhalefet modu & geri dönüş — kayıtta varsa geri yüklenir
            if (save.Opposition != null)
                OppositionSystem.LoadSaveData(save.Opposition);

            // M61.1: stratejik emtia piyasası — kayıtta varsa geri yüklenir
            if (save.CommodityMarket != null)
                CommodityMarketSystem.LoadSaveData(save.CommodityMarket);

            // M61.2: ikili ticaret anlaşmaları, tarifeler, ambargolar — kayıtta varsa geri yüklenir
            if (save.BilateralTrade != null)
                BilateralTradeSystem.LoadSaveData(save.BilateralTrade);

            // M61.3: ticaret koridorları ve SeaZone entegrasyonu — kayıtta varsa geri yüklenir
            if (save.TradeRoutes != null)
                TradeRouteSystem.LoadSaveData(save.TradeRoutes);

            // M61.4: merkez bankası ve IMF — kayıtta varsa geri yüklenir
            if (save.CentralBank != null)
                CentralBankSystem.LoadSaveData(save.CentralBank);

            // M62.1: çok maddeli pazarlık masası — kayıtta varsa geri yüklenir
            if (save.Negotiation != null)
                NegotiationSystem.LoadSaveData(save.Negotiation);

            // M62.3: uluslararası zirveler — kayıtta varsa geri yüklenir
            if (save.Summit != null)
                SummitSystem.LoadSaveData(save.Summit);

            // M63.1: kampanya bağışçıları — kayıtta varsa geri yüklenir
            if (save.Donor != null)
                DonorSystem.LoadSaveData(save.Donor);

            // M63.2: karakter yaşlanması, sağlık & enerji — kayıtta varsa geri yüklenir
            if (save.Aging != null)
                CharacterAgingSystem.LoadSaveData(save.Aging);

            // M63.3: halef yetiştirme — kayıtta varsa geri yüklenir
            if (save.Succession != null)
                SuccessionSystem.LoadSaveData(save.Succession);

            // 5) Sinyaller: harita sahipliği, UI, tarih
            var gm = GameManager.Instance;
            gm.EmitSignal(GameManager.SignalName.CountryOwnershipChanged);
            gm.EmitSignal(GameManager.SignalName.PlayerCountryChanged, save.PlayerCountryId);
            gm.EmitSignal(GameManager.SignalName.PlayerCountryDataChanged);
            gm.EmitSignal(GameManager.SignalName.DateChanged, gm.GetDateText());
            gm.EmitSignal(GameManager.SignalName.DayChanged, (long)gm.TotalDays);

            // 6) Yüklenen oyun DURAKLATILMIŞ başlar
            gm.SetSpeed(0);

            GD.Print($"[SaveSystem] Oyun yüklendi: {sourceLabel} — Senaryo={scenarioId}, Tarih={save.GameDate}, Ülke={save.PlayerCountryId}, RngState={save.RngState}");
            return true;
        }
        catch (Exception e)
        {
            GD.PrintErr($"[SaveSystem] Yükleme HATA (apply): {sourceLabel} — {e}");
            return false;
        }
    }

    // ===== Character serialization helpers (M24.1) =====
    public static CharacterSave CharacterSaveFrom(Character c)
    {
        if (c == null) return null;
        return new CharacterSave
        {
            Id = c.Id,
            FirstName = c.FirstName,
            LastName = c.LastName,
            Age = c.Age,
            Gender = c.Gender,
            BirthCountryId = c.BirthCountryId,
            CultureKey = c.CultureKey,
            Background = c.Background,
            Diplomacy = c.Diplomacy,
            Administration = c.Administration,
            Intelligence = c.Intelligence,
            Charisma = c.Charisma,
            Military = c.Military,
            Economy = c.Economy,
            Law = c.Law,
            Traits = c.Traits?.ToArray() ?? Array.Empty<string>(),
            SkinTone = c.SkinTone,
            HairColor = c.HairColor,
            ClothingStyle = c.ClothingStyle,
            Health = c.Health,
            SpouseId = c.SpouseId,
            IsMarried = c.IsMarried,
            PartyId = c.PartyId,
            Recognition = c.Recognition,
            Reputation = c.Reputation,
            HasCriminalRecord = c.HasCriminalRecord,
        };
    }

    public static Character CharacterSaveTo(CharacterSave s)
    {
        if (s == null) return null;
        return new Character
        {
            Id = s.Id,
            FirstName = s.FirstName,
            LastName = s.LastName,
            Age = s.Age,
            Gender = s.Gender,
            BirthCountryId = s.BirthCountryId,
            CultureKey = s.CultureKey,
            Background = s.Background,
            Diplomacy = s.Diplomacy,
            Administration = s.Administration,
            Intelligence = s.Intelligence,
            Charisma = s.Charisma,
            Military = s.Military,
            Economy = s.Economy,
            Law = s.Law,
            Traits = s.Traits != null ? new List<string>(s.Traits) : new List<string>(),
            SkinTone = s.SkinTone,
            HairColor = s.HairColor,
            ClothingStyle = s.ClothingStyle,
            Health = s.Health,
            SpouseId = s.SpouseId ?? "",
            IsMarried = s.IsMarried,
            PartyId = s.PartyId ?? "",
            Recognition = s.Recognition,
            Reputation = s.Reputation,
            HasCriminalRecord = s.HasCriminalRecord,
        };
    }

    // ===== SLOT BİLGİSİ (Load menüsü listelemesi için) =====
    public class SlotInfo
    {
        public int Slot { get; set; }           // 1-10 veya 0=auto
        public bool Exists { get; set; }
        public string SlotName { get; set; }    // M15.3: kullanıcı kayıt adı
        public string DateText { get; set; }
        public string CountryName { get; set; }
        public string CountryId { get; set; }
        public int Speed { get; set; }
        public string SavedAt { get; set; }
        public string ScenarioId { get; set; }      // M17.1: kaydın senaryosu (v1 → modern_world)
        public string ScenarioName { get; set; }    // M17.1: LoadGamePanel satırında gösterilir
        public string SavedAtText { get; set; }  // M15.3: "14 Oct 2026 15:30" gibi kısa gösterim
    }

    public static SlotInfo GetSlotInfo(int slot) => ReadSlotInfo(SlotPath(slot), slot);

    public static SlotInfo GetAutoSaveInfo() => ReadSlotInfo(SlotPath(0, auto: true), 0);

    private static SlotInfo ReadSlotInfo(string relPath, int slot)
    {
        string path = Globalized(relPath);
        var info = new SlotInfo { Slot = slot, Exists = false };
        if (!File.Exists(path)) return info;

        try
        {
            string json = File.ReadAllText(path);
            var save = JsonSerializer.Deserialize<SaveFile>(json, _jsonOpts);
            if (save == null) return info;

            info.Exists = true;
            if (DateTime.TryParse(save.GameDate, out var dt))
                info.DateText = dt.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
            else
                info.DateText = save.GameDate;
            info.CountryName = save.PlayerCountryName;
            info.CountryId = save.PlayerCountryId;
            info.Speed = save.Speed;
            info.SavedAt = save.SavedAt;
            info.SlotName = save.SlotName;
            // M17.1: senaryo bilgisi (v1 kayıtlar → modern_world)
            info.ScenarioId = save.Version >= 2 && !string.IsNullOrEmpty(save.ScenarioId)
                ? save.ScenarioId : "modern_world";
            info.ScenarioName = ScenarioSystem.GetById(info.ScenarioId)?.Name ?? info.ScenarioId;
            // Kayıt anının kısa bilgisi (gerçek dünya zamanı)
            if (DateTime.TryParse(save.SavedAt, out var savedAt))
                info.SavedAtText = savedAt.ToString("d MMM yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            else
                info.SavedAtText = save.SavedAt;
        }
        catch { /* bozuk dosya — Exists=false olarak göster */ }
        return info;
    }
}
