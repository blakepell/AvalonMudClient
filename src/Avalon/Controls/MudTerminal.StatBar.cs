using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Avalon.Models;
using Mosaic.UI.Wpf.Themes;

namespace Avalon.Controls
{
    public partial class MudTerminal
    {
        private ICollectionView? _statBarView;
        private ObservableCollection<Variable>? _statBarSource;
        private readonly HashSet<Variable> _statBarWatched = [];
        private bool _statBarRefreshQueued;
        private FrameworkElement? _statBarDragContainer;
        private Point _statBarDragStart;
        private bool _statBarDragging;
        private TranslateTransform? _statBarDragSlide;
        private int _statBarDropIndex = -1;

        /// <summary>
        /// Shows a shield above the command input for every variable marked Stat Bar Visible, following
        /// the profile's variables as they are added, removed, reordered or toggled.
        /// </summary>
        private void InitializeStatBar()
        {
            PropertyChangedEventManager.AddHandler(Game, Game_OnVariablesChanged, nameof(Game.Variables));
            StatBarDropMarker.SetResourceReference(Shape.FillProperty, MosaicTheme.AccentBrush);
            BindStatBar();
        }

        private void Game_OnVariablesChanged(object? sender, PropertyChangedEventArgs e) => BindStatBar();

        /// <summary>
        /// Opens the stat bar's appearance settings in the Properties window.
        /// </summary>
        private void StatBarProperties_OnClick(object sender, RoutedEventArgs e)
        {
            _settings.StatBar ??= new StatBarSettings();
            ViewModels.AppCommands.ShowProperties(_settings.StatBar);
        }

        private void BindStatBar()
        {
            EndStatBarDrag(commit: false);
            UnbindStatBar();

            // The view is refreshed by hand when a variable's flag or order changes: live filtering does not
            // reliably drop an item whose flag is turned off.
            _statBarSource = Game.Variables;
            CollectionChangedEventManager.AddHandler(_statBarSource, StatBarSource_OnCollectionChanged);
            WatchStatBarVariables();

            // A view owned outright by the stat bar: a CollectionViewSource that nothing holds on to can lose its
            // filter, after which a refresh shows every variable.
            var view = new ListCollectionView(_statBarSource)
            {
                Filter = item => item is Variable { StatBarVisible: true }
            };
            view.SortDescriptions.Add(new SortDescription(nameof(Variable.DisplayOrder), ListSortDirection.Ascending));

            _statBarView = view;
            CollectionChangedEventManager.AddHandler(_statBarView, StatBarView_OnCollectionChanged);
            StatBarItems.ItemsSource = _statBarView;
            UpdateStatBarVisibility();
        }

        private void UnbindStatBar()
        {
            if (_statBarSource is not null)
            {
                CollectionChangedEventManager.RemoveHandler(_statBarSource, StatBarSource_OnCollectionChanged);
                _statBarSource = null;
            }

            foreach (var variable in _statBarWatched)
            {
                PropertyChangedEventManager.RemoveHandler(variable, StatBarVariable_OnPropertyChanged, string.Empty);
            }

            _statBarWatched.Clear();
            if (_statBarView is not null)
            {
                CollectionChangedEventManager.RemoveHandler(_statBarView, StatBarView_OnCollectionChanged);
                _statBarView = null;
            }
        }

        private void StatBarSource_OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => WatchStatBarVariables();

        /// <summary>
        /// Listens to every variable in the profile, and stops listening to ones that were removed.
        /// </summary>
        private void WatchStatBarVariables()
        {
            if (_statBarSource is null)
            {
                return;
            }

            var current = _statBarSource.ToHashSet();
            foreach (var removed in _statBarWatched.Where(variable => !current.Contains(variable)).ToList())
            {
                PropertyChangedEventManager.RemoveHandler(removed, StatBarVariable_OnPropertyChanged, string.Empty);
                _statBarWatched.Remove(removed);
            }

            foreach (var added in current)
            {
                if (_statBarWatched.Add(added))
                {
                    PropertyChangedEventManager.AddHandler(added, StatBarVariable_OnPropertyChanged, string.Empty);
                }
            }
        }

        private void StatBarVariable_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is null or "" or nameof(Variable.StatBarVisible) or nameof(Variable.DisplayOrder))
            {
                QueueStatBarRefresh();
            }
        }

        /// <summary>
        /// Refreshes the stat bar once, after a burst of changes such as a reorder renumbering several variables.
        /// </summary>
        private void QueueStatBarRefresh()
        {
            if (_statBarRefreshQueued)
            {
                return;
            }

            _statBarRefreshQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.DataBind, () =>
            {
                _statBarRefreshQueued = false;
                if (_disposed || _statBarView is null)
                {
                    return;
                }

                EndStatBarDrag(commit: false);
                _statBarView.Refresh();
                UpdateStatBarVisibility();
            });
        }

        private void StatBarView_OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateStatBarVisibility();

        private void UpdateStatBarVisibility() =>
            StatBar.Visibility = _statBarView is { IsEmpty: false } ? Visibility.Visible : Visibility.Collapsed;

        private void DisposeStatBar()
        {
            EndStatBarDrag(commit: false);
            PropertyChangedEventManager.RemoveHandler(Game, Game_OnVariablesChanged, nameof(Game.Variables));
            UnbindStatBar();
            StatBarItems.ItemsSource = null;
        }

        private void StatBarItems_OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _statBarDragContainer = ItemsControl.ContainerFromElement(StatBarItems, (DependencyObject)e.OriginalSource) as FrameworkElement;
            _statBarDragStart = e.GetPosition(StatBarItems);
        }

        private void StatBarItems_OnPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_statBarDragContainer is null)
            {
                return;
            }

            if (e.LeftButton != MouseButtonState.Pressed)
            {
                EndStatBarDrag(commit: false);
                return;
            }

            var position = e.GetPosition(StatBarItems);
            if (!_statBarDragging)
            {
                if (Math.Abs(position.X - _statBarDragStart.X) < SystemParameters.MinimumHorizontalDragDistance)
                {
                    return;
                }

                // Slide the shield along with the mouse, drawn over its neighbors.  Everything is set up before
                // the capture because CaptureMouse raises a mouse move of its own before it returns.
                _statBarDragSlide = new TranslateTransform();
                _statBarDragContainer.RenderTransform = _statBarDragSlide;
                _statBarDragContainer.Opacity = 0.7;
                Panel.SetZIndex(_statBarDragContainer, 1);
                StatBarDropMarker.Visibility = Visibility.Visible;
                _statBarDragging = true;
                StatBarItems.CaptureMouse();
                if (!_statBarDragging)
                {
                    return;
                }
            }

            if (_statBarDragSlide is null)
            {
                return;
            }

            _statBarDragSlide.X = position.X - _statBarDragStart.X;
            UpdateStatBarDropMarker(position.X);
            e.Handled = true;
        }

        private void StatBarItems_OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_statBarDragging)
            {
                e.Handled = true;
            }

            EndStatBarDrag(commit: true);
        }

        private void StatBarItems_OnLostMouseCapture(object sender, MouseEventArgs e) => EndStatBarDrag(commit: false);

        /// <summary>
        /// Finds the gap nearest the mouse, the index the dragged shield would be inserted at, and moves the marker there.
        /// </summary>
        private void UpdateStatBarDropMarker(double x)
        {
            var containers = GetStatBarContainers();
            _statBarDropIndex = containers.Count;
            for (int i = 0; i < containers.Count; i++)
            {
                var (left, width) = GetStatBarBounds(containers[i]);
                if (x < left + width / 2)
                {
                    _statBarDropIndex = i;
                    break;
                }
            }

            // Each shield has a 6px right margin, so the gap before a shield ends at its left edge.
            double markerX = 0;
            if (containers.Count > 0)
            {
                markerX = _statBarDropIndex < containers.Count
                    ? GetStatBarBounds(containers[_statBarDropIndex]).Left - 4
                    : GetStatBarBounds(containers[^1]) is var (lastLeft, lastWidth) ? lastLeft + lastWidth - 4 : 0;
            }

            Canvas.SetLeft(StatBarDropMarker, Math.Max(-4, markerX));
        }

        private List<FrameworkElement> GetStatBarContainers()
        {
            var containers = new List<FrameworkElement>(StatBarItems.Items.Count);
            for (int i = 0; i < StatBarItems.Items.Count; i++)
            {
                if (StatBarItems.ItemContainerGenerator.ContainerFromIndex(i) is FrameworkElement container)
                {
                    containers.Add(container);
                }
            }

            return containers;
        }

        /// <summary>
        /// Returns a shield's position in the bar, ignoring the slide applied while it is dragged.
        /// </summary>
        private (double Left, double Width) GetStatBarBounds(FrameworkElement container)
        {
            var left = container.TranslatePoint(new Point(0, 0), StatBarItems).X;
            if (ReferenceEquals(container, _statBarDragContainer) && _statBarDragSlide is not null)
            {
                left -= _statBarDragSlide.X;
            }

            return (left, container.ActualWidth);
        }

        private void EndStatBarDrag(bool commit)
        {
            var container = _statBarDragContainer;
            var dragging = _statBarDragging;
            var dropIndex = _statBarDropIndex;
            _statBarDragContainer = null;
            _statBarDragging = false;
            _statBarDragSlide = null;
            _statBarDropIndex = -1;

            if (!dragging || container is null)
            {
                return;
            }

            container.RenderTransform = Transform.Identity;
            container.ClearValue(OpacityProperty);
            container.ClearValue(Panel.ZIndexProperty);
            StatBarDropMarker.Visibility = Visibility.Collapsed;
            if (StatBarItems.IsMouseCaptured)
            {
                StatBarItems.ReleaseMouseCapture();
            }

            if (commit && dropIndex >= 0 && StatBarItems.ItemContainerGenerator.ItemFromContainer(container) is Variable variable)
            {
                MoveStatBarVariable(variable, dropIndex);
            }
        }

        /// <summary>
        /// Moves a variable to a new place on the stat bar and renumbers the stat bar variables to match.
        /// The display order values they already use are handed back out in the new order, so their places
        /// among the other variables in the Variables window are kept, unless those values are shared.
        /// </summary>
        private void MoveStatBarVariable(Variable variable, int insertIndex)
        {
            var ordered = StatBarItems.Items.OfType<Variable>().ToList();
            var from = ordered.IndexOf(variable);
            if (from < 0)
            {
                return;
            }

            var to = insertIndex > from ? insertIndex - 1 : insertIndex;
            if (to == from)
            {
                return;
            }

            var slots = ordered.Select(item => item.DisplayOrder).Order().ToList();
            if (slots.Distinct().Count() != slots.Count)
            {
                slots = Enumerable.Range(slots[0], slots.Count).ToList();
            }

            ordered.RemoveAt(from);
            ordered.Insert(to, variable);
            for (int i = 0; i < ordered.Count; i++)
            {
                ordered[i].DisplayOrder = slots[i];
            }
        }
    }
}
