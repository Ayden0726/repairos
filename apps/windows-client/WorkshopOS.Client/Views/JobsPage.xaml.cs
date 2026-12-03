using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using WorkshopOS.Client.Models;
using WorkshopOS.Client.Services;
using WorkshopOS.Client.ViewModels;

namespace WorkshopOS.Client.Views;

public sealed partial class JobsPage : Page
{
    public JobsViewModel ViewModel { get; }
    private readonly AuthSession _session;

    public JobsPage()
    {
        ViewModel = App.Services.GetRequiredService<JobsViewModel>();
        _session = App.Services.GetRequiredService<AuthSession>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private async void FilterBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FilterBox.SelectedItem is ComboBoxItem item)
            ViewModel.Filter = item.Tag?.ToString() ?? "";
        if (ViewModel.LoadCommand.CanExecute(null))
            await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private async void Query_KeyUp(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && ViewModel.LoadCommand.CanExecute(null))
            await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private async void ViewMode_Click(object sender, RoutedEventArgs e)
    {
        // Clear table-only filter when switching to board so columns show the full pipeline.
        if (ViewModel.IsBoardView)
            ViewModel.Filter = "";
        if (ViewModel.LoadCommand.CanExecute(null))
            await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private void Jobs_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not JobRowDto job) return;
        JobNavigation.OpenJob(Frame, _session.User?.Role, job.Id);
    }

    private void BoardCard_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not BoardCardDto card || !card.IsJob) return;
        JobNavigation.OpenJob(Frame, _session.User?.Role, card.Id);
    }

    private async void Move_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: BoardMoveDto move })
            await ViewModel.MoveJobCommand.ExecuteAsync(move);
    }

    private async void CheckIn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: BoardCardDto card })
            await ViewModel.CheckInAppointmentCommand.ExecuteAsync(card);
    }
}
