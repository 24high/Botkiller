using Botkiller.App.Models;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;

namespace Botkiller.App.Views
{
    public partial class ChangeReviewWindow : Window
    {
        public ChangeReviewWindow(IEnumerable<ChangeReviewItem> items, bool dryRunMode)
        {
            InitializeComponent();
            Items = new ObservableCollection<ChangeReviewItem>((items ?? Enumerable.Empty<ChangeReviewItem>()).ToList());
            DryRunHint = dryRunMode
                ? "Dry-Run ist aktiv. Es wird weiterhin ein frisches Backup erfasst, aber es werden keine Änderungen geschrieben."
                : "Vor allen freigegebenen Änderungen wird ein frisches Backup erzeugt. Danach werden nur die in diesem Dialog bestätigten Einträge angewendet.";

            DataContext = this;
        }

        public ObservableCollection<ChangeReviewItem> Items { get; private set; }

        public string DryRunHint { get; private set; }

        private void ApplyClick(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }

        private void CancelClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}