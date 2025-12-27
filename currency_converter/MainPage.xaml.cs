using currency_converter.ViewModel;
using Microsoft.Maui.Controls;

namespace currency_converter
{
    public partial class MainPage : ContentPage
    {
        public MainPage()
        {
            InitializeComponent();
            BindingContext = new ConverterLogic();
        }
    }
}