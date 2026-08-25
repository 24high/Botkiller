using Botkiller.App.Helpers;
using Botkiller.App.Services;
using Botkiller.App.ViewModels;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;

namespace Botkiller.App.Views
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();

            // The licence check runs in App.OnStartup, before this window is
            // constructed. The .NET Reactor check that used to sit here read
            // startuppurge.license and only showed a message box, so an
            // unlicensed copy carried on running anyway.

            var logService = new LogService();
            var signatureVerifier = new SignatureVerifier(logService);
            var registryHelper = new RegistryHelper(logService);
            var wmiHelper = new WmiHelper(logService);
            var taskSchedulerHelper = new TaskSchedulerHelper(logService);
            var serviceControllerFacade = new ServiceControllerFacade(logService, signatureVerifier);
            var backupManager = new BackupManager(registryHelper, taskSchedulerHelper, serviceControllerFacade, logService);
            var autorunScanner = new AutorunScanner(registryHelper, taskSchedulerHelper, wmiHelper, signatureVerifier, logService);
            var autorunRemover = new AutorunRemover(registryHelper, taskSchedulerHelper, logService);
            var serviceClassifier = new ServiceClassifier(logService);
            var driverInspector = new DriverInspector(registryHelper, wmiHelper, signatureVerifier, new PeInspector(), serviceControllerFacade);
            var rootkitScanner = new RootkitScanner(driverInspector, wmiHelper, registryHelper, taskSchedulerHelper, new EventLogHelper());
            var userPromptService = new UserPromptService();

            DataContext = new MainViewModel(autorunScanner, autorunRemover, backupManager, serviceControllerFacade, serviceClassifier, rootkitScanner, userPromptService, logService);
            StateChanged += OnStateChanged;
            UpdateMaximizeRestoreGlyph();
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