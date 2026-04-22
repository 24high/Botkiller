using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using Botkiller.App.Services;

namespace Botkiller.App.Views
{
    public partial class CleanupSummaryWindow : Window
    {
        public CleanupSummaryWindow(string title, string summaryMessage, IEnumerable<string> errors)
        {
            InitializeComponent();

            var allErrors = (errors ?? Enumerable.Empty<string>())
                .Where(error => !string.IsNullOrWhiteSpace(error))
                .ToList();

            var localization = LocalizationService.Instance;

            WindowTitle = string.IsNullOrWhiteSpace(title) ? localization["cleanupSummary.windowTitle"] : title;
            SummaryMessage = summaryMessage ?? string.Empty;
            Errors = new ObservableCollection<string>(allErrors);
            ErrorHeading = allErrors.Count == 1
                ? localization["cleanupSummary.errorHeading.single"]
                : localization["cleanupSummary.errorHeading.plural"];

            DataContext = this;
        }

        public string WindowTitle { get; private set; }

        public string SummaryMessage { get; private set; }

        public ObservableCollection<string> Errors { get; private set; }

        public string ErrorHeading { get; private set; }

        private void CloseClick(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }
    }
}