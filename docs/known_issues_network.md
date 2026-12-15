# Network

## Timeout-ul HTTPS fără răspuns pierde motivul eșecului

- **Loc:** `src/Network/HttpsProbe.cs:56–66` în acest PR.
- **Reproducere:** `TestOfflineHttps` simulează separat `WebExceptionStatus.Timeout` și `TrustFailure`, fără răspuns HTTP. Ambele produc `ProbeResult.Status = "Failed"`.
- **Impact:** diagnosticul nu poate distinge expirarea de respingerea certificatului pe baza stării probei.
- **Propunere:** într-un PR separat, distinge expirarea de eroarea TLS în diagnostic și verifică compatibilitatea cu exportul, traducerile și clasificarea agregată. Păstrează verificarea certificatului activă.
