# Probleme cunoscute în Cleanup · 2.3.19

Observații pe Windows, cu fișiere temporare izolate. Testele descriu comportamentul actual. Remedierea și actualizarea așteptărilor se fac separat.

## Atributele System și Hidden nu exclud un fișier

- **Loc:** `src/Cleanup/CleanupScanner.cs:45,114` și `src/Cleanup/CleanupPaths.cs:75–79`.
- **Reproducere:** `TestReviewedStorage` scanează fișiere eligibile de câte un octet și execută ștergerea manuală. Fișierele marcate separat Hidden și System dispar. Cel ReadOnly rămâne pe disc.
- **Impact:** un fișier cu rol special dintr-o rădăcină eligibilă poate fi șters dacă accesul permite. Testul nu demonstrează ștergeri în directoarele Windows.
- **Propunere:** exclude implicit fișierele System și Hidden la scanare și la reverificarea imediat anterioară ștergerii. Verifică și schimbarea atributelor după scanare, inclusiv în fluxul automat.

## O cale invalidă poate întrerupe lotul automat

- **Loc:** `src/Cleanup/CleanupPaths.cs:32,75` și `src/Cleanup/CleanupRemoval.cs:68–71`.
- **Reproducere:** `TestCleanupBoundaries` furnizează un candidat sintetic cu un caracter nul în cale. În fluxul manual este omis. Din DeleteAutomaticFiles se propagă ArgumentException.
- **Impact:** dacă o cale invalidă ajunge la această metodă, restul lotului poate rămâne neprocesat. Nu s-a observat un astfel de nume rezultat din enumerarea normală pe disc.
- **Propunere:** validează calea înainte de verificarea directoarelor protejate, refuză candidatul invalid și continuă cu următorul. Adaugă un test cu un candidat valid după cel invalid.
