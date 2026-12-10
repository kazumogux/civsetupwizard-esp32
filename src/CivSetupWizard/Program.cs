using System.Windows.Forms;
using CivSetupWizard.UI;

namespace CivSetupWizard;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
