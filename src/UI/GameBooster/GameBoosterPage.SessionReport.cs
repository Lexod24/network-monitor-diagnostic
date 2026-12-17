using System;
using System.Drawing;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed partial class GameBoosterPage
    {
        private readonly GlassButton closeSessionReport = new GlassButton { Name = "CloseSessionReport", Text = "×" };
        private readonly Label sessionHeading = new Label { Name = "SessionHeading", UseMnemonic = false };
        private readonly Label sessionHint = new Label { Name = "SessionHint", UseMnemonic = false };
        private Action resizeSession;

        private void InitializeSessionReport(Control card)
        {
            sessionHeading.BackColor = sessionHint.BackColor = Color.Transparent;
            sessionHeading.Font = new Font("Segoe UI Semibold", 12F, FontStyle.Bold);
            sessionHeading.ForeColor = Color.FromArgb(142, 194, 255);
            sessionHint.Font = new Font("Segoe UI", 10F);
            sessionHint.ForeColor = LiquidGlassTheme.Text;
            report.UseMnemonic = false;
            closeSessionReport.Font = new Font("Segoe UI", 13F);
            closeSessionReport.Click += delegate
            {
                if (Active) return;
                lastName = null;
                if (!priorityBoost.Applied) priorityBoost.Status = null;
                if (!powerPlan.Pending) powerPlan.Status = null;
                Render();
            };
            card.Controls.AddRange(new Control[] { sessionHeading, sessionHint, closeSessionReport });
        }

        private static int PlaceSessionLabel(Label label, int top, int width)
        {
            int height = label.Text.Length == 0 ? 0 :
                label.GetPreferredSize(new Size(Math.Max(1, width), 0)).Height + 4;
            label.SetBounds(20, top, width, height);
            return top + height;
        }

        private int FitSessionReport(int width)
        {
            int y = PlaceSessionLabel(status, 18, width);
            if (lastName != null)
            {
                y += 8;
                closeSessionReport.SetBounds(20 + Math.Max(0, width - 34), y, 34, 32);
                y = Math.Max(y + 32, PlaceSessionLabel(sessionHeading, y, Math.Max(0, width - 44)));
            }
            y = PlaceSessionLabel(sessionHint, y + 6, width);
            if (report.Text.Length > 0) y = PlaceSessionLabel(report, y + 12, width);
            return y + 18;
        }

        private string SessionExplanation()
        {
            if (Active)
                return T("CPU, GPU, RAM and latency show system peaks since the game started, not live readings.",
                    "CPU, GPU, RAM și latența arată maximele sistemului de la pornirea jocului. Valorile curente pot fi mai mici.",
                    "CPU, GPU, RAM et latence indiquent les pics du système depuis le début de la partie, pas les valeurs instantanées.",
                    "CPU, GPU, RAM y latencia muestran los máximos del sistema desde el inicio del juego, no los valores actuales.",
                    "CPU, GPU, RAM e latenza indicano i picchi del sistema dall’avvio del gioco, non i valori attuali.",
                    "CPU, GPU, RAM und Latenz zeigen die Spitzenwerte des Systems seit Spielstart, keine aktuellen Messwerte.",
                    "CPU, GPU, RAM e latência mostram os máximos do sistema desde o início do jogo, não os valores atuais.");
            if (lastName != null)
                return T("CPU, GPU, RAM and latency show system peaks from the last session. Current readings may differ.",
                    "CPU, GPU, RAM și latența arată maximele sistemului din ultima sesiune. Aceste valori nu indică utilizarea actuală.",
                    "CPU, GPU, RAM et latence indiquent les pics du système lors de la dernière session. Les valeurs actuelles peuvent différer.",
                    "CPU, GPU, RAM y latencia indican los máximos del sistema en la última sesión. Los valores actuales pueden variar.",
                    "CPU, GPU, RAM e latenza indicano i picchi del sistema nell’ultima sessione. I valori attuali possono variare.",
                    "CPU, GPU, RAM und Latenz zeigen die Spitzenwerte des Systems aus der letzten Sitzung. Aktuelle Werte können abweichen.",
                    "CPU, GPU, RAM e latência indicam os máximos do sistema na última sessão. Os valores atuais podem diferir.");
            return T("Launch a saved game. Monitoring starts automatically and session statistics appear here.",
                "Pornește un joc salvat. Monitorizarea începe automat, iar statisticile sesiunii apar aici.",
                "Lancez un jeu enregistré. Le suivi démarre automatiquement et les statistiques de la session s’affichent ici.",
                "Abre un juego guardado. La supervisión comienza automáticamente y las estadísticas de la sesión aparecen aquí.",
                "Avvia un gioco salvato. Il monitoraggio inizia automaticamente e le statistiche della sessione appaiono qui.",
                "Starte ein gespeichertes Spiel. Die Überwachung beginnt automatisch und die Sitzungsstatistik erscheint hier.",
                "Inicie um jogo guardado. A monitorização começa automaticamente e as estatísticas da sessão aparecem aqui.");
        }

        private void PresentSession(string gameLabel, string details)
        {
            status.ForeColor = Active ? Color.FromArgb(110, 233, 195) : LiquidGlassTheme.Text;
            bool completed = !Active && lastName != null;
            closeSessionReport.AccessibleName = T("Close session report", "Închide raportul sesiunii",
                "Fermer le rapport de session", "Cerrar el informe de sesión", "Chiudi il resoconto della sessione",
                "Sitzungsbericht schließen", "Fechar relatório da sessão");
            closeSessionReport.Visible = completed;
            sessionHeading.Visible = lastName != null;
            string heading = completed ? T("Session ended", "Sesiune încheiată", "Session terminée",
                "Sesión finalizada", "Sessione terminata", "Sitzung beendet", "Sessão terminada") + " · " : "";
            sessionHeading.Text = lastName == null ? "" : heading + gameLabel + "   ·   " +
                (Active ? runtime.Elapsed : lastDuration).ToString(@"hh\:mm\:ss");
            sessionHint.Text = SessionExplanation();
            report.Text = details;
            report.Visible = details.Length > 0;
            if (resizeSession != null && FitSessionReport(Math.Max(0, status.Parent.ClientSize.Width - 40)) != status.Parent.Height)
                resizeSession();
        }
    }
}
