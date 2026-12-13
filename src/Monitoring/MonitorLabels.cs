using System;

namespace NetworkMonitorApp
{
    internal static class MonitorLabels
    {
        internal static AppLanguage LanguageFromIndex(int index)
        {
            AppLanguage[] languages = new[] { AppLanguage.English, AppLanguage.Romanian, AppLanguage.French, AppLanguage.Spanish, AppLanguage.Italian, AppLanguage.German, AppLanguage.Portuguese };
            return index >= 0 && index < languages.Length ? languages[index] : AppLanguage.English;
        }

        internal static string ExitText(AppLanguage language, string key)
        {
            int index = key == "title" ? 0 : key == "working" ? 1 : key == "cancelling" ? 2 : key == "cancel" ? 3 : key == "user-temp" ? 4 : key == "browser-cache" ? 5 : key == "complete" ? 6 : key == "privacy" ? 7 : 3;
            string english = new[] { "Automatic cleanup on exit", "Cleaning eligible temporary files…", "Stopping safely…", "Cancel", "Cleaning user temporary files…", "Checking browser temporary cache…", "Cleanup finished.", "Only eligible temporary files are removed." }[index];
            string[] romanian = { "Curățare automată la închidere", "Se curăță fișierele temporare eligibile…", "Se oprește în siguranță…", "Anulează", "Se curăță fișierele temporare ale utilizatorului…", "Se verifică memoria cache temporară a browserului…", "Curățarea s-a încheiat.", "Sunt eliminate doar fișierele temporare eligibile." };
            string[] french = { "Nettoyage automatique à la fermeture", "Nettoyage des fichiers temporaires concernés…", "Arrêt en toute sécurité…", "Annuler", "Nettoyage des fichiers temporaires utilisateur…", "Vérification du cache temporaire du navigateur…", "Nettoyage terminé.", "Seuls les fichiers temporaires éligibles sont supprimés." };
            string[] spanish = { "Limpieza automática al cerrar", "Limpiando archivos temporales aplicables…", "Deteniendo de forma segura…", "Cancelar", "Limpiando archivos temporales del usuario…", "Comprobando la caché temporal del navegador…", "Limpieza completada.", "Solo se eliminan archivos temporales aptos." };
            string[] italian = { "Pulizia automatica alla chiusura", "Pulizia dei file temporanei idonei…", "Arresto sicuro in corso…", "Annulla", "Pulizia dei file temporanei utente…", "Verifica della cache temporanea del browser…", "Pulizia completata.", "Vengono rimossi solo i file temporanei idonei." };
            string[] german = { "Automatische Bereinigung beim Beenden", "Zulässige temporäre Dateien werden bereinigt…", "Sicheres Beenden…", "Abbrechen", "Benutzer-Temporärdateien werden bereinigt…", "Browser-Cache wird überprüft…", "Bereinigung abgeschlossen.", "Es werden nur geeignete temporäre Dateien entfernt." };
            string[] portuguese = { "Limpeza automática ao fechar", "Limpando ficheiros temporários elegíveis…", "A parar em segurança…", "Cancelar", "Limpando ficheiros temporários do utilizador…", "A verificar a cache temporária do navegador…", "Limpeza concluída.", "Só são removidos ficheiros temporários elegíveis." };
            if (language == AppLanguage.Romanian) return romanian[index];
            if (language == AppLanguage.French) return french[index];
            if (language == AppLanguage.Spanish) return spanish[index];
            if (language == AppLanguage.Italian) return italian[index];
            if (language == AppLanguage.German) return german[index];
            if (language == AppLanguage.Portuguese) return portuguese[index];
            return english;
        }
    }
}
