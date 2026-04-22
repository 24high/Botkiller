using Botkiller.App.Models;
using Botkiller.App.Services;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Data;

namespace Botkiller.App.Views
{
    public partial class ChangeReviewWindow : Window
    {
        public ChangeReviewWindow(IEnumerable<ChangeReviewItem> items, bool dryRunMode)
        {
            InitializeComponent();
            var allItems = (items ?? Enumerable.Empty<ChangeReviewItem>()).ToList();
            Items = new ObservableCollection<ChangeReviewItem>(allItems);
            RegularItems = new ObservableCollection<ChangeReviewItem>(allItems.Where(item => item != null && !item.IsNotifyOnly));
            ScanOnlyItems = new ObservableCollection<ChangeReviewItem>(allItems.Where(item => item != null && item.IsNotifyOnly));
            var localization = LocalizationService.Instance;
            DryRunHint = dryRunMode
                ? localization["review.dryRun.enabled"]
                : localization["review.dryRun.disabled"];

            DataContext = this;
        }

        public ObservableCollection<ChangeReviewItem> Items { get; private set; }

        public ObservableCollection<ChangeReviewItem> RegularItems { get; private set; }

        public ObservableCollection<ChangeReviewItem> ScanOnlyItems { get; private set; }

        public string DryRunHint { get; private set; }

        public bool HasRegularItems
        {
            get { return RegularItems.Any(); }
        }

        public bool HasScanOnlyItems
        {
            get { return ScanOnlyItems.Any(); }
        }

        private void ApplyClick(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }

        private void CancelClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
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