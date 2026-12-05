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
        /// <summary>Pushes the commits the direct dry run produced, after an explicit confirmation.</summary>
        private async void OnConfirmDirectPush(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (DataContext is ViewModels.BatchOperation vm)
                await vm.ConfirmDirectPushAsync();
        }
    }
}
