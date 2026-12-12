using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace NetworkMonitorApp
{
    internal sealed partial class GameBoosterPage
    {
        [DllImport("powrprof.dll")]
        private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);
        [DllImport("powrprof.dll")]
        private static extern uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid activePolicyGuid);
        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);

        private static bool HasExternalPower()
        {
            return SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online;
        }

        private static Guid? ReadActivePowerScheme()
        {
            IntPtr pointer = IntPtr.Zero;
            try
            {
                if (PowerGetActiveScheme(IntPtr.Zero, out pointer) != 0 || pointer == IntPtr.Zero) return null;
                return (Guid)Marshal.PtrToStructure(pointer, typeof(Guid));
            }
            finally { if (pointer != IntPtr.Zero) LocalFree(pointer); }
        }

        private static Guid? ReadPowerRecovery()
        {
            try
            {
                string saved = Registry.GetValue(Key, PowerRecoveryValue, null) as string;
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
            originalPowerScheme = null;
            powerRestorePending = false;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\NetworkSystemMonitor\GameBooster", true))
                    if (key != null) key.DeleteValue(PowerRecoveryValue, false);
            }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }

        private void ApplyGamePowerPlan()
        {
            if (!WantsGamePowerPlan || originalPowerScheme.HasValue) return;
            if (!HasExternalPower())
            {
                powerPlanBoostStatus = T("High performance requires AC power", "Planul Performanță ridicată necesită alimentare la priză", "Le mode Haute performance nécessite une alimentation secteur", "Alto rendimiento requiere alimentación de red", "Prestazioni elevate richiede l'alimentazione di rete", "Höchstleistung erfordert Netzbetrieb", "Alto desempenho requer alimentação da rede");
                return;
            }
            try
            {
                Guid? current = ReadActivePowerScheme();
                if (!current.HasValue)
                {
                    powerPlanBoostStatus = T("Windows could not read the active power plan", "Windows nu a putut citi planul de energie activ", "Windows n'a pas pu lire le mode d'alimentation actif", "Windows no pudo leer el plan de energía activo", "Impossibile leggere il piano energetico attivo", "Aktiver Windows-Energieplan konnte nicht gelesen werden", "O Windows não conseguiu ler o plano de energia ativo");
                    return;
                }
                if (current == HighPerformanceScheme)
                {
                    powerPlanBoostStatus = T("High performance power plan is already active", "Planul Performanță ridicată este deja activ", "Le mode Haute performance est déjà actif", "El plan Alto rendimiento ya está activo", "Il piano Prestazioni elevate è già attivo", "Der Energieplan Höchstleistung ist bereits aktiv", "O plano Alto desempenho já está ativo");
                    return;
                }
                Guid target = HighPerformanceScheme;
                // Save the previous plan before the system-wide write so a restart can recover it.
                Registry.SetValue(Key, PowerRecoveryValue, current.Value.ToString("D"), RegistryValueKind.String);
                originalPowerScheme = current;
                uint setResult = PowerSetActiveScheme(IntPtr.Zero, ref target);
                if (setResult != 0)
                {
                    FinishPowerRecovery();
                    powerPlanBoostStatus = T("High performance plan is unavailable; your power plan was not changed", "Planul Performanță ridicată nu este disponibil; planul de energie nu a fost schimbat", "Mode Haute performance indisponible ; aucun changement effectué", "El plan Alto rendimiento no está disponible; no se cambió el plan", "Piano Prestazioni elevate non disponibile; nessuna modifica applicata", "Energieplan Höchstleistung nicht verfügbar; keine Änderung vorgenommen", "Plano Alto desempenho indisponível; o plano não foi alterado");
                    return;
                }
                powerPlanBoostStatus = T("High performance power plan active for this game session", "Planul Performanță ridicată este activ pentru această sesiune", "Mode Haute performance actif pour cette session", "Plan Alto rendimiento activo durante esta sesión", "Piano Prestazioni elevate attivo per questa sessione", "Energieplan Höchstleistung für diese Sitzung aktiv", "Plano Alto desempenho ativo nesta sessão");
            }
            catch (Exception)
            {
                powerRestorePending = originalPowerScheme.HasValue;
                powerPlanBoostStatus = T("Windows did not allow a temporary power plan change", "Windows nu a permis schimbarea temporară a planului de energie", "Windows n'a pas autorisé le changement temporaire du mode d'alimentation", "Windows no permitió cambiar temporalmente el plan de energía", "Windows non ha consentito la modifica temporanea del piano energetico", "Windows hat die temporäre Änderung des Energieplans nicht zugelassen", "O Windows não permitiu a alteração temporária do plano de energia");
            }
        }

        private void RestoreGamePowerPlan()
        {
            if (!originalPowerScheme.HasValue) return;
            powerRestorePending = true;
            Guid restore = originalPowerScheme.Value;
            try
            {
                Guid? active = ReadActivePowerScheme();
                if (!active.HasValue)
                {
                    powerPlanBoostStatus = T("Windows could not read the active plan to restore it; retrying", "Windows nu a putut citi planul activ pentru restaurare; reîncearcă", "Impossible de lire le mode actif pour le restaurer ; nouvelle tentative", "No se pudo leer el plan activo para restaurarlo; se volverá a intentar", "Impossibile leggere il piano attivo da ripristinare; nuovo tentativo", "Aktiver Plan zum Wiederherstellen nicht lesbar; erneuter Versuch", "Não foi possível ler o plano ativo para restaurar; nova tentativa");
                    return;
                }
                if (!ShouldRestorePowerPlan(active.Value, HighPerformanceScheme))
                {
                    FinishPowerRecovery();
                    powerPlanBoostStatus = T("Your power plan changed during the game; it was left unchanged", "Planul de energie a fost schimbat în timpul jocului; a rămas neschimbat", "Le mode d'alimentation a changé pendant le jeu ; il reste inchangé", "El plan de energía cambió durante el juego; se dejó como está", "Il piano energetico è cambiato durante il gioco; è stato lasciato invariato", "Der Energieplan wurde während des Spiels geändert und bleibt unverändert", "O plano de energia mudou durante o jogo e foi mantido");
                    return;
                }
                uint setResult = PowerSetActiveScheme(IntPtr.Zero, ref restore);
                if (setResult == 0)
                {
                    FinishPowerRecovery();
                    powerPlanBoostStatus = T("Previous Windows power plan restored", "Planul de energie Windows anterior a fost restaurat", "Mode d'alimentation Windows précédent restauré", "Plan de energía de Windows anterior restaurado", "Piano energetico Windows precedente ripristinato", "Vorheriger Windows-Energieplan wiederhergestellt", "Plano de energia anterior do Windows restaurado");
                }
                else powerPlanBoostStatus = T("Could not restore the previous Windows power plan; retrying", "Nu s-a putut restaura planul de energie anterior; reîncearcă", "Impossible de restaurer le mode précédent ; nouvelle tentative", "No se pudo restaurar el plan anterior; se volverá a intentar", "Impossibile ripristinare il piano precedente; nuovo tentativo", "Vorheriger Energieplan nicht wiederhergestellt; erneuter Versuch", "Não foi possível restaurar o plano anterior; nova tentativa");
            }
            catch (Exception)
            {
                powerPlanBoostStatus = T("Could not restore the previous Windows power plan; retrying", "Nu s-a putut restaura planul de energie anterior; reîncearcă", "Impossible de restaurer le mode précédent ; nouvelle tentative", "No se pudo restaurar el plan anterior; se volverá a intentar", "Impossibile ripristinare il piano precedente; nuovo tentativo", "Vorheriger Energieplan nicht wiederhergestellt; erneuter Versuch", "Não foi possível restaurar o plano anterior; nova tentativa");
            }
        }

        internal static bool ShouldRestorePowerPlan(Guid activeScheme, Guid temporaryScheme)
        {
            return activeScheme == temporaryScheme;
        }
    }
}
