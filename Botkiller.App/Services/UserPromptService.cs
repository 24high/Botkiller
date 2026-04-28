using Botkiller.App.Models;
using Botkiller.App.Views;
using Microsoft.Win32;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;

namespace Botkiller.App.Services
{
    public sealed class UserPromptService
    {
        public bool Confirm(string title, string message, MessageBoxImage image)
        {
            return ShowMessageDialog(title, message, image, MessageBoxButton.YesNo, MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        public void ShowInfo(string title, string message)
        {
            ShowMessageDialog(title, message, MessageBoxImage.Information, MessageBoxButton.OK, MessageBoxResult.OK);
        }

        public void ShowWarning(string title, string message)
        {
            ShowMessageDialog(title, message, MessageBoxImage.Warning, MessageBoxButton.OK, MessageBoxResult.OK);
        }

        public void ShowError(string title, string message)
        {
            ShowMessageDialog(title, message, MessageBoxImage.Error, MessageBoxButton.OK, MessageBoxResult.OK);
        }

        public void ShowCleanupSummary(string title, string summaryMessage, IEnumerable<string> errors)
        {
            var dialog = new CleanupSummaryWindow(title, summaryMessage, errors == null ? new List<string>() : errors.Where(entry => !string.IsNullOrWhiteSpace(entry)).ToList());
            if (Application.Current != null && Application.Current.MainWindow != null && Application.Current.MainWindow != dialog)
            {
                dialog.Owner = Application.Current.MainWindow;
            }

            dialog.ShowDialog();
        }

        public void ShowCleanupSummary(string windowTitle, string summaryMessageTitle, string summaryMessage, IEnumerable<string> errors)
        {
            var effectiveSummary = string.IsNullOrWhiteSpace(summaryMessageTitle)
                ? summaryMessage
                : summaryMessageTitle + "\n\n" + (summaryMessage ?? string.Empty);

            ShowCleanupSummary(windowTitle, effectiveSummary, errors);
        }

        public bool ReviewPendingChanges(IList<ChangeReviewItem> items)
        {
            var dialog = new ChangeReviewWindow(items);
            if (Application.Current != null && Application.Current.MainWindow != null && Application.Current.MainWindow != dialog)
            {
                dialog.Owner = Application.Current.MainWindow;
            }

            return dialog.ShowDialog() == true;
        }

        public string ShowSaveDialog(string title, string filter, string defaultFileName)
        {
            var dialog = new SaveFileDialog
            {
                Title = title,
                Filter = filter,
                FileName = defaultFileName,
                AddExtension = true,
                OverwritePrompt = true
            };

            return dialog.ShowDialog() == true ? dialog.FileName : string.Empty;
        }

        public string ShowOpenDialog(string title, string filter)
        {
            var dialog = new OpenFileDialog
            {
                Title = title,
                Filter = filter,
                CheckFileExists = true,
                Multiselect = false
            };

            return dialog.ShowDialog() == true ? dialog.FileName : string.Empty;
        }

        public void OpenWithShell(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        private static MessageBoxResult ShowMessageDialog(string title, string message, MessageBoxImage image, MessageBoxButton buttons, MessageBoxResult defaultResult)
        {
            var dialog = new MessageDialogWindow(title, message, image, buttons, defaultResult);
            if (Application.Current != null && Application.Current.MainWindow != null && Application.Current.MainWindow != dialog)
            {
                dialog.Owner = Application.Current.MainWindow;
            }

            dialog.ShowDialog();
            return dialog.Result;
        }
    }
}