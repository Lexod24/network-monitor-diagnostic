# Network

## Motivul eșecului HTTPS fără răspuns

Motivul este clasificat la nivel de probă prin `ProbeResult.FailureKind`; propagarea către Sample, DiagnosticEngine, CSV și interfață rămâne de făcut într-un PR separat.

- **Impact:** diagnosticul încă nu poate distinge expirarea de eroarea TLS până la propagarea `FailureKind` în `Sample`, `DiagnosticEngine`, CSV și interfață.
