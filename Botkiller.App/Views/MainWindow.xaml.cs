using Botkiller.App.Helpers;
using Botkiller.App.Services;
using Botkiller.App.ViewModels;
using System.Windows;

namespace Botkiller.App.Views
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();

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
        }
    }
}