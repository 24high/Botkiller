using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
            StateChanged += OnStateChanged;
            UpdateMaximizeRestoreGlyph();
        }

        public string WindowTitle { get; private set; }

        public string SummaryMessage { get; private set; }

        public ObservableCollection<string> Errors { get; private set; }

        public string ErrorHeading { get; private set; }

        private void CloseClick(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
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
}