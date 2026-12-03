using Microsoft.UI.Xaml.Controls;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class TechBoardPage : Page
{
    public TechBoardViewModel ViewModel { get; }
    private readonly AuthSession _session;

    public TechBoardPage()
    {
        ViewModel = App.Services.GetRequiredService<TechBoardViewModel>();
        _session = App.Services.GetRequiredService<AuthSession>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private void Job_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is TechJobDto job)
            JobNavigation.OpenJob(Frame, _session.User?.Role, job.Id);
    }
}
