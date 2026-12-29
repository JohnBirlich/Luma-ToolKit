using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LumaToolKit.ViewModels;

namespace LumaToolKit.Views.Pages;

public partial class CatalogPage : UserControl
{
    private MainViewModel? _subscribedVm;

    public CatalogPage()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => TryScrollToSelectedCategory();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_subscribedVm is not null)
        {
            _subscribedVm.PropertyChanged -= OnVmPropertyChanged;
            _subscribedVm = null;
        }

        if (e.NewValue is MainViewModel vm)
        {
            _subscribedVm = vm;
            _subscribedVm.PropertyChanged += OnVmPropertyChanged;
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.SelectedCategoryKey) ||
            e.PropertyName == nameof(MainViewModel.ActiveSection))
        {
            Dispatcher.InvokeAsync(TryScrollToSelectedCategory);
        }
    }

    private void TryScrollToSelectedCategory()
    {
        if (_subscribedVm is null) return;
        string key = _subscribedVm.SelectedCategoryKey;
        if (string.IsNullOrWhiteSpace(key) || string.Equals(key, "All", StringComparison.OrdinalIgnoreCase))
        {
            CategoryGroupsControl.ApplyTemplate();
            if (CategoryGroupsControl.Template.FindName("CatalogScrollViewer", CategoryGroupsControl) is ScrollViewer scroll)
                scroll.ScrollToTop();
            return;
        }

        // Find the category group container by Tag == key.
        if (FindGroupContainer(CategoryGroupsControl, key) is FrameworkElement target)
        {
            target.BringIntoView();
        }
        else
        {
            // The selected category filter reduces the items to its group. Its virtual
            // container may not exist yet, so reset the single scrolling surface.
            CategoryGroupsControl.ApplyTemplate();
            if (CategoryGroupsControl.Template.FindName("CatalogScrollViewer", CategoryGroupsControl) is ScrollViewer scroll)
                scroll.ScrollToTop();
        }
    }

    private static FrameworkElement? FindGroupContainer(DependencyObject root, string key)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement fe && string.Equals(fe.Tag as string, key, StringComparison.OrdinalIgnoreCase))
            {
                return fe;
            }

            var found = FindGroupContainer(child, key);
            if (found is not null) return found;
        }

        return null;
    }

    private void OnCardDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 &&
            sender is FrameworkElement { DataContext: AppCardViewModel card } &&
            DataContext is MainViewModel vm &&
            vm.LaunchAppCommand.CanExecute(card))
        {
            vm.LaunchAppCommand.Execute(card);
            e.Handled = true;
        }
    }
}
