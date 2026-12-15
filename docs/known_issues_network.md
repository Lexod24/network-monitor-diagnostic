# Network

## Latența DNS poate include un timeout chiar când starea este Success

- **Loc:** `src/Network/NetworkSampleCapture.cs:116–118,170`. Valoarea este exportată în `src/Diagnostics/CsvLogger.cs:93`.
- **Reproducere:** `TestOfflineClassification` injectează o rezoluție reușită în 4 ms, un eșec fără latență și o expirare la 2500 ms. Rezultatul este `Success`, 1/3, cu `DnsLatencyMs = 2500`.
- **Impact:** valoarea maximă a tuturor încercărilor poate fi interpretată drept timpul unei rezoluții reușite.
- **Propunere:** clarifică semnificația metricii. Dacă indică latența răspunsurilor valide, agregă numai reușitele și lasă valoarea absentă când toate eșuează. Păstrează numărul de eșecuri separat.

## Motivul eșecului HTTPS fără răspuns

Motivul este clasificat la nivel de probă prin `ProbeResult.FailureKind`; propagarea către Sample, DiagnosticEngine, CSV și interfață rămâne de făcut într-un PR separat.
