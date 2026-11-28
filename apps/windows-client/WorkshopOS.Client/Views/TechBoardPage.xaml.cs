using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class TechBoardPage : Page
{
    public TechBoardViewModel ViewModel { get; }

    public TechBoardPage()
    {
        ViewModel = App.Services.GetRequiredService<TechBoardViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private void Job_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is TechJobDto job)
            Frame?.Navigate(typeof(JobDetailPage), job.Id);
    }
}
