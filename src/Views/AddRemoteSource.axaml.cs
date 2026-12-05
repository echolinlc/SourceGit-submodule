using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class AddRemoteSource : UserControl
    {
        public AddRemoteSource()
        {
            InitializeComponent();
        }

        private async void OnDiscover(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.AddRemoteSource vm)
                await vm.DiscoverAsync();

            e.Handled = true;
        }
    }
}
