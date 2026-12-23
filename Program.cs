using PAL_Labels_Printer.Logging;
using PAL_Labels_Printer.UI;

namespace PAL_Labels_Printer
{
    internal static class Program
    {
        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            AppDomain.CurrentDomain.UnhandledException += (_, e) => ReportFatal((Exception)e.ExceptionObject);
            TaskScheduler.UnobservedTaskException += (_, e) => Log.Error("Error in a background task", e.Exception);
            ApplicationConfiguration.Initialize();

            // Two running copies would overwrite each other's print list and block each other's files.
            using var running = new Mutex(false, @"Local\PAL Labels Printer", out bool first);
            if (!first)
            {
                MessageBox.Show("Aplicația este deja deschisă. O găsești în bara de activități Windows, în partea de jos a ecranului.",
                    "PAL Labels Printer", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            Log.Start();

            Log.SelfCheck();
            Data.ProductSearch.SelfCheck();
            Printing.PrintQueue.SelfCheck();
            UI.RoText.SelfCheck();
            Labels.ZplBarcode.SelfCheck();
            Labels.LabelTemplate.SelfCheck();
            Labels.LabelPreview.SelfCheck();
            var form = new MainForm();
            Application.ThreadException += (_, e) =>
            {
                Log.Error("Unexpected error", e.Exception);
                // Posted, because WinForms drops every error raised before this handler returns.
                if (form.IsHandleCreated)
                    form.BeginInvoke(form.ShowUnexpectedError);
            };
            Application.Run(form);
            Log.FlushAsync().Wait(TimeSpan.FromSeconds(2));
        }

        /// <summary>
        /// Runs when the process is about to end because of an error: the main window could not be created, or a
        /// background thread failed. There may be no window to open an in-app dialog in, so this is a system message box;
        /// then the log folder opens, since the button in Setări cannot be reached.
        /// </summary>
        private static void ReportFatal(Exception error)
        {
            Log.Error("Fatal error, the app closes", error);
            Log.FlushAsync().Wait(TimeSpan.FromSeconds(2));
            MessageBox.Show("Aplicația a întâmpinat o eroare și se închide.\n\n" +
                "Apasă OK ca să se deschidă folderul cu jurnalul de erori, apoi trimite fișierul selectat persoanei care " +
                "se ocupă de aplicație.", "PAL Labels Printer", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Log.ShowInFolderAsync().Wait(TimeSpan.FromSeconds(5));
        }
    }
}
