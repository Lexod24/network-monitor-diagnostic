# Probleme cunoscute în Memory · 2.3.19

## Închiderea se bazează pe filtrarea din interfață

- **Loc:** `src/Memory/MemoryApplications.cs:54–55,82–83,89–95`. Interfața filtrează selecția în `src/UI/MemoryManagement/MemoryManagementPage.CloseApplication.cs:18`.
- **Reproducere:** `TestMemoryClosePolicy` folosește exclusiv o instanță simulată cu numele protejat `explorer`, o fereastră și o identitate stabilă. `Largest` întoarce `CanClose = false`. Dacă se apelează direct `RequestClose` și `ForceClose` cu acea selecție, simularea înregistrează cererea și oprirea forțată.
- **Impact:** un apelant intern care omite filtrul UI poate trimite comenzi unui proces exclus. Testul nu demonstrează ocolirea filtrului din interfața actuală. Nu s-a interacționat cu procesul Explorer al utilizatorului.
- **Propunere:** înaintea ambelor comenzi, refuză selecțiile nepermise și reevaluează `MemoryOptimizerPolicy.CanCloseApplication` cu identitatea, numele și fereastra curente. Păstrează verificarea momentului de pornire. În PR-ul de remediere, schimbă testele de caracterizare astfel încât să ceară zero comenzi pentru selecțiile protejate.
