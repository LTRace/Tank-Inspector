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
                this.ViewModel?.Hide();
            }
        }
    }
}
