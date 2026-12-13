# Probleme cunoscute

## Cleanup · 2.3.19

### Un director poate deveni Hidden sau System după scanare

- **Loc:** `src/Cleanup/CleanupPaths.cs:60–79`, SafeDirectoryTree și DeleteReviewedFile.
- **Impact:** verificarea strămoșilor respinge punctele de reanalizare, dar schimbarea acestor atribute ale directorului nu blochează ștergerea fișierului.
- **Propunere:** într-un PR separat, testează și reverifică atributele directoarelor din rădăcina eligibilă înainte de ștergerea manuală și automată.
