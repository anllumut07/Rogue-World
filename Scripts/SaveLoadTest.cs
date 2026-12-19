using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

/// <summary>
/// M12 Doğrulama Testi: Kaydet/Yükle determinizm kontrolü.
/// --save-load-test arg'ıyla çalışır; normal oyunda ASLA çağrılmaz.
/// Akış: 100 gün → kaydet → 50 gün → özet A → yükle → 50 gün → özet B → A==B ?
/// </summary>
public static class SaveLoadTest
{
    private const ulong TestSeed = 0x20240101DEADC0DEUL; // Sabit test tohumu
    private const int DaysPhase1 = 100; // Kaydetmeden önce
    private const int DaysPhase2 = 50;  // Kaydettikten / yükledikten sonra

    public static void Run()
    {
        GD.Print("=========================================");
        GD.Print("  M12 SAVE/LOAD DOĞRULAMA TESTİ BAŞLADI");
        GD.Print("=========================================");

        // Önceki test dosyası varsa temizle
        SaveSystem.DeleteTestFile();

        // 1) Deterministik RNG
        DeterministicRNG.InitializeForNewGame(TestSeed);
        GD.Print($"[Test] RNG tohum sabitlendi: {TestSeed:X}");

        // 2) Oyuncu ülkesini seç (senaryoya göre: historical_1936=DEU, modern=DEU — M17.4 iki senaryo testi)
        var gm = GameManager.Instance;
        string testCountry = ScenarioSystem.ActiveId switch
        {
            "modern_world" => "DEU",
            "historical_1936" => "DEU",  // historical_1936 uses DEU not GER
            _ => "DEU"
        };
        gm.SetPlayerCountry(testCountry);
        GD.Print($"[Test] Oyuncu ülke: {gm.PlayerCountryId} ({gm.PlayerCountryData?.Name ?? "?"}) — senaryo: {ScenarioSystem.ActiveId}");

        // 3) Test modları: event auto-choose (popup bloklamasın), focus auto-pick (zengin state)
        EventSystem.EnableAutoChooseTest();
        FocusSystem.EnableAutoPickTest();
        GD.Print("[Test] Event auto-choose + Focus auto-pick etkin");

        // M44.2/M44.5: iller ve kültür katmanı — headless akışta WorldMap sahnesi
        // yüklenmez, o yüzden katman burada kurulur (normal oyunda WorldMap.SetProvinces yapar).
        if (ProvinceOwnershipSystem.TotalProvinceCount == 0)
        {
            var provinceSource = new ProceduralProvinceSource();
            var provs = provinceSource.LoadProvinces().ToList();
            ProvinceOwnershipSystem.InitializeFromProvinces(provs);
            ProvinceCultureSystem.GenerateFor(provs, ScenarioSystem.ActiveId);
            // M47.4: il ekonomi ağırlık katmanı — kültür katmanından SONRA üretilir
            // (nüfus payı il nüfus kaydına bağlanır). Bu olmadan "İlEkonomisi"
            // özet satırı kayıt=0/hash=0 kalır ve M47.2'den sonraki devir durumu
            // A==B karşılaştırmasına hiç girmiyordu.
            ProvinceEconomySystem.GenerateFor(provs, ScenarioSystem.ActiveId);
            // M50.4: iç çatışma — isyan bölgesi seçimi komşuluk grafini kullanır.
            // Normal oyunda bunu WorldMap.SetProvinces yapar; headless akışta
            // WorldMap hiç yüklenmediği için CivilWarSystem.IsReady false kalır ve
            // EvaluateCivilWars hiç koşulmaz. Katman burada kurulur.
            CivilWarSystem.SetWorld(provs);
            GD.Print($"[Test] İller + kültür + ekonomi katmanı kuruldu: {provs.Count} il, " +
                     $"kültür={ProvinceCultureSystem.RecordCount}, ekonomi={ProvinceEconomySystem.RecordCount}, " +
                     $"iç_çatışma={CivilWarSystem.IsReady}");
        }

        // M45.4: Save/load testine GERÇEK bir bağımlılık ekle.
        // Bu olmadan "İlakKayıtları" / "Özerklik" / "Direniş" özet satırları
        // kayıt=0/hash=0 kalır ve A==B karşılaştırması bu satırlar için boş olur.
        // Overlord oyuncu DEĞİL bir ülke seçilir: kaynak çıkarım katsayısı yalnızca
        // oyuncu ekonomisine uygulanır, böylece mevcut özet satırları gereksiz
        // darbe almaz.
        SetupSubjectWorldForTest();

        // M50.4: A==B senaryosuna gerçek bir çöküş zorla. M50.2'de bu satır
        // isyan patlak vermediği için 0/0/0 olarak geçiyordu — yani iç çatışma
        // hiç doğrulanmıyordu. Çöküş göstergeleri burada kurulur; patlak verme
        // Faz 1'in 100 günü içinde EvaluateCivilWars tarafından doğal yoldan
        // olur (test, sistemi Elle tetiklemez).
        SetupCivilWarForTest();

        // 4) 100 gün ilerlet
        GD.Print($"[Test] Faz 1: {DaysPhase1} gün ilerletiliyor...");
        gm.AdvanceDaysForTest(DaysPhase1);
        GD.Print($"[Test] Faz 1 tamam — Tarih={gm.CurrentDate:yyyy-MM-dd}, Gün={gm.TotalDays}");

        // M38.1: Beklenen bildirimleri kuyruğa ekle (kayıtta korunup yüklenmeli)
        TimeTempoSystem.QueueImportantNotification("test", "Test bildirimi A", "İlk bekleyen olay");
        TimeTempoSystem.QueueImportantNotification("test", "Test bildirimi B", "İkinci bekleyen olay");
        GD.Print($"[Test] Bildirim kuyruğu: {TimeTempoSystem.PendingNotificationCount} bekleyen");

        // 5) Kaydet
        GD.Print("[Test] Kayıt yazılıyor (test_save.json)...");
        SaveSystem.SaveTestFile();

        // 6) 50 gün daha ilerlet (oynanış A)
        GD.Print($"[Test] Faz 2A: {DaysPhase2} gün ilerletiliyor...");
        gm.AdvanceDaysForTest(DaysPhase2);
        string summaryA = BuildSummaryCore(); // label'sız çekirdek özet
        GD.Print($"[Test] ÖZET A:\n=== ÖZET [A (kaydet sonrası)] ===\n{summaryA}");

        // 7) Kaydı yükle
        GD.Print("[Test] Kayıt yükleniyor...");
        bool loaded = SaveSystem.LoadTestFile();
        if (!loaded)
        {
            GD.PrintErr("[Test] YÜKLEME BAŞARISIZ — test iptal");
            return;
        }
        GD.Print($"[Test] Yükleme başarılı — Tarih={gm.CurrentDate:yyyy-MM-dd}, Gün={gm.TotalDays}");

        // 8) AYNI 50 günü tekrar ilerlet (oynanış B)
        GD.Print($"[Test] Faz 2B: {DaysPhase2} gün tekrar ilerletiliyor...");
        gm.AdvanceDaysForTest(DaysPhase2);
        string summaryB = BuildSummaryCore(); // label'sız çekirdek özet
        GD.Print($"[Test] ÖZET B:\n=== ÖZET [B (yükle sonrası)] ===\n{summaryB}");

        // 9) Karşılaştır (label'sız çekirdek)
        bool pass = summaryA == summaryB;
        GD.Print("=========================================");
        if (pass)
        {
            GD.Print("  SONUÇ: PASS ✓  (A == B)");
            GD.Print("=========================================");
            SaveSystem.DeleteTestFile();
        }
        else
        {
            GD.PrintErr("  SONUÇ: FAIL ✗  (A != B)");
            GD.Print("=========================================");
            // Farkı bul
            FindDiff(summaryA, summaryB);
            // test_save.json'i bırak (inceleme için)
        }
        GameManager.Instance.GetTree().Quit(pass ? 0 : 1);
    }

    /// <summary>
    /// M45.4: Save/load test dünyasına gerçek bir ilhak kurar.
    ///
    /// Amaç: "İlakKayıtları" / "Özerklik" / "Direniş" özet satırlarını kayıt=0
    /// boşluğundan çıkarmak. Yoksa A==B karşılaştırması bu satırlar için anlamsızdır.
    /// 100 gün Faz 1 boyunca özerklik kayması ve direniş baskısı işler; eylem
    /// patlarsa RNG ile hedef il seçilir — tam olarak save/load'un doğrulaması
    /// gereken yer.
    /// </summary>
    private static void SetupSubjectWorldForTest()
    {
        var gm = GameManager.Instance;
        if (gm == null) return;

        string playerId = gm.PlayerCountryId;

        // Overlord: en çok ili olan OYUNCU OLMAYAN ülke (kaynak çıkarımı oyuncuya
        // uygulanmasın, mevcut özet satırları etkilenmesin).
        var overlord = CountryDatabase.All()
            .Where(c => c != null && !c.IsAnnexed &&
                !string.Equals(c.Id, playerId, StringComparison.OrdinalIgnoreCase) &&
                ProvinceOwnershipSystem.GetProvincesByOwner(c.Id).Count > 0)
            .OrderByDescending(c => ProvinceOwnershipSystem.GetProvincesByOwner(c.Id).Count)
            .ThenBy(c => c.Id, StringComparer.Ordinal)
            .FirstOrDefault();

        // Bağımlı: kültürü overlord'dan farklı, 3+ ili olan en küçük ülke
        // (kültür farkı olmadan direniş sisteminin zorlanması anlamsız).
        string overlordCulture = "";
        if (overlord != null)
        {
            var dist = ProvinceCultureSystem.GetCultureDistribution(overlord.Id);
            overlordCulture = dist.Count > 0
                ? dist.OrderByDescending(kv => kv.Value)
                    .ThenBy(kv => kv.Key, StringComparer.Ordinal).First().Key
                : "";
        }

        var subject = CountryDatabase.All()
            .Where(c => c != null && !c.IsAnnexed &&
                !string.Equals(c.Id, playerId, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(c.Id, overlord?.Id, StringComparison.OrdinalIgnoreCase) &&
                ProvinceOwnershipSystem.GetProvincesByOwner(c.Id).Count >= 3)
            .OrderBy(c => ProvinceOwnershipSystem.GetProvincesByOwner(c.Id).Count)
            .ThenBy(c => c.Id, StringComparer.Ordinal)
            .FirstOrDefault();

        if (overlord == null || subject == null)
        {
            GD.Print("[Test] M45.4: bağımlı kurulumu atlandı — uygun ülke bulunamadı");
            return;
        }

        var subjectProvinces = ProvinceOwnershipSystem.GetProvincesByOwner(subject.Id)
            .OrderBy(id => id, StringComparer.Ordinal).ToList();
        int civTaken = subject.CivFactories;
        int milTaken = subject.MilFactories;
        int dockTaken = subject.Dockyards;

        // Kayıt, iller devredilmeden ÖNCE düşmeli (ReleasableSystem snapshot alır)
        ReleasableSystem.RecordSubject(subject.Id, overlord.Id, false,
            civTaken, milTaken, dockTaken);

        subject.IsAnnexed = true;
        subject.OwnerId = overlord.Id;
        overlord.CivFactories += civTaken;
        overlord.MilFactories += milTaken;
        overlord.Dockyards += dockTaken;
        subject.CivFactories = subject.MilFactories = subject.Dockyards = 0;

        foreach (var p in subjectProvinces)
            ProvinceOwnershipSystem.SetProvinceOwner(p, overlord.Id);
        ProvinceCultureSystem.ReassignCountry(subjectProvinces, overlord.Id);

        GD.Print($"[Test] M45.4: bağımlı kuruldu — {subject.Id} ilhak edildi {overlord.Id} " +
                 $"(il={subjectProvinces.Count}, fabrika c{civTaken}/m{milTaken}/t{dockTaken}, " +
                 $"overlord kültürü={overlordCulture})");
    }

    /// <summary>
    /// M50.4: A==B senaryosunda iç çatışmayı gerçekten patlatır.
    ///
    /// M50.2'de bu eksikti: A==B özetindeki "İç çatışma" satırı isyan
    /// patlamadığı için sürekli 0/0/0 geçiyordu, yani save/load iç savaşı hiç
    /// doğrulamıyordu. Bu kurulum çöküş göstergelerini bir ülkeye uygular;
    /// patlak verme Faz 1'in 100 günü içinde normal günlük tikten
    /// (GameManager.EvaluateCivilWars) geçer — test isyanı Elle tetiklemez.
    ///
    /// Ülke seçimi deterministiktir (RNG yok): oyuncu, M45.4'un kurduğu
    /// overlord ve bağımlı dışından, illeri en çok olan ülke seçilir. Böylece
    /// mevcut özet satırları (İlakKayıtları/Özerklik/Direniş) etkilenmez.
    /// </summary>
    private static void SetupCivilWarForTest()
    {
        var gm = GameManager.Instance;
        if (gm == null) return;

        // Patlak vermesi için asgari il sayısı — 3 il altındaki ülkelerde
        // çöküşün bahsedilecek bir bölgesi yok.
        // M45.4'un kurduğu ilhak zincirinden çöküş DÖNÜYOR: bağımlı (COL) ve
        // onu ilhak eden overlord (RUS) hariç tutulur. Yoksa RUS çöküşe
        // sürüklenip M45.4'ün özet satırları (İlakKayıtları/Özerklik/Direniş)
        // etkilenir.
        var subjectIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var overlordIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in CountryDatabase.All())
        {
            if (c == null) continue;
            if (c.IsAnnexed && !string.IsNullOrEmpty(c.OwnerId))
            {
                subjectIds.Add(c.Id);
                overlordIds.Add(c.OwnerId);
            }
        }

        var target = CountryDatabase.All()
            .Where(c => c != null && !c.IsAnnexed &&
                !string.Equals(c.Id, gm.PlayerCountryId, StringComparison.OrdinalIgnoreCase) &&
                !subjectIds.Contains(c.Id) &&
                !overlordIds.Contains(c.Id) &&
                ProvinceOwnershipSystem.GetProvincesByOwner(c.Id).Count >= 5)
            .OrderByDescending(c => ProvinceOwnershipSystem.GetProvincesByOwner(c.Id).Count)
            .ThenBy(c => c.Id, StringComparer.Ordinal)
            .FirstOrDefault();

        if (target == null)
        {
            GD.Print("[Test] M50.4: çöküş kurulumu atlandı — uygun ülke bulunamadı");
            return;
        }

        // Çöküş göstergeleri — puanı patlak eşiğinin (55) çok üstüne çıkarır.
        // İlk ~30 gün huzursuzluk kanalı tam ağırlıkta olduğu için puan yayılım
        // eşiğini (70) de aşar; sonra recency sönümlenip isyan sınırlarında
        // kalır. Yayılım + sabit kalma birlikte doğrulanır.
        target.StabilityPercent = 15.0;
        foreach (var g in PublicSatisfactionSystem.Groups)
            PublicSatisfactionSystem.SetSatisfaction(target.Id, g.Id, 5.0);
        if (PoliticalUnrestSystem.States.TryGetValue(target.Id, out var unrest))
        {
            unrest.ProtestCount = 3;
            unrest.StrikeCount = 2;
            unrest.CoupAttemptCount = 1;
            unrest.LastProtestDay = gm.TotalDays;
            unrest.LastStrikeDay = gm.TotalDays;
            unrest.LastVoteOfConfidenceDay = gm.TotalDays;
        }
        StatisticsSystem.SetValue(target.Id, "unemployment", 24.0);
        StatisticsSystem.SetValue(target.Id, "public_debt", 140.0);
        StatisticsSystem.SetValue(target.Id, "gdp_growth", -4.0);

        // Patlak verme Faz 1'i BEKLEMEZ: stabilite/memnuniyet/istatistik
        // göstergeleri günlükte siyasi ve bütçe sistemleri tarafından yeniden
        // hesaplanıp eziliyor. Bu yüzden çöküşü kurduktan hemen sonra aynı gün
        // değerlendirilir — göstergeler henüz toparlanmadan puan eşiği geçer.
        var outbreak = CivilWarSystem.Evaluate(target.Id, gm.TotalDays);
        double score = CivilWarSystem.Score(target.Id, gm.TotalDays).Total;
        GD.Print($"[Test] M50.4: çöküş kuruldu — {target.Id} ({target.Name}) " +
                 $"(il={ProvinceOwnershipSystem.GetProvincesByOwner(target.Id).Count}, " +
                 $"stabilite=15, memnuniyet=5, puan={score:F1}) — " +
                 $"patlak={outbreak.Outbroke} ({outbreak.Reason}), isyan kaydı={CivilWarSystem.IsRebelling(target.Id)}");
    }

    private static string BuildSummaryCore()
    {
        var sb = new StringBuilder();
        var gm = GameManager.Instance;
        string playerId = gm.PlayerCountryId;

        sb.AppendLine($"Tarih: {gm.CurrentDate:d MMM yyyy} | Gün: {gm.TotalDays} | RNG: {DeterministicRNG.GetState():X} | Tension: {DiplomacySystem.WorldTension:F1} | Hız: {gm.Speed}");
        // M46.4: harita görünümü (mod + kültür vurgusu) — sunum durumu A==B'ye girer
        string highlight = WorldMap.Instance?.CultureHighlight.Length > 0 ? WorldMap.Instance.CultureHighlight : "(yok)";
        sb.AppendLine($"Harita görünümü: mod={WorldMap.Instance?.CurrentMapMode}, vurgu={highlight}");

        // --- Ülkeler ---
        sb.AppendLine("Ülkeler (id | civ mil dock | PP | Tümen):");
        foreach (var c in CountryDatabase.All())
        {
            if (c == null) continue;
            string id = c.Id;
            int civ = c.CivFactories;
            int mil = c.MilFactories;
            int dock = c.Dockyards;
            double pp = c.PoliticalPower;
            int divs = (id == playerId)
                ? ArmySystem.Divisions.Count
                : CountryAI.GetDivisions(id);

            sb.AppendLine($"  {id} | {civ,2} {mil,2} {dock,2} | {pp,7:F1} | {divs}");
        }

        // --- Savaşlar ---
        var wars = WarSystem.ActiveWars.Where(w => !w.IsEnded).ToList();
        sb.AppendLine($"Savaşlar ({wars.Count}):");
        foreach (var w in wars)
        {
            sb.AppendLine($"  {w.Id}: {w.AttackerId}->{w.DefenderId} ({w.DefenderName}) prog={w.WarProgress:F1}% kayıp P:{w.PlayerCasualties}/E:{w.EnemyCasualties} off={w.OffensiveActive} front={w.FrontlineStance}");
        }
        if (wars.Count == 0) sb.AppendLine("  (yok)");

        // --- Odaklar ---
        sb.AppendLine("Odaklar (ülke: tamamlanmış, aktif@gün):");
        foreach (var c in CountryDatabase.All())
        {
            if (c == null) continue;
            var fst = FocusSystem.GetOrCreateState(c.Id);
            if (fst == null) continue;
            string activeInfo = fst.Active != null ? $"{fst.Active.Id}@{fst.ActiveDays}" : "—";
            sb.AppendLine($"  {c.Id}: tam={fst.Completed.Count}, aktif={activeInfo}, aiEx={fst.AiExhausted}");
        }

        // --- Ekonomi ---
        var eq = EconomySystem.CurrentLaw;
        int queueCount = EconomySystem.ConstructionQueue.Count;
        int convoy = EconomySystem.ConvoyCount;
        sb.AppendLine($"Ekonomi: yasa={(int)eq}, kuyruk={queueCount}, konvoy={convoy}");
        if (queueCount > 0)
        {
            foreach (var q in EconomySystem.ConstructionQueue)
                sb.AppendLine($"  {q.DisplayName}: {q.PointsDone}/{q.PointsNeeded} ({q.ProgressPercent:F0}%) fab={q.AssignedFactories}");
        }

        // --- Teknoloji ---
        int techRes = TechnologySystem.ResearchedIds.Count;
        int techActive = TechnologySystem.ActiveResearchList.Count;
        var playerC = gm.PlayerCountryData;
        sb.AppendLine($"Teknoloji: tam={techRes}, aktif={techActive}, slot={playerC?.ResearchSlots ?? 0}, techSeviye={playerC?.TechLevel ?? 1}");
        if (techActive > 0)
        {
            foreach (var a in TechnologySystem.ActiveResearchList)
                sb.AppendLine($"  {a.Tech.Id}: {a.ProgressDays:F1}/{a.Tech.Cost} ({a.ProgressPercent:F0}%)");
        }

        // --- Ekipman ---
        int equipLines = EquipmentSystem.Lines.Count;
        long totalStock = EquipmentSystem.Stocks.Values.Sum();
        sb.AppendLine($"Ekipman: hat={equipLines}, stok={totalStock}");
        if (equipLines > 0)
        {
            foreach (var l in EquipmentSystem.Lines)
                sb.AppendLine($"  {EquipmentSystem.GetDisplayName(l.EquipmentId, l.VariantId)}: {l.AssignedFactories}f %{l.Efficiency*100:F0} prod={l.TotalProduced:F0}");
        }

        // --- Ordu ---
        int playerDivs = ArmySystem.Divisions.Count;
        int playerTpls = ArmySystem.Templates.Count;
        int playerArmys = ArmySystem.Armies.Count;
        int training = ArmySystem.TrainingQueue.Count;

        // M66.1: General info
        int generalCount = 0;
        int totalGeneralXP = 0;
        int totalGeneralLevel = 0;
        int totalTraits = 0;
        ulong generalHash = 0;
        foreach (var a in ArmySystem.Armies.Where(a => a.CountryId == playerId))
        {
            generalCount++;
            totalGeneralXP += a.GeneralXP;
            totalGeneralLevel += a.GeneralLevel;
            totalTraits += a.Traits.Count;
            // Use deterministic FNV-1a hash instead of GetHashCode()
            string generalStr = a.Id + "|" + a.GeneralName + "|" + a.GeneralSkill + "|" + a.GeneralXP + "|" + a.GeneralLevel + "|" + string.Join(",", a.Traits);
            generalHash = DeterministicRNG.HashCombine(generalHash, DeterministicRNG.HashString(generalStr));
        }
        int avgLevel = generalCount > 0 ? totalGeneralLevel / generalCount : 0;
        sb.AppendLine($"Ordu (oyuncu): tümen={playerDivs}, şablon={playerTpls}, ordu={playerArmys}, eğitim={training}, generaller={generalCount}, toplamXP={totalGeneralXP}, ortLevel={avgLevel}, toplamTrait={totalTraits}, generalHash={generalHash}");

        // --- Diplomasi ---
        int factions = DiplomacySystem.Factions.Count;
        int relations = DiplomacySystem.Relations.Count;
        int guarantees = DiplomacySystem.Guarantees.Count;
        int agreements = DiplomacySystem.Agreements.Count;
        int pressEvents = DiplomacySystem.PressEvents.Count;
        int sanctions = DiplomacySystem.Sanctions.Count;
        sb.AppendLine($"Diplomasi: faksiyon={factions}, ilişki={relations}, garanti={guarantees}, anlaşma={agreements}, basın={pressEvents}, yaptırım={sanctions}");

        // --- M28.1: Sosyal Medya / Gündem ---
        int socialTweets = SocialMediaSystem.TweetCount;
        sb.AppendLine($"SosyalMedya: tweet={socialTweets}");

        // --- M28.2: Kurgusal Sosyal Medya Profilleri ---
        int socialProfiles = SocialProfileSystem.ProfileCount;
        sb.AppendLine($"SosyalProfiller: profile={socialProfiles}");

        // --- M17A: Casus Belli ---
        int activeJustifications = CasusBelliSystem.Justifications.Count(j => !j.IsConsumed && j.BuildDaysLeft == 0 && j.UltimatumDaysLeft == 0);
        int buildingJustifications = CasusBelliSystem.Justifications.Count(j => !j.IsConsumed && j.BuildDaysLeft > 0);
        int activeTruces = CasusBelliSystem.Truces.Count;
        float playerLegitimacy = CasusBelliSystem.GetLegitimacy(playerId);
        sb.AppendLine($"CasusBelli: aktif_gerekçe={activeJustifications}, inşaat={buildingJustifications}, ateşkes={activeTruces}, oyuncu_meşruiyet={playerLegitimacy:F1}");

        // --- AI ---
        int aiCountries = 0;
        int aiTotalDivs = 0;
        foreach (var c in CountryDatabase.All())
        {
            if (c != null && CountryAI.IsAiCountry(c.Id))
            {
                aiCountries++;
                aiTotalDivs += CountryAI.GetDivisions(c.Id);
            }
        }
        sb.AppendLine($"AI: ülke={aiCountries}, toplam_tümen={aiTotalDivs}");

        // --- M20.1: İstatistikler ---
        var statSave = StatisticsSystem.GetSaveData();
        int statCountries = statSave?.Countries?.Length ?? 0;
        int statValues = statSave?.Countries?.Sum(c => c.Values?.Count ?? 0) ?? 0;
        int statHistoryPoints = statSave?.Countries?.Sum(c => c.History?.Values.Sum(h => h.Count) ?? 0) ?? 0;
        sb.AppendLine($"İstatistikler: ülke={statCountries}, gösterge_değeri={statValues}, geçmiş_kayıt={statHistoryPoints}");

        // --- M26.1: Afetler ---
        var disasterSave = DisasterSystem.GetSaveData();
        int disasterActive = disasterSave?.Active?.Length ?? 0;
        int disasterHistory = disasterSave?.History?.Length ?? 0;
        sb.AppendLine($"Afetler: aktif={disasterActive}, geçmiş_kayıt={disasterHistory}");

        // --- M26.3: Müdahaleler ---
        var interventionSave = InterventionSystem.GetSaveData();
        int interventionActive = interventionSave?.Active?.Length ?? 0;
        int interventionHistory = interventionSave?.History?.Length ?? 0;
        sb.AppendLine($"Müdahaleler: aktif={interventionActive}, geçmiş_kayıt={interventionHistory}");

        // --- M26.4: Beklenmedik olaylar ---
        var unexpectedEventSave = UnexpectedEventSystem.GetSaveData();
        int unexpectedEventActive = unexpectedEventSave?.Active?.Length ?? 0;
        int unexpectedEventHistory = unexpectedEventSave?.History?.Length ?? 0;
        sb.AppendLine($"Beklenmedik Olaylar: aktif={unexpectedEventActive}, geçmiş_kayıt={unexpectedEventHistory}");

        // --- M20.2: Bütçe ---
        var budgetSave = BudgetSystem.GetSaveData();
        int budgetCountries = budgetSave?.Countries?.Length ?? 0;
        double totalDebt = budgetSave?.Countries?.Sum(c => c.GovernmentDebt) ?? 0;
        double avgDebt = budgetCountries > 0 ? totalDebt / budgetCountries : 0;
        sb.AppendLine($"Bütçe: ülke={budgetCountries}, ortalama_borç=%{avgDebt:F1} GDP");

        // --- M20.3: Halk memnuniyeti ---
        var satSave = PublicSatisfactionSystem.GetSaveData();
        int satCountries = satSave?.Countries?.Length ?? 0;
        double avgSat = 0;
        int satCount = 0;
        if (satSave?.Countries != null)
        {
            foreach (var c in satSave.Countries)
            {
                foreach (var v in c.Satisfaction?.Values ?? Enumerable.Empty<double>())
                { avgSat += v; satCount++; }
            }
        }
        avgSat = satCount > 0 ? avgSat / satCount : 0;
        sb.AppendLine($"Memnuniyet: ülke={satCountries}, grup_ortalama=%{avgSat:F1}");

        // --- M20.4: Göstergeler arası bağlantılar ---
        var formulaSave = FormulaSystem.GetSaveData();
        sb.AppendLine($"Formüller: bağlantı={formulaSave?.LinkCount ?? 0}");

        // --- M21.1: Kabine atamaları ---
        var cabinetSave = CabinetSystem.GetSaveData();
        int cabinetCountries = cabinetSave?.Countries?.Length ?? 0;
        int cabinetAssignments = cabinetSave?.Countries?.Sum(c => c.Assignments?.Count ?? 0) ?? 0;
        int cabinetScandals = cabinetSave?.Countries?.Sum(c => c.Scandals?.Length ?? 0) ?? 0;
        sb.AppendLine($"Kabine: ülke={cabinetCountries}, atama={cabinetAssignments}, skandal={cabinetScandals}");

        // --- M21.5: Bakan sadakati (kabine toplantısı etkisi) ---
        int totalLoyalty = 0;
        int ministerCount = 0;
        if (cabinetSave?.Countries != null)
        {
            foreach (var c in cabinetSave.Countries)
            {
                if (c.MinisterStats != null)
                {
                    foreach (var s in c.MinisterStats)
                    {
                        totalLoyalty += s.Loyalty;
                        ministerCount++;
                    }
                }
            }
        }
        int avgLoyalty = ministerCount > 0 ? totalLoyalty / ministerCount : 0;
        sb.AppendLine($"Bakan sadakati: ortalama=%{avgLoyalty}, bakan_sayısı={ministerCount}");

        // --- M22.2: Yasalar ---
        var lawSave = LawSystem.GetSaveData();
        int lawCountries = lawSave?.Countries?.Length ?? 0;
        int lawActive = lawSave?.Countries?.Sum(c => c.ActiveLawIds?.Length ?? 0) ?? 0;
        int lawEffectIndicators = lawSave?.Countries?.Sum(c => c.Effects?.Length ?? 0) ?? 0;
        sb.AppendLine($"Yasalar: ülke={lawCountries}, etkin_yasa={lawActive}, etki_göstergesi={lawEffectIndicators}");

        // --- M22.3: Parlamento ---
        var parliamentSave = ParliamentSystem.GetSaveData();
        int parliamentParties = parliamentSave?.Parties?.Length ?? 0;
        int parliamentVetoes = parliamentSave?.VetoedProposals?.Length ?? 0;
        sb.AppendLine($"Parlamento: parti={parliamentParties}, veto={parliamentVetoes}, sandalye={ParliamentSystem.TotalSeats}");

        // --- M22.4: Otoriter sistemler ---
        var autoritarianSave = AutoritarianSystem.GetSaveData();
        sb.AppendLine($"Otoriter: kongre_onayli={autoritarianSave.ApprovedProposals?.Length ?? 0}, darbe={autoritarianSave.CoupAttempts}, son_risk=%{autoritarianSave.LastCoupRiskPercent:F1}");

        // --- M23.1: Seçim takvimi ---
        var electionSave = ElectionSystem.GetSaveData();
        int electionCountries = electionSave?.Countries?.Length ?? 0;
        long nextElection = electionSave?.Countries?.FirstOrDefault(c => c.CountryId == gm.PlayerCountryId)?.LastElectionDay ?? 0;
        sb.AppendLine($"Seçim: ülke={electionCountries}, oyuncu_son_seçim_gün={nextElection}");

        // --- M23.2: Kampanya aksiyonları ve vaatler ---
        var campaignSave = ElectionCampaignSystem.GetSaveData();
        int campaignCountries = campaignSave?.Countries?.Length ?? 0;
        int campaignActions = campaignSave?.Countries?.Sum(c => c.Actions?.Length ?? 0) ?? 0;
        int activePromises = 0;
        if (campaignSave?.Countries != null)
        {
            foreach (var c in campaignSave.Countries)
            {
                if (c.Actions != null)
                    foreach (var a in c.Actions)
                        if (a.IsPromise && !a.IsFulfilled) activePromises++;
            }
        }
        sb.AppendLine($"Kampanya: ülke={campaignCountries}, aksiyon={campaignActions}, aktif_vaat={activePromises}");

// --- M37: Uluslararası örgütler ---
        var orgSave = OrganizationSystem.GetSaveData();
        int orgMemberships = orgSave?.Memberships?.Length ?? 0;
        int orgArt5 = orgSave?.Article5Activations?.Length ?? 0;
        sb.AppendLine($"Örgütler: sayısı={OrganizationSystem.OrganizationCount}, üyelik={orgMemberships}, madde5={orgArt5}");

// --- M38.1: Bildirim kuyruğu (NEXT EVENT öğeleri kayıtta korunur) ---
        int pendingNotifications = TimeTempoSystem.PendingNotificationCount;
        sb.AppendLine($"BildirimKuyrugu: bekleyen={pendingNotifications}");

// --- M17.2: Liderler ---
        int leaderCount = LeaderSystem.LoadedCount;
        sb.AppendLine($"Liderler: {leaderCount} ülke");

        // M23.4: Halk refahı (protesto, grev, güven oylaması, darbe)
        var unrestSave = PoliticalUnrestSystem.GetSaveData();
        int unrestCountries = unrestSave?.Countries?.Length ?? 0;
        int totalProtests = unrestSave?.Countries?.Sum(c => c.ProtestCount) ?? 0;
        int totalStrikes = unrestSave?.Countries?.Sum(c => c.StrikeCount) ?? 0;
        int totalConfidenceVotes = unrestSave?.Countries?.Sum(c => c.VoteOfConfidenceCount) ?? 0;
        int totalCoups = unrestSave?.Countries?.Sum(c => c.CoupAttemptCount) ?? 0;
        sb.AppendLine($"HalkRefahı: ülke={unrestCountries}, protesto={totalProtests}, grev={totalStrikes}, güven_oylama={totalConfidenceVotes}, darbe={totalCoups}");

        // M18.5: İl sahipliği özeti
        var provOwners = ProvinceOwnershipSystem.GetSaveData();
        sb.AppendLine($"İller: {provOwners.Count} kayıt (provinceId -> countryId)");

        // M44.2: İl kültür/nüfus katmanı özeti (save/load A==B karşılaştırması kapsar)
        var cultureSave = ProvinceCultureSystem.GetSaveData();
        int cultureRecords = cultureSave?.Records?.Length ?? 0;
        long culturePopulation = cultureSave?.Records?.Sum(r => r.Population) ?? 0L;
        int cultureHash = 0;
        if (cultureSave?.Records != null)
        {
            foreach (var r in cultureSave.Records)
            {
                string cultureStr = r.ProvinceId + "|" + r.Culture + "|" + r.Population;
                cultureHash = cultureHash * 31 + (int)DeterministicRNG.HashString(cultureStr);
            }
        }
        sb.AppendLine($"KültürKatmanı: kayıt={cultureRecords}, nüfus={culturePopulation}, hash={cultureHash}");

        // M47.4: İl ekonomi ağırlık katmanı özeti (save/load A==B karşılaştırması kapsar).
        // Hash'e harmanlanmış paylar da girer: M47.2 devri sonrası yüklenen kaydın
        // ağırlıkları gerçekten geri geldiğini gösterir.
        var econSave = ProvinceEconomySystem.GetSaveData();
        int econRecords = econSave?.Weights?.Length ?? 0;
        long econFactories = 0, econPopulation = 0;
        int econHash = 0;
        if (econSave?.Weights != null)
        {
            foreach (var w in econSave.Weights)
            {
                econFactories += w.Civ + w.Mil + w.Dock;
                econPopulation += w.Population;
                string econStr = w.ProvinceId + "|" + w.CountryId + "|" +
                     w.Civ + "/" + w.Mil + "/" + w.Dock + "|" +
                     w.Steel + "/" + w.Oil + "|" + w.Population;
                econHash = econHash * 31 + (int)DeterministicRNG.HashString(econStr);
            }
        }
        sb.AppendLine($"İlEkonomisi: kayıt={econRecords}, fabrika={econFactories}, " +
                      $"nüfus={econPopulation}, hash={econHash}");

        // M44.3: Kurgu ülke kurulumları özeti
        var formableSave = FormableSystem.GetSaveData();
        int pending = formableSave?.Pending?.Length ?? 0;
        int formableHash = 0;
        if (formableSave?.Pending != null)
        {
            foreach (var p in formableSave.Pending)
            {
                string formableStr = p.CountryId + "|" + p.FormableId + "|" + p.DaysElapsed + "|" + p.DaysRequired;
                formableHash = formableHash * 31 + (int)DeterministicRNG.HashString(formableStr);
            }
        }
        sb.AppendLine($"KurguKurulum: bekleyen={pending}, hash={formableHash}");

        // M44.4: İlhak/kukla kayıtları özeti
        var releasableSave = ReleasableSystem.GetSaveData();
        int subjects = releasableSave?.Subjects?.Length ?? 0;
        int releasableHash = 0;
        if (releasableSave?.Subjects != null)
        {
            foreach (var s in releasableSave.Subjects)
            {
                string releasableStr = s.CountryId + "|" + s.OverlordId + "|" + s.IsPuppet + "|" + s.FactoriesTaken +
                     "|" + (s.ProvinceIds?.Length ?? 0);
                releasableHash = releasableHash * 31 + (int)DeterministicRNG.HashString(releasableStr);
            }
        }
        sb.AppendLine($"İlakKayıtları: kayıt={subjects}, hash={releasableHash}");

        // M45.2: Bağımlı özerklik seviyeleri özeti (save/load A==B karşılaştırmasına girer)
        var autonomySave = AutonomySystem.GetSaveData();
        int autonomyCount = autonomySave?.Subjects?.Length ?? 0;
        int autonomyHash = 0;
        if (autonomySave?.Subjects != null)
        {
            foreach (var a in autonomySave.Subjects)
            {
                string autonomyStr = a.CountryId + "|" + a.OverlordId + "|" + a.Level.ToString("R") +
                     "|" + a.LastChangeDay + "|" + a.GrantCount + "|" + a.RevokeCount +
                     "|" + a.LastDailyDrift.ToString("R");
                autonomyHash = autonomyHash * 31 + (int)DeterministicRNG.HashString(autonomyStr);
            }
        }
        sb.AppendLine($"Özerklik: kayıt={autonomyCount}, hash={autonomyHash}");

        // M45.3: İl bazlı direniş özeti (save/load A==B karşılaştırmasına girer)
        var resistanceSave = ResistanceSystem.GetSaveData();
        int resistanceCount = resistanceSave?.Entries?.Length ?? 0;
        int resistanceHash = 0;
        if (resistanceSave?.Entries != null)
        {
            foreach (var r in resistanceSave.Entries)
            {
                string resistanceStr = r.CountryId + "|" + r.OverlordId + "|" + r.Accumulated.ToString("R") +
                     "|" + r.LastDailyRate.ToString("R") + "|" + r.StrikeCount +
                     "|" + r.LastStrikeProvinceId + "|" + r.IsOccupied +
                     "|" + r.OccupiedDays + "|" + r.OccupationRate.ToString("R");
                resistanceHash = resistanceHash * 31 + (int)DeterministicRNG.HashString(resistanceStr);
            }
        }
        sb.AppendLine($"Direniş: kayıt={resistanceCount}, hash={resistanceHash}");

        // M49.1-M49.3: İl işgali özeti. Kısmi çıtarımın yıkım alanları da
        // hash'e girer — save/load sonrası dünya toplamının korunması için.
        var occupationSave = OccupationSystem.GetSaveData();
        int occupiedCount = occupationSave?.Occupied?.Length ?? 0;
        int pressureCount = occupationSave?.Pressures?.Length ?? 0;
        int occupationHash = 0;
        if (occupationSave?.Occupied != null)
        {
            foreach (var o in occupationSave.Occupied)
            {
                string occStr = o.ProvinceId + "|" + o.OccupierId + "|" + o.PreWarOwnerId + "|" + o.WarKey +
                     "|" + o.Day + "|" + o.DisruptedCiv + "|" + o.DisruptedMil + "|" + o.DisruptedDock +
                     "|" + o.DisruptedOil + "|" + o.DisruptedRubber + "|" + o.DisruptedSteel +
                     "|" + o.DisruptedAluminum + "|" + o.DisruptedTungsten + "|" + o.DisruptedChromium +
                     "|" + o.DisruptedPopulation;
                occupationHash = occupationHash * 31 + (int)DeterministicRNG.HashString(occStr);
            }
        }
        if (occupationSave?.Pressures != null)
        {
            foreach (var p in occupationSave.Pressures)
            {
                string pressureStr = p.WarKey + "|" + p.Attacker.ToString("R") + "|" + p.Defender.ToString("R") +
                     "|" + p.Day;
                occupationHash = occupationHash * 31 + (int)DeterministicRNG.HashString(pressureStr);
            }
        }
        sb.AppendLine($"İşgal: il={occupiedCount}, basınç={pressureCount}, hash={occupationHash}");

        // M67: Occupation Compliance & Collaboration özeti
        double avgCompliance = 0.0;
        double avgCollaboration = 0.0;
        double totalSuppression = 0.0;
        double avgEfficiency = 0.0;
        int complianceCount = 0;
        if (occupationSave?.Occupied != null)
        {
            foreach (var o in occupationSave.Occupied)
            {
                avgCompliance += o.Compliance;
                avgCollaboration += o.Collaboration;
                complianceCount++;
                totalSuppression += OccupationSystem.GetRequiredSuppression(o.ProvinceId);
                avgEfficiency += OccupationSystem.GetGarrisonEfficiency(o.ProvinceId);
            }
        }
        if (complianceCount > 0)
        {
            avgCompliance /= complianceCount;
            avgCollaboration /= complianceCount;
            avgEfficiency /= complianceCount;
        }
        sb.AppendLine($"İşgal Uyum: ort_compliance={avgCompliance:F1}, ort_collab={avgCollaboration:F1}, baskın_toplam={totalSuppression:F1}, verimlilik_ort={avgEfficiency:F2}");

        // M50.1: İç çatışma özeti. İsyanın illeri ve patlak geçmişi de A==B
        // karşılaştırmasına girer — isyan save/load sonrası başka bir bölgeye
        // kayarsa (yani seçim deterministik değilse) test bunu yakalar.
        // M50.4: isyancı tarafın kimliği/adı/doğum anı (M50.2) ve yayılım
        // sayaçları (M50.3) de girdiye bağlandı — yoksa save/load'un bunları
        // bozması A==B'de görünmüyordu.
        var civilWarSave = CivilWarSystem.GetSaveData();
        int rebellionCount = civilWarSave?.Rebellions?.Length ?? 0;
        int outbreakCount = civilWarSave?.LastOutbreak?.Length ?? 0;
        int joinedCount = 0;
        int leftCount = 0;
        int civilWarHash = 0;
        if (civilWarSave?.Rebellions != null)
        {
            foreach (var r in civilWarSave.Rebellions)
            {
                joinedCount += r.JoinedCount;
                leftCount += r.LeftCount;
                string cwStr = r.CountryId + "|" + r.StartDay + "|" + r.RebelCulture + "|" +
                     string.Join(",", r.Provinces ?? Array.Empty<string>()) + "|" +
                     r.RebelCountryId + "|" + r.RebelCountryName + "|" +
                     r.CountrySpawned + "|" + r.SpawnDay + "|" +
                     r.JoinedCount + "|" + r.LeftCount;
                civilWarHash = civilWarHash * 31 + (int)DeterministicRNG.HashString(cwStr);
            }
        }
        if (civilWarSave?.LastOutbreak != null)
        {
            foreach (var o in civilWarSave.LastOutbreak)
            {
                string obStr = o.CountryId + "|" + o.Day;
                civilWarHash = civilWarHash * 31 + (int)DeterministicRNG.HashString(obStr);
            }
        }
        sb.AppendLine($"İç çatışma: isyan={rebellionCount}, patlak_geçmişi={outbreakCount}, " +
                      $"katılan={joinedCount}, ayrılan={leftCount}, hash={civilWarHash}");

        // M52.4: Tanınma sistemi özeti (save/load A==B karşılaştırmasına girer)
        // Doğulanmamış yeni doğan ülkeler, tanıyan ülke sayısı ve ikililer A==B test edilir.
        var recognitionSave = RecognitionSystem.GetSaveData();
        int birthCount = recognitionSave?.Births?.Length ?? 0;
        int recognitionCount = recognitionSave?.Recognitions?.Length ?? 0;
        int recognitionHash = 0;
        if (recognitionSave?.Births != null)
        {
            foreach (var b in recognitionSave.Births)
            {
                string bStr = b.CountryId + "|" + b.ParentId + "|" + b.BirthDay + "|" + b.Reason;
                recognitionHash = recognitionHash * 31 + (int)DeterministicRNG.HashString(bStr);
            }
        }
        if (recognitionSave?.Recognitions != null)
        {
            foreach (var r in recognitionSave.Recognitions)
            {
                string rStr = r.ToString(); // Use ToString for deterministic hash
                recognitionHash = recognitionHash * 31 + (int)DeterministicRNG.HashString(rStr);
            }
        }
        sb.AppendLine($"Tanınma: doğan={birthCount}, tanınma={recognitionCount}, hash={recognitionHash}");

        // M53: Danışman ekibi özeti (save/load A==B karşılaştırmasına girer)
        var advisorSave = AdvisorSystem.GetSaveData();
        int activeAdvisors = advisorSave?.ActiveAdvisors?.Length ?? 0;
        int cooldowns = advisorSave?.Cooldowns?.Length ?? 0;
        int historyCount = advisorSave?.History?.Length ?? 0;
        int advisorHash = 0;
        if (advisorSave?.ActiveAdvisors != null)
        {
            foreach (var a in advisorSave.ActiveAdvisors)
            {
                string aStr = a.Type + "|" + a.ProfileId + "|" + a.HiredDay + "|" + a.AdviceCount + "|" + a.LastAdviceDay;
                advisorHash = advisorHash * 31 + (int)DeterministicRNG.HashString(aStr);
            }
        }
        if (advisorSave?.Cooldowns != null)
        {
            foreach (var c in advisorSave.Cooldowns)
            {
                string cStr = c.Type + "|" + c.DaysRemaining;
                advisorHash = advisorHash * 31 + (int)DeterministicRNG.HashString(cStr);
            }
        }
        if (advisorSave?.History != null)
        {
            foreach (var h in advisorSave.History)
            {
                string hStr = h.Type + "|" + h.AdvisorId + "|" + h.Confidence + "|" + h.GeneratedDay + "|" + h.IsUrgent;
                advisorHash = advisorHash * 31 + (int)DeterministicRNG.HashString(hStr);
            }
        }
        sb.AppendLine($"Danışmanlar: aktif={activeAdvisors}, cooldown={cooldowns}, geçmiş={historyCount}, hash={advisorHash}");

        // M55: İklim sistemi özeti (save/load A==B karşılaştırmasına girer)
        var climateSave = ClimateSystem.GetSaveData();
        int climateCountries = climateSave?.Countries?.Length ?? 0;
        int activePolicies = climateSave?.Countries?.Sum(c => c.ActivePolicies?.Count ?? 0) ?? 0;
        int signedAgreements = climateSave?.Countries?.Sum(c => c.SignedAgreements?.Count ?? 0) ?? 0;
        int triggeredTP = climateSave?.TippingPoints?.Count(tp => tp.Triggered) ?? 0;
        int climateHistoryCount = climateSave?.History?.Count ?? 0;
        int climateHash = 0;
        if (climateSave != null)
        {
            climateHash = (int)(climateSave.GlobalCO2 * 1000) ^ (int)(climateSave.GlobalWarming * 1000) ^
                          (int)(climateSave.CumulativeEmissionsGt * 100) ^ climateSave.YearCounter;
            if (climateSave.TippingPoints != null)
            {
                foreach (var tp in climateSave.TippingPoints)
                    if (tp.Triggered) climateHash ^= (int)DeterministicRNG.HashString(tp.Id);
            }
            if (climateSave.Countries != null)
            {
                foreach (var c in climateSave.Countries)
                {
                    foreach (var p in c.ActivePolicies ?? Enumerable.Empty<string>())
                        climateHash = climateHash * 31 + (int)DeterministicRNG.HashString(p);
                    foreach (var a in c.SignedAgreements ?? Enumerable.Empty<string>())
                        climateHash = climateHash * 31 + (int)DeterministicRNG.HashString(a);
                }
            }
            // M55.3 fix: warming chart history hash
            if (climateSave.History != null)
            {
                foreach (var h in climateSave.History)
                {
                    climateHash = climateHash * 31 + (int)DeterministicRNG.HashString(h.Year.ToString());
                    climateHash = climateHash * 31 + (int)(h.CO2 * 1000);
                    climateHash = climateHash * 31 + (int)(h.Warming * 1000);
                }
            }
        }
        sb.AppendLine($"İklim: CO2={climateSave?.GlobalCO2:F1}ppm, ısınma={climateSave?.GlobalWarming:F2}°C, ülke={climateCountries}, politika={activePolicies}, anlaşma={signedAgreements}, TP={triggeredTP}, geçmiş={climateHistoryCount}, hash={climateHash}");

        // M56: Göç ve Mülteci Krizleri özeti
        var migrationSave = MigrationSystem.GetSaveData();
        int migrationCountries = migrationSave?.Countries?.Length ?? 0;
        int totalRefugees = migrationSave?.Countries?.Sum(c => c.RefugeePopulation) ?? 0;
        int totalFlows = migrationSave?.Flows?.Length ?? 0;
        int totalCrises = migrationSave?.Countries?.Sum(c => c.ActiveCrises?.Length ?? 0) ?? 0;
        int migrationHash = 0;
        if (migrationSave != null)
        {
            if (migrationSave.Countries != null)
            {
                foreach (var c in migrationSave.Countries)
                {
                    migrationHash = migrationHash * 31 + (int)DeterministicRNG.HashString(c.CountryId);
                    migrationHash = migrationHash * 31 + c.RefugeePopulation;
                    migrationHash = migrationHash * 31 + (int)DeterministicRNG.HashString(c.BorderPolicyId);
                    if (c.ActiveCrises != null)
                    {
                        foreach (var cr in c.ActiveCrises)
                        {
                            migrationHash = migrationHash * 31 + (int)DeterministicRNG.HashString(cr.TypeId);
                            migrationHash = migrationHash * 31 + cr.RefugeeCount;
                        }
                    }
                }
            }
            if (migrationSave.Flows != null)
            {
                foreach (var f in migrationSave.Flows)
                {
                    migrationHash = migrationHash * 31 + (int)DeterministicRNG.HashString(f.SourceCountryId);
                    migrationHash = migrationHash * 31 + (int)DeterministicRNG.HashString(f.DestinationCountryId);
                    migrationHash = migrationHash * 31 + f.AnnualFlow;
                }
            }
        }
        sb.AppendLine($"Göç: ülke={migrationCountries}, mülteciler={totalRefugees:N0}, akış={totalFlows}, kriz={totalCrises}, hash={migrationHash}");

        // M60.1: Seçim vaatleri ve güvenilirlik özeti (save/load A==B karşılaştırmasına girer)
        var promiseSave = PromiseSystem.GetSaveData();
        int promiseCountries = promiseSave?.Promises?.GroupBy(p => p.CountryId).Count() ?? 0;
        int totalPromises = promiseSave?.Promises?.Length ?? 0;
        int keptPromises = 0, brokenPromises = 0, activePromiseCount = 0;
        double totalCredibility = 0;
        int credCount = 0;
        int promiseHash = 0;
        if (promiseSave?.Promises != null)
        {
            foreach (var p in promiseSave.Promises.OrderBy(x => x.CountryId).ThenBy(x => x.CreatedDay))
            {
                if (p.Status == 1) keptPromises++;      // Fulfilled
                else if (p.Status == 2) brokenPromises++; // Broken
                else if (p.Status == 0) activePromiseCount++;  // Active
                string pStr = p.CountryId + "|" + p.Category + "|" + p.TargetIndicator + "|" + p.TargetValue + "|" + p.Status + "|" + p.CreatedDay + "|" + p.DeadlineDay;
                promiseHash = promiseHash * 31 + (int)DeterministicRNG.HashString(pStr);
            }
        }
        if (promiseSave?.Credibility != null)
        {
            // Hash'e yalnızca vaat geçmişi olan veya varsayılan (50) olmayan güvenilirlik dahil et
            // Bu, sivil isyan/yeni ülke gibi dinamik oluşturulan varsayılan kayıtların
            // save/load sırasındaki sıra farkından kaynaklı hash çakışmasını önler.
            foreach (var c in promiseSave.Credibility
                .Where(x => x.PromisesMade > 0 || x.PromisesKept > 0 || x.PromisesBroken > 0 || Math.Abs(x.CredibilityScore - 50.0) > 0.001)
                .OrderBy(x => x.CountryId))
            {
                totalCredibility += c.CredibilityScore;
                credCount++;
                string cStr = c.CountryId + "|" + c.CredibilityScore + "|" + c.PromisesKept + "|" + c.PromisesBroken;
                promiseHash = promiseHash * 31 + (int)DeterministicRNG.HashString(cStr);
            }
        }
        double avgCredibility = credCount > 0 ? totalCredibility / credCount : 50.0;
        sb.AppendLine($"Vaatler: ülke={promiseCountries}, toplam={totalPromises}, tutulan={keptPromises}, kırılan={brokenPromises}, aktif={activePromiseCount}, ort_credibility={avgCredibility:F1}, hash={promiseHash}");

        // M60.2: Münazara ve Basın Baskısı özeti (save/load A==B karşılaştırmasına girer)
        var debateSave = DebateSystem.GetSaveData();
        int debateEvents = debateSave?.Events?.Length ?? 0;
        int debateCountries = 0;
        double totalSwing = 0;
        int pressPressureCount = 0;
        int debateHash = 0;
        if (debateSave?.Events != null)
        {
            var countrySet = new HashSet<string>();
            foreach (var e in debateSave.Events)
            {
                countrySet.Add(e.CountryId);
                totalSwing += e.TotalSwing;
                if (Math.Abs(e.TotalSwing) >= DebateSystem.PressPressureThreshold)
                    pressPressureCount++;
                string eStr = e.Id + "|" + e.CountryId + "|" + e.OpponentCountryId + "|" + e.Day + "|" + e.TotalSwing.ToString("R") + "|" + e.Outcome + "|" + e.IsCompleted;
                debateHash = debateHash * 31 + (int)DeterministicRNG.HashString(eStr);
                if (e.Rounds != null)
                {
                    foreach (var r in e.Rounds)
                    {
                        string rStr = r.TopicId + "|" + r.PlayerArgumentId + "|" + r.OpponentArgumentId + "|" + r.SwingEffect.ToString("R");
                        debateHash = debateHash * 31 + (int)DeterministicRNG.HashString(rStr);
                    }
                }
            }
            debateCountries = countrySet.Count;
        }
        sb.AppendLine($"Münazara: ülke={debateCountries}, event={debateEvents}, toplam_swing={totalSwing:F1}, basın_baskısı={pressPressureCount}, hash={debateHash}");

        // M60.3: Koalisyon Pazarlıkları özeti (save/load A==B karşılaştırmasına girer)
        var coalitionSave = CoalitionSystem.GetSaveData();
        int activeCoalitions = coalitionSave?.ActiveCoalitions?.Length ?? 0;
        int coalitionHistory = coalitionSave?.History?.Length ?? 0;
        int activeNegotiations = coalitionSave?.Negotiations?.Length ?? 0;
        int coalitionHash = 0;
        if (coalitionSave?.ActiveCoalitions != null)
        {
            foreach (var a in coalitionSave.ActiveCoalitions)
            {
                string aStr = a.Id + "|" + a.CountryId + "|" + a.LeadingPartyId + "|" + string.Join(",", a.PartnerPartyIds) + "|" + a.Status + "|" + a.FormedDay + "|" + a.PolicyPromises.Length + "|" + a.RedLines.Length;
                coalitionHash = coalitionHash * 31 + (int)DeterministicRNG.HashString(aStr);
            }
        }
        if (coalitionSave?.History != null)
        {
            foreach (var a in coalitionSave.History)
            {
                string aStr = a.Id + "|" + a.CountryId + "|" + a.LeadingPartyId + "|" + string.Join(",", a.PartnerPartyIds) + "|" + a.Status + "|" + a.FormedDay + "|" + a.PolicyPromises.Length + "|" + a.RedLines.Length;
                coalitionHash = coalitionHash * 31 + (int)DeterministicRNG.HashString(aStr);
            }
        }
        if (coalitionSave?.Negotiations != null)
        {
            foreach (var n in coalitionSave.Negotiations)
            {
                string nStr = n.Id + "|" + n.CountryId + "|" + n.LeadingPartyId + "|" + string.Join(",", n.InvitedPartyIds) + "|" + n.Status + "|" + n.StartedDay + "|" + n.Offers.Length;
                coalitionHash = coalitionHash * 31 + (int)DeterministicRNG.HashString(nStr);
            }
        }
        sb.AppendLine($"Koalisyon: aktif={activeCoalitions}, geçmiş={coalitionHistory}, müzakere={activeNegotiations}, hash={coalitionHash}");

        // M60.4: Muhalefet Modu & Geri Dönüş özeti (save/load A==B karşılaştırmasına girer)
        var oppositionSave = OppositionSystem.GetSaveData();
        int oppCountries = oppositionSave?.Countries?.Length ?? 0;
        int inOppositionCount = oppositionSave?.Countries?.Count(c => c.IsInOpposition) ?? 0;
        double totalOppSupport = 0;
        int oppHash = 0;
        if (oppositionSave?.Countries != null)
        {
            foreach (var c in oppositionSave.Countries.OrderBy(x => x.CountryId))
            {
                if (c.IsInOpposition)
                {
                    totalOppSupport += c.Support;
                    string cStr = c.CountryId + "|" + c.PartyId + "|" + c.IsInOpposition + "|" + c.Support + "|" + c.ParliamentActionsCount + "|" + c.MediaActionsCount + "|" + c.ProtestActionsCount + "|" + c.ScandalsExposed + "|" + c.ElectionCancelled + "|" + c.CoupRisk + "|" + c.CivilWarRisk;
                    oppHash = oppHash * 31 + (int)DeterministicRNG.HashString(cStr);
                }
            }
        }
        double avgOppSupport = inOppositionCount > 0 ? totalOppSupport / inOppositionCount : 0.0;
        sb.AppendLine($"Muhalefet: ülke={oppCountries}, muhalefette={inOppositionCount}, ort_destek={avgOppSupport:F1}, hash={oppHash}");

        // M61.1: Stratejik Emtia Piyasası özeti (save/load A==B karşılaştırmasına girer)
        var commoditySave = CommodityMarketSystem.GetSaveData();
        int commodityCount = commoditySave?.Commodities?.Length ?? 0;
        int activeShockCount = commoditySave?.ActiveShocks?.Length ?? 0;
        int commodityHash = 0;
        if (commoditySave?.Commodities != null)
        {
            foreach (var c in commoditySave.Commodities.OrderBy(x => x.Id))
            {
                string cStr = c.Id + "|" + c.CurrentPrice.ToString("R") + "|" + c.CurrentSupply.ToString("R") + "|" + c.CurrentDemand.ToString("R");
                commodityHash = commodityHash * 31 + (int)DeterministicRNG.HashString(cStr);
            }
        }
        if (commoditySave?.ActiveShocks != null)
        {
            foreach (var s in commoditySave.ActiveShocks.OrderBy(x => x.Id))
            {
                string sStr = s.Id + "|" + s.Multiplier.ToString("R") + "|" + s.RemainingDays;
                commodityHash = commodityHash * 31 + (int)DeterministicRNG.HashString(sStr);
            }
        }
        double oilPrice = commoditySave?.Commodities?.FirstOrDefault(c => c.Id == "oil")?.CurrentPrice ?? 0.0;
        double gasPrice = commoditySave?.Commodities?.FirstOrDefault(c => c.Id == "natural_gas")?.CurrentPrice ?? 0.0;
        double wheatPrice = commoditySave?.Commodities?.FirstOrDefault(c => c.Id == "wheat")?.CurrentPrice ?? 0.0;
        double chipPrice = commoditySave?.Commodities?.FirstOrDefault(c => c.Id == "semiconductor")?.CurrentPrice ?? 0.0;
        double rarePrice = commoditySave?.Commodities?.FirstOrDefault(c => c.Id == "rare_earth")?.CurrentPrice ?? 0.0;
        sb.AppendLine($"Emtia: emtia={commodityCount}, şok={activeShockCount}, petrol=${oilPrice:F2}, gaz=${gasPrice:F2}, buğday=${wheatPrice:F2}, çip=${chipPrice:F2}, nadir=${rarePrice:F0}, hash={commodityHash}");

        // M61.2: İkili Ticaret Anlaşmaları özeti (save/load A==B karşılaştırmasına girer)
        var bilateralSave = BilateralTradeSystem.GetSaveData();
        int agrCount = bilateralSave?.Agreements?.Length ?? 0;
        int tariffCount = bilateralSave?.Tariffs?.Length ?? 0;
        int embargoCount = bilateralSave?.Embargoes?.Length ?? 0;
        int disputeCount = bilateralSave?.Disputes?.Length ?? 0;
        int bilateralHash = 0;
        if (bilateralSave != null)
        {
            if (bilateralSave.Agreements != null)
            {
                foreach (var a in bilateralSave.Agreements.OrderBy(x => x.Id))
                {
                    string aStr = a.Id + "|" + a.Type + "|" + a.CountryA + "|" + a.CountryB + "|" + a.Active + "|" + a.DaySigned + "|" + a.DurationDays;
                    bilateralHash = bilateralHash * 31 + (int)DeterministicRNG.HashString(aStr);
                }
            }
            if (bilateralSave.Embargoes != null)
            {
                foreach (var e in bilateralSave.Embargoes.OrderBy(x => x.Id))
                {
                    string eStr = e.Id + "|" + e.Type + "|" + e.InitiatorId + "|" + e.TargetId + "|" + e.Active + "|" + e.DayStarted + "|" + e.DurationDays;
                    bilateralHash = bilateralHash * 31 + (int)DeterministicRNG.HashString(eStr);
                }
            }
        }
        sb.AppendLine($"İkiliTicaret: anlaşma={agrCount}, tarife={tariffCount}, ambargo={embargoCount}, uyuşmazlık={disputeCount}, hash={bilateralHash}");

        // M61.3: Ticaret Koridorları özeti (save/load A==B karşılaştırmasına girer)
        var tradeRouteSave = TradeRouteSystem.GetSaveData();
        int corridorCount = tradeRouteSave?.Corridors?.Length ?? 0;
        int incidentCount = tradeRouteSave?.ActiveIncidents?.Length ?? 0;
        int tradeRouteHash = 0;
        if (tradeRouteSave != null)
        {
            if (tradeRouteSave.Corridors != null)
            {
                foreach (var c in tradeRouteSave.Corridors.OrderBy(x => x.Id))
                {
                    string cStr = c.Id + "|" + c.Type + "|" + c.OriginCountryId + "|" + c.DestinationCountryId + "|" + c.Status + "|" + c.SecurityLevel.ToString("R") + "|" + c.CurrentEfficiency.ToString("R");
                    tradeRouteHash = tradeRouteHash * 31 + (int)DeterministicRNG.HashString(cStr);
                }
            }
            if (tradeRouteSave.ActiveIncidents != null)
            {
                foreach (var i in tradeRouteSave.ActiveIncidents.OrderBy(x => x.Id))
                {
                    string iStr = i.Id + "|" + i.CorridorId + "|" + i.Reason + "|" + i.Severity.ToString("R") + "|" + i.DayStarted + "|" + i.DurationDays;
                    tradeRouteHash = tradeRouteHash * 31 + (int)DeterministicRNG.HashString(iStr);
                }
            }
        }
        sb.AppendLine($"TicaretKoridorları: koridor={corridorCount}, olay={incidentCount}, hash={tradeRouteHash}");

        // M61.4: Merkez Bankası ve IMF özeti (save/load A==B karşılaştırmasına girer)
        var centralBankSave = CentralBankSystem.GetSaveData();
        int bankCount = centralBankSave?.CentralBanks?.Length ?? 0;
        int imfProgramCount = centralBankSave?.IMFPrograms?.Length ?? 0;
        int reviewCount = centralBankSave?.ReviewHistory?.Length ?? 0;
        int centralBankHash = 0;
        if (centralBankSave != null)
        {
            if (centralBankSave.CentralBanks != null)
            {
                foreach (var b in centralBankSave.CentralBanks.OrderBy(x => x.CountryId))
                {
                    string bStr = b.CountryId + "|" + b.PolicyRate.ToString("R") + "|" + b.ForeignReserves.ToString("R") + "|" + b.ExchangeRate.ToString("R") + "|" + b.Stance;
                    centralBankHash = centralBankHash * 31 + (int)DeterministicRNG.HashString(bStr);
                }
            }
            if (centralBankSave.IMFPrograms != null)
            {
                foreach (var p in centralBankSave.IMFPrograms.OrderBy(x => x.Id))
                {
                    string pStr = p.Id + "|" + p.Type + "|" + p.Active + "|" + p.TotalAmount.ToString("R") + "|" + p.DisbursedAmount.ToString("R") + "|" + p.CompletedReviews;
                    centralBankHash = centralBankHash * 31 + (int)DeterministicRNG.HashString(pStr);
                }
            }
        }
        double avgPolicyRate = centralBankSave?.CentralBanks?.Average(b => b.PolicyRate) ?? 0.0;
        double totalReserves = centralBankSave?.CentralBanks?.Sum(b => b.ForeignReserves) ?? 0.0;
        int activeIMF = centralBankSave?.IMFPrograms?.Count(p => p.Active) ?? 0;
        sb.AppendLine($"MerkezBankası: banka={bankCount}, ort_faiz={avgPolicyRate:F2}%, toplam_rezerv=${totalReserves:F1}mld, IMF_programı={imfProgramCount}, aktif_IMF={activeIMF}, hash={centralBankHash}");

        // M62.1: Çok Maddeli Pazarlık Masası özeti (save/load A==B karşılaştırmasına girer)
        var negotiationSave = NegotiationSystem.GetSaveData();
        int activeSessions = negotiationSave?.ActiveSessions?.Length ?? 0;
        int negotiationHistoryCount = negotiationSave?.History?.Length ?? 0;
        int negotiationHash = 0;
        if (negotiationSave != null)
        {
            if (negotiationSave.ActiveSessions != null)
            {
                foreach (var s in negotiationSave.ActiveSessions.OrderBy(x => x.Id))
                {
                    int itemsHash = 0;
                    if (s.ItemsOnTable != null)
                    {
                        foreach (var i in s.ItemsOnTable.OrderBy(x => x.Type.ToString()))
                        {
                            string iStr = i.Type + "|" + i.BaseValue + "|" + i.TargetCountryId;
                            itemsHash = itemsHash * 31 + (int)DeterministicRNG.HashString(iStr);
                        }
                    }
                    string sStr = s.Id + "|" + s.InitiatorId + "|" + s.TargetId + "|" + s.State + "|" + s.AcceptanceScore.ToString("R") + "|" + itemsHash;
                    negotiationHash = negotiationHash * 31 + (int)DeterministicRNG.HashString(sStr);
                }
            }
            if (negotiationSave.History != null)
            {
                foreach (var s in negotiationSave.History.OrderBy(x => x.Id))
                {
                    int itemsHash = 0;
                    if (s.ItemsOnTable != null)
                    {
                        foreach (var i in s.ItemsOnTable.OrderBy(x => x.Type.ToString()))
                        {
                            string iStr = i.Type + "|" + i.BaseValue + "|" + i.TargetCountryId;
                            itemsHash = itemsHash * 31 + (int)DeterministicRNG.HashString(iStr);
                        }
                    }
                    string sStr = s.Id + "|" + s.InitiatorId + "|" + s.TargetId + "|" + s.State + "|" + s.AcceptanceScore.ToString("R") + "|" + itemsHash;
                    negotiationHash = negotiationHash * 31 + (int)DeterministicRNG.HashString(sStr);
                }
            }
        }
        sb.AppendLine($"PazarlıkMasası: aktif={activeSessions}, geçmiş={negotiationHistoryCount}, hash={negotiationHash}");

        // M62.2: Gizli Anlaşmalar özeti
        var negotiationSave2 = NegotiationSystem.GetSaveData();
        int secretCount = negotiationSave2?.SecretAgreements?.Length ?? 0;
        int leakedCount = negotiationSave2?.SecretAgreements?.Count(s => s.IsLeaked) ?? 0;
        int secretHash = 0;
        if (negotiationSave2?.SecretAgreements != null)
        {
            foreach (var s in negotiationSave2.SecretAgreements.OrderBy(x => x.Id))
            {
                string sStr = s.Id + "|" + s.Type + "|" + s.InitiatorId + "|" + s.TargetId + "|" + s.Active + "|" + s.IsLeaked + "|" + s.StartDay;
                secretHash = secretHash * 31 + (int)DeterministicRNG.HashString(sStr);
            }
        }
        sb.AppendLine($"GizliAnlaşmalar: toplam={secretCount}, sızdırılan={leakedCount}, hash={secretHash}");

        // M63.2: Karakter Yaşlanması, Sağlık & Enerji özeti (save/load A==B karşılaştırmasına girer)
        var agingSave = CharacterAgingSystem.GetSaveData();
        int agingCountries = agingSave?.HealthStates?.Length ?? 0;
        int totalHealthEvents = agingSave?.HealthStates?.Sum(s => s.State?.History?.Count ?? 0) ?? 0;
        int agingHash = 0;
        if (agingSave?.HealthStates != null)
        {
            foreach (var hs in agingSave.HealthStates.OrderBy(x => x.CountryId))
            {
                if (hs?.State != null)
                {
                    string hsStr = hs.CountryId + "|" + hs.State.Age + "|" + hs.State.Health + "|" + hs.State.Energy + "|" + hs.State.Stress + "|" + hs.State.YearsInOffice + "|" + hs.State.HasChronicCondition + "|" + hs.State.ChronicConditionId + "|" + hs.State.ChronicConditionSeverity + "|" + hs.State.History.Count;
                    agingHash = agingHash * 31 + (int)DeterministicRNG.HashString(hsStr);
                }
            }
        }
        sb.AppendLine($"Yaşlanma: ülke={agingCountries}, olay={totalHealthEvents}, hash={agingHash}");

        // M63.3: Halef Yetiştirme (Succession) özeti (save/load A==B karşılaştırmasına girer)
        var successionSave = SuccessionSystem.GetSaveData();
        int candidateCount = successionSave?.Candidates?.Length ?? 0;
        int activeProcessCount = successionSave?.ActiveProcesses?.Length ?? 0;
        int completedProcessCount = successionSave?.CompletedProcesses?.Length ?? 0;
        int successionHash = 0;
        if (successionSave?.Candidates != null)
        {
            foreach (var c in successionSave.Candidates.OrderBy(x => x.CountryId).ThenBy(x => x.Id))
            {
                string cStr = c.Id + "|" + c.CountryId + "|" + c.Age + "|" + c.Origin + "|" + c.Loyalty + "|" + c.Competence + "|" + c.Popularity + "|" + c.IsDesignated + "|" + c.TrainingLevel;
                successionHash = successionHash * 31 + (int)DeterministicRNG.HashString(cStr);
            }
        }
        if (successionSave?.ActiveProcesses != null)
        {
            foreach (var p in successionSave.ActiveProcesses.OrderBy(x => x.CountryId).ThenBy(x => x.Id))
            {
                string pStr = p.Id + "|" + p.CountryId + "|" + p.LeaderId + "|" + p.HeirId + "|" + p.Status + "|" + p.TrainingProgress + "|" + p.StartDay + "|" + p.IsCompleted;
                successionHash = successionHash * 31 + (int)DeterministicRNG.HashString(pStr);
            }
        }
        if (successionSave?.CompletedProcesses != null)
        {
            foreach (var p in successionSave.CompletedProcesses.OrderBy(x => x.CountryId).ThenBy(x => x.Id))
            {
                string pStr = p.Id + "|" + p.CountryId + "|" + p.LeaderId + "|" + p.HeirId + "|" + p.Status + "|" + p.CompletionReason + "|" + p.CompletedDay;
                successionHash = successionHash * 31 + (int)DeterministicRNG.HashString(pStr);
            }
        }
        sb.AppendLine($"HalefSistemi: aday={candidateCount}, aktif_süreç={activeProcessCount}, tamamlanan={completedProcessCount}, hash={successionHash}");

        if (leaderCount > 0)
        {
            foreach (var kv in LeaderSystem.All.OrderBy(k => k.Key))
            {
                var l = kv.Value;
                sb.AppendLine($"  {l.CountryId}: {l.FirstName} {l.LastName} ({l.Age}yr, {l.Party}, {l.Ideology}, Dip={l.Diplomacy}, Adm={l.Administration}, Cha={l.Charisma}, Mil={l.Military}, Int={l.Intelligence}, Eco={l.Economy}, traits={string.Join(",", l.Traits)})");
            }
        }

        // M68.1: FocusRewards özeti (save/load A==B karşılaştırmasına girer)
        var rewardsSave = FocusSystem.GetRewardsSaveData();
        int timedCount = rewardsSave?.TimedEffects?.Length ?? 0;
        int researchBonusCount = rewardsSave?.ResearchBonuses?.Length ?? 0;
        int flagCount = rewardsSave?.CountryFlags?.Length ?? 0;
        int rewardsHash = 0;
        if (rewardsSave?.TimedEffects != null)
        {
            foreach (var t in rewardsSave.TimedEffects.OrderBy(x => x.CountryId).ThenBy(x => x.EffectId))
            {
                string tStr = t.CountryId + "|" + t.EffectId + "|" + t.RemainingDays;
                rewardsHash = rewardsHash * 31 + (int)DeterministicRNG.HashString(tStr);
            }
        }
        if (rewardsSave?.ResearchBonuses != null)
        {
            foreach (var r in rewardsSave.ResearchBonuses.OrderBy(x => x.CountryId).ThenBy(x => x.Category))
            {
                string rStr = r.CountryId + "|" + r.Category + "|" + r.RemainingDays + "|" + r.UsesRemaining + "|" + r.SpeedBonusPercent.ToString("R");
                rewardsHash = rewardsHash * 31 + (int)DeterministicRNG.HashString(rStr);
            }
        }
        if (rewardsSave?.CountryFlags != null)
        {
            foreach (var f in rewardsSave.CountryFlags.OrderBy(x => x.CountryId).ThenBy(x => x.Flag))
            {
                string fStr = f.CountryId + "|" + f.Flag + "|" + f.DurationDays + "|" + f.Value;
                rewardsHash = rewardsHash * 31 + (int)DeterministicRNG.HashString(fStr);
            }
        }
        sb.AppendLine($"OdakÖdülleri: süreli_etki={timedCount}, araştırma_bonusu={researchBonusCount}, bayrak={flagCount}, hash={rewardsHash}");

        return sb.ToString();
    }

    /// <summary>
    /// M33: --soak-test için label'sız çekirdek özeti (public erişim).
    /// </summary>
    public static string GetSummaryCore() => BuildSummaryCore();

    public static void FindDiff(string a, string b)
    {
        var linesA = a.Split('\n');
        var linesB = b.Split('\n');
        int max = Math.Max(linesA.Length, linesB.Length);
        int diffCount = 0;
        for (int i = 0; i < max; i++)
        {
            string la = i < linesA.Length ? linesA[i] : "(EOF)";
            string lb = i < linesB.Length ? linesB[i] : "(EOF)";
            if (la != lb)
            {
                diffCount++;
                GD.Print($"[Diff] Satır {i+1}:");
                GD.Print($"  A: {la}");
                GD.Print($"  B: {lb}");
            }
        }
        GD.Print($"[Diff] Toplam farklı satır: {diffCount}");
    }
}