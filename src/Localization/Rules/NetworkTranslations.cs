using System;
using System.Collections.Generic;

namespace NetworkMonitorApp
{
    internal static class NetworkTranslations
    {
        // French, Spanish, Italian, German, Portuguese.
        internal static readonly Dictionary<string, string[]> Labels = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "WiFiDisconnected", new[] { "Wi‑Fi déconnecté", "Wi-Fi desconectado", "Wi-Fi disconnesso", "WLAN getrennt", "Wi-Fi desligado" } },
            { "WeakWiFiSignal", new[] { "Signal Wi-Fi faible", "Señal Wi-Fi débil", "Segnale Wi-Fi debole", "Schwaches WLAN-Signal", "Sinal Wi-Fi fraco" } },
            { "GatewayUnreachable", new[] { "La passerelle ne répond pas", "La puerta de enlace no responde", "Il gateway non risponde", "Gateway antwortet nicht", "O gateway não responde" } },
            { "InternetTargetDisagreement", new[] { "Réponses divergentes des cibles Internet", "Respuestas distintas de los destinos de Internet", "Risposte discordanti dalle destinazioni Internet", "Unterschiedliche Antworten der Internetziele", "Respostas divergentes dos destinos da Internet" } },
            { "IPv6TargetDisagreement", new[] { "Réponses IPv6 divergentes", "Respuestas IPv6 distintas", "Risposte IPv6 discordanti", "Unterschiedliche IPv6-Antworten", "Respostas IPv6 divergentes" } },
            { "IPv6OnlyReachable", new[] { "Accès IPv6 confirmé", "Acceso IPv6 confirmado", "Accesso IPv6 confermato", "IPv6-Zugriff bestätigt", "Acesso IPv6 confirmado" } },
            { "CaptivePortalSuspected", new[] { "Portail captif ou interception HTTPS possible", "Posible portal cautivo o interceptación HTTPS", "Possibile portale captive o intercettazione HTTPS", "Verdacht auf Captive Portal oder HTTPS-Abfangen", "Possível portal cativo ou interceção HTTPS" } },
            { "ActiveRouteChanged", new[] { "Windows a changé d’interface pour la route active", "Windows cambió la interfaz de la ruta activa", "Windows ha cambiato l’interfaccia della rotta attiva", "Windows hat die Schnittstelle der aktiven Route gewechselt", "O Windows mudou a interface da rota ativa" } },
            { "ICMPUnavailableHTTPSOk", new[] { "Ping indisponible, HTTPS réussi", "Ping no disponible, HTTPS correcto", "Ping non disponibile, HTTPS riuscito", "Ping nicht verfügbar, HTTPS erfolgreich", "Ping indisponível, HTTPS bem-sucedido" } },
            { "InternetOutage", new[] { "Tests Internet non concluants", "Pruebas de Internet no concluyentes", "Test Internet inconcludenti", "Internettests ohne eindeutiges Ergebnis", "Testes de Internet inconclusivos" } },
            { "InternetOutageSuspected", new[] { "Interruption Internet possible", "Posible interrupción de Internet", "Possibile interruzione di Internet", "Möglicher Internetausfall", "Possível interrupção da Internet" } },
            { "DNSFailure", new[] { "Échec DNS", "Fallo de DNS", "Errore DNS", "DNS-Fehler", "Falha de DNS" } },
            { "DNSProbeDisagreement", new[] { "Résultats DNS différents selon le domaine", "Los resultados DNS varían según el dominio", "I risultati DNS variano per dominio", "DNS-Ergebnisse variieren je nach Domain", "Os resultados DNS variam por domínio" } },
            { "GatewayLatencySpike", new[] { "Pic de latence de la passerelle", "Pico de latencia de la puerta de enlace", "Picco di latenza del gateway", "Latenzspitze am Gateway", "Pico de latência do gateway" } },
            { "InternetLatencySpike", new[] { "Pic de latence Internet", "Pico de latencia de Internet", "Picco di latenza Internet", "Latenzspitze im Internet", "Pico de latência da Internet" } },
            { "HTTPSLatencySpike", new[] { "Pic de latence HTTPS", "Pico de latencia HTTPS", "Picco di latenza HTTPS", "HTTPS-Latenzspitze", "Pico de latência HTTPS" } },
            { "HTTPSProbeDisagreement", new[] { "Réponses HTTPS divergentes", "Respuestas HTTPS distintas", "Risposte HTTPS discordanti", "Unterschiedliche HTTPS-Antworten", "Respostas HTTPS divergentes" } },
            { "WifiAccessPointChanged", new[] { "Changement de point d’accès Wi-Fi", "Cambio de punto de acceso Wi-Fi", "Punto di accesso Wi-Fi cambiato", "WLAN-Zugangspunkt gewechselt", "Ponto de acesso Wi-Fi alterado" } },
            { "WindowsWifiConnected", new[] { "Journal Windows : Wi-Fi connecté", "Registro de Windows: Wi-Fi conectado", "Registro di Windows: Wi-Fi connesso", "Windows-Protokoll: WLAN verbunden", "Registo do Windows: Wi-Fi ligado" } },
            { "WindowsWifiDisconnected", new[] { "Journal Windows : Wi-Fi déconnecté", "Registro de Windows: Wi-Fi desconectado", "Registro di Windows: Wi-Fi disconnesso", "Windows-Protokoll: WLAN getrennt", "Registo do Windows: Wi-Fi desligado" } },
            { "WindowsWifiConnectFailed", new[] { "Journal Windows : échec de connexion Wi-Fi", "Registro de Windows: error de conexión Wi-Fi", "Registro di Windows: connessione Wi-Fi non riuscita", "Windows-Protokoll: WLAN-Verbindung fehlgeschlagen", "Registo do Windows: falha na ligação Wi-Fi" } },
            { "WindowsDnsTimeout", new[] { "Journal Windows : délai DNS dépassé", "Registro de Windows: tiempo de espera DNS agotado", "Registro di Windows: tempo di attesa DNS scaduto", "Windows-Protokoll: DNS-Zeitüberschreitung", "Registo do Windows: tempo limite de DNS excedido" } },
            { "WindowsDhcpIssue", new[] { "Journal Windows : problème DHCP", "Registro de Windows: problema de DHCP", "Registro di Windows: problema DHCP", "Windows-Protokoll: DHCP-Problem", "Registo do Windows: problema de DHCP" } },
            { "WindowsInterfaceDisconnected", new[] { "Journal Windows : interface déconnectée", "Registro de Windows: interfaz desconectada", "Registro di Windows: interfaccia disconnessa", "Windows-Protokoll: Schnittstelle getrennt", "Registo do Windows: interface desligada" } },
            { "WindowsInterfaceConnected", new[] { "Journal Windows : interface reconnectée", "Registro de Windows: interfaz reconectada", "Registro di Windows: interfaccia riconnessa", "Windows-Protokoll: Schnittstelle wieder verbunden", "Registo do Windows: interface novamente ligada" } },
            { "WindowsAdapterReset", new[] { "Journal Windows : réinitialisation de la carte lancée ou terminée", "Registro de Windows: reinicio del adaptador iniciado o finalizado", "Registro di Windows: ripristino della scheda avviato o completato", "Windows-Protokoll: Zurücksetzen des Adapters gestartet oder abgeschlossen", "Registo do Windows: reposição do adaptador iniciada ou concluída" } },
            { "WindowsEventAccessNotConsented", new[] { "Journal Windows : collecte désactivée pour cette session.", "Registro de Windows: recopilación desactivada para esta sesión.", "Registro di Windows: raccolta disattivata per questa sessione.", "Windows-Protokoll: Erfassung für diese Sitzung deaktiviert.", "Registo do Windows: recolha desativada nesta sessão." } },
            { "WindowsEventAccessDenied", new[] { "Journal Windows : accès refusé à au moins un canal. Les tests actifs ont continué sans droits administrateur.", "Registro de Windows: acceso denegado a uno o más canales. Las pruebas activas continuaron sin permisos de administrador.", "Registro di Windows: accesso negato ad almeno un canale. I test attivi sono proseguiti senza privilegi di amministratore.", "Windows-Protokoll: Zugriff auf mindestens einen Kanal verweigert. Aktive Tests liefen ohne Administratorrechte weiter.", "Registo do Windows: acesso negado a pelo menos um canal. Os testes ativos continuaram sem privilégios de administrador." } },
            { "WindowsEventAccessUnavailable", new[] { "Journal Windows : canaux désactivés, absents ou indisponibles. Les tests actifs ont continué.", "Registro de Windows: canales desactivados, ausentes o no disponibles. Las pruebas activas continuaron.", "Registro di Windows: canali disattivati, mancanti o non disponibili. I test attivi sono proseguiti.", "Windows-Protokoll: Kanäle deaktiviert, fehlend oder nicht verfügbar. Aktive Tests liefen weiter.", "Registo do Windows: canais desativados, em falta ou indisponíveis. Os testes ativos continuaram." } },
            { "WindowsEventAccessReadable", new[] { "Journal Windows : au moins un canal autorisé a été lu avec les droits de l’utilisateur actuel.", "Registro de Windows: se leyó al menos un canal autorizado con los permisos del usuario actual.", "Registro di Windows: almeno un canale autorizzato è stato letto con i permessi dell’utente corrente.", "Windows-Protokoll: Mindestens ein zulässiger Kanal wurde mit den aktuellen Benutzerrechten gelesen.", "Registo do Windows: foi lido pelo menos um canal autorizado com as permissões do utilizador atual." } },
            { "ProbeError", new[] { "Erreur lors de la collecte de cet échantillon.", "Error al recoger esta muestra.", "Errore durante la raccolta del campione.", "Fehler beim Erfassen dieses Messwerts.", "Erro ao recolher esta amostra." } },
            { "Connected", new[] { "Connecté", "Conectado", "Connesso", "Verbunden", "Ligado" } },
            { "Disconnected", new[] { "Déconnecté", "Desconectado", "Disconnesso", "Getrennt", "Desligado" } },
            { "Unavailable", new[] { "Indisponible", "No disponible", "Non disponibile", "Nicht verfügbar", "Indisponível" } },
            { "Degraded", new[] { "Dégradé", "Degradada", "Degradata", "Beeinträchtigt", "Degradada" } },
            { "OutageSuspected", new[] { "Interruption possible", "Posible interrupción", "Possibile interruzione", "Möglicher Ausfall", "Possível interrupção" } },
            { "AllFailed", new[] { "Tous les tests ont échoué", "Todas las pruebas fallaron", "Tutti i test sono falliti", "Alle Tests fehlgeschlagen", "Todos os testes falharam" } },
            { "Partial", new[] { "Réponse partielle", "Respuesta parcial", "Risposta parziale", "Teilantwort", "Resposta parcial" } },
            { "Success", new[] { "Réussite", "Éxito", "Operazione riuscita", "Erfolgreich", "Com êxito" } },
            { "NotChecked", new[] { "Non vérifié", "Sin comprobar", "Non verificato", "Nicht geprüft", "Não verificado" } },
            { "NotNeeded", new[] { "Non nécessaire", "No necesario", "Non necessario", "Nicht erforderlich", "Desnecessário" } },
            { "TimedOut", new[] { "Délai dépassé", "Tiempo de espera agotado", "Tempo scaduto", "Zeitüberschreitung", "Tempo limite excedido" } },
            { "Failed", new[] { "Échec", "Error", "Operazione non riuscita", "Fehlgeschlagen", "Falha" } }
        };
    }
}
