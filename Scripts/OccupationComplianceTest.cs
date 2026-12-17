using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// M67: Occupation Compliance/Collaboration headless test (--occupation-compliance-test).
/// Partial class for GameManager - keeps test code out of main GameManager.cs
/// </summary>
public partial class GameManager
{
    /// <summary>
    /// M67: Occupation Compliance/Collaboration headless testi (--occupation-compliance-test).
    ///
    /// Minimal test — world setup + core compliance mantığını test eder:
    ///   1) Dünya kurulumu (provinces, ownership, world ready)
    ///   2) LoadSettings — JSON ayarları yüklenir
    ///   3) ResetCompliance — state temizlenir
    ///   4) OnProvinceOccupied/Liberate — compliance kaydı oluşturulup silinir
    ///   5) GetAverageCompliance, GetRequiredSuppression, GetGarrisonEfficiency — metodlar çağrılır
    ///   6) AdvanceCompliance — compliance/collaboration büyümesi
    ///   7) Save/Load — compliance state A==B
    ///   8) ResistanceSystem entegrasyonu — GetAverageCompliance çağrılır
    /// </summary>
    private void RunOccupationComplianceTest()
    {
        GD.Print("=========================================");
        GD.Print("  M67: OCCUPATION COMPLIANCE TEST (--occupation-compliance-test)");
        GD.Print("=========================================");

        bool ok = true;
        DeterministicRNG.InitializeForNewGame(0x4D3637_434FUL);

        // ---- 0) Dünya kurulumu (RunOccupationTest ile aynı pattern) ----
        var source = new ProceduralProvinceSource();
        var provinces = source.LoadProvinces().ToList();
        ProvinceOwnershipSystem.InitializeFromProvinces(provinces);
        ProvinceCultureSystem.GenerateFor(provinces, ScenarioSystem.ActiveId);

        OccupationSystem.SetWorld(provinces);
        OccupationSystem.ResetForNewGame();
        OccupationSystem.LoadSettings();

        bool worldOk = provinces.Count > 0 && OccupationSystem.IsReady;
        GD.Print($"[ComplianceTest] 0) World setup: {provinces.Count} provinces, world ready: {OccupationSystem.IsReady} ({worldOk})");
        if (!worldOk)
        {
            GD.PrintErr("[ComplianceTest] HATA: dünya kurulamadı");
            GetTree().Quit(1);
            return;
        }

        // ---- 1) Ayarları yükle ----
        OccupationSystem.LoadComplianceSettings();
        GD.Print($"[ComplianceTest] 1) LoadSettings: base={OccupationSystem.CSettings?.ComplianceGrowthBase ?? -1:F3}, resistBase={OccupationSystem.CSettings?.ResistanceTargetBase ?? -1:F1}");
        if (OccupationSystem.CSettings == null) ok = false;

        // ---- 2) State reset ----
        OccupationSystem.ResetCompliance();
        bool resetOk = OccupationSystem.ComplianceByProvince.Count == 0;
        GD.Print($"[ComplianceTest] 2) ResetCompliance: count={OccupationSystem.ComplianceByProvince.Count} ({resetOk})");
        if (!resetOk) ok = false;

        // Find a test province owned by one country that we can "occupy"
        var byId = new Dictionary<string, ProvinceData>(StringComparer.Ordinal);
        foreach (var p in provinces)
            if (p != null && !string.IsNullOrEmpty(p.Id)) byId[p.Id] = p;

        // Pick a province owned by some country
        string testProvince = null;
        string testPreWarOwner = null;
        foreach (var p in provinces)
        {
            if (p != null && !string.IsNullOrEmpty(p.Id))
            {
                string owner = ProvinceOwnershipSystem.GetProvinceOwner(p.Id);
                if (owner != "?" && !string.IsNullOrEmpty(owner))
                {
                    testProvince = p.Id;
                    testPreWarOwner = owner;
                    break;
                }
            }
        }

        if (string.IsNullOrEmpty(testProvince))
        {
            GD.PrintErr("[ComplianceTest] HATA: test için uygun il bulunamadı");
            ok = false;
            GetTree().Quit(ok ? 0 : 1);
            return;
        }

        string testOccupier = "TST";

        // ---- 3) Compliance kaydı oluştur/sil ----
        OccupationSystem.OnProvinceOccupied(testProvince, testOccupier, testPreWarOwner);
        var state = OccupationSystem.GetComplianceState(testProvince);
        bool created = state != null && state.Compliance == 0.0 && state.Collaboration == 0.0;
        GD.Print($"[ComplianceTest] 3a) OnProvinceOccupied: province={testProvince}, preWar={testPreWarOwner}, state!=null={state != null}, comp={state?.Compliance ?? -1:F1}, collab={state?.Collaboration ?? -1:F1} ({created})");
        if (!created) ok = false;

        OccupationSystem.OnProvinceLiberated(testProvince);
        var afterLiberate = OccupationSystem.GetComplianceState(testProvince);
        bool removed = afterLiberate == null;
        GD.Print($"[ComplianceTest] 3b) OnProvinceLiberated: silindi={removed} ({removed})");
        if (!removed) ok = false;

        // ---- 4) Core metodlar (state olmadan) ----
        double avgComp = OccupationSystem.GetAverageCompliance(testOccupier);
        // For non-existent province, suppression/efficiency should return 0 (safe defaults)
        double suppression = OccupationSystem.GetRequiredSuppression("NONEXISTENT");
        double efficiency = OccupationSystem.GetGarrisonEfficiency("NONEXISTENT");
        bool methodsOk = avgComp >= 0.0 && suppression == 0.0 && efficiency == 0.0;
        GD.Print($"[ComplianceTest] 4) Core methods: avgComp={avgComp:F1}, suppression={suppression:F1}, efficiency={efficiency:F3} ({methodsOk})");
        if (!methodsOk) ok = false;

        // Also test with actual occupied province
        ProvinceOwnershipSystem.SetProvinceOwner(testProvince, testOccupier);
        OccupationSystem.OnProvinceOccupied(testProvince, testOccupier, testPreWarOwner);
        state = OccupationSystem.GetComplianceState(testProvince);
        double realSuppression = OccupationSystem.GetRequiredSuppression(testProvince);
        double realEfficiency = OccupationSystem.GetGarrisonEfficiency(testProvince);
        bool realMethodsOk = realSuppression >= 10.0 && realSuppression <= 100.0 && realEfficiency >= 0.0 && realEfficiency <= 1.0;
        GD.Print($"[ComplianceTest] 4b) Real province methods: suppression={realSuppression:F1}, efficiency={realEfficiency:F3} ({realMethodsOk})");
        if (!realMethodsOk) ok = false;

        // ---- 5) State ile compliance büyümesi ----
        // Province must be occupied and owned by the occupier for growth to happen
        ProvinceOwnershipSystem.SetProvinceOwner(testProvince, testOccupier);
        OccupationSystem.OnProvinceOccupied(testProvince, testOccupier, testPreWarOwner);
        state = OccupationSystem.GetComplianceState(testProvince);
        double compBefore = state.Compliance;
        double collabBefore = state.Collaboration;

        // Güncelle (barışta simülasyon - atPeace=true döndürecek proxy)
        OccupationSystem.AdvanceCompliance(1);
        double compAfter = state.Compliance;
        double collabAfter = state.Collaboration;
        bool grew = compAfter > compBefore && collabAfter > collabBefore;
        GD.Print($"[ComplianceTest] 5) AdvanceCompliance: province={testProvince}, comp {compBefore:F2}→{compAfter:F2}, collab {collabBefore:F2}→{collabAfter:F2} ({grew})");
        if (!grew) ok = false;

        // ---- 6) Save/Load ----
        var saveData = OccupationSystem.GetComplianceSaveData();
        OccupationSystem.ResetCompliance();
        OccupationSystem.LoadComplianceSaveData(saveData);
        var loadedState = OccupationSystem.GetComplianceState(testProvince);
        bool saveLoadOk = loadedState != null &&
            Math.Abs(loadedState.Compliance - compAfter) < 0.01 &&
            Math.Abs(loadedState.Collaboration - collabAfter) < 0.01;
        GD.Print($"[ComplianceTest] 6) Save/Load: comp {compAfter:F2}→{loadedState?.Compliance ?? -1:F2}, collab {collabAfter:F2}→{loadedState?.Collaboration ?? -1:F2} ({saveLoadOk})");
        if (!saveLoadOk) ok = false;

        // ---- 7) ResistanceSystem entegrasyonu ----
        double avgForResist = OccupationSystem.GetAverageCompliance("NONEXISTENT");
        bool resistOk = avgForResist >= 0.0;
        GD.Print($"[ComplianceTest] 7) Resistance integration: avg={avgForResist:F1} ({resistOk})");
        if (!resistOk) ok = false;

        // Cleanup
        OccupationSystem.ResetCompliance();

        GD.Print(ok ? "[ComplianceTest] SONUÇ: PASS ✓" : "[ComplianceTest] SONUÇ: FAIL ✗");
        GD.Print("=========================================");
        GetTree().Quit(ok ? 0 : 1);
    }
}