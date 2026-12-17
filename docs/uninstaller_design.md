# Dezinstalare aplicații în Network & System Monitor

## Principiu și limite

Dacă proprietatea asupra unui element este incertă, îl păstrăm. Selecția în interfață nu înlocuiește autorizarea. Repetăm verificările la executarea fiecărei operații.

Directoarele de date ale Logitech G HUB și Discord au deja protecții dedicate în Cleanup (CleanupPaths.IsProtectedAppPath) și sunt cazuri permanente de regresie pentru detectarea și carantina resturilor: testele din PR 8–11 cer ca aceste locații să nu fie propuse sau mutate fără dovezi de proprietate exclusivă. Dezinstalarea aplicațiilor în sine nu este interzisă.

Modulul folosește mecanisme publice Windows 10/11 și interfața proprie a aplicației. Nu copiază resurse sau implementări din alte produse. Nu modificăm Cleanup, Memory, rețeaua sau validarea certificatelor. Jurnalul local reține identificatori de operație, rezultate, numărători și coduri de eroare, fără date personale, căi, argumente sau telemetrie.

## Livrare și ordine

**Etapa 1 — inventar și dezinstalare oficială.** PR-urile 1–7 nu includ cod propriu de ștergere a fișierelor sau a cheilor. Numai dezinstalatorul oficial confirmat poate modifica instalarea.

| PR | Conținut și verificare |
|---|---|
| 0 | Acest document. |
| 1 | Inventar numai pentru citire. Modele, interfață de citire, adaptor Windows, parser și teste în memorie. Fără filtre de politică, interfață grafică sau procese. După PR 1, raportează pe calculatorul utilizatorului, doar citire, distribuția agregată a formelor de UninstallString (numărătoare pe categorii, fără căi sau nume), ca să calibrăm regula din PR 5. |
| 2 | Filtrare, deduplicare, identificarea aplicațiilor protejate și teste de refuz. |
| 3 | Număr rezervat. Localizarea trece integral în PR 4. Nu se deschide un PR separat. |
| 4 | Pagină de inventar după Curățare, căutare, sortare, detalii și localizarea în cele șapte limbi. Fără acțiuni de dezinstalare. |
| 5 | Interpretarea și validarea comenzilor EXE și MSI. Numai planuri de execuție, fără lansare. PR 5 inventariază categoriile de dezinstalatoare pe care regulile le vor refuza (de exemplu aplicații Squirrel cu Update.exe în folderul părinte al InstallLocation și pachete Burn din Package Cache), le oferă ca fallback pagina Setări Windows și include teste pentru aceste forme de comandă. |
| 6 | Execuție oficială, așteptare, interpretarea rezultatului și confirmare independentă. Teste cu procese simulate. |
| 7 | Confirmarea utilizatorului, progres, anulare, rezultat și verificarea manuală a întregului flux pe Windows. |

**Etapa 2 — resturi.** Două aprobări distincte limitează ce se poate implementa.

- Înainte de PR 8 prezentăm regulile concrete pentru încredere ridicată și exemple pentru minimum opt aplicații reale diferite. Acoperim editori cu un produs și cu mai multe produse, Electron, MSI, aplicații portabile, jocuri și nume scurte. Prezentăm și metoda de calibrare numai prin citire pe calculatorul utilizatorului. Așteptăm aprobarea explicită înainte de PR 8.
- PR-urile 8–10 produc exclusiv un raport. Calibrarea compară local propunerile cu instalările cunoscute și datele partajate. Înregistrăm potrivirile greșite și cazurile incerte fără a muta sau șterge date. Nu încărcăm inventarul în exterior.
- După evaluarea detecției pe date reale cerem o nouă aprobare explicită. Până atunci nu începem nici carantina, nici eliminarea, nici restaurarea din PR-urile 11–13.

| PR | Conținut |
|---|---|
| 8 | Detectarea fișierelor și a locațiilor comune, numai citire. |
| 9 | Detectarea cheilor reziduale, numai citire. |
| 10 | Raport cu dovezi, nivel de încredere, dimensiuni și motive de protecție. Fără comenzi de eliminare. |
| 11 | Carantină și restaurare pentru fișiere eligibile, cu teste de întrerupere. |
| 12 | Backup verificat, eliminare exactă și restaurare selectivă pentru registry. |
| 13 | Confirmarea selecției, istoricul, recuperarea și retenția. |

**Etapa 3 (opțională, condiționată).** Planificăm un helper privilegiat pentru Program Files, ProgramData și HKLM numai dacă detecția din etapa 2 se dovedește fiabilă pe date reale și utilizatorul aprobă explicit această etapă. Aplicația principală transmite doar un identificator de operație. Helperul refuză căi arbitrare și reface independent toate verificările privind rădăcinile permise, proprietatea exclusivă, punctele de reanalizare (reparse points) și politica aplicațiilor protejate. Fiecare operație necesită confirmare UAC. Nu refolosim helperul de memorie.

Microsoft Store, eliminarea forțată și operațiile în lot necesită evaluări și PR-uri ulterioare separate.

## Structură și testabilitate

| Folder în src/ | Responsabilitate |
|---|---|
| Uninstall/Models | InstalledApplication, ApplicationIdentity, plan, rezultat, candidat și înregistrare de recuperare. |
| Uninstall/Inventory | IApplicationRegistry numai pentru citire, parser, filtre și deduplicare. |
| Uninstall/Execution | Plan EXE/MSI, IUninstallProcessRunner, rezultat și IMsiProductQuery. |
| Uninstall/Detection | Inventar înainte și după, dovezi de apartenență și locații partajate. |
| Uninstall/Safety | Politici independente pentru produse, comenzi, căi și chei. |
| Uninstall/Recovery | Carantină, backup, restaurare și retenție, numai după aprobare. |
| Uninstall/Infrastructure | Adaptoare Windows pentru registry, procese, fișiere, directoare cunoscute, ceas și stocare. Drepturile de scriere au contracte separate. |
| UI/Uninstall | Pagina WinForms, progresul și dialogurile. Integrare prin MainForm.Navigation și MainForm.Initialization. |
| Localization/Rules | Cataloage reutilizabile prin Localization și TranslationLookup pentru EN, RO, FR, ES, IT, DE și PT. |
| Tests | SelfTests pe domenii, cu dubluri în memorie și ceas controlat. |

Pagina folosește tema și controalele existente, încărcare asincronă, listă virtualizată și păstrarea selecției la navigare. Verificăm textele și parametrii de formatare în toate limbile. Mesajele noi intră odată cu funcția aferentă.

Un PR are un singur scop, aproximativ 15 fișiere și 600 de linii modificate cel mult. Ținta este sub 300 de linii pe fișier, limita absolută 500. Înregistrăm fiecare sursă nouă în tools/application-sources.ps1. Fără schimbări de versiune, update.json, installer sau publicare.

Scriem testele întâi. Separăm erorile de compilare pentru tipuri noi de eșecurile de comportament. Rulăm build.ps1 și tests/run-self-tests.ps1 pe baza curată și după modificări. Testele automate nu accesează registry-ul, procesele, rețeaua sau fișierele reale ale utilizatorului. Folosim date sintetice și rezultate simulate. Așteptăm confirmarea după fiecare PR.

## Inventar și identitate

Citim Software\Microsoft\Windows\CurrentVersion\Uninstall din HKLM și HKCU prin RegistryView.Registry32 și RegistryView.Registry64 unde sunt disponibile. Nu concatenăm manual WOW6432Node și nu folosim Win32_Product.

Păstrăm numele, editorul, versiunea, data, dimensiunea estimată, InstallLocation, UninstallString, QuietUninstallString, DisplayIcon, hive-ul, vizualizarea, subcheia, tipul instalării și ProductCode MSI când există. Valorile necunoscute rămân absente. Vizualizarea registry-ului nu demonstrează arhitectura executabilului.

Identitatea include cheia exactă și contextul instalării. Pentru MSI includem codul produsului. Eliminăm numai duplicatele demonstrate, niciodată produse distincte cu același nume. Capturăm identitatea înainte de lansare și recitim intrarea înainte de orice comandă.

Din PR 2 filtrăm SystemComponent, ParentKeyName, actualizările Windows și intrările fără nume valid. Respectăm NoRemove. Blocăm cu explicație aplicația proprie, componentele Microsoft/Windows, driverele, produsele de securitate, runtime-urile partajate precum Visual C++ Redistributable și orice identitate incertă.

## Calibrare PR 5: forme de UninstallString

Pe un singur calculator Windows am clasificat 197 de intrări distincte, cu 21 de duplicate HKCU ignorate și 0 citiri omise.

| Forma comenzii | Intrări |
|---|---:|
| msiexec | 137 |
| Executabil sub InstallLocation | 26 |
| Package Cache (Burn) | 7 |
| Executabil în Program Files, AppData sau ProgramData fără potrivire cu InstallLocation | 18 |
| Altă formă sau comandă necunoscută | 3 |
| Fără comandă | 6 |
| Executabil în folderul părinte al InstallLocation (Squirrel) | 0 |
| rundll32 | 0 |
| cmd sau PowerShell | 0 |

Pentru Squirrel, rundll32 și cmd/PowerShell nu avem exemple în eșantion. Verificăm aceste forme pe un sistem Windows de test. Cifrele includ componente pe care PR 2 le filtrează sau le blochează. După PR 4 repetăm măsurarea pe lista vizibilă în pagină.

**Regulă propusă pentru cele 18 intrări fără potrivire cu InstallLocation.** Pe lângă verificările generale, permitem lansarea numai dacă folderul executabilului se află cu cel puțin un nivel sub o rădăcină cunoscută, niciun alt produs din inventar nu folosește acel folder și calea nu se află pe lista de interdicții. Numele fișierului (de exemplu, `unins000.exe`) nu dovedește apartenența la produs. Dacă o condiție nu este îndeplinită sau nu poate fi verificată, oferim deschiderea paginii Aplicații instalate din Setări Windows. În MVP, pentru Burn/Package Cache oferim întotdeauna această alternativă.

## Dezinstalator oficial și confirmare

1. Utilizatorul confirmă produsul și editorul. Reverificăm identitatea și politica. Nu executăm automat QuietUninstallString.
2. Pentru MSI validăm ProductCode și contextul prin IMsiProductQuery. Folosim msiexec.exe din directorul de sistem Windows cu /x, interactiv, fără repornire automată solicitată de modul.
3. Pentru EXE acceptăm numai un executabil local existent, cu extensia .exe, cale absolută neambiguă și argumente separate. Nu căutăm în PATH. Semnătura Authenticode nu este obligatorie.
4. Calea finală canonicalizată trebuie să fie strict sub InstallLocation validat, dedicat exclusiv produsului, sau sub un director propriu produsului din Program Files, Program Files (x86) ori LocalAppData\Programs. Obținem rădăcinile din Windows. Directorul trebuie să corespundă exact unei locații declarate pentru produs sau structurii editor/produs ori produs sub rădăcina cunoscută, fără alt produs înregistrat la aceeași locație. Refuzăm locațiile ambigue. Simpla prezență sub o rădăcină cunoscută nu ajunge.
5. Refuzăm rădăcini generice, Windows, directoare temporare, Downloads, căi de rețea, dispozitive, redirecționări, executabile înlocuite și comenzi ambigue. Blocăm cmd, PowerShell, pwsh, rundll32, interpretoare și scripturi inclusiv prin argumente de lansare. Oferim deschiderea paginii Aplicații instalate din Setări Windows.
6. Pornim exclusiv executabilul validat, fără interpretare prin shell de comenzi. Aplicația rămâne neprivilegiată. Dacă lansarea oficială prin ShellExecuteEx cu SEE_MASK_NOCLOSEPROCESS necesită UAC, Windows afișează solicitarea interactivă. Nu relansăm automat cu privilegii o comandă din registry. Refuzul UAC înseamnă anulare.
7. Solicităm un handle al procesului lansat prin mecanismul Windows documentat, așteptăm asincron terminarea și citim codul de ieșire când este disponibil. Lipsa handle-ului sau a rezultatului lasă operația neconfirmată.
8. Dacă procesul părinte deleagă unui copil, urmărim numai descendenții identificați sigur și repetăm inventarierea într-un interval limitat. Ieșirea părintelui nu dovedește finalizarea. La expirare, pierderea urmăririi sau oprirea așteptării nu terminăm forțat procese și nu autorizăm curățarea.
9. Pentru MSI distingem succesul (0), anularea (1602), eșecul (1603), produsul necunoscut (1605), instalarea concurentă (1618) și repornirea (1641/3010). Nu aplicăm automat codurile MSI executabilelor EXE. La repornire amânăm verificarea până după restart.
10. Confirmarea independentă cere dispariția intrării dintr-un inventar recitit cu succes **și**, pentru MSI, confirmarea prin IMsiProductQuery că produsul nu mai este instalat în contextul său. Un rezultat MSI necunoscut sau imposibil de citit nu înseamnă absență. Pentru EXE fără produs MSI, verificarea MSI este neaplicabilă. Orice dovadă contradictorie sau rezultat incert blochează operațiile asupra resturilor.

**Criteriu obligatoriu pentru PR 7.** Pe Windows real sau într-o mașină virtuală izolată, cu produse de test, verificăm UAC acceptat și refuzat, proces copil care continuă după părinte, anulare, repornire și reinventariere. Consemnăm ce s-a observat. Simulările offline nu demonstrează aceste comportamente.

## Detecție și siguranța fișierelor

După aprobarea începerii PR 8, comparăm observațiile de dinainte și după dezinstalare pentru InstallLocation, LocalAppData, AppData roaming, ProgramData, Program Files, HKCU\Software și intrarea Uninstall. Nu căutăm pe tot discul. Fiecare candidat indică tipul, calea sau cheia exactă, aplicația, motivul, dovezile, încrederea, dimensiunea disponibilă și eventualul motiv de blocare.

- Încredere ridicată cere asociere exactă, dovezi independente și proprietate exclusivă. Regulile concrete se aprobă înainte de PR 8. Numele, editorul, pictograma sau simpla prezență înainte de dezinstalare nu sunt suficiente.
- Potrivirile probabile sunt doar informative. Numele scurte sau comune, potrivirile parțiale, directoarele editorului și locațiile partajate nu autorizează eliminarea.
- După aprobarea etapei de eliminare permitem numai elemente selectate explicit, în subdirectoare proprii produsului sub LocalAppData sau AppData roaming ale utilizatorului curent. Nimic nu este bifat implicit. InstallLocation nu extinde aceste drepturi.
- Interzicem rădăcinile de volum sau profil, Windows, Program Files, ProgramData, Common Files, WindowsApps, cache-urile de instalare, alte profiluri, zonele sincronizate, documentele, desktopul, descărcările, bibliotecile și salvările de jocuri, profilurile de browser, credențialele, configurațiile personale sau partajate și datele aplicației noastre.

### Ordinea verificărilor pentru fiecare element

1. IsWithinRoot este prima verificare a căii. Respinge fără excepție căile invalide, relative, UNC, de dispozitiv, traversările, fluxurile alternative și ieșirea din rădăcina permisă. Verificăm limita segmentelor, nu un simplu prefix.
2. Aplicăm lista de interdicții, inclusiv directoarele cunoscute redirecționate. Verificăm selecția, identitatea produsului, absența reinstalării și proprietatea exclusivă.
3. Refuzăm junction-uri, legături simbolice și orice reparse point pe traseu. Excludem fișierele și directoarele candidate Hidden sau System, fișierele ReadOnly și legăturile fizice multiple. Nu schimbăm atributele pentru a forța operația.
4. Pregătim recuperarea. Imediat înainte de mutare reverificăm atributele curente ale fișierului și directoarelor din zona eligibilă, identitatea obiectului, dimensiunea și ultima modificare. Operăm pe obiectul verificat. Dacă nu putem exclude substituirea, omitem elementul.
5. Verificăm rezultatul individual. Un candidat invalid nu oprește lotul. Fără ștergere recursivă. Directoarele pot fi eliminate doar dacă sunt autorizate separat, reverificate și goale.

## Registry și reversibilitate

În PR 12, după aprobarea etapei de eliminare, limităm operațiile la `HKCU\Software\<Editor>\<Aplicație>`, cu identitate și apartenență demonstrate. Subcheia Uninstall a produsului nu este eliminată de modul. Dacă persistă după dezinstalare, rămâne doar în raport; curățarea intrărilor orfane este o etapă separată, după aprobare.

Nu eliminăm rădăcini de editor, HKLM, HKCR, HKU, HKCC, Classes, cheile Microsoft, servicii, drivere, politici, autentificare sau înregistrări interne Windows Installer. Verificăm hive-ul, vizualizarea, cheia, subcheile, numele, tipurile și datele valorilor. Orice diferență față de revizuire blochează operația. Fără ștergere recursivă oarbă.

- Carantina este privată, pe același volum. Păstrăm un manifest local al etapelor și verificăm mutarea. Pentru registry cerem backup structurat verificat înainte de eliminare, cu protecție DPAPI și export .reg opțional. Dacă backupul eșuează, sursa rămâne intactă.
- **Manifestul nu este de încredere.** La restaurare reconstruim rădăcinile autorizate din Windows și revalidăm complet fiecare sursă, destinație, cale și cheie față de politicile curente. Nu importăm orbește fișiere .reg. Refuzăm conflictele, reinstalările și suprascrierile. Păstrăm backupul dacă restaurarea eșuează.
- Retenția propusă este de 30 de zile. Eliminarea definitivă necesită confirmare până la validarea separată a expirării. Raportăm distinct spațiul mutat în carantină și cel efectiv eliberat. Restaurarea resturilor nu reinstalează produsul.

## Validare fără mașină virtuală

Pe calculatorul utilizatorului, Windows Home nu oferă Windows Sandbox sau Hyper-V. Nu există o mașină virtuală sau un al doilea calculator. Testăm pe Windows real și limităm riscul prin restricțiile de mai jos.

- **Poarta de test.** Până la acceptarea explicită a utilizatorului, `UninstallExecutionCoordinator` poate lansa numai dezinstalatoarele aplicațiilor de test proprii. Sunt obligatorii atât editorul „NSM Test”, cât și un identificator din lista de test. Restul verificărilor de siguranță rămân obligatorii. Orice alt produs primește `Fallback` către Setări Windows. Testele automate cer zero lansări în afara listei.
- **Pachete.** Pregătim patru aplicații dummy cu identificatori distincți. Folosim Inno Setup per utilizator și per calculator (cu UAC), plus MSI per utilizator și per calculator. Fiecare instalează un singur fișier de test într-un folder izolat propriu și înregistrează o intrare Uninstall cu editorul „NSM Test”.
- **Protocol.** Înainte de fiecare serie, utilizatorul creează un punct de restaurare Windows. Testele se fac dintr-un cont local standard dedicat. Utilizatorul acceptă sau refuză UAC conform scenariului. Raportul consemnează rezultatele fără căi sau nume personale.
- **Scoaterea porții.** Cerem rezultate trecute pe aplicațiile dummy pentru UAC acceptat și refuzat, anularea dezinstalării, proces copil care continuă, lipsa unui handle, MSI 3010, închiderea aplicației și două cereri simultane de dezinstalare. Poarta se elimină numai printr-un PR dedicat, aprobat explicit de utilizator după verificarea rezultatelor.

GPT scrie codul, scripturile și pachetele dummy, rulează build-urile și testele automate și redactează raportul. Utilizatorul activează System Restore, creează punctele de restaurare și contul standard, instalează pachetele și răspunde solicitărilor UAC. GPT nu creează conturi sau puncte de restaurare, nu își ridică privilegiile și nu lansează dezinstalatoare din afara listei. Dacă un pas cere administrator, GPT se oprește și îi cere utilizatorului să îl efectueze.

## Decizii pentru PR 6 și PR 7

Aceste decizii înlocuiesc indicațiile anterioare despre lansarea directă prin ShellExecuteEx și urmărirea descendenților.

- Identificăm executabilul prin volum, ID de fișier, dimensiune și momentul ultimei modificări. Reverificăm strămoșii și respingem punctele de reanalizare. Nu calculăm SHA-256 al conținutului executabilului.
- Folosim `Process.Start` cu `UseShellExecute=true`. Un rezultat `null` lasă operația neconfirmată. Introducem P/Invoke pentru lansare numai dacă un test real demonstrează o limită.
- Nu urmărim procesele copil. Repetăm inventarierea la două secunde și cerem două confirmări consecutive ale absenței. Păstrăm verificarea MSI independentă. „Neconfirmat” este o stare normală. În PR 7 oferim opțiunile manuale „Am terminat” și „Continuă să aștept”. Acestea nu înlocuiesc verificările.
- Nu recuperăm persistent operațiile întrerupte. Jurnalul minimal exclude nume, căi, comenzi și ProductCode.
- Fereastra de confirmare din PR 7 afișează numele și editorul aplicației, numele fișierului dezinstalatorului și folderul acestuia.
- Putem uni PR 6B și PR 6C dacă respectăm limitele de fișiere și linii.
