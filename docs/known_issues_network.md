# Network

## Latența DNS poate include un timeout chiar când starea este Success

- **Loc:** `src/Network/NetworkSampleCapture.cs:116–118,170`. Valoarea este exportată în `src/Diagnostics/CsvLogger.cs:93`.
- **Reproducere:** `TestOfflineClassification` injectează o rezoluție reușită în 4 ms, un eșec fără latență și o expirare la 2500 ms. Rezultatul este `Success`, 1/3, cu `DnsLatencyMs = 2500`.
- **Impact:** valoarea maximă a tuturor încercărilor poate fi interpretată drept timpul unei rezoluții reușite.
- **Propunere:** clarifică semnificația metricii. Dacă indică latența răspunsurilor valide, agregă numai reușitele și lasă valoarea absentă când toate eșuează. Păstrează numărul de eșecuri separat.

## Timeout-ul HTTPS fără răspuns pierde motivul eșecului

- **Loc:** `src/Network/HttpsProbe.cs:56–66` în acest PR.
- **Reproducere:** `TestOfflineHttps` simulează separat `WebExceptionStatus.Timeout` și `TrustFailure`, fără răspuns HTTP. Ambele produc `ProbeResult.Status = "Failed"`.
- **Impact:** diagnosticul nu poate distinge expirarea de respingerea certificatului pe baza stării probei.
- **Propunere:** într-un PR separat, distinge expirarea de eroarea TLS în diagnostic și verifică compatibilitatea cu exportul, traducerile și clasificarea agregată. Păstrează verificarea certificatului activă.
