using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Smellyriver.TankInspector.UIComponents
{
    public partial class CompareView : UserControl
    {
        internal CompareViewModel ViewModel => this.DataContext as CompareViewModel;

        public CompareView()
        {
            InitializeComponent();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            this.ViewModel?.Hide();
        }

        private void UserControl_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (this.ViewModel != null && !string.IsNullOrEmpty(this.ViewModel.SearchText))
                    this.ViewModel.SearchText = string.Empty;
                else
                    this.ViewModel?.Hide();
            }
            else if (e.Key == Key.Enter && this.ViewModel != null && this.ViewModel.SearchResults.Count > 0)
            {
                e.Handled = true;
                this.ViewModel.AddSearchResult(this.ViewModel.SearchResults[0]);
            }
        }
    }
}
