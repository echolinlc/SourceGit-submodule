using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class BatchOperation : UserControl
    {
        public BatchOperation()
        {
            InitializeComponent();
        }

        private async void OnAnalyze(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.BatchOperation vm)
                await vm.AnalyzeAsync();

            e.Handled = true;
        }

        private async void OnPushSelected(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.BatchOperation vm)
                await vm.PushSelectedAsync();

            e.Handled = true;
        }
    }
}
