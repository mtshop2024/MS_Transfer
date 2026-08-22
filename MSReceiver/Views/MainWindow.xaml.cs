using System.Windows;

namespace MSReceiver.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
#if !DEBUG
        SimulateButton.Visibility = Visibility.Collapsed;
#endif
    }
}

