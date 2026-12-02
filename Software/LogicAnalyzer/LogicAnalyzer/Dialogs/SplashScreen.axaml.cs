using Avalonia.Controls;
using LogicAnalyzer.Classes;

namespace LogicAnalyzer.Dialogs
{
    public partial class SplashScreen : Window
    {
        public SplashScreen()
        {
            InitializeComponent();
            txtVersion.Text = $"V{AppVersion.Short}";
        }
    }
}
