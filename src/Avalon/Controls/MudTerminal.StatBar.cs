using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using Avalon.Models;

namespace Avalon.Controls;

public partial class MudTerminal
{
    private ICollectionView? _statBarView;

    /// <summary>
    /// Shows a shield above the command input for every variable marked Stat Bar Visible, following
    /// the profile's variables as they are added, removed, reordered or toggled.
    /// </summary>
    private void InitializeStatBar()
    {
        PropertyChangedEventManager.AddHandler(Game, Game_OnVariablesChanged, nameof(Game.Variables));
        BindStatBar();
    }

    private void Game_OnVariablesChanged(object? sender, PropertyChangedEventArgs e) => BindStatBar();

    private void BindStatBar()
    {
        if (_statBarView is not null)
        {
            CollectionChangedEventManager.RemoveHandler(_statBarView, StatBarView_OnCollectionChanged);
        }

        var source = new CollectionViewSource { Source = Game.Variables, IsLiveFilteringRequested = true, IsLiveSortingRequested = true };
        source.LiveFilteringProperties.Add(nameof(Variable.StatBarVisible));
        source.LiveSortingProperties.Add(nameof(Variable.DisplayOrder));
        source.SortDescriptions.Add(new SortDescription(nameof(Variable.DisplayOrder), ListSortDirection.Ascending));
        source.Filter += (_, e) => e.Accepted = e.Item is Variable { StatBarVisible: true };

        _statBarView = source.View;
        CollectionChangedEventManager.AddHandler(_statBarView, StatBarView_OnCollectionChanged);
        StatBarItems.ItemsSource = _statBarView;
        UpdateStatBarVisibility();
    }

    private void StatBarView_OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateStatBarVisibility();

    private void UpdateStatBarVisibility() =>
        StatBar.Visibility = _statBarView is { IsEmpty: false } ? Visibility.Visible : Visibility.Collapsed;

    private void DisposeStatBar()
    {
        PropertyChangedEventManager.RemoveHandler(Game, Game_OnVariablesChanged, nameof(Game.Variables));
        if (_statBarView is not null)
        {
            CollectionChangedEventManager.RemoveHandler(_statBarView, StatBarView_OnCollectionChanged);
            _statBarView = null;
        }

        StatBarItems.ItemsSource = null;
    }
}
