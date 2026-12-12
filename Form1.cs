namespace PAL_Labels_Printer
{
    public partial class Form1 : Form
    {
        public Form1()
        {
            InitializeComponent();
            // Reuses the exe's embedded ApplicationIcon for the title bar and taskbar.
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
    }
}
