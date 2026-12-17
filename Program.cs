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
            Data.ProductSearch.SelfCheck();
            Printing.PrintQueue.SelfCheck();
            UI.RoText.SelfCheck();
            Labels.ZplBarcode.SelfCheck();
            Labels.LabelTemplate.SelfCheck();
            Labels.LabelPreview.SelfCheck();
            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm());
        }
    }
}
