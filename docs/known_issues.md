# Probleme cunoscute în Cleanup · 2.3.19

Observații pe Windows, cu fișiere temporare izolate. Testele descriu comportamentul actual. Remedierea și actualizarea așteptărilor se fac separat.

## Atributele System și Hidden nu exclud un fișier

- **Loc:** `src/Cleanup/CleanupScanner.cs:45,114` și `src/Cleanup/CleanupPaths.cs:75–79`.
- **Reproducere:** `TestReviewedStorage` scanează fișiere eligibile de câte un octet și execută ștergerea manuală. Fișierele marcate separat Hidden și System dispar. Cel ReadOnly rămâne pe disc.
- **Impact:** un fișier cu rol special dintr-o rădăcină eligibilă poate fi șters dacă accesul permite. Testul nu demonstrează ștergeri în directoarele Windows.
- **Propunere:** exclude implicit fișierele System și Hidden la scanare și la reverificarea imediat anterioară ștergerii. Verifică și schimbarea atributelor după scanare, inclusiv în fluxul automat.

## Un director poate deveni Hidden sau System după scanare

- **Loc:** `src/Cleanup/CleanupPaths.cs:60–79`, SafeDirectoryTree și DeleteReviewedFile.
- **Reproducere propusă:** într-un sandbox, scanează un fișier normal eligibil, marchează directorul părinte Hidden sau System, apoi trimite candidatul la ștergere.
- **Impact:** verificarea strămoșilor respinge punctele de reanalizare, dar schimbarea acestor atribute ale directorului nu blochează ștergerea fișierului.
- **Propunere:** într-un PR separat, testează și reverifică atributele directoarelor din rădăcina eligibilă înainte de ștergerea manuală și automată.
