using System;
using System.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace NetworkMonitorApp
{
    internal delegate string GameTranslation(params string[] values);

    internal interface IGamePriority
    {
        SafeProcessHandle OpenForPriority(int processId);
        string Read(SafeProcessHandle game);
        ProcessPriorityClass GetPriorityClass(SafeProcessHandle game);
        bool SetPriorityClass(SafeProcessHandle game, ProcessPriorityClass priority);
        bool HasExited(SafeProcessHandle game);
        ProcessPriorityClass ReadPriority(int pid, string path);
    }

    internal sealed class GamePriority
    {
        private readonly IGamePriority processes;
        private readonly GameTranslation T;
        private SafeProcessHandle priorityBoostHandle;
        internal ProcessPriorityClass Original { get; private set; }
        internal string Status { get; set; }
        internal bool Applied { get { return priorityBoostHandle != null; } }

        internal GamePriority(IGamePriority processes, GameTranslation translate)
        {
            this.processes = processes;
            T = translate;
        }

        internal static bool CanPromotePriority(ProcessPriorityClass priority)
        {
            return priority == ProcessPriorityClass.Normal || priority == ProcessPriorityClass.BelowNormal;
        }

        internal void Apply(int processId, bool wanted, string sessionExecutable)
        {
            if (processId <= 0 || !wanted || priorityBoostHandle != null) return;
            SafeProcessHandle game = null;
            try
            {
                game = processes.OpenForPriority(processId);
                if (game.IsInvalid) throw new System.ComponentModel.Win32Exception();
                if (!GameDetection.Matches(sessionExecutable, processes.Read(game)))
                {
                    Status = T("Game executable could not be verified", "Executabilul jocului nu a putut fi verificat", "Impossible de vérifier l’exécutable du jeu", "No se pudo verificar el ejecutable del juego", "Impossibile verificare l’eseguibile del gioco", "Spieldatei konnte nicht überprüft werden", "Não foi possível verificar o executável do jogo");
                    return;
                }
                ProcessPriorityClass current = processes.GetPriorityClass(game);
                if (current == 0) throw new System.ComponentModel.Win32Exception();
                if (!CanPromotePriority(current))
                {
                    Status = T("The game's current priority was kept", "Prioritatea curentă a jocului a fost păstrată", "La priorité actuelle du jeu a été conservée", "Se mantuvo la prioridad actual del juego", "La priorità attuale del gioco è stata mantenuta", "Die aktuelle Spielpriorität wurde beibehalten", "A prioridade atual do jogo foi mantida");
                    return;
                }
                if (!processes.SetPriorityClass(game, ProcessPriorityClass.AboveNormal))
                    throw new System.ComponentModel.Win32Exception();
                Original = current;
                priorityBoostHandle = game;
                game = null;
                Status = T("Temporary Above normal priority is active", "Prioritatea temporară Peste normal este activă", "La priorité temporaire supérieure à la normale est active", "La prioridad temporal superior a lo normal está activa", "La priorità temporanea superiore al normale è attiva", "Temporäre Priorität Über normal ist aktiv", "A prioridade temporária Acima do normal está ativa");
            }
            catch (Exception)
            {
                Status = T("Windows or the game denied the temporary priority change", "Windows sau jocul au refuzat schimbarea temporară a priorității", "Windows ou le jeu a refusé le changement temporaire de priorité", "Windows o el juego rechazaron el cambio temporal de prioridad", "Windows o il gioco hanno negato la modifica temporanea della priorità", "Windows oder das Spiel haben die temporäre Prioritätsänderung abgelehnt", "O Windows ou o jogo recusou a alteração temporária da prioridade");
            }
            finally { if (game != null) game.Dispose(); }
        }

        internal void Restore()
        {
            SafeProcessHandle game = priorityBoostHandle;
            if (game == null) return;
            try
            {
                if (processes.HasExited(game))
                {
                    ClearPriorityRestoreState();
                    return;
                }
                ProcessPriorityClass current = processes.GetPriorityClass(game);
                if (current == 0) throw new System.ComponentModel.Win32Exception();
                if (current == ProcessPriorityClass.AboveNormal &&
                    !processes.SetPriorityClass(game, Original))
                    throw new System.ComponentModel.Win32Exception();
                Status = null;
                ClearPriorityRestoreState();
            }
            catch (Exception)
            {
                Status = T("Could not restore the game's original priority; retrying", "Nu s-a putut restaura prioritatea inițială a jocului; reîncearcă", "Impossible de restaurer la priorité d'origine ; nouvelle tentative", "No se pudo restaurar la prioridad original; se volverá a intentar", "Impossibile ripristinare la priorità originale; nuovo tentativo", "Ursprüngliche Spielpriorität nicht wiederhergestellt; erneuter Versuch", "Não foi possível restaurar a prioridade original; nova tentativa");
            }
        }

        internal void ClearPriorityRestoreState()
        {
            if (priorityBoostHandle != null) priorityBoostHandle.Dispose();
            priorityBoostHandle = null;
        }
    }
}
