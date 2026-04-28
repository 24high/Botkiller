using Botkiller.App.Models;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace Botkiller.App.Views
{
    public partial class ChangeReviewWindow : Window
    {
        public ChangeReviewWindow(IEnumerable<ChangeReviewItem> items)
        {
            InitializeComponent();
            var allItems = (items ?? Enumerable.Empty<ChangeReviewItem>()).ToList();
            Items = new ObservableCollection<ChangeReviewItem>(allItems);
            RegularItems = new ObservableCollection<ChangeReviewItem>(allItems.Where(item => item != null && !item.IsNotifyOnly));
            ForceEligibleItems = new ObservableCollection<ChangeReviewItem>(allItems.Where(item => item != null && item.IsNotifyOnly && item.CanForceChange));

            DataContext = this;
            StateChanged += OnStateChanged;
            UpdateMaximizeRestoreGlyph();
        }

        public ObservableCollection<ChangeReviewItem> Items { get; private set; }

        public ObservableCollection<ChangeReviewItem> RegularItems { get; private set; }

        public ObservableCollection<ChangeReviewItem> ForceEligibleItems { get; private set; }

        public bool HasRegularItems
        {
            get { return RegularItems.Any(); }
        }

        public bool HasForceEligibleItems
        {
            get { return ForceEligibleItems.Any(); }
        }

        private void ApplyClick(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }

        private void CancelClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void TitleBar_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ToggleWindowState();
                return;
            }

            DragMove();
        }

        private void MinimizeButton_OnClick(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void MaximizeRestoreButton_OnClick(object sender, RoutedEventArgs e)
        {
            ToggleWindowState();
        }

        private void CloseButton_OnClick(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void OnStateChanged(object sender, System.EventArgs e)
        {
            UpdateMaximizeRestoreGlyph();
        }

        private void ToggleWindowState()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private void UpdateMaximizeRestoreGlyph()
        {
            var maximizeRestoreIcon = FindName("MaximizeRestoreIcon") as TextBlock;
            if (maximizeRestoreIcon == null)
            {
                return;
            }

            maximizeRestoreIcon.Text = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        }
    }

    public sealed class BooleanToVisibilityConverter : IValueConverter
    {
        public static readonly BooleanToVisibilityConverter Instance = new BooleanToVisibilityConverter();

        public object Convert(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            var isVisible = value is bool booleanValue && booleanValue;
            if (string.Equals(parameter as string, "Invert", System.StringComparison.OrdinalIgnoreCase))
            {
                isVisible = !isVisible;
            }

            return isVisible ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            return value is Visibility visibility && visibility == Visibility.Visible;
        }
    }
}