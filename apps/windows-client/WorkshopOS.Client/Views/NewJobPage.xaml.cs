using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class NewJobPage : Page
{
    public NewJobViewModel ViewModel { get; }
    public NewJobPage()
    {
        ViewModel = App.Services.GetRequiredService<NewJobViewModel>();
        InitializeComponent();
        ViewModel.Created = id => Frame?.Navigate(typeof(JobDetailPage), id);
    }
}
