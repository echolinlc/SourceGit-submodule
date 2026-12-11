using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class BatchCommit : UserControl
    {
        public BatchCommit()
        {
            InitializeComponent();
        }

        private async void OnAnalyze(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.BatchCommit vm)
                await vm.AnalyzeAsync();

            e.Handled = true;
        }

        private void OnDeleteCandidate(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { CommandParameter: ViewModels.BatchCandidateRow row } ||
                DataContext is not ViewModels.BatchCommit vm)
                return;

            SourceGit.Models.BatchCandidateStore.Remove(row.Id);
            vm.Candidates.Remove(row);
            e.Handled = true;
        }
    }
}
