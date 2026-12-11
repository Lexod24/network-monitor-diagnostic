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
        internal static bool CanPromotePriority(ProcessPriorityClass priority)
        {
            return priority == ProcessPriorityClass.Normal || priority == ProcessPriorityClass.BelowNormal;
        }

        private void ApplyGamePriority(int processId)
        {
            if (processId <= 0 || !WantsGamePriority || priorityBoostHandle != null) return;
            SafeProcessHandle game = null;
            try
            {
                game = ProcessPath.OpenForPriority(processId);
                if (game.IsInvalid) throw new System.ComponentModel.Win32Exception();
                if (!Matches(sessionExecutable, ProcessPath.Read(game)))
                {
                    priorityBoostStatus = T("Game executable could not be verified", "Executabilul jocului nu a putut fi verificat", "Impossible de vérifier l’exécutable du jeu", "No se pudo verificar el ejecutable del juego", "Impossibile verificare l’eseguibile del gioco", "Spieldatei konnte nicht überprüft werden", "Não foi possível verificar o executável do jogo");
                    return;
                }
                ProcessPriorityClass current = ProcessPath.GetPriorityClass(game);
                if (current == 0) throw new System.ComponentModel.Win32Exception();
                if (!CanPromotePriority(current))
                {
                    priorityBoostStatus = T("The game's current priority was kept", "Prioritatea curentă a jocului a fost păstrată", "La priorité actuelle du jeu a été conservée", "Se mantuvo la prioridad actual del juego", "La priorità attuale del gioco è stata mantenuta", "Die aktuelle Spielpriorität wurde beibehalten", "A prioridade atual do jogo foi mantida");
                    return;
                }
                if (!ProcessPath.SetPriorityClass(game, ProcessPriorityClass.AboveNormal))
                    throw new System.ComponentModel.Win32Exception();
                originalPriority = current;
                priorityBoostHandle = game;
                game = null;
                priorityBoostStatus = T("Temporary Above normal priority is active", "Prioritatea temporară Peste normal este activă", "La priorité temporaire supérieure à la normale est active", "La prioridad temporal superior a lo normal está activa", "La priorità temporanea superiore al normale è attiva", "Temporäre Priorität Über normal ist aktiv", "A prioridade temporária Acima do normal está ativa");
            }
            catch (Exception)
            {
                priorityBoostStatus = T("Windows or the game denied the temporary priority change", "Windows sau jocul au refuzat schimbarea temporară a priorității", "Windows ou le jeu a refusé le changement temporaire de priorité", "Windows o el juego rechazaron el cambio temporal de prioridad", "Windows o il gioco hanno negato la modifica temporanea della priorità", "Windows oder das Spiel haben die temporäre Prioritätsänderung abgelehnt", "O Windows ou o jogo recusou a alteração temporária da prioridade");
            }
            finally { if (game != null) game.Dispose(); }
        }

        private void RestoreGamePriority()
        {
            SafeProcessHandle game = priorityBoostHandle;
            if (game == null) return;
            try
            {
                if (ProcessPath.HasExited(game))
                {
                    ClearPriorityRestoreState();
                    return;
                }
                ProcessPriorityClass current = ProcessPath.GetPriorityClass(game);
                if (current == 0) throw new System.ComponentModel.Win32Exception();
                if (current == ProcessPriorityClass.AboveNormal &&
                    !ProcessPath.SetPriorityClass(game, originalPriority))
                    throw new System.ComponentModel.Win32Exception();
                priorityBoostStatus = null;
                ClearPriorityRestoreState();
            }
            catch (Exception)
            {
                priorityBoostStatus = T("Could not restore the game's original priority; retrying", "Nu s-a putut restaura prioritatea inițială a jocului; reîncearcă", "Impossible de restaurer la priorité d'origine ; nouvelle tentative", "No se pudo restaurar la prioridad original; se volverá a intentar", "Impossibile ripristinare la priorità originale; nuovo tentativo", "Ursprüngliche Spielpriorität nicht wiederhergestellt; erneuter Versuch", "Não foi possível restaurar a prioridade original; nova tentativa");
            }
        }

        private void ClearPriorityRestoreState()
        {
            if (priorityBoostHandle != null) priorityBoostHandle.Dispose();
            priorityBoostHandle = null;
        }
    }
}
