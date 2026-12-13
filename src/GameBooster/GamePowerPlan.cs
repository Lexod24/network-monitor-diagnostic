using System;
using Microsoft.Win32;
using System.IO;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed class GamePowerPlan
    {
        internal static readonly Guid HighPerformanceScheme = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
        private readonly IGamePower power;
        private readonly IGameSettings settings;
        private readonly string PowerRecoveryValue;
        private readonly GameTranslation T;
        internal Guid? Original { get; private set; }
        internal bool Pending { get; private set; }
        internal string Status { get; set; }

        internal GamePowerPlan(IGamePower power, IGameSettings settings, GameTranslation translate)
        {
            this.power = power;
            this.settings = settings;
            T = translate;
            PowerRecoveryValue = "PreviousPowerScheme." + settings.MachineName;
        }

        internal void Recover()
        {
            Original = ReadPowerRecovery();
            Pending = Original.HasValue;
        }

        internal void Reconcile(bool active, bool wanted)
        {
            if (!Original.HasValue) return;
            if (!active || !wanted || Pending || !HasExternalPower())
                Restore();
            else
            {
                Guid? scheme = power.Current();
                if (scheme.HasValue && !ShouldRestorePowerPlan(scheme.Value, HighPerformanceScheme))
                    Restore();
            }
        }

        private bool HasExternalPower()
        {
            return power.Supply == PowerLineStatus.Online;
        }

        private Guid? ReadPowerRecovery()
        {
            try
            {
                string saved = settings.Read(PowerRecoveryValue, null) as string;
                return ParsePowerRecovery(saved);
            }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            return null;
        }

        internal static Guid? ParsePowerRecovery(string saved)
        {
            Guid original;
            if (Guid.TryParseExact(saved, "D", out original) && original != Guid.Empty && original != HighPerformanceScheme)
                return original;
            return null;
        }

        private void FinishPowerRecovery()
        {
            Original = null;
            Pending = false;
            try
            {
                settings.Delete(PowerRecoveryValue);
            }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }

        internal void Apply(bool wanted)
        {
            if (!wanted || Original.HasValue) return;
            if (!HasExternalPower())
            {
                Status = T("High performance requires AC power", "Planul Performanță ridicată necesită alimentare la priză", "Le mode Haute performance nécessite une alimentation secteur", "Alto rendimiento requiere alimentación de red", "Prestazioni elevate richiede l'alimentazione di rete", "Höchstleistung erfordert Netzbetrieb", "Alto desempenho requer alimentação da rede");
                return;
            }
            try
            {
                Guid? current = power.Current();
                if (!current.HasValue)
                {
                    Status = T("Windows could not read the active power plan", "Windows nu a putut citi planul de energie activ", "Windows n'a pas pu lire le mode d'alimentation actif", "Windows no pudo leer el plan de energía activo", "Impossibile leggere il piano energetico attivo", "Aktiver Windows-Energieplan konnte nicht gelesen werden", "O Windows não conseguiu ler o plano de energia ativo");
                    return;
                }
                if (current == HighPerformanceScheme)
                {
                    Status = T("High performance power plan is already active", "Planul Performanță ridicată este deja activ", "Le mode Haute performance est déjà actif", "El plan Alto rendimiento ya está activo", "Il piano Prestazioni elevate è già attivo", "Der Energieplan Höchstleistung ist bereits aktiv", "O plano Alto desempenho já está ativo");
                    return;
                }
                Guid target = HighPerformanceScheme;
                // Save the previous plan before the system-wide write so a restart can recover it.
                settings.Write(PowerRecoveryValue, current.Value.ToString("D"), RegistryValueKind.String);
                Original = current;
                uint setResult = power.Set(target);
                if (setResult != 0)
                {
                    FinishPowerRecovery();
                    Status = T("High performance plan is unavailable; your power plan was not changed", "Planul Performanță ridicată nu este disponibil; planul de energie nu a fost schimbat", "Mode Haute performance indisponible ; aucun changement effectué", "El plan Alto rendimiento no está disponible; no se cambió el plan", "Piano Prestazioni elevate non disponibile; nessuna modifica applicata", "Energieplan Höchstleistung nicht verfügbar; keine Änderung vorgenommen", "Plano Alto desempenho indisponível; o plano não foi alterado");
                    return;
                }
                Status = T("High performance power plan active for this game session", "Planul Performanță ridicată este activ pentru această sesiune", "Mode Haute performance actif pour cette session", "Plan Alto rendimiento activo durante esta sesión", "Piano Prestazioni elevate attivo per questa sessione", "Energieplan Höchstleistung für diese Sitzung aktiv", "Plano Alto desempenho ativo nesta sessão");
            }
            catch (Exception)
            {
                Pending = Original.HasValue;
                Status = T("Windows did not allow a temporary power plan change", "Windows nu a permis schimbarea temporară a planului de energie", "Windows n'a pas autorisé le changement temporaire du mode d'alimentation", "Windows no permitió cambiar temporalmente el plan de energía", "Windows non ha consentito la modifica temporanea del piano energetico", "Windows hat die temporäre Änderung des Energieplans nicht zugelassen", "O Windows não permitiu a alteração temporária do plano de energia");
            }
        }

        internal void Restore()
        {
            if (!Original.HasValue) return;
            Pending = true;
            Guid restore = Original.Value;
            try
            {
                Guid? active = power.Current();
                if (!active.HasValue)
                {
                    Status = T("Windows could not read the active plan to restore it; retrying", "Windows nu a putut citi planul activ pentru restaurare; reîncearcă", "Impossible de lire le mode actif pour le restaurer ; nouvelle tentative", "No se pudo leer el plan activo para restaurarlo; se volverá a intentar", "Impossibile leggere il piano attivo da ripristinare; nuovo tentativo", "Aktiver Plan zum Wiederherstellen nicht lesbar; erneuter Versuch", "Não foi possível ler o plano ativo para restaurar; nova tentativa");
                    return;
                }
                if (!ShouldRestorePowerPlan(active.Value, HighPerformanceScheme))
                {
                    FinishPowerRecovery();
                    Status = T("Your power plan changed during the game; it was left unchanged", "Planul de energie a fost schimbat în timpul jocului; a rămas neschimbat", "Le mode d'alimentation a changé pendant le jeu ; il reste inchangé", "El plan de energía cambió durante el juego; se dejó como está", "Il piano energetico è cambiato durante il gioco; è stato lasciato invariato", "Der Energieplan wurde während des Spiels geändert und bleibt unverändert", "O plano de energia mudou durante o jogo e foi mantido");
                    return;
                }
                uint setResult = power.Set(restore);
                if (setResult == 0)
                {
                    FinishPowerRecovery();
                    Status = T("Previous Windows power plan restored", "Planul de energie Windows anterior a fost restaurat", "Mode d'alimentation Windows précédent restauré", "Plan de energía de Windows anterior restaurado", "Piano energetico Windows precedente ripristinato", "Vorheriger Windows-Energieplan wiederhergestellt", "Plano de energia anterior do Windows restaurado");
                }
                else Status = T("Could not restore the previous Windows power plan; retrying", "Nu s-a putut restaura planul de energie anterior; reîncearcă", "Impossible de restaurer le mode précédent ; nouvelle tentative", "No se pudo restaurar el plan anterior; se volverá a intentar", "Impossibile ripristinare il piano precedente; nuovo tentativo", "Vorheriger Energieplan nicht wiederhergestellt; erneuter Versuch", "Não foi possível restaurar o plano anterior; nova tentativa");
            }
            catch (Exception)
            {
                Status = T("Could not restore the previous Windows power plan; retrying", "Nu s-a putut restaura planul de energie anterior; reîncearcă", "Impossible de restaurer le mode précédent ; nouvelle tentative", "No se pudo restaurar el plan anterior; se volverá a intentar", "Impossibile ripristinare il piano precedente; nuovo tentativo", "Vorheriger Energieplan nicht wiederhergestellt; erneuter Versuch", "Não foi possível restaurar o plano anterior; nova tentativa");
            }
        }

        internal static bool ShouldRestorePowerPlan(Guid activeScheme, Guid temporaryScheme)
        {
            return activeScheme == temporaryScheme;
        }
    }
}
