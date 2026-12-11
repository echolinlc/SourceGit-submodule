using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class BatchPull : UserControl
    {
        public BatchPull()
        {
            InitializeComponent();
        }

        private async void OnAnalyze(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.BatchPull vm)
                await vm.AnalyzeAsync();

            e.Handled = true;
        }
    }
}
