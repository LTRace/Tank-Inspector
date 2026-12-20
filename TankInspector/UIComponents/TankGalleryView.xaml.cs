using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Smellyriver.TankInspector.UIComponents
{
    /// <summary>
    /// Interaction logic for TankGalleryView.xaml
    /// </summary>
    public partial class TankGalleryView : UserControl
    {

        internal TankGalleryViewModel ViewModel
        {
            get => this.DataContext as TankGalleryViewModel;
	        set => this.DataContext = value;
        }

        public TankGalleryView()
        {
            InitializeComponent();
        }

        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                this.ViewModel?.JumpToNextMatch();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                TechTreeFilter.Current.SearchText = string.Empty;
                e.Handled = true;
            }
        }

        private void ClearSearch_Click(object sender, RoutedEventArgs e)
        {
            TechTreeFilter.Current.SearchText = string.Empty;
            this.SearchBox.Focus();
        }

        private void ResetFilters_Click(object sender, RoutedEventArgs e) => TechTreeFilter.Current.Reset();

    }
}
