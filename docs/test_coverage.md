# Auditul testelor directe · 2.3.19

Bază [3c263b5](https://github.com/Lexod24/network-monitor-diagnostic/tree/3c263b5). Din **119 clase**, 89 au cel puțin o referință directă în teste și **30 nu au**. Cele trei clase P0 fără referințe directe sunt în Cleanup și Memory. Începe cu ștergerea pe date temporare izolate, apoi cu închiderea unui proces creat de test.

## Cum se citește raportul

- Am analizat semantic cu Roslyn sursele compilate de [build-ul de test](../tests/build-test-app.ps1). Inventarul cuprinde toate clasele din cele zece directoare cerute, inclusiv subdirectoare, modele, adaptoare și clase imbricate. Declarațiile partial se numără o dată. Interfețele, structurile și enumerările sunt excluse.
- Unitatea de numărare este metoda din [SelfTests](../src/Tests) cu nume de forma `Test` urmat de cel puțin un caracter. Sunt 21, inclusiv metodele apelate din alte teste. Numerele între paranteze trimit la indexul de mai jos.
- **Da** înseamnă că metoda construiește clasa sau folosește un membru declarat de ea, inclusiv în lambda. Număr o singură dată fiecare pereche metodă–clasă. Nu număr simpla declarare a tipului, referințele prin interfețe, apelurile indirecte sau testele WebView2 separate.
- **Nu** înseamnă zero referințe directe după această regulă. De exemplu, `VerifyInstalledGameDiscovery` verifică deja parserul de jocuri, iar `PlanFixture.Connect` exercită autentificarea. Metodele auxiliare `Test(...)`, `Verify…` și fabricile de date nu adaugă metode în total.
- Acesta este un inventar static. Un constructor sau un câmp accesat nu demonstrează verificarea comportamentului. De exemplu, pentru `GameProcesses` și `LoadLatencyTestDialog` apare numai constructorul. Pentru `HttpsProbe` sunt verificate clasificarea și proxy-ul, fără un apel direct la `Execute`.
- Prioritatea indică impactul unei erori, inclusiv pentru clasele deja atinse. **P0** ștergere sau terminare de procese, **P1** configurare persistentă, acces la sistem, rețea ori intrări externe, **P2** decizii, sincronizare și calcule, **P3** prezentare și modele simple. Nu reprezintă o listă de defecte confirmate.

## Inventar

Mai întâi apar cele 30 de clase fără referințe directe, în ordinea propusă pentru verificare. Urmează clasele cu referințe, grupate pe directoare. Căile sunt relative la `src/`.

| Clasă | Folder | Teste directe | Risc | Prioritate |
|---|---|---|---|---|
| `WindowsCleanupStorage.ReviewedFile` | Cleanup | Nu · 0 | Ștergere prin FileInfo.Delete. Verifică prin Inspect pe fișiere temporare izolate. | P0 |
| `WindowsCleanupStorage` | Cleanup | Nu · 0 | Selectarea fișierului pentru ștergere. Verifică atributele și directoarele redirecționate. | P0 |
| `WindowsMemoryProcesses.RunningProcess` | Memory | Nu · 0 | CloseMainWindow și Kill. Folosește doar procese de test lansate de suită. | P0 |
| `GameSettings` | GameBooster | Nu · 0 | Scriere și ștergere de valori în registry. Păstrează valorile vecine. | P1 |
| `WindowsPreferences` | Monitoring | Nu · 0 | Persistența pornirii automate și a curățării la ieșire. | P1 |
| `WindowsUpdates` | Monitoring | Nu · 0 | Descărcare și aplicare de pachete. Verifică refuzul unui pachet nevalid. | P1 |
| `WindowsAnalysisClient` | Monitoring | Nu · 0 | Expediere de date către furnizorul AI și deconectare. | P1 |
| `PlanSignIn` | Integrations/ChatGpt/Plan | Nu · 0 | Autorizare și validarea răspunsului. Există probe prin PlanFixture.Connect. | P1 |
| `PlanCallback` | Integrations/ChatGpt/Plan | Nu · 0 | Ascultător local și parsare OAuth. Există probe prin SelfTestLoopbackCallback. | P1 |
| `NetworkProbe.WindowsProbeSource` | Network | Nu · 0 | Adaptor ICMP, DNS, HTTPS și evenimente Windows. Simulările ocolesc adaptorul. | P1 |
| `WindowsSampleSource` | Monitoring | Nu · 0 | Captură de rețea și scriere CSV. Verifică erorile de scriere. | P1 |
| `WindowsRouteProbe` | Monitoring | Nu · 0 | Lansarea trasării rutei și preluarea rezultatului. | P1 |
| `DnsProbe` | Network | Nu · 0 | Rezoluție externă. Verifică eșecul parțial și expirarea. | P1 |
| `IcmpProbe` | Network | Nu · 0 | Ping. Verifică diferența dintre expirare și lipsa accesului. | P1 |
| `InstalledGameCatalog` | GameBooster/Catalog | Nu · 0 | Parsarea manifestelor externe. Verificări existente în VerifyInstalledGameDiscovery. | P1 |
| `GameRuntime` | GameBooster | Nu · 0 | Pornirea executabilului jocului și inițializarea capturii. | P1 |
| `WindowsGamePriority` | GameBooster | Nu · 0 | Schimbarea priorității unui proces și validarea identității. | P1 |
| `WindowsGamePower` | GameBooster | Nu · 0 | Modificarea planului de energie al sistemului. | P1 |
| `WindowsReportStorage` | Monitoring | Nu · 0 | Scrierea raportului și deschiderea folderului de jurnale. | P1 |
| `PlanRuntime.RefreshMutex` | Integrations/ChatGpt/Plan | Nu · 0 | Blocarea reînnoirilor simultane și eliberarea mutexului. | P2 |
| `CleanupRuntime.TimerAdapter` | Cleanup | Nu · 0 | Gestionarea temporizatorului de curățare. | P2 |
| `WindowsHardware.Volume` | SystemHealth | Nu · 0 | Volum indisponibil sau demontat în timpul citirii. | P2 |
| `NetworkMessages` | Localization/Rules | Nu · 0 | Interpretarea codurilor cu număr de evenimente. Verificări prin Localization. | P2 |
| `TranslationLookup` | Localization/Rules | Nu · 0 | Alegerea traducerii de rezervă. Verificări prin Localization. | P2 |
| `LanguageFormat` | Localization/Rules | Nu · 0 | Cultură și substituirea parametrilor de format. | P2 |
| `ApplicationLabels` | Localization/Rules | Nu · 0 | Etichete de interfață în engleză și română. | P3 |
| `DiagnosticLabels` | Localization/Rules | Nu · 0 | Textele diagnosticului. | P3 |
| `InstalledGame` | GameBooster/Catalog | Nu · 0 | Date de catalog verificate prin VerifyInstalledGameDiscovery. | P3 |
| `InternetTargetDefinition` | Models | Nu · 0 | Model de destinație. Verifică asocierea numelui cu adresa. | P3 |
| `LoadLatencyResult` | Network/LoadLatency | Nu · 0 | Model de rezultat al măsurătorii sub sarcină. | P3 |
| `CleanupCatalog` | Cleanup | Da · 1 (3) | Selecția datelor pentru ștergere | P1 |
| `CleanupPaths` | Cleanup | Da · 1 (3) | Ștergere și validarea căii | P0 |
| `CleanupRemoval` | Cleanup | Da · 1 (3) | Ștergere și validarea căii | P0 |
| `CleanupRuntime` | Cleanup | Da · 1 (3) | Selecția datelor pentru ștergere | P1 |
| `CleanupScanner` | Cleanup | Da · 1 (3) | Selecția datelor pentru ștergere | P1 |
| `CleanupSelection` | Cleanup | Da · 1 (3) | Selecția datelor pentru ștergere | P1 |
| `CleanupText` | Cleanup | Da · 1 (3) | Text și localizare | P3 |
| `ConnectionAlertTracker` | Diagnostics | Da · 1 (5) | Alerte, măsurători și inventar | P2 |
| `CsvLogger` | Diagnostics | Da · 2 (5, 14) | Persistență și recuperarea datelor | P1 |
| `DiagnosticEngine` | Diagnostics | Da · 4 (4, 5, 6, 17) | Diagnostic și agregare | P2 |
| `DiagnosticEvidence` | Diagnostics | Da · 1 (6) | Diagnostic și agregare | P2 |
| `DiagnosticStatistics` | Diagnostics | Da · 1 (6) | Diagnostic și agregare | P2 |
| `MonitoringSessionPolicy` | Diagnostics | Da · 1 (14) | Controlul sesiunii și intervale | P2 |
| `ReportExportFormatter` | Diagnostics | Da · 1 (1) | Confidențialitatea raportului | P1 |
| `SegmentAssessment` | Diagnostics | Da · 1 (6) | Diagnostic și agregare | P2 |
| `WindowsDiagnosticEventContext` | Diagnostics | Da · 1 (6) | Diagnostic și agregare | P2 |
| `BenchmarkBoost` | GameBooster | Da · 1 (7) | Plan de energie și prioritate | P1 |
| `BenchmarkConfiguration` | GameBooster | Da · 1 (7) | Calcule și interpretare | P2 |
| `BenchmarkHistory` | GameBooster | Da · 1 (7) | Persistență și recuperarea datelor | P1 |
| `BenchmarkSummary` | GameBooster | Da · 1 (7) | Calcule și interpretare | P2 |
| `GameDetection.GameScan` | GameBooster | Da · 2 (2, 7) | Date de intrare sau rezultat | P3 |
| `GameDetection` | GameBooster | Da · 3 (2, 7, 8) | Identificare și acces la procese | P1 |
| `GamePeaks` | GameBooster | Da · 1 (7) | Calcule și interpretare | P2 |
| `GamePowerPlan` | GameBooster | Da · 2 (7, 8) | Plan de energie și prioritate | P1 |
| `GamePriority` | GameBooster | Da · 2 (7, 8) | Plan de energie și prioritate | P1 |
| `GameProcesses` | GameBooster | Da · 1 (2) | Identificare și acces la procese | P1 |
| `ProcessPath` | GameBooster | Da · 1 (2) | Identificare și acces la procese | P1 |
| `GameProfiles` | GameBooster | Da · 2 (7, 8) | Persistență și recuperarea datelor | P1 |
| `ChatGptCredentials` | Integrations/ChatGpt | Da · 1 (16) | Date de sesiune | P2 |
| `ChatGptPlanClient` | Integrations/ChatGpt | Da · 1 (1) | Autentificare și date de sesiune | P1 |
| `OidcTokenValidator` | Integrations/ChatGpt | Da · 1 (15) | Autentificare și date de sesiune | P1 |
| `PlanErrors` | Integrations/ChatGpt/Plan | Da · 1 (16) | Expunerea mesajelor de eroare | P2 |
| `PlanExplanation` | Integrations/ChatGpt/Plan | Da · 1 (16) | Cereri și răspunsuri externe | P1 |
| `PlanHttp` | Integrations/ChatGpt/Plan | Da · 1 (16) | Cereri și răspunsuri externe | P1 |
| `PlanProtocol` | Integrations/ChatGpt/Plan | Da · 1 (16) | Autentificare și date de sesiune | P1 |
| `PlanResponse` | Integrations/ChatGpt/Plan | Da · 1 (16) | Cereri și răspunsuri externe | P1 |
| `PlanRuntime` | Integrations/ChatGpt/Plan | Da · 1 (16) | Autentificare și date de sesiune | P1 |
| `PlanSession` | Integrations/ChatGpt/Plan | Da · 1 (16) | Autentificare și date de sesiune | P1 |
| `PlanSummary` | Integrations/ChatGpt/Plan | Da · 1 (16) | Confidențialitatea raportului | P1 |
| `WindowsPlanStore` | Integrations/ChatGpt/Plan | Da · 1 (20) | Ștergere și validarea căii | P0 |
| `Localization` | Localization | Da · 12 (2, 4, 5, 6, 8, 10, 11, 14, 17, 18, 19, 21) | Text și localizare | P3 |
| `KeyTranslations` | Localization/Rules | Da · 1 (10) | Text și localizare | P3 |
| `NetworkTranslations` | Localization/Rules | Da · 1 (10) | Text și localizare | P3 |
| `TextTranslations` | Localization/Rules | Da · 1 (10) | Text și localizare | P3 |
| `MemoryApplications` | Memory | Da · 1 (12) | Închidere normală sau forțată | P0 |
| `MemoryHelper` | Memory | Da · 1 (12) | Controlul memoriei proceselor | P1 |
| `MemorySchedule` | Memory | Da · 1 (12) | Controlul sesiunii și intervale | P2 |
| `MemoryText` | Memory | Da · 1 (12) | Text și localizare | P3 |
| `WindowsMemory` | Memory | Da · 1 (2) | Controlul memoriei proceselor | P1 |
| `WindowsMemoryProcesses` | Memory | Da · 1 (12) | Identificare și acces la procese | P1 |
| `WorkingSetPass` | Memory | Da · 1 (12) | Controlul memoriei proceselor | P1 |
| `InternetTargetObservation` | Models | Da · 3 (1, 4, 5) | Date de intrare sau rezultat | P3 |
| `LatencyStatistics` | Models | Da · 1 (5) | Diagnostic și agregare | P2 |
| `LoadLatencyComparison` | Models | Da · 1 (17) | Date de intrare sau rezultat | P3 |
| `ProbeResult` | Models | Da · 1 (4) | Date de intrare sau rezultat | P3 |
| `RouteTraceHop` | Models | Da · 1 (4) | Date de intrare sau rezultat | P3 |
| `Sample` | Models | Da · 10 (1, 4, 5, 6, 7, 11, 13, 14, 17, 18) | Date de intrare sau rezultat | P3 |
| `WifiTelemetry` | Models | Da · 1 (14) | Date de intrare sau rezultat | P3 |
| `WindowsEventObservation` | Models | Da · 1 (6) | Date de intrare sau rezultat | P3 |
| `MetricValues` | Monitoring | Da · 1 (11) | Calcule și interpretare | P2 |
| `MonitoringSession` | Monitoring | Da · 1 (11) | Controlul sesiunii și intervale | P2 |
| `MonitorLabels` | Monitoring | Da · 1 (11) | Text și localizare | P3 |
| `ReportFiles` | Monitoring | Da · 1 (11) | Persistență și recuperarea datelor | P1 |
| `RouteSummary` | Monitoring | Da · 1 (11) | Diagnostic și agregare | P2 |
| `SamplingWait` | Monitoring | Da · 1 (11) | Controlul sesiunii și intervale | P2 |
| `SystemSamplingDelay` | Monitoring | Da · 1 (11) | Controlul sesiunii și intervale | P2 |
| `SessionAnalysis` | Monitoring | Da · 1 (11) | Cereri și răspunsuri externe | P1 |
| `SessionReportText` | Monitoring | Da · 1 (11) | Date de sesiune | P2 |
| `UpdateOffers` | Monitoring | Da · 1 (11) | Decizia de actualizare | P1 |
| `HttpsProbe` | Network | Da · 2 (2, 4) | Interpretarea datelor externe | P1 |
| `LoadLatencyRequestBudget` | Network/LoadLatency | Da · 1 (14) | Trafic, destinații și limite | P1 |
| `LoadLatencySessionMarker` | Network/LoadLatency | Da · 1 (14) | Date de intrare sau rezultat | P3 |
| `LoadLatencyTestDialog` | Network/LoadLatency | Da · 1 (14) | Trafic, destinații și limite | P1 |
| `LoadLatencyTestPolicy` | Network/LoadLatency | Da · 1 (14) | Trafic, destinații și limite | P1 |
| `LoadLatencyAnalysis` | Network | Da · 1 (17) | Diagnostic și agregare | P2 |
| `NetworkProbe` | Network | Da · 3 (4, 5, 11) | Trafic, destinații și limite | P1 |
| `NetworkSampleCapture` | Network | Da · 1 (13) | Trafic, destinații și limite | P1 |
| `RouteTrace` | Network | Da · 1 (4) | Interpretarea datelor externe | P1 |
| `WifiTelemetryReader` | Network | Da · 1 (14) | Interpretarea datelor externe | P1 |
| `WindowsNetworkEvents` | Network | Da · 1 (14) | Interpretarea datelor externe | P1 |
| `HardwareAlerts` | SystemHealth | Da · 1 (9) | Alerte, măsurători și inventar | P2 |
| `HardwareConfiguration` | SystemHealth | Da · 1 (9) | Alerte, măsurători și inventar | P2 |
| `HardwareAlert` | SystemHealth | Da · 1 (9) | Date de intrare sau rezultat | P3 |
| `HardwareDrives` | SystemHealth | Da · 1 (9) | Alerte, măsurători și inventar | P2 |
| `DriveMetric` | SystemHealth | Da · 1 (9) | Date de intrare sau rezultat | P3 |
| `HardwareRefreshGate` | SystemHealth | Da · 1 (9) | Alerte, măsurători și inventar | P2 |
| `HardwareText` | SystemHealth | Da · 1 (9) | Text și localizare | P3 |
| `HardwareUsage` | SystemHealth | Da · 1 (9) | Alerte, măsurători și inventar | P2 |
| `WindowsHardware` | SystemHealth | Da · 1 (9) | Alerte, măsurători și inventar | P2 |

## Indexul metodelor de test

1. `TestAiIntegration`
2. `TestCleanupAndProcessSafety`
3. `TestCleanupLogic`
4. `TestConnectionDiagnosis`
5. `TestConnectionHistoryAndAlerts`
6. `TestDiagnosticRules`
7. `TestGameLogic`
8. `TestGameProfilesAndBenchmarks`
9. `TestHardwareLogic`
10. `TestLocalizationRules`
11. `TestMainFormLogic`
12. `TestMemoryLogic`
13. `TestNetworkCapture`
14. `TestNetworkTelemetry`
15. `TestOidc`
16. `TestPlanLogic`
17. `TestReportsAndUpdates`
18. `TestSpeedTestAndDashboard`
19. `TestSystemAndWidget`
20. `TestWindowsPlanStore`
21. `TestWorkspaceAndMaintenance`
